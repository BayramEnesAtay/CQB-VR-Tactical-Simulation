"""Training/evaluation entry point. Only load checkpoints produced by trusted runs."""
import argparse
import hashlib
import json
import os
import platform
import random
import shutil
import subprocess
import tempfile
import time
import uuid
from pathlib import Path
import numpy as np
import torch
from torch import nn
from torch.nn import functional as F
from torch.utils.data import DataLoader
from data import Plans, ROOMS, ICONS
from metrics import Scores
from models import build_model, logits, encoder_settings


def sha(path):
    value = hashlib.sha256()
    with open(path, 'rb') as stream:
        for block in iter(lambda: stream.read(1024*1024), b''):
            value.update(block)
    return value.hexdigest()


def save_checkpoint(run, state, best=False):
    """Local serialization, verified durable copy, then publish a small pointer."""
    run = Path(run)
    index_path = run / 'checkpoints.json'
    index = json.loads(index_path.read_text()) if index_path.exists() else {}
    name = 'checkpoint-' + uuid.uuid4().hex + '.pt'
    with tempfile.TemporaryDirectory() as temp:
        local = Path(temp) / name
        torch.save(state, local)
        expected = sha(local)
        if shutil.disk_usage(run).free < local.stat().st_size * 1.1:
            raise IOError('Insufficient checkpoint storage; previous verified checkpoints retained')
        pending = run / (name + '.partial')
        shutil.copyfile(local, pending)
        if sha(pending) != expected:
            raise IOError('Checkpoint copy verification failed')
        os.replace(pending, run / name)
    index['previous'] = index.get('latest')
    index['latest'] = {'file': name, 'sha256': expected}
    if best:
        index['best'] = index['latest']
    pending_index = run / 'checkpoints.json.partial'
    pending_index.write_text(json.dumps(index, indent=2))
    os.replace(pending_index, index_path)
    keep = {entry['file'] for entry in index.values() if entry}
    for path in run.glob('checkpoint-*.pt'):
        if path.name not in keep:
            path.unlink()


def load_checkpoint(run, kind='latest'):
    root = Path(run).resolve()
    entry = json.loads((root / 'checkpoints.json').read_text())[kind]
    path = (root / entry['file']).resolve()
    if not path.is_relative_to(root) or sha(path) != entry['sha256']:
        raise IOError('Invalid checkpoint path or checksum')
    return torch.load(path, map_location='cpu', weights_only=False)


def loss_for(output, labels, weights=None):
    output = F.interpolate(output, labels.shape[-2:], mode='bilinear', align_corners=False)
    weights = weights or (None,None)
    return (F.cross_entropy(output[:, :12], labels[:, 0], weight=weights[0], ignore_index=255) +
            F.cross_entropy(output[:, 12:], labels[:, 1], weight=weights[1], ignore_index=255))


def loss_weights(config, device):
    if 'class_weights' not in config:
        return None
    result = []
    for head, length in (('rooms',12),('icons',11)):
        weight = torch.tensor(config['class_weights'][head],dtype=torch.float32,device=device)
        if weight.shape != (length,) or not torch.isfinite(weight).all() or (weight <= 0).any():
            raise ValueError('Invalid class weights: '+head)
        result.append(weight)
    return result


@torch.no_grad()
def evaluate(model, loader, device, tolerance, weights=None):
    model.eval()
    scores = [Scores(12, tolerance), Scores(11, tolerance)]
    losses = []
    for images, labels in loader:
        images, labels = images.to(device), labels.to(device)
        output = F.interpolate(logits(model, images), labels.shape[-2:], mode='bilinear', align_corners=False)
        losses.append(float(loss_for(output, labels, weights)))
        for index, segment in enumerate((output[:, :12], output[:, 12:])):
            scores[index].update(segment.argmax(1).cpu().numpy(), labels[:, index].cpu().numpy())
    return {'loss': float(np.mean(losses)), 'rooms': scores[0].result(), 'icons': scores[1].result()}


