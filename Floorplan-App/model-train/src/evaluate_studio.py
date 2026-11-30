"""Evaluate the deployed Studio hourglass checkpoint on the common full test split.

Raw masks only: preserve Studio OpenCV preprocessing and four-rotation logit
averaging, then use the same Scores class/GT grid as the two trained models.
Only the SHA-256-pinned local Studio checkpoint is accepted before unpickling.
"""
import argparse
import hashlib
import json
import os
import sys
import time
from pathlib import Path

import cv2
import numpy as np
import torch
from PIL import Image
from torch.nn import functional as F

from data import letterbox, ROOMS, ICONS
from metrics import Scores

OFFICIAL = Path(__file__).resolve().parents[2] / 'runtime/official'
sys.path.insert(0, str(OFFICIAL))

MODEL = 'studio-hourglass-tta4'
SIZE = 512
TOLERANCE = 2
EXPECTED_COUNT = 400
VERIFIED_MANIFEST = 'd83b7aadc4fda4e1d24b813057d0fedde6fde76b8da91d94ae522c8dfd242d9b'
CHECKPOINT_SHA256 = 'dd20b4e1bf1d670f2125107b079df06958b1ccd36e49a464ab739aeb00b8e7a2'
ROTATIONS = ((0, 0), (1, -1), (2, 2), (-1, 1))


def sha(path):
    digest = hashlib.sha256()
    with Path(path).open('rb') as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b''):
            digest.update(block)
    return digest.hexdigest()


def write_json(path, value):
    path = Path(path)
    temporary = path.with_name(path.name + '.partial')
    temporary.write_text(json.dumps(value, indent=2), encoding='utf-8')
    os.replace(temporary, path)


def prepare_input(image):
    # Same function as runtime/run_inference.py; test compares it byte for byte.
    height, width = image.shape[:2]
    ratio = SIZE / max(height, width)
    w, h = max(1, round(width * ratio)), max(1, round(height * ratio))
    left, top = (SIZE - w) // 2, (SIZE - h) // 2
    canvas = np.full((SIZE, SIZE, 3), 255, dtype=np.uint8)
    canvas[top:top+h, left:left+w] = cv2.resize(image, (w, h), interpolation=cv2.INTER_AREA)
    rgb = canvas[:, :, ::-1].astype(np.float32) / 255
    tensor = torch.from_numpy((2 * rgb - 1).transpose(2, 0, 1))[None]
    return tensor, (left, top, w, h)


def load_network(checkpoint, device):
    if sha(checkpoint) != CHECKPOINT_SHA256:
        raise ValueError('Not the SHA-256-verified Studio checkpoint; refusing to load')
    from floortrans.models.hg_furukawa_original import hg_furukawa_original
    state = torch.load(checkpoint, map_location='cpu', weights_only=False)
    # get_model() loads a pose-estimation initializer before loading the full final
    # state. Skip that redundant initializer; strict=True replaces every parameter
    # and buffer with the deployed checkpoint, including the 44-channel head.
    network = hg_furukawa_original(51)
    network.conv4_ = torch.nn.Conv2d(256, 44, bias=True, kernel_size=1)
    network.upsample = torch.nn.ConvTranspose2d(44, 44, kernel_size=4, stride=4)
    network.load_state_dict(state['model_state'], strict=True)
    epoch = int(state['epoch'])
    del state
    return network.to(device).eval(), epoch


@torch.inference_mode()
def predict(network, tensor):
    from floortrans.loaders.augmentations import RotateNTurns
    rotate = RotateNTurns()
    predictions = []
    for forward, back in ROTATIONS:
        output = network(rotate(tensor, 'tensor', forward))
        output = rotate(output, 'tensor', back)
        output = rotate(output, 'points', back)
        predictions.append(F.interpolate(output, size=(SIZE, SIZE),
                                          mode='bilinear', align_corners=True)[0])
    logits = torch.mean(torch.stack(predictions), 0)
    if logits.shape != (44, SIZE, SIZE) or not torch.isfinite(logits).all():
        raise ValueError('Invalid Studio model output')
    # Original channels: 21 junction heatmaps, 12 room logits, 11 icon logits.
    return np.stack((logits[21:33].argmax(0).cpu().numpy(),
                     logits[33:44].argmax(0).cpu().numpy())).astype(np.uint8)


