"""Read saved test metrics and visualize a fixed sample using trusted best checkpoints.

This is a descriptive review of a held-out test, not a hyperparameter search.
No training, full-test evaluation, or checkpoint writes are performed.
"""
import argparse
import csv
import json
import math
import random
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

from data import ROOMS, ICONS

MODELS = ('segformer-b2', 'mit-unet-b2')
ROOM_COLORS = np.array([
    [240, 240, 240], [70, 180, 170], [225, 100, 45], [245, 195, 55],
    [80, 180, 100], [95, 130, 225], [170, 100, 200], [80, 190, 220],
    [145, 145, 120], [185, 125, 80], [150, 180, 70], [220, 125, 165],
], dtype=np.uint8)
ICON_COLORS = np.array([
    [240, 240, 240], [35, 125, 220], [220, 65, 125], [140, 105, 200],
    [235, 155, 45], [65, 185, 160], [90, 170, 70], [175, 135, 80],
    [225, 80, 45], [80, 185, 220], [125, 125, 125],
], dtype=np.uint8)


def read_json(path):
    return json.loads(Path(path).read_text(encoding='utf-8'))


def selection(manifest, count, seed):
    records = manifest['splits']['test']
    ids = [r['id'] for r in records]
    if len(set(ids)) != len(ids):
        raise ValueError('Duplicate test IDs')
    if not 1 <= count <= len(ids):
        raise ValueError('Count must be between 1 and the number of test plans')
    # Selection depends only on IDs and seed, never on model performance.
    return random.Random(seed).sample(sorted(ids), count)


def metric_rows(results, models=MODELS):
    rows = []
    supports = {}
    for model in models:
        for head, classes in (('rooms', ROOMS), ('icons', ICONS)):
            metrics = results[model][head]
            cm = np.asarray(metrics['confusion'], dtype=np.int64)
            if cm.shape != (len(classes), len(classes)) or (cm < 0).any():
                raise ValueError('Invalid confusion matrix: ' + model + '/' + head)
            if head in supports and not np.array_equal(supports[head], cm.sum(1)):
                raise ValueError('Models were evaluated on different target pixels: ' + head)
            supports[head] = cm.sum(1)
            tp = cm.diagonal().astype(float)
            union = cm.sum(0) + cm.sum(1) - tp
            denominator = cm.sum(0) + cm.sum(1)
            iou = np.divide(tp, union, out=np.full(len(classes), np.nan), where=union > 0)
            f1 = np.divide(2 * tp, denominator, out=np.full(len(classes), np.nan), where=denominator > 0)
            # Check that labels/ordering/averages match the saved evaluation.
            for key, values in (('iou', iou), ('f1', f1)):
                saved = np.array([np.nan if x is None else x for x in metrics[key]])
                if not np.allclose(saved, values, equal_nan=True):
                    raise ValueError('Saved class metrics disagree with confusion matrix')
            if not (math.isclose(float(np.nanmean(iou)), metrics['miou'], abs_tol=1e-10)
                    and math.isclose(float(np.nanmean(f1)), metrics['macro_f1'], abs_tol=1e-10)):
                raise ValueError('Saved averages disagree with confusion matrix')
            for index, name in enumerate(classes):
                rows.append(dict(model=model, head=head, class_id=index, class_name=name,
                    gt_pixels=int(cm[index].sum()),
                    iou=None if np.isnan(iou[index]) else float(iou[index]),
                    f1=None if np.isnan(f1[index]) else float(f1[index])))
    return rows


def percent(value):
    return 'N/A' if value is None else f'{100 * value:.2f}%'


