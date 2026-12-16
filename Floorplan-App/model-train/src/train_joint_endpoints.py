"""Train the MiT-U-Net decoder tail, segmentation projection, and door endpoint head."""
import argparse
import json
import math
from pathlib import Path
import random
import shutil
import time

import numpy as np
import torch
from torch.nn import functional as F
from torch.utils.data import DataLoader

from endpoint_data import FULL_MANIFEST, EndpointPlans, collate, sha
from endpoint_model import EndpointMiT, gaussian_focal, load_base, model_digest
from evaluate_endpoints import evaluate
from train import loss_weights


MAIN_EPOCHS = 20
EXTRA_EPOCHS = 10
PATIENCE = 5


def save_json(path, data):
    temporary = path.with_suffix('.partial')
    temporary.write_text(json.dumps(data, indent=2, allow_nan=False) + '\n', encoding='utf-8')
    temporary.replace(path)


def trainable_modules(model):
    return {'decoder_tail': model.base.blocks[-1], 'segmentation': model.base.head,
            'endpoint': model.endpoint}


def frozen_digest(model):
    return tuple(model_digest(m) for m in (model.base.encoder, *model.base.blocks[:-1]))


def enable_joint(model):
    model.enable_joint_decoder()
    model.base.head.requires_grad_(True)
    expected = {id(p) for m in trainable_modules(model).values() for p in m.parameters()}
    assert {id(p) for p in model.parameters() if p.requires_grad} == expected


def check_frozen(model, expected):
    parts = (model.base.encoder, *model.base.blocks[:-1])
    assert all(not child.training for part in parts for child in part.modules())
    assert all(not p.requires_grad and p.grad is None for part in parts for p in part.parameters())
    assert frozen_digest(model) == expected


def losses_for(model, batch, config, weights, device):
    images = batch['image'].to(device)
    segmentation = batch['segmentation'].to(device)
    heat = batch['heat'].to(device)
    valid = batch['valid'].to(device)
    with torch.autocast(device_type=device.type, enabled=device.type == 'cuda'):
        logits, endpoints = model(images)
        logits = F.interpolate(logits, segmentation.shape[-2:], mode='bilinear', align_corners=False)
        room_weight, icon_weight = weights or (None, None)
        room = F.cross_entropy(logits[:, :12], segmentation[:, 0], weight=room_weight, ignore_index=255)
        icon = F.cross_entropy(logits[:, 12:], segmentation[:, 1], weight=icon_weight, ignore_index=255)
    ep = gaussian_focal(endpoints.float(), heat, valid, config['focal_alpha'], config['focal_beta'])
    total = room.float() + icon.float() + config['endpoint_weight'] * ep
    if not torch.isfinite(total):
        raise ValueError('Non-finite joint loss')
    return total, room, icon, ep


def optimizer_for(model, config):
    modules = trainable_modules(model)
    groups = [{'params': modules[name].parameters(),
               'lr': config['lr'] if name == 'endpoint' else config['decoder_lr'], 'name': name}
              for name in modules]
    return torch.optim.AdamW(groups, weight_decay=config['weight_decay'])


def make_schedule(optimizer, steps, config):
    warmup = max(1, round(steps * config['warmup_fraction']))
    floor = config['min_lr'] / config['lr']

    def factor(step):
        if step < warmup:
            return (step + 1) / warmup
        progress = min(1., (step - warmup) / max(1, steps - warmup))
        return floor + (1 - floor) * .5 * (1 + math.cos(math.pi * progress))

    return torch.optim.lr_scheduler.LambdaLR(optimizer, factor)


def summarize(result):
    scores = result['object']['0.5']
    return dict(door_f1=scores['C']['f1'] or 0.,
                door_f1_without_endpoint=scores['B']['f1'] or 0.,
                endpoint_f1_4px=result['raw_endpoints']['4']['f1'],
                room_miou=result['segmentation']['rooms']['miou'],
                icon_miou=result['segmentation']['icons']['miou'],
                door_pixel_f1=result['segmentation']['icons']['f1'][2])


def evaluate_joint(args, manifest, labels, config, model, device, cohort):
    result = evaluate(args.data, args.raw, manifest, labels, config, model, device, cohort)
    # The shared evaluator's A aliases B. This run uses the joint masks for B/C/D.
    result.pop('ab_segmentation_exact')
    result['segmentation_scope'] = 'Joint masks shared by B, C and D'
    result['arms'] = {'B': 'Joint masks + wall thickness',
                      'C': 'B + learned endpoints', 'D': 'B + SVG endpoints (diagnostic)'}
    for scores in result['object'].values():
        scores.pop('A')
    result['object_width_buckets'].pop('A')
    for plan in result['plans']:
        for scores in plan['scores'].values():
            scores.pop('A')
    return result