def sample(data, record):
    image_path = data / record['image']
    if sha(image_path) != record['image_sha256']:
        raise ValueError('Test image checksum mismatch: ' + record['id'])
    image = cv2.imdecode(np.fromfile(image_path, dtype=np.uint8), cv2.IMREAD_COLOR)
    if image is None:
        raise ValueError('Unreadable image: ' + record['id'])
    tensor, box = prepare_input(image)
    with Image.open(image_path) as source:
        rgb = source.convert('RGB')
    masks = []
    for head, count in (('rooms', 12), ('icons', 11)):
        with Image.open(data / record[head]) as source:
            mask = source.copy()
        values = np.asarray(mask)
        if mask.size != rgb.size or not np.all((values < count) | (values == 255)):
            raise ValueError('Invalid GT mask: ' + record['id'])
        masks.append(mask)
    if rgb.size != (image.shape[1], image.shape[0]):
        raise ValueError('OpenCV/PIL image orientation mismatch')
    # GT is precisely the same PIL/nearest-neighbour letterbox used by Plans.
    _, labels = letterbox(rgb, masks, SIZE)
    return tensor, labels, box


def load_cached(path, sample_id, identity):
    with np.load(path, allow_pickle=False) as cache:
        if str(cache['id'].item()) != sample_id or str(cache['identity'].item()) != identity:
            raise ValueError('Prediction cache identity mismatch')
        masks = cache['masks']
        if (masks.shape != (2, SIZE, SIZE) or masks.dtype != np.uint8
                or masks[0].max() >= 12 or masks[1].max() >= 11):
            raise ValueError('Invalid cached predictions')
        seconds = float(cache['inference_seconds'].item())
        return masks.copy(), seconds


def cache_path(output, sample_id):
    # IDs can contain slashes; use a safe stable filename, retain full ID inside.
    return Path(output) / 'predictions' / (hashlib.sha256(sample_id.encode()).hexdigest() + '.npz')


