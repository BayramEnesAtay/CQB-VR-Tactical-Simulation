"""Audit prepared data and publish/restore a checksum-verified, immutable ZIP."""
import argparse
import json
import shutil
import tempfile
import zipfile
from pathlib import Path
import numpy as np
from PIL import Image
from data import letterbox, ROOMS, ICONS
from prepare import digest, TRAIN_DUPLICATES


def safe_path(root, relative):
    path = (root / relative).resolve()
    if not path.is_relative_to(root.resolve()) or Path(relative).is_absolute():
        raise ValueError('Invalid relative path: ' + relative)
    return path


def audit(root, size=512, require_full=True):
    root = Path(root).resolve()
    manifest = json.loads((root/'manifest.json').read_text())
    counts = {s: len(v) for s,v in manifest['splits'].items()}
    exclusions = manifest.get('excluded_train', [])
    expected_train = 4195 if exclusions else 4200
    if exclusions:
        if ({(x['id'],x['retained_split'],x['retained_id']) for x in exclusions} != set(TRAIN_DUPLICATES)
            or len(exclusions) != 5
            or manifest.get('original_split_sizes') != dict(train=4200,val=400,test=400)):
            raise ValueError('Unrecognized split adjustment policy')
        train_ids = {x['id'] for x in manifest['splits']['train']}
        for entry in exclusions:
            retained = {x['id']:x for x in manifest['splits'][entry['retained_split']]}
            if (entry['id'] in train_ids or entry['retained_id'] not in retained or
                retained[entry['retained_id']]['image_sha256'] != entry['image_sha256']):
                raise ValueError('Invalid exclusion record')
    if require_full and (manifest['smoke_subset'] or counts != dict(train=expected_train,val=400,test=400)):
        raise ValueError('Unexpected full split counts')
    report = dict(manifest_sha256=digest(root/'manifest.json'), size=size,
                  splits=counts, classes=dict(rooms=ROOMS,icons=ICONS), files={})
    report['excluded_train'] = exclusions
    pixels = [np.zeros(12,dtype=np.int64),np.zeros(11,dtype=np.int64)]
    seen_ids, seen_images = set(), {}
    report['files']['manifest.json'] = digest(root/'manifest.json')
    for split, records in manifest['splits'].items():
        for number, record in enumerate(records,1):
            if record['id'] in seen_ids:
                raise ValueError('Duplicate sample ID')
            seen_ids.add(record['id'])
            paths = [safe_path(root,record[key]) for key in ('image','rooms','icons')]
            with Image.open(paths[0]) as source:
                image = source.convert('RGB')
            masks = []
            for path, classes in zip(paths[1:],(12,11)):
                with Image.open(path) as source:
                    mask = source.copy()
                if mask.size != image.size or mask.mode != 'L':
                    raise ValueError('Invalid mask dimensions/mode: ' + str(path))
                labels = np.asarray(mask)
                if not np.all((labels < classes) | (labels == 255)):
                    raise ValueError('Invalid class ID')
                masks.append(mask)
            image_hash = digest(paths[0])
            if image_hash != record['image_sha256']:
                raise ValueError('Image checksum mismatch')
            if image_hash in seen_images and seen_images[image_hash] != split:
                raise ValueError('Image bytes overlap across splits')
            seen_images[image_hash] = split
            for key,path in zip(('image','rooms','icons'),paths):
                report['files'][record[key]] = digest(path)
            if split == 'train':
                _, labels = letterbox(image,masks,size)
                for channel,total in zip(labels,pixels):
                    total += np.bincount(channel[channel != 255],minlength=len(total))
            if number % 100 == 0:
                print('audit',split,number,flush=True)
    report['train_pixels'] = dict(rooms=pixels[0].tolist(),icons=pixels[1].tolist())
    report['train_fractions'] = {key:(value/max(value.sum(),1)).tolist()
        for key,value in zip(('rooms','icons'),pixels)}
    report['loss_decision'] = 'Pending review; baseline uses identical unweighted two-head CE.'
    (root/'audit.json').write_text(json.dumps(report,indent=2))
    return report