def smoke(model, weights, loader, config, device, frozen):
    optimizer = optimizer_for(model, config)
    previous = {name: model_digest(m) for name, m in trainable_modules(model).items()}
    model.train()
    batch = next(iter(loader))
    total, *_ = losses_for(model, batch, config, weights, device)
    optimizer.zero_grad(set_to_none=True)
    total.backward()
    for name, module in trainable_modules(model).items():
        gradients = [p.grad for p in module.parameters()]
        assert all(g is not None and torch.isfinite(g).all() for g in gradients), name
        assert any(torch.count_nonzero(g).item() for g in gradients), name
    optimizer.step()
    check_frozen(model, frozen)
    assert all(previous[name] != model_digest(m) for name, m in trainable_modules(model).items())
    print('Joint smoke test passed', flush=True)


def save_state(path, model, config, epoch, labels_sha):
    temporary = path.with_suffix('.partial')
    torch.save(dict(epoch=epoch, config=config, manifest_sha256=FULL_MANIFEST,
                    labels_sha256=labels_sha,
                    modules={name: m.state_dict() for name, m in trainable_modules(model).items()}),
               temporary)
    temporary.replace(path)


def segmentation_eligible(summary, baseline, config):
    return all(summary[key] >= baseline[key] - config['max_miou_drop']
               for key in ('room_miou', 'icon_miou'))


