"""Convert official SVG labels using the repository's existing CubiCasa parser."""
import argparse
import hashlib
import json
import shutil
import sys
from pathlib import Path
import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'runtime' / 'official'))
from floortrans.loaders.house import House


def digest(path):
    value = hashlib.sha256()
    with open(path, 'rb') as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b''):
            value.update(block)
    return value.hexdigest()


def prepare(source, target, limit=0, resume=False):
    source, target = Path(source).resolve(), Path(target).resolve()
    if target.exists() and any(target.iterdir()) and not resume:
        raise ValueError('Choose a new empty output directory; prepared datasets are immutable.')
    split_ids = {}
    for split in ('train', 'val', 'test'):
        entries = [s.strip().strip('/') for s in (source / (split + '.txt')).read_text().splitlines() if s.strip()]
        if len(entries) != len(set(entries)):
            raise ValueError('Duplicate IDs in ' + split)
        for entry in entries:
            if not (source / entry).resolve().is_relative_to(source):
                raise ValueError('Invalid dataset path')
        split_ids[split] = entries
    for a, b in [('train', 'val'), ('train', 'test'), ('val', 'test')]:
        if set(split_ids[a]) & set(split_ids[b]):
            raise ValueError('Split overlap')
    manifest = {'schema': 1, 'smoke_subset': bool(limit), 'splits': {},
                'split_hashes': {s: digest(source / (s + '.txt')) for s in split_ids}}
    signature = dict(split_hashes=manifest['split_hashes'], limit=limit,
        parser={name: digest(Path(sys.modules[House.__module__].__file__).parent / name)
                for name in ('house.py', 'svg_utils.py')})
    target.mkdir(parents=True, exist_ok=True)
    progress = target / 'preparation.json'
    if progress.exists():
        previous = json.loads(progress.read_text())
        if previous != signature:
            # Only this exact, semantics-preserving dtype repair may reuse caches.
            # uint8 successfully processed IDs <=255 identically; ID 256 failed.
            house_file = Path(sys.modules[House.__module__].__file__)
            current = house_file.read_text(encoding='utf-8')
            fixed = 'self.wall_ids = np.empty((height, width), dtype=np.int32)'
            legacy = 'self.wall_ids = np.empty((height, width), dtype=np.uint8)'
            accepted = json.loads(json.dumps(signature))
            accepted['parser']['house.py'] = hashlib.sha256(
                current.replace(fixed, legacy).encode('utf-8')).hexdigest()
            if (not resume or (target/'manifest.json').exists() or
                current.count(fixed) != 1 or previous != accepted):
                raise ValueError('Preparation version changed; choose a new output directory')
            pending = progress.with_suffix('.partial')
            pending.write_text(json.dumps(signature, sort_keys=True))
            pending.replace(progress)
            print('Compatible wall-ID dtype repair: preserving verified completed samples.', flush=True)
    elif any(target.iterdir()):
        raise ValueError('Unrecognized partial output; choose a new output directory')
    else:
        progress.write_text(json.dumps(signature, sort_keys=True))
    seen_hashes = {}
    for split, entries in split_ids.items():
        records = []
        for number, entry in enumerate(entries[:limit] if limit else entries, 1):
            folder = source / entry
            image_path = folder / 'F1_scaled.png'
            svg = folder / 'model.svg'
            image_hash = digest(image_path)
            if image_hash in seen_hashes and seen_hashes[image_hash] != split:
                raise ValueError('Identical image bytes across splits: ' + entry)
            seen_hashes[image_hash] = split
            relative = Path(split) / entry
            destination = target / relative
            marker = destination / 'record.json'
            svg_hash = digest(svg)
            if marker.exists():
                cached = json.loads(marker.read_text())
                if (cached['record']['image_sha256'] == image_hash and
                    cached['record']['svg_sha256'] == svg_hash and
                    all((destination / name).is_file() and digest(destination / name) == value
                        for name, value in cached['files'].items())):
                    records.append(cached['record'])
                    continue
            with Image.open(image_path) as image:
                width, height = image.size
            labels = House(str(svg), height, width).get_segmentation_tensor()
            if labels.shape != (2, height, width):
                raise ValueError('Label/image shape mismatch: ' + entry)
            if labels[0].min() < 0 or labels[0].max() >= 12 or labels[1].min() < 0 or labels[1].max() >= 11:
                raise ValueError('Unexpected class IDs: ' + entry)
            destination.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(image_path, destination / 'image.png')
            for index, name in enumerate(('rooms', 'icons')):
                Image.fromarray(labels[index].astype(np.uint8)).save(destination / (name + '.png'))
            records.append({'id': entry, 'image': (relative / 'image.png').as_posix(),
                'rooms': (relative / 'rooms.png').as_posix(), 'icons': (relative / 'icons.png').as_posix(),
                'image_sha256': image_hash, 'svg_sha256': svg_hash})
            temporary = marker.with_suffix('.partial')
            temporary.write_text(json.dumps({'record': records[-1], 'files': {
                name: digest(destination / name) for name in ('image.png', 'rooms.png', 'icons.png')}}))
            temporary.replace(marker)
            if number % 50 == 0:
                print(split, number, '/', len(entries), flush=True)
        manifest['splits'][split] = records
        print(split, len(records), flush=True)
    manifest['parser_sha256'] = digest(Path(sys.modules[House.__module__].__file__))
    manifest['preparation'] = signature
    (target / 'manifest.json').write_text(json.dumps(manifest, indent=2), encoding='utf-8')


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--source', required=True)
    parser.add_argument('--output', required=True)
    parser.add_argument('--limit', type=int, default=0, help='Smoke subset per split; never use for final results')
    parser.add_argument('--resume', action='store_true')
    args = parser.parse_args()
    prepare(args.source, args.output, args.limit, args.resume)
