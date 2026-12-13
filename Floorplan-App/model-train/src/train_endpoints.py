"""Prepare targets, overfit a tiny subset, or run the approved frozen pilot."""
import argparse
from collections import Counter
import json
import math
from pathlib import Path
import platform
import random
import subprocess
import sys
import time

import matplotlib
matplotlib.use('Agg')
import matplotlib.pyplot as plt
import numpy as np
from PIL import Image
import torch
from torch.utils.data import DataLoader

from endpoint_data import (FULL_MANIFEST, EndpointPlans, collate, parse_doors, rasterize,
                           sha, target_pairs)
from endpoint_metrics import peak_matches, peaks, rates
from endpoint_model import EndpointMiT, gaussian_focal, load_base, model_digest

ROOT=Path(__file__).resolve().parents[1]


def write_json(path,payload):
    path.write_text(json.dumps(payload,indent=2,allow_nan=False)+'\n',encoding='utf8')


def choose_preview(records,targets,seed):
    rng=random.Random(seed)
    groups={}
    for record in records:
        if targets[record['id']]:
            groups.setdefault(record['id'].split('/')[0],[]).append(record)
    for rows in groups.values():
        rng.shuffle(rows)
    picked=[]
    while len(picked)<12 and any(groups.values()):
        for rows in groups.values():
            if rows and len(picked)<12:
                picked.append(rows.pop())
    if len(picked)<10:
        raise ValueError('Need at least ten door-containing training plans')
    return picked


def label_preview(dataset,out):
    fig,axes=plt.subplots(3,4,figsize=(14,11),squeeze=False)
    for ax in axes.flat:
        ax.axis('off')
    for ax,row in zip(axes.flat,dataset):
        ax.imshow(row['canvas'])
        mask=row['segmentation'][1].numpy()==2
        ax.imshow(np.ma.masked_where(~mask,mask),cmap='winter',alpha=.42,vmin=0,vmax=1)
        heat=row['heat'].numpy()
        ax.imshow(np.ma.masked_less(heat,.04),cmap='autumn',alpha=.65,vmin=0,vmax=1)
        for pair in row['pairs']:
            ax.plot(*pair.T,color='#15d47e',marker='.',markersize=4,linewidth=.8)
        points=row['pairs'].reshape(-1,2)
        margin=19
        x0,y0=points.min(axis=0)-margin
        x1,y1=points.max(axis=0)+margin
        ax.set(xlim=(max(0,x0),min(511,x1)),ylim=(min(511,y1),max(0,y0)))
        ax.set_title(f"{row['id']} | {len(row['pairs'])} doors",fontsize=8)
    fig.suptitle('Train labels | blue: door mask · green: SVG opening · warm colors: heatmap')
    fig.tight_layout()
    fig.savefig(out,dpi=155)
    plt.close(fig)


def prepare(args,manifest,config,identity):
    targets={}
    counts=Counter()
    split_counts={}
    for split in ('train','val'):
        subset=Counter()
        for r in manifest['splits'][split]:
            folder=args.raw/r['id']
            svg=folder/'model.svg'
            if sha(svg)!=r['svg_sha256'] or sha(folder/'F1_scaled.png')!=r['image_sha256']:
                raise ValueError('Original image/SVG hash mismatch: '+r['id'])
            image=args.data/r['image']
            if sha(image)!=r['image_sha256']:
                raise ValueError('Prepared image hash mismatch: '+r['id'])
            doors,stats=parse_doors(svg)
            with Image.open(image) as f:
                size=f.size
            scale=min(512/size[0],512/size[1])
            rw,rh=(max(1,round(n*scale)) for n in size)
            x,y=(512-rw)//2,(512-rh)//2
            valid=np.zeros((512,512),bool)
            valid[y:y+rh,x:x+rw]=True
            _,quality=rasterize(target_pairs(doors,size),valid,config['sigma'])
            targets[r['id']]=doors
            subset.update(stats)
            subset.update(quality)
            subset['plans']+=1
        counts.update(subset)
        split_counts[split]=dict(subset)
    selected=choose_preview(manifest['splits']['train'],targets,config['seed'])
    result=dict(manifest_sha256=identity,split_counts=split_counts,totals=dict(counts),
                preview=[r['id'] for r in selected],targets=targets)
    args.out.mkdir(parents=True,exist_ok=False)
    label_preview(EndpointPlans(args.data,selected,targets,config['sigma']),args.out/'label-preview.png')
    write_json(args.out/'labels.json',result)
    print(json.dumps({k:v for k,v in result.items() if k!='targets'},indent=2),flush=True)