def write_tables(output, results, rows, models=MODELS):
    with (output / 'class-metrics.csv').open('w', newline='', encoding='utf-8-sig') as stream:
        writer = csv.DictWriter(stream, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)
    lines = ['# Saved test results', '',
        'Computed over the full test split, not just the visual sample. '
        'CSV IoU/F1 values are fractions in [0, 1]. Background/Empty are included.', '',
        '| Model | Head | mIoU | Macro F1 | Boundary F1 |',
        '|---|---|---:|---:|---:|']
    for model in models:
        for head in ('rooms', 'icons'):
            m = results[model][head]
            lines.append(f"| {model} | {head} | {percent(m['miou'])} | "
                f"{percent(m['macro_f1'])} | {percent(m['boundary_f1'])} |")
    for head, classes in (('rooms', ROOMS), ('icons', ICONS)):
        columns = [(model, metric) for metric in ('iou', 'f1') for model in models]
        lines.extend(['', '## ' + head, '',
            '| Class | ' + ' | '.join(f'{model} {metric.upper()}' for model, metric in columns) + ' |',
            '|---|' + '---:|' * len(columns)])
        for name in classes:
            values = {model: next(r for r in rows if r['model'] == model and r['head'] == head
                                 and r['class_name'] == name) for model in models}
            lines.append('| ' + name + ' | ' + ' | '.join(
                percent(values[model][metric]) for model, metric in columns) + ' |')
    lines.extend(['', '## Interpretation', '',
        '- Boundary F1 detects class transitions with the configured pixel tolerance; '
        'it is not polygon boundary F1 or physical room counting accuracy.',
        '- Visualizations use the model input grid (including ignored letterbox padding). '
        'They do not represent original-resolution outputs.',
        '- Test inspection is descriptive. Changes motivated by these examples require '
        'a separate untouched evaluation set for an unbiased final claim.',
        '- Legacy test-metrics.json files do not record their checkpoint hash. '
        'Provenance records the current verified best checkpoint and saved metric file '
        'separately; this review cannot retroactively prove which checkpoint produced that file.',
        '- Old 391-plan results and polygon metrics are not directly comparable here.', ''])
    (output / 'comparison.md').write_text('\n'.join(lines), encoding='utf-8')


def font(size):
    for name in ('DejaVuSans.ttf', 'arial.ttf'):
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            pass
    return ImageFont.load_default()


def overlay(image, labels, valid, colors):
    result = image.copy()
    # Background/Empty remains visible; ignored pixels never become a class.
    painted = valid & (labels != 0)
    result[painted] = np.rint(.45 * image[painted] + .55 * colors[labels[painted]]).astype(np.uint8)
    return Image.fromarray(result)