def main(args):
    config = json.loads(Path(args.config).read_text())
    if args.epochs:
        config['epochs'] = args.epochs
    if args.size:
        config['size'] = args.size
    seed = config['seed']
    random.seed(seed); np.random.seed(seed); torch.manual_seed(seed)
    device = torch.device('cuda' if torch.cuda.is_available() else 'cpu')
    if config.get('require_cuda') and device.type != 'cuda':
        raise ValueError('This full training recipe requires a GPU runtime')
    weights = loss_weights(config,device)
    run = Path(args.run)
    run.mkdir(parents=True, exist_ok=True)
    state = load_checkpoint(run, 'best' if args.evaluate else 'latest') if args.resume or args.evaluate else None
    manifest_hash = sha(Path(args.data) / 'manifest.json')
    if config.get('expected_manifest_sha256',manifest_hash) != manifest_hash:
        raise ValueError('Recipe was created for a different dataset manifest')
    if 'audit_sha256' in config and sha(Path(args.data)/'audit.json') != config['audit_sha256']:
        raise ValueError('Recipe audit hash mismatch')
    if state and (state['config'] != config or state['manifest_sha256'] != manifest_hash):
        raise ValueError('Resume requires identical config and prepared dataset manifest')
    if state and state['sample_limit'] != args.limit:
        raise ValueError('Resume requires identical sample limit')
    if not state and (run / 'environment.json').exists():
        raise ValueError('Run already exists. Use --resume or choose a new run directory.')
    train_set = Plans(args.data, 'train', config['size'], augment=True, limit=args.limit)
    val_set = Plans(args.data, 'test' if args.evaluate else 'val', config['size'], limit=args.limit)
    if train_set.manifest['smoke_subset'] and not args.limit:
        raise ValueError('Subset dataset requires explicit --limit; cannot represent a full experiment')
    generator = torch.Generator().manual_seed(seed)
    train_loader = DataLoader(train_set, batch_size=config['batch_size'], shuffle=True,
        num_workers=config['workers'], generator=generator)
    val_loader = DataLoader(val_set, batch_size=config['batch_size'], num_workers=config['workers'])
    model = build_model(config, pretrained=state is None,
                        encoder_config=state['encoder_config'] if state else None).to(device)
    optimizer = torch.optim.AdamW(model.parameters(), lr=config['lr'], weight_decay=config['weight_decay'])
    scheduler = torch.optim.lr_scheduler.CosineAnnealingLR(optimizer, T_max=config['epochs'])
    scaler = torch.amp.GradScaler('cuda', enabled=config['amp'] and device.type == 'cuda')
    start, step, best = 0, 0, -1.
    if state:
        model.load_state_dict(state['model'])
        optimizer.load_state_dict(state['optimizer']); scheduler.load_state_dict(state['scheduler'])
        scaler.load_state_dict(state['scaler'])
        start, step, best = state['next_epoch'], state['global_step'], state['best']
        random.setstate(state['python_rng']); np.random.set_state(state['numpy_rng'])
        torch.set_rng_state(state['torch_rng']); generator.set_state(state['loader_rng'])
        if device.type == 'cuda' and state['cuda_rng']:
            torch.cuda.set_rng_state_all(state['cuda_rng'])
        print('Resuming at epoch', start, 'step', step, '; partial epochs restart with saved updated weights.')
    if args.evaluate:
        result = evaluate(model, val_loader, device, config['boundary_tolerance'], weights)
        (run / 'test-metrics.json').write_text(json.dumps(result, indent=2))
        print(json.dumps(result, indent=2)); return
    try:
        commit = subprocess.check_output(['git', 'rev-parse', 'HEAD'], text=True).strip()
        dirty = subprocess.check_output(['git', 'status', '--porcelain'], text=True).strip()
    except (OSError, subprocess.CalledProcessError):
        commit, dirty = 'unknown', 'unknown'
    environment = {'python': platform.python_version(), 'torch': torch.__version__,
        'cuda': torch.version.cuda, 'gpu': torch.cuda.get_device_name() if device.type == 'cuda' else 'cpu',
        'commit': commit, 'dirty': dirty, 'manifest_sha256': manifest_hash,
        'smoke_limit': args.limit, 'rooms': ROOMS, 'icons': ICONS, 'config': config}
    (run / ('environment-resume.json' if state else 'environment.json')).write_text(json.dumps(environment, indent=2))
    packages = subprocess.check_output([os.sys.executable, '-m', 'pip', 'freeze'], text=True)
    (run / ('packages-resume.txt' if state else 'packages.txt')).write_text(packages)
    config_path = run / 'config.json'
    config_path.write_text(json.dumps(config, indent=2))

    def snapshot(next_epoch, is_best=False):
        save_checkpoint(run, {'model': model.state_dict(), 'optimizer': optimizer.state_dict(),
            'scheduler': scheduler.state_dict(), 'scaler': scaler.state_dict(), 'next_epoch': next_epoch,
            'global_step': step, 'best': best, 'config': config, 'manifest_sha256': manifest_hash,
            'sample_limit': args.limit,
            'encoder_config': encoder_settings(model), 'python_rng': random.getstate(),
            'numpy_rng': np.random.get_state(), 'torch_rng': torch.get_rng_state(),
            'cuda_rng': torch.cuda.get_rng_state_all() if device.type == 'cuda' else [],
            'loader_rng': generator.get_state(), 'commit': commit}, is_best)

    last_save = time.monotonic()
    print('Training:',config['model'],'device:',device,'epochs:',config['epochs'],
          'train:',len(train_set),'val:',len(val_set),'effective batch:',
          config['batch_size']*config['accumulation'],flush=True)
    for epoch in range(start, config['epochs']):
        model.train(); optimizer.zero_grad(set_to_none=True)
        epoch_start = time.monotonic()
        for batch, (images, labels) in enumerate(train_loader):
            images, labels = images.to(device), labels.to(device)
            window = min(config['accumulation'], len(train_loader) - (batch // config['accumulation']) * config['accumulation'])
            with torch.autocast(device_type=device.type, enabled=scaler.is_enabled()):
                loss = loss_for(logits(model, images), labels, weights) / window
            if not torch.isfinite(loss):
                raise RuntimeError('Non-finite loss')
            scaler.scale(loss).backward()
            if (batch+1) % config.get('log_every',25) == 0:
                print('epoch',epoch+1,'batch',batch+1,'/',len(train_loader),
                      'loss',round(float(loss.detach())*window,5),flush=True)
            if (batch + 1) % config['accumulation'] == 0 or batch + 1 == len(train_loader):
                scaler.unscale_(optimizer); nn.utils.clip_grad_norm_(model.parameters(), 1.)
                scaler.step(optimizer); scaler.update(); optimizer.zero_grad(set_to_none=True)
                step += 1
                if time.monotonic() - last_save >= config['checkpoint_minutes'] * 60:
                    snapshot(epoch); last_save = time.monotonic()
        scheduler.step()
        result = evaluate(model, val_loader, device, config['boundary_tolerance'], weights)
        score = (result['rooms']['miou'] + result['icons']['miou']) / 2
        improved = score > best
        best = max(best, score)
        result.update(epoch=epoch+1, step=step, seconds=time.monotonic()-epoch_start)
        with open(run / 'metrics.jsonl', 'a', encoding='utf-8') as stream:
            stream.write(json.dumps(result) + '\n')
        snapshot(epoch+1, improved); last_save = time.monotonic()
        print(json.dumps(result), flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    for name in ('config', 'data', 'run'):
        parser.add_argument('--' + name, required=True)
    parser.add_argument('--resume', action='store_true')
    parser.add_argument('--evaluate', action='store_true', help='Evaluate best checkpoint on held-out test split')
    parser.add_argument('--epochs', type=int)
    parser.add_argument('--size', type=int)
    parser.add_argument('--limit', type=int, default=0)
    main(parser.parse_args())
