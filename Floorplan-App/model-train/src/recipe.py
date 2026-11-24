"""Create immutable, dataset-bound recipes from training-only pixel statistics."""
import argparse
import json
from pathlib import Path
import numpy as np
from data import ROOMS, ICONS, Plans
from prepare import digest

VERIFIED_MANIFEST = 'd83b7aadc4fda4e1d24b813057d0fedde6fde76b8da91d94ae522c8dfd242d9b'


def class_weights(counts):
    counts = np.asarray(counts,dtype=np.float64)
    if not np.isfinite(counts).all() or (counts <= 0).any():
        raise ValueError('Every class must have positive finite training pixel counts')
    weights = 1 / np.sqrt(counts / counts.sum())
    return np.clip(weights / weights.mean(), .25, 5.).tolist()


def create_recipes(data, output):
    data, output = Path(data),Path(output)
    report = json.loads((data/'audit.json').read_text())
    identity = digest(data/'manifest.json')
    if identity != VERIFIED_MANIFEST or report['manifest_sha256'] != identity:
        raise ValueError('Expected the verified full dataset manifest; do not use smoke data')
    if report['splits'] != dict(train=4195,val=400,test=400) or report['size'] != 512:
        raise ValueError('Unexpected audited split counts or input size')
    if report['classes'] != dict(rooms=ROOMS,icons=ICONS):
        raise ValueError('Class mapping changed')
    weights = {head:class_weights(report['train_pixels'][head]) for head in ('rooms','icons')}
    output.mkdir(parents=True,exist_ok=True)
    for model in ('segformer-b2','mit-unet-b2'):
        config = json.loads((Path(__file__).resolve().parents[1]/'configs'/(model+'.json')).read_text())
        config.update(expected_manifest_sha256=identity, require_cuda=True,
            audit_sha256=digest(data/'audit.json'),
            class_weights=weights, recipe='weighted-ce-v1',
            loss_policy='inverse sqrt train pixel frequency / class mean; clamp [0.25,5]',
            log_every=25)
        path = output/(model+'.json')
        if path.exists() and json.loads(path.read_text()) != config:
            raise ValueError('Recipe already exists with different settings; choose a new version')
        if not path.exists():
            path.write_text(json.dumps(config,indent=2),encoding='utf-8')
        print('Recipe:',path,flush=True)
    print('Common class weights:',json.dumps(weights),flush=True)


def preflight(data, config_path):
    data, config_path = Path(data),Path(config_path)
    config = json.loads(config_path.read_text())
    if digest(data/'manifest.json') != config['expected_manifest_sha256']:
        raise ValueError('Dataset identity mismatch')
    if digest(data/'audit.json') != config['audit_sha256']:
        raise ValueError('Dataset audit identity mismatch')
    # Package restore has already verified all files; check the model-facing loader.
    for split in ('train','val'):
        dataset = Plans(data,split,config['size'])
        image, labels = dataset[0]
        if image.shape != (3,512,512) or labels.shape != (2,512,512):
            raise ValueError('Unexpected model input/target shapes')
        print(split,len(dataset),'loader OK',flush=True)
    print('CPU preflight complete; no training started.',flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('action',choices=['create','check'])
    parser.add_argument('--data',required=True)
    parser.add_argument('--output')
    parser.add_argument('--config')
    args = parser.parse_args()
    if args.action == 'create':
        if not args.output: parser.error('--output required')
        create_recipes(args.data,args.output)
    else:
        if not args.config: parser.error('--config required')
        preflight(args.data,args.config)