def render_plan(path, sample_id, image, truth, predictions, models=MODELS):
    tile, top, group_height = 384, 78, 440
    sheet = Image.new('RGB', (tile * (2 + len(models)), top + group_height * 2 + 280), '#f5f6f8')
    draw = ImageDraw.Draw(sheet)
    draw.text((16, 12), sample_id, fill='#162333', font=font(20))
    draw.text((16, 42), 'Input-grid overlays | same palette | GT = ground truth | ignored padding unchanged',
              fill='#4c5868', font=font(15))
    for head_index, (head, classes, colors) in enumerate((
            ('rooms', ROOMS, ROOM_COLORS), ('icons', ICONS, ICON_COLORS))):
        y = top + head_index * group_height
        valid = truth[head_index] != 255
        panels = [Image.fromarray(image), overlay(image, truth[head_index], valid, colors)]
        panels += [overlay(image, predictions[m][head_index], valid, colors) for m in models]
        for column, (title, panel) in enumerate(zip(('Original', 'GT', *models), panels)):
            x = column * tile
            draw.text((x + 10, y + 8), f'{head} / {title}', fill='#162333', font=font(17))
            panel = panel.resize((tile - 16, tile - 16), Image.Resampling.NEAREST)
            sheet.paste(panel, (x + 8, y + 42))
        ly = top + group_height * 2 + 12 + head_index * 125
        draw.text((16, ly), head + ' legend (0 = unchanged background/empty)', fill='#162333', font=font(16))
        for index, name in enumerate(classes):
            x = 16 + (index % 6) * 252
            sy = ly + 30 + (index // 6) * 32
            draw.rectangle((x, sy, x + 17, sy + 17), fill=tuple(int(v) for v in colors[index]))
            draw.text((x + 24, sy), name, fill='#162333', font=font(14))
    sheet.save(path)


def review(data, runs_root, run_name, output, count=10, seed=42, selection_path=None,
           device_name='auto', studio_result=None):
    import torch
    from torch.nn import functional as F
    from data import Plans
    from models import build_model, logits
    from train import load_checkpoint, sha

    data, runs_root, output = Path(data), Path(runs_root), Path(output)
    manifest = read_json(data / 'manifest.json')
    if manifest.get('smoke_subset') or len(manifest['splits']['test']) != 400:
        raise ValueError('Expected the full 400-plan test split')
    manifest_sha = sha(data / 'manifest.json')
    if selection_path:
        chosen = read_json(selection_path)
        if chosen['manifest_sha256'] != manifest_sha or chosen['split'] != 'test':
            raise ValueError('Selection belongs to different data or split')
        selected = chosen['ids']
        if not selected or len(set(selected)) != len(selected):
            raise ValueError('Empty or duplicate selection')
    else:
        selected = selection(manifest, count, seed)
        chosen = dict(manifest_sha256=manifest_sha, split='test', seed=seed, ids=selected)
    ids = {r['id']: index for index, r in enumerate(manifest['splits']['test'])}
    if any(sample_id not in ids for sample_id in selected):
        raise ValueError('Selected ID missing from test split')
    if output.exists():
        raise ValueError('Output already exists; select a new output directory')
    # Prepare all summaries before expensive inference; reject incompatible runs.
    results, configs, provenance = {}, {}, {}
    for model in MODELS:
        run = runs_root / model / run_name
        configs[model] = read_json(run / 'config.json')
        results[model] = read_json(run / 'test-metrics.json')
        provenance[model] = dict(run=str(run.resolve()), test_metrics_sha256=sha(run / 'test-metrics.json'))
    all_models = MODELS
    for key in ('size', 'boundary_tolerance'):
        if configs[MODELS[0]][key] != configs[MODELS[1]][key]:
            raise ValueError('Incompatible comparison setting: ' + key)
    device = torch.device('cuda' if device_name == 'auto' and torch.cuda.is_available()
                          else 'cpu' if device_name == 'auto' else device_name)
    torch.manual_seed(seed)
    predictions = {sample_id: {} for sample_id in selected}
    if studio_result:
        from evaluate_studio import MODEL, CHECKPOINT_SHA256, cache_path, load_cached
        studio_result = Path(studio_result)
        contract = read_json(studio_result / 'contract.json')
        metadata = read_json(studio_result / 'provenance.json')
        import hashlib
        identity = hashlib.sha256(json.dumps(contract, sort_keys=True).encode()).hexdigest()
        if (contract['model'] != MODEL or metadata['model'] != MODEL
                or contract['checkpoint_sha256'] != CHECKPOINT_SHA256
                or metadata['checkpoint']['sha256'] != CHECKPOINT_SHA256
                or contract['manifest_sha256'] != manifest_sha or metadata['test_count'] != 400
                or contract['test_ids'] != [r['id'] for r in manifest['splits']['test']]
                or contract['classes'] != dict(rooms=ROOMS, icons=ICONS)
                or contract['size'] != configs[MODELS[0]]['size']
                or contract['boundary_tolerance'] != configs[MODELS[0]]['boundary_tolerance']
                or metadata['contract_sha256'] != identity
                or metadata['test_metrics_sha256'] != sha(studio_result / 'test-metrics.json')):
            raise ValueError('Studio evaluation does not match the comparison contract')
        results[MODEL] = read_json(studio_result / 'test-metrics.json')
        provenance[MODEL] = metadata
        all_models = (*MODELS, MODEL)
        for sample_id in selected:
            masks, _ = load_cached(cache_path(studio_result, sample_id), sample_id, identity)
            predictions[sample_id][MODEL] = masks
    rows = metric_rows(results, all_models)
    images, targets = {}, {}
    for name in MODELS:
        run = runs_root / name / run_name
        print('Verifying and loading best checkpoint:', name, flush=True)
        state = load_checkpoint(run, 'best')
        if (state['manifest_sha256'] != manifest_sha or state['config'] != configs[name]
                or state['config']['model'] != name or state['sample_limit'] != 0):
            raise ValueError('Checkpoint config/dataset mismatch: ' + name)
        if configs[name].get('audit_sha256') and sha(data / 'audit.json') != configs[name]['audit_sha256']:
            raise ValueError('Dataset audit mismatch')
        history = [json.loads(line) for line in (run / 'metrics.jsonl').read_text().splitlines() if line.strip()]
        best = max(history, key=lambda r: (r['rooms']['miou'] + r['icons']['miou']) / 2)
        score = (best['rooms']['miou'] + best['icons']['miou']) / 2
        if state['next_epoch'] != best['epoch'] or not math.isclose(state['best'], score, abs_tol=1e-10):
            raise ValueError('Best checkpoint does not match validation history')
        provenance[name].update(best_epoch=state['next_epoch'],
            checkpoint=read_json(run / 'checkpoints.json')['best'],
            config=configs[name])
        network = build_model(configs[name], pretrained=False, encoder_config=state['encoder_config'])
        network.load_state_dict(state['model'])
        del state
        network.to(device).eval()
        dataset = Plans(data, 'test', configs[name]['size'])
        with torch.inference_mode():
            for number, sample_id in enumerate(selected, 1):
                x, labels = dataset[ids[sample_id]]
                out = F.interpolate(logits(network, x.unsqueeze(0).to(device)),
                    size=labels.shape[-2:], mode='bilinear', align_corners=False)
                predictions[sample_id][name] = np.stack([
                    out[0, :12].argmax(0).cpu().numpy(), out[0, 12:].argmax(0).cpu().numpy()]).astype(np.uint8)
                if name == MODELS[0]:
                    rgb = x.permute(1, 2, 0).numpy() * [.229, .224, .225] + [.485, .456, .406]
                    images[sample_id] = np.rint(np.clip(rgb, 0, 1) * 255).astype(np.uint8)
                    targets[sample_id] = labels.numpy()
                print(name, number, '/', len(selected), sample_id, flush=True)
        del network
        if device.type == 'cuda':
            torch.cuda.empty_cache()
    output.mkdir(parents=True, exist_ok=False)
    write_tables(output, results, rows, all_models)
    if studio_result:
        with (output / 'comparison.md').open('a', encoding='utf-8') as stream:
            stream.write('\n## Studio baseline protocol\n\n'
                '- Studio uses OpenCV INTER_AREA, RGB normalization to [-1,1], and four rotations. '
                'New models use PIL bilinear, ImageNet normalization, and a single forward pass. '
                'This compares deployed pipelines, not architecture alone.\n'
                '- The official checkpoint training history is not fully reconstructed; '
                'the original split has a train/test duplicate (colorful/6296 vs high_quality/5836). '
                'It was excluded from new-model training; official-checkpoint exposure is unknown.\n')
    (output / 'selection.json').write_text(json.dumps(chosen, indent=2), encoding='utf-8')
    for number, sample_id in enumerate(selected, 1):
        render_plan(output / f'plan-{number:02d}.png', sample_id,
                    images[sample_id], targets[sample_id], predictions[sample_id], all_models)
    metadata = dict(manifest_sha256=manifest_sha, selection=chosen, runs=provenance,
        device=str(device), torch=torch.__version__,
        tool_sha256=sha(Path(__file__)), boundary_tolerance=configs[MODELS[0]]['boundary_tolerance'],
        note='Saved full-test metrics; visual sample only. No training or test-based tuning. '
             'Legacy metric files lack checkpoint identity; see comparison.md.')
    (output / 'provenance.json').write_text(json.dumps(metadata, indent=2), encoding='utf-8')
    print('Review saved:', output, flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--data', required=True)
    parser.add_argument('--runs-root', required=True)
    parser.add_argument('--run-name', default='full-weighted-ce-v1')
    parser.add_argument('--output', required=True)
    parser.add_argument('--count', type=int, default=10)
    parser.add_argument('--seed', type=int, default=42)
    parser.add_argument('--selection', type=Path)
    parser.add_argument('--device', choices=('auto', 'cuda', 'cpu'), default='auto')
    parser.add_argument('--studio-result', type=Path, help='Verified evaluate_studio output directory')
    args = parser.parse_args()
    review(args.data, args.runs_root, args.run_name, args.output,
           args.count, args.seed, args.selection, args.device, args.studio_result)
