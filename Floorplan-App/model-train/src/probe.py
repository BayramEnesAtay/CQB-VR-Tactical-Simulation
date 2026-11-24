"""Short GPU memory/speed check. Temporary weights are discarded; no run is saved."""
import argparse
import json
import time
from pathlib import Path
import torch
from torch.utils.data import DataLoader
from data import Plans
from models import build_model, logits
from train import loss_for, loss_weights
from recipe import preflight


def probe(data, config_path):
    if not torch.cuda.is_available():
        raise ValueError('GPU runtime required')
    preflight(data,config_path)
    config = json.loads(Path(config_path).read_text())
    torch.manual_seed(config['seed'])
    model = build_model(config).cuda().train()
    optimizer = torch.optim.AdamW(model.parameters(),lr=config['lr'])
    weights = loss_weights(config,'cuda')
    scaler = torch.amp.GradScaler('cuda',enabled=config['amp'])
    images, labels = next(iter(DataLoader(Plans(data,'train',config['size']),batch_size=config['batch_size'])))
    images, labels = images.cuda(),labels.cuda()
    torch.cuda.reset_peak_memory_stats()
    durations = []
    for step in range(7):
        optimizer.zero_grad(set_to_none=True)
        torch.cuda.synchronize(); start=time.monotonic()
        with torch.autocast('cuda',enabled=config['amp']):
            loss=loss_for(logits(model,images),labels,weights)
        if not torch.isfinite(loss): raise RuntimeError('Non-finite probe loss')
        scaler.scale(loss).backward(); scaler.step(optimizer); scaler.update()
        torch.cuda.synchronize()
        if step>=2: durations.append(time.monotonic()-start)
    print(json.dumps(dict(model=config['model'],gpu=torch.cuda.get_device_name(),
        batch_size=config['batch_size'],input_size=config['size'],
        mean_step_seconds=sum(durations)/len(durations),
        peak_allocated_gib=torch.cuda.max_memory_allocated()/2**30,
        peak_reserved_gib=torch.cuda.max_memory_reserved()/2**30,
        note='Repeated one batch, full optimizer step each time; not an epoch throughput or accuracy benchmark'),indent=2),flush=True)


if __name__ == '__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--data',required=True)
    parser.add_argument('--config',required=True)
    args=parser.parse_args()
    probe(args.data,args.config)
