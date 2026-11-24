"""Fetch the official archive with Zenodo checksum verification and safe extraction."""
import argparse
import hashlib
import json
import shutil
import urllib.request
import zipfile
from pathlib import Path


def download(archive_dir, extract_dir):
    archive_dir, extract_dir = Path(archive_dir), Path(extract_dir).resolve()
    with urllib.request.urlopen('https://zenodo.org/api/records/2613548', timeout=60) as response:
        record = json.load(response)
    entry = next(item for item in record['files'] if item['key'] == 'cubicasa5k.zip')
    algorithm, expected = entry['checksum'].split(':', 1)
    archive_dir.mkdir(parents=True, exist_ok=True)
    archive = archive_dir / entry['key']
    if not archive.exists():
        free = shutil.disk_usage(archive_dir).free
        if free < entry['size'] * 1.1:
            raise RuntimeError('Insufficient archive storage')
        partial = archive.with_suffix('.zip.partial')
        with urllib.request.urlopen(entry['links']['self'], timeout=120) as response, open(partial, 'wb') as out:
            shutil.copyfileobj(response, out, length=8 * 1024 * 1024)
        partial.replace(archive)
    checksum = hashlib.new(algorithm)
    with open(archive, 'rb') as stream:
        for block in iter(lambda: stream.read(8 * 1024 * 1024), b''):
            checksum.update(block)
    if checksum.hexdigest() != expected:
        raise RuntimeError('Archive checksum mismatch; do not extract')
    extract_dir.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(archive) as bundle:
        for item in bundle.infolist():
            if not (extract_dir / item.filename).resolve().is_relative_to(extract_dir):
                raise ValueError('Unsafe zip path')
            if (item.external_attr >> 16) & 0o170000 == 0o120000:
                raise ValueError('Zip symlinks not supported')
        if shutil.disk_usage(extract_dir).free < sum(i.file_size for i in bundle.infolist()) * 1.15:
            raise RuntimeError('Insufficient extraction storage')
        bundle.extractall(extract_dir)
    (archive_dir / 'zenodo-record.json').write_text(json.dumps(record, indent=2), encoding='utf-8')
    print('Verified archive:', archive, '\nExtracted to:', extract_dir)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--archive-dir', required=True)
    parser.add_argument('--extract-dir', required=True)
    args = parser.parse_args()
    download(args.archive_dir, args.extract_dir)