def check_frozen(model,images,digest):
    assert model_digest(model.base)==digest and not any(p.requires_grad for p in model.base.parameters())
    assert all(not module.training for module in model.base.modules())
    with torch.no_grad():
        reference=model.base(images)
        branch,_=model(images)
    assert torch.equal(reference,branch)
    return True


def overfit(args,records,labels,config,model,device,digest,identity):
    selected={r['id']:r for r in records}
    dataset=EndpointPlans(args.data,[selected[k] for k in labels['preview']],labels['targets'],config['sigma'])
    rows=[dataset[i] for i in range(len(dataset))]
    if not 8<=len(rows)<=16:
        raise ValueError('Overfit cohort must contain 8–16 training images')
    model.train()
    images=torch.stack([r['image'] for r in rows])
    check_frozen(model,images[:1].to(device),digest)
    with torch.no_grad():
        features=torch.cat([model.features(a.to(device)).cpu() for a in images.split(2)])
    optim=torch.optim.AdamW(model.endpoint.parameters(),lr=config['lr'],weight_decay=config['weight_decay'])
    rng=np.random.default_rng(config['seed'])
    curve=[]
    started=time.perf_counter()

    @torch.no_grad()
    def measure(step):
        model.endpoint.eval()
        loss=tp=fp=fn=paired=doors=0
        for i,row in enumerate(rows):
            out=model.endpoint(features[i:i+1].to(device)).squeeze(1)[0]
            loss+=float(gaussian_focal(out,row['heat'].to(device),row['valid'].to(device)))
            pred=peaks(out.sigmoid().cpu().numpy(),row['valid'].numpy(),config['peak_threshold'])
            met=peak_matches(row['pairs'],pred,4)
            tp+=met['tp']; fp+=met['fp']; fn+=met['fn']
            paired+=met['per_door'].count(2); doors+=len(row['pairs'])
        model.endpoint.train()
        stats=dict(step=step,loss=loss/len(rows),**rates(tp,fp,fn),both=paired/doors)
        curve.append(stats)
        print(stats,flush=True)
        return stats

    initial=measure(0)
    for step in range(1,args.steps+1):
        indices=rng.choice(len(rows),size=min(4,len(rows)),replace=False)
        target=torch.stack([rows[i]['heat'] for i in indices]).to(device)
        valid=torch.stack([rows[i]['valid'] for i in indices]).to(device)
        optim.zero_grad(set_to_none=True)
        pred=model.endpoint(features[indices].to(device)).squeeze(1)
        loss=gaussian_focal(pred,target,valid,config['focal_alpha'],config['focal_beta'])
        loss.backward()
        optim.step()
        if step%25==0 or step==args.steps:
            final=measure(step)
            if (final['recall'] or 0)>=.70 and final['both']>=.50 and (final['precision'] or 0)>=.25 and final['loss']<initial['loss']:
                break
    passed=bool((final['recall'] or 0)>=.70 and final['both']>=.50 and
                (final['precision'] or 0)>=.25 and final['loss']<initial['loss'])
    check_frozen(model,images[:1].to(device),digest)
    args.out.mkdir(parents=True,exist_ok=False)
    write_json(args.out/'overfit.json',dict(passed=passed,manifest_sha256=identity,
        labels_sha256=sha(args.labels),base_sha256=config['checkpoint_sha256'],config=config,
        device=str(device),gpu=torch.cuda.get_device_name() if device.type=='cuda' else None,
        seconds=time.perf_counter()-started,plans=[r['id'] for r in rows],
        frozen_equal=True,segmentation_logits_equal=True,curve=curve))
    torch.save(model.endpoint.state_dict(),args.out/'overfit-head.pt')
    print('Overfit gate:',passed,flush=True)