def pack(root, destination, require_full=True):
    root,destination = Path(root).resolve(),Path(destination).resolve()
    if destination.exists() or destination.with_suffix('.json').exists():
        raise ValueError('Package already exists; use restore or a new version name')
    if destination.is_relative_to(root):
        raise ValueError('Archive destination must be outside the prepared directory')
    report = audit(root,require_full=require_full)
    destination.parent.mkdir(parents=True,exist_ok=True)
    with tempfile.TemporaryDirectory() as temporary:
        local = Path(temporary)/'prepared.zip'
        files = [*report['files'],'audit.json']
        required = sum((root/name).stat().st_size for name in files)
        if shutil.disk_usage(temporary).free < required*1.1:
            raise IOError('Insufficient local space for package')
        with zipfile.ZipFile(local,'w',compression=zipfile.ZIP_DEFLATED,compresslevel=1) as archive:
            for name in files:
                archive.write(safe_path(root,name),name)
        expected = digest(local)
        if shutil.disk_usage(destination.parent).free < local.stat().st_size*1.1:
            raise IOError('Insufficient persistent storage')
        partial = destination.with_suffix('.partial')
        shutil.copyfile(local,partial)
        if digest(partial) != expected:
            raise IOError('Persistent copy checksum mismatch')
        partial.replace(destination)
    info = dict(sha256=expected,manifest_sha256=report['manifest_sha256'],
                audit_sha256=digest(root/'audit.json'),files=len(files),splits=report['splits'])
    metadata = destination.with_suffix('.json')
    pending = metadata.with_suffix('.json.partial')
    pending.write_text(json.dumps(info,indent=2)); pending.replace(metadata)
    print('Verified package:',destination,flush=True)


def restore(archive_path, output):
    archive_path,output = Path(archive_path),Path(output).resolve()
    info = json.loads(archive_path.with_suffix('.json').read_text())
    if digest(archive_path) != info['sha256']:
        raise IOError('Package checksum mismatch')
    if output.exists() and any(output.iterdir()):
        raise ValueError('Restore requires an empty destination')
    with zipfile.ZipFile(archive_path) as archive:
        members = archive.infolist()
        names = [member.filename for member in members]
        if len(names) != len(set(names)) or len(names) != info['files']:
            raise ValueError('Invalid archive file list')
        for member in members:
            safe_path(output,member.filename)
            if (member.external_attr >> 16) & 0o170000 == 0o120000:
                raise ValueError('Archive symlink not allowed')
        output.mkdir(parents=True,exist_ok=True)
        if shutil.disk_usage(output).free < sum(m.file_size for m in members)*1.1:
            raise IOError('Insufficient extraction storage')
        archive.extractall(output)
    if digest(output/'audit.json') != info['audit_sha256']:
        raise IOError('Audit checksum mismatch')
    report = json.loads((output/'audit.json').read_text())
    if digest(output/'manifest.json') != info['manifest_sha256']:
        raise IOError('Manifest checksum mismatch')
    if set(names) != set(report['files']) | {'audit.json'}:
        raise IOError('Unexpected archive contents')
    for name,expected in report['files'].items():
        if digest(safe_path(output,name)) != expected:
            raise IOError('Extracted file checksum mismatch: '+name)
    print('Restored and verified:',output,flush=True)


if __name__ == '__main__':
    p = argparse.ArgumentParser()
    p.add_argument('action',choices=['audit','pack','restore'])
    p.add_argument('--data')
    p.add_argument('--archive')
    p.add_argument('--output')
    a = p.parse_args()
    if a.action == 'audit':
        if not a.data: p.error('--data required')
        audit(a.data)
    elif a.action == 'pack':
        if not a.data or not a.archive: p.error('--data and --archive required')
        pack(a.data,a.archive)
    else:
        if not a.archive or not a.output: p.error('--archive and --output required')
        restore(a.archive,a.output)