def evaluate(data, checkpoint, output, device_name='cuda', resume=False):
    data, checkpoint, output = Path(data), Path(checkpoint), Path(output)
    manifest_sha = sha(data / 'manifest.json')
    if manifest_sha != VERIFIED_MANIFEST:
        raise ValueError('Expected the previously verified full dataset manifest')
    manifest = json.loads((data / 'manifest.json').read_text())
    records = manifest['splits']['test']
    if (manifest.get('smoke_subset') or len(records) != EXPECTED_COUNT
            or len({r['id'] for r in records}) != EXPECTED_COUNT):
        raise ValueError('Expected all 400 distinct test plans')
    checkpoint_sha = sha(checkpoint)
    if checkpoint_sha != CHECKPOINT_SHA256:
        raise ValueError('Checkpoint SHA-256 does not match the actual Studio weights')
    audit_path = data / 'audit.json'
    audit = json.loads(audit_path.read_text())
    if (audit['manifest_sha256'] != manifest_sha or audit['size'] != SIZE
            or audit['classes'] != dict(rooms=ROOMS, icons=ICONS)):
        raise ValueError('Dataset audit/class mapping mismatch')
    device = torch.device(device_name)
    if device.type == 'cuda' and not torch.cuda.is_available():
        raise ValueError('Select a GPU runtime first')
    contract = dict(model=MODEL, manifest_sha256=manifest_sha, audit_sha256=sha(audit_path),
        checkpoint_sha256=checkpoint_sha, size=SIZE, boundary_tolerance=TOLERANCE,
        classes=dict(rooms=ROOMS, icons=ICONS), test_ids=[r['id'] for r in records],
        preprocessing='Studio OpenCV INTER_AREA letterbox; RGB 2*x/255-1',
        rotations=ROTATIONS, averaging='unrotated logits; bilinear align_corners=True',
        scope='raw semantic masks, no polygon postprocessing',
        sources={name: sha(path) for name, path in {
            'evaluate_studio.py': Path(__file__),
            'data.py': Path(__file__).with_name('data.py'),
            'metrics.py': Path(__file__).with_name('metrics.py'),
            'hourglass.py': OFFICIAL / 'floortrans/models/hg_furukawa_original.py',
            'augmentations.py': OFFICIAL / 'floortrans/loaders/augmentations.py',
        }.items()})
    # JSON normalization turns the rotations' tuples into lists for resume equality.
    contract = json.loads(json.dumps(contract))
    identity = hashlib.sha256(json.dumps(contract, sort_keys=True).encode()).hexdigest()
    if output.exists():
        if not resume:
            raise ValueError('Output exists; use --resume with the same evaluation contract')
        saved = json.loads((output / 'contract.json').read_text())
        if saved != contract:
            raise ValueError('Resume contract differs; use a new output directory')
    else:
        output.mkdir(parents=True)
        write_json(output / 'contract.json', contract)
    (output / 'predictions').mkdir(exist_ok=True)
    scores = [Scores(12, TOLERANCE), Scores(11, TOLERANCE)]
    network, epoch = None, None
    elapsed_start = time.monotonic()
    total_inference_seconds, inferred, reused = 0., 0, 0
    print('Studio baseline:', EXPECTED_COUNT, 'test plans; 512; TTA=4; raw masks', flush=True)
    for number, record in enumerate(records, 1):
        tensor, labels, _ = sample(data, record)
        path = cache_path(output, record['id'])
        cached = path.exists()
        if cached:
            masks, seconds = load_cached(path, record['id'], identity)
            reused += 1
        else:
            if network is None:
                network, epoch = load_network(checkpoint, device)
            if device.type == 'cuda':
                torch.cuda.synchronize()
            start = time.monotonic()
            masks = predict(network, tensor.to(device))
            if device.type == 'cuda':
                torch.cuda.synchronize()
            seconds = time.monotonic() - start
            temporary = path.with_name(path.name + '.partial')
            with temporary.open('wb') as stream:
                np.savez_compressed(stream, id=record['id'], identity=identity,
                                    masks=masks, inference_seconds=seconds)
            os.replace(temporary, path)
            inferred += 1
        total_inference_seconds += seconds
        for head, score in enumerate(scores):
            score.update(masks[head][None], labels[head][None])
        print(f"test {number}/{EXPECTED_COUNT} | {record['id']} | "
              f"{'cached' if cached else 'inferred'}", flush=True)
    result = dict(rooms=scores[0].result(), icons=scores[1].result())
    write_json(output / 'test-metrics.json', result)
    # Record the new metric-to-checkpoint association explicitly.
    metadata = dict(model=MODEL, manifest_sha256=manifest_sha,
        checkpoint=dict(file=checkpoint.name, sha256=checkpoint_sha),
        test_metrics_sha256=sha(output / 'test-metrics.json'), contract_sha256=identity,
        size=SIZE, boundary_tolerance=TOLERANCE, test_count=len(records),
        checkpoint_epoch=epoch, device=str(device), torch=torch.__version__,
        gpu=torch.cuda.get_device_name() if device.type == 'cuda' else None,
        current_session=dict(inferred=inferred, reused=reused,
                             wall_seconds=time.monotonic() - elapsed_start),
        summed_cached_and_new_inference_seconds=total_inference_seconds,
        limitation='New models: one forward pass; Studio: four rotations. '
          'This is a deployed-pipeline baseline, not an isolated architecture comparison. '
          'Official checkpoint training provenance is not fully reconstructed. '
          'The original CubiCasa split has a known train/test duplicate '
          '(colorful/6296 and high_quality/5836); it was removed from the new training set '
          'but exposure in the official checkpoint cannot be excluded.')
    if epoch is None and (output / 'provenance.json').exists():
        metadata['checkpoint_epoch'] = json.loads((output / 'provenance.json').read_text()).get('checkpoint_epoch')
    write_json(output / 'provenance.json', metadata)
    print(json.dumps(result, indent=2), flush=True)
    print('Baseline saved:', output, flush=True)
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--data', required=True)
    parser.add_argument('--checkpoint', required=True)
    parser.add_argument('--output', required=True)
    parser.add_argument('--device', choices=('cuda', 'cpu'), default='cuda')
    parser.add_argument('--resume', action='store_true')
    args = parser.parse_args()
    evaluate(args.data, args.checkpoint, args.output, args.device, args.resume)