def train(args, loader, manifest, labels, config, model, device, weights, frozen):
    args.out.mkdir(parents=True, exist_ok=False)
    labels_sha = sha(args.labels)
    baseline_result = evaluate_joint(args, manifest, labels, config, model, device, 'development')
    baseline = summarize(baseline_result)
    baseline['door_f1'] = baseline['door_f1_without_endpoint']
    baseline['endpoint_f1_4px'] = None
    save_json(args.out / 'baseline-development.json', baseline_result)
    save_json(args.out / 'environment.json', dict(
        config=config, gpu=torch.cuda.get_device_name(), torch=str(torch.__version__),
        trainer_sha256=sha(Path(__file__)), labels_sha256=labels_sha,
        trainable_params={name: sum(p.numel() for p in module.parameters())
                          for name, module in trainable_modules(model).items()}))
    optimizer = optimizer_for(model, config)
    accumulation = config['accumulation']
    schedule = make_schedule(optimizer, MAIN_EPOCHS * math.ceil(len(loader) / accumulation), config)
    scaler = torch.amp.GradScaler('cuda')
    torch.cuda.reset_peak_memory_stats()
    history, best = [], None
    stop_reason = 'max_epochs'
    for epoch in range(1, MAIN_EPOCHS + EXTRA_EPOCHS + 1):
        model.train()
        start = time.perf_counter()
        optimizer.zero_grad(set_to_none=True)
        running = torch.zeros(4, device=device)
        for index, batch in enumerate(loader):
            total, room, icon, ep = losses_for(model, batch, config, weights, device)
            group = min(accumulation, len(loader) - index // accumulation * accumulation)
            scaler.scale(total / group).backward()
            running += torch.stack([loss.detach().float() for loss in (total, room, icon, ep)])
            if (index + 1) % accumulation == 0 or index + 1 == len(loader):
                old_scale = scaler.get_scale()
                scaler.step(optimizer)
                scaler.update()
                if epoch <= MAIN_EPOCHS and scaler.get_scale() >= old_scale:
                    schedule.step()
                optimizer.zero_grad(set_to_none=True)
        torch.cuda.synchronize()
        seconds = time.perf_counter() - start
        check_frozen(model, frozen)
        result = evaluate_joint(args, manifest, labels, config, model, device, 'development')
        row = dict(epoch=epoch, train_seconds=seconds, **summarize(result))
        row['losses'] = dict(zip(('total', 'rooms', 'icons', 'endpoint'), (running / len(loader)).tolist()))
        row['lr'] = {g['name']: g['lr'] for g in optimizer.param_groups}
        row['peak_gpu_bytes'] = torch.cuda.max_memory_allocated()
        row['segmentation_eligible'] = segmentation_eligible(row, baseline, config)
        history.append(row)
        save_state(args.out / 'last-joint.pt', model, config, epoch, labels_sha)
        if row['segmentation_eligible'] and (best is None or row['door_f1'] > best['door_f1']):
            best = row
            save_state(args.out / 'best-joint.pt', model, config, epoch, labels_sha)
            save_json(args.out / 'best-development.json', dict(result, epoch=epoch))
        save_json(args.out / 'history.json', history)
        print(json.dumps(row, ensure_ascii=False), flush=True)
        if epoch == MAIN_EPOCHS:
            if best is not None:
                shutil.copyfile(args.out / 'best-joint.pt', args.out / 'best-20ep-joint.pt')
            save_json(args.out / 'main20-summary.json', dict(best=best, final=row, baseline=baseline))
            if best is None or MAIN_EPOCHS - best['epoch'] >= PATIENCE:
                stop_reason = 'no_recent_eligible_improvement'
                break
            for group, start_lr in zip(optimizer.param_groups, schedule.base_lrs):
                group['lr'] = start_lr * config['min_lr'] / config['lr']
            print('Extension started at minimum learning rates', flush=True)
        if epoch > MAIN_EPOCHS and epoch - best['epoch'] >= PATIENCE:
            stop_reason = 'early_stopping'
            break
    save_json(args.out / 'summary.json',
              dict(best=best, last_epoch=history[-1]['epoch'], stop_reason=stop_reason, baseline=baseline))
    print('Training complete', stop_reason, flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('mode', choices=('smoke', 'train', 'evaluate'))
    for name in ('data', 'raw', 'labels', 'checkpoint', 'config', 'out'):
        parser.add_argument('--' + name, type=Path, required=True)
    parser.add_argument('--state', type=Path)
    parser.add_argument('--cohort', choices=('development', 'remaining'))
    args = parser.parse_args()
    torch.set_num_threads(5)
    config = json.loads(args.config.read_text(encoding='utf-8'))
    random.seed(config['seed'])
    np.random.seed(config['seed'])
    torch.manual_seed(config['seed'])
    device = torch.device('cuda' if torch.cuda.is_available() else 'cpu')
    manifest_path = args.data / 'manifest.json'
    manifest = json.loads(manifest_path.read_text(encoding='utf-8'))
    labels = json.loads(args.labels.read_text(encoding='utf-8'))
    if sha(manifest_path) != FULL_MANIFEST or labels['manifest_sha256'] != FULL_MANIFEST:
        raise ValueError('Expected original verified full-data split')
    base, recipe, identity = load_base(args.checkpoint, config['checkpoint_sha256'])
    if identity != FULL_MANIFEST:
        raise ValueError('Checkpoint dataset mismatch')
    model = EndpointMiT(base).to(device)
    frozen = frozen_digest(model)
    enable_joint(model)

    if args.mode == 'evaluate':
        if args.state is None or args.cohort is None:
            parser.error('evaluation requires --state and --cohort')
        state = torch.load(args.state, map_location='cpu', weights_only=True)
        if (state['config'], state['manifest_sha256'], state['labels_sha256']) != (
                config, FULL_MANIFEST, sha(args.labels)):
            raise ValueError('State configuration, data, or labels mismatch')
        for name, module in trainable_modules(model).items():
            module.load_state_dict(state['modules'][name], strict=True)
        check_frozen(model, frozen)
        args.out.mkdir(parents=True, exist_ok=False)
        result = evaluate_joint(args, manifest, labels, config, model, device, args.cohort)
        save_json(args.out / 'results.json',
                  dict(result, epoch=state['epoch'], state_sha256=sha(args.state)))
        print(json.dumps(summarize(result), indent=2), flush=True)
        return

    if args.mode == 'train' and device.type != 'cuda':
        parser.error('training requires CUDA')
    records = manifest['splits']['train']
    if args.mode == 'smoke':
        ids = set(labels['preview'])
        records = [r for r in records if r['id'] in ids]
    dataset = EndpointPlans(args.data, records, labels['targets'], config['sigma'], augment=True)
    loader = DataLoader(dataset, batch_size=config['batch_size'], shuffle=True, collate_fn=collate,
                        num_workers=config['workers'] if args.mode == 'train' else 0,
                        generator=torch.Generator().manual_seed(config['seed']),
                        pin_memory=device.type == 'cuda')
    weights = loss_weights(recipe, device)
    if args.mode == 'smoke':
        smoke(model, weights, loader, config, device, frozen)
        args.out.mkdir(parents=True, exist_ok=True)
        save_json(args.out / 'smoke.json', dict(passed=True, config=config, manifest_sha256=identity,
                  labels_sha256=sha(args.labels), trainer_sha256=sha(Path(__file__))))
    else:
        report = json.loads((args.out.parent / 'preflight/smoke.json').read_text(encoding='utf-8'))
        if not report['passed'] or (report['config'], report['manifest_sha256'],
                                    report['labels_sha256'], report['trainer_sha256']) != (
                config, FULL_MANIFEST, sha(args.labels), sha(Path(__file__))):
            raise ValueError('Run the smoke test for this configuration and source first')
        train(args, loader, manifest, labels, config, model, device, weights, frozen)


if __name__ == '__main__':
    main()