def save_head(path,model,config,identity,epoch):
    temporary=path.with_suffix('.partial')
    torch.save(dict(endpoint=model.endpoint.state_dict(),config=config,
                    manifest_sha256=identity,epoch=epoch),temporary)
    temporary.replace(path)


def train(args,manifest,labels,config,model,device,digest,identity):
    from evaluate_endpoints import evaluate
    if not args.accept_preflight or identity!=FULL_MANIFEST or device.type!='cuda':
        raise ValueError('Pilot requires approval, audited full data and CUDA')
    preflight=json.loads(args.overfit_report.read_text())
    if not (preflight['passed'] and preflight['frozen_equal'] and preflight['segmentation_logits_equal']
            and preflight['manifest_sha256']==identity and preflight['labels_sha256']==sha(args.labels)
            and preflight['base_sha256']==config['checkpoint_sha256'] and preflight['config']==config):
        raise ValueError('Overfit report must pass with this data and configuration')
    n=config['epochs']
    if not 1<=n<=8:
        raise ValueError('Expected 1–8 pilot epochs')
    args.out.mkdir(parents=True,exist_ok=False)
    dataset=EndpointPlans(args.data,manifest['splits']['train'],labels['targets'],config['sigma'],augment=True)
    generator=torch.Generator().manual_seed(config['seed'])
    loader=DataLoader(dataset,batch_size=config['batch_size'],shuffle=True,collate_fn=collate,
                      num_workers=config['workers'],generator=generator,pin_memory=True)
    optim=torch.optim.AdamW(model.endpoint.parameters(),lr=config['lr'],weight_decay=config['weight_decay'])
    steps=n*math.ceil(len(loader)/config['accumulation'])
    warmup=max(1,round(steps*config['warmup_fraction']))
    floor=config['min_lr']/config['lr']
    schedule=torch.optim.lr_scheduler.LambdaLR(optim,lambda s:
        (s+1)/warmup if s<warmup else floor+(1-floor)*.5*(1+math.cos(math.pi*(s-warmup)/max(1,steps-warmup))))
    scaler=torch.amp.GradScaler('cuda')
    try:
        commit=subprocess.check_output(['git','rev-parse','HEAD'],text=True).strip()
    except (OSError,subprocess.CalledProcessError):
        commit=None
    write_json(args.out/'environment.json',dict(config=config,manifest_sha256=identity,
        labels_sha256=sha(args.labels),svg_audit=labels['split_counts'],
        torch=torch.__version__,python=platform.python_version(),
        gpu=torch.cuda.get_device_name(),cuda=torch.version.cuda,commit=commit,
        params=sum(p.numel() for p in model.parameters()),
        trainable=sum(p.numel() for p in model.parameters() if p.requires_grad)))
    torch.cuda.reset_peak_memory_stats()
    best=-1.
    history=[]
    for epoch in range(1,n+1):
        model.train()
        start=time.perf_counter()
        optim.zero_grad(set_to_none=True)
        accum=config['accumulation']
        losses=[]
        for idx,batch in enumerate(loader):
            with torch.autocast(device_type='cuda'):
                _,out=model(batch['image'].to(device))
            loss=gaussian_focal(out,batch['heat'].to(device),batch['valid'].to(device),
                                config['focal_alpha'],config['focal_beta'])
            if not torch.isfinite(loss):
                raise ValueError('Non-finite endpoint loss')
            group=min(accum,len(loader)-(idx//accum)*accum)
            scaler.scale(loss/group).backward()
            losses.append(float(loss.detach()))
            if (idx+1)%accum==0 or idx+1==len(loader):
                old_scale=scaler.get_scale()
                scaler.step(optim); scaler.update()
                if scaler.get_scale()>=old_scale:
                    schedule.step()
                optim.zero_grad(set_to_none=True)
        torch.cuda.synchronize()
        seconds=time.perf_counter()-start
        check_frozen(model,batch['image'][:1].to(device),digest)
        stats=evaluate(args.data,args.raw,manifest,labels,config,model,device,'development')
        score=stats['object']['0.5']['C']['f1'] or 0.
        row=dict(epoch=epoch,train_loss=float(np.mean(losses)),train_seconds=seconds,
                 peak_gpu_allocated_bytes=torch.cuda.max_memory_allocated(),
                 peak_gpu_reserved_bytes=torch.cuda.max_memory_reserved(),lr=optim.param_groups[0]['lr'],
                 dev_f1=score,raw_endpoints=stats['raw_endpoints'])
        history.append(row)
        save_head(args.out/'last-head.pt',model,config,identity,epoch)
        if score>best:
            best=score
            save_head(args.out/'best-head.pt',model,config,identity,epoch)
            write_json(args.out/'best-development.json',stats)
        write_json(args.out/'history.json',history)
        print(row,flush=True)
    fig,axes=plt.subplots(1,2,figsize=(9,3))
    for ax,key in zip(axes,('train_loss','dev_f1')):
        ax.plot([r['epoch'] for r in history],[r[key] for r in history],marker='o')
        ax.set(xlabel='Epoch',ylabel=key)
    fig.tight_layout()
    fig.savefig(args.out/'training-curves.png',dpi=140)
    plt.close(fig)


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('mode',choices=('prepare','overfit','pilot'))
    for name in ('data','raw','out'):
        parser.add_argument('--'+name,type=Path,required=True)
    for name in ('labels','checkpoint','overfit-report'):
        parser.add_argument('--'+name,type=Path)
    parser.add_argument('--config',type=Path,default=ROOT/'configs/mit-unet-b2-endpoints.json')
    parser.add_argument('--steps',type=int,default=400)
    parser.add_argument('--local-subset',action='store_true')
    parser.add_argument('--accept-preflight',action='store_true')
    args=parser.parse_args()
    torch.set_num_threads(5)
    config=json.loads(args.config.read_text())
    random.seed(config['seed']); np.random.seed(config['seed']); torch.manual_seed(config['seed'])
    path=args.data/'manifest.json'
    identity=sha(path)
    manifest=json.loads(path.read_text(encoding='utf8'))
    if identity!=FULL_MANIFEST and not (args.local_subset and args.mode!='pilot' and manifest.get('local_crc_subset')):
        raise ValueError('Dataset manifest differs from the original full-data run')
    if args.mode=='prepare':
        return prepare(args,manifest,config,identity)
    if not args.labels or not args.checkpoint:
        parser.error('overfit/pilot require --labels and --checkpoint')
    labels=json.loads(args.labels.read_text())
    if labels['manifest_sha256']!=identity:
        raise ValueError('Label manifest mismatch')
    device=torch.device('cuda' if torch.cuda.is_available() else 'cpu')
    base,_,base_data=load_base(args.checkpoint,config['checkpoint_sha256'])
    assert base_data==FULL_MANIFEST
    digest=model_digest(base)
    model=EndpointMiT(base).to(device)
    if args.mode=='overfit':
        if args.steps<1:
            parser.error('--steps must be positive')
        return overfit(args,manifest['splits']['train'],labels,config,model,device,digest,identity)
    if not args.overfit_report:
        parser.error('pilot requires --overfit-report')
    train(args,manifest,labels,config,model,device,digest,identity)


if __name__=='__main__':
    main()
