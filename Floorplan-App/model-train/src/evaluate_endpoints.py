"""Evaluate trained endpoint heads with and without geometric application."""
import argparse
from collections import Counter,defaultdict
import json
from pathlib import Path
import time

import cv2
import numpy as np
from shapely.geometry import Polygon
import torch
from torch.nn import functional as F
import matplotlib.pyplot as plt

from endpoint_data import EndpointPlans, FULL_MANIFEST, layout, sha
from endpoint_geometry import (Span, baseline_stage, door_reference, endpoint_stage,
                               filter_doors, mask_doors, polygon_iou, score_doors,
                               svg_wall_ids, wall_status)
from endpoint_metrics import WIDTH_BUCKETS,bucket,paired_bootstrap,peak_matches,peaks,rates
from endpoint_model import EndpointMiT,load_base
from metrics import Scores

ROOT=Path(__file__).resolve().parents[1]
ARMS=('A','B','C','D')
TOLERANCES=(2,4,8)


def apply_endpoints(doors,detected):
    """Inference-only. Reserve points globally and preserve each candidate's wall."""
    proposals=[]
    for j,door in enumerate(doors):
        span=Span.from_door(door)
        along,cross=detected[:,span.axis],detected[:,1-span.axis]
        width=span.hi-span.lo
        radius=max(3,min(12,.35*width))
        on_wall=np.abs(cross-span.center)<=max(2,min(5,.5*span.thickness+1))
        left=np.flatnonzero(on_wall&(np.abs(along-span.lo)<=radius))
        right=np.flatnonzero(on_wall&(np.abs(along-span.hi)<=radius))
        for x in left:
            for y in right:
                length=along[y]-along[x]
                if x==y or length<max(2,.5*width) or length>1.6*width:
                    continue
                displacement=(abs(along[x]-span.lo)+abs(along[y]-span.hi))/(2*radius)
                lateral=(abs(cross[x]-span.center)+abs(cross[y]-span.center))/10
                gain=float(min(detected[x,2],detected[y,2])-.30*displacement-.15*lateral)
                proposals.append((gain,j,int(x),int(y)))
    updated=doors.copy()
    used,assigned=set(),{}
    for _,j,x,y in sorted(proposals,key=lambda p:(-p[0],*p[1:])):
        if j in assigned or x in used or y in used:
            continue
        span=Span.from_door(doors[j])
        updated[j]=Span(span.axis,detected[x,span.axis],detected[y,span.axis],
                        span.center,span.thickness).door()
        assigned[j]=[x,y]
        used.update((x,y))
    return updated,assigned


def geometry(labels,meta,raw,peaks_for_plan):
    scale,offset=layout(meta['size'])
    w,h=meta['size']
    rw,rh=np.rint(np.array([w,h])*scale).astype(int)
    x,y=offset
    svg=raw/meta['id']/'model.svg'
    truth=door_reference(svg,scale,offset,Polygon([(x,y),(x+rw,y),(x+rw,y+rh),(x,y+rh)]))
    rooms,icons=np.where(meta['valid'].numpy(),labels,0)
    wall=np.ascontiguousarray(rooms==2,dtype=np.uint8)
    tracks=[cv2.morphologyEx(a,cv2.MORPH_OPEN,np.ones((1,5),np.uint8)) for a in (wall,wall.T.copy())]
    events=[]
    start=time.perf_counter()
    baseline,rejected=mask_doors(rooms,icons,trace=events)
    _,filtered=filter_doors(baseline,tracks)
    removed={row['baseline_index'] for row in filtered}
    _,components=cv2.connectedComponents(np.ascontiguousarray(icons==2,dtype=np.uint8),connectivity=8)
    state=dict(truth=truth,baseline=baseline,events=events,kept_indices=[i for i in range(len(baseline)) if i not in removed],
               predicted_walls=wall,wall_tracks=tracks,svg=svg,size=(w,h),box=(x,y,rw,rh),labels=components)
    _,thick,measurements=baseline_stage(state)
    mask_geometry_seconds=time.perf_counter()-start
    t=time.perf_counter()
    predicted,count=apply_endpoints(thick,peaks_for_plan)
    pairing_seconds=time.perf_counter()-t
    rejected=dict(rejected,weak_wall=len(filtered))
    bscore=score_doors(truth,thick,rejected,scale,offset,.50)
    diagnostic,_=endpoint_stage(state,thick,measurements,bscore)
    doors=dict(A=thick,B=thick,C=predicted,D=diagnostic)
    walls=svg_wall_ids(state)
    statuses={}
    for key,candidates in doors.items():
        for tolerance in (.3,.5):
            metric=score_doors(truth,candidates,rejected,scale,offset,tolerance)
            for m in metric['matches']:
                ref,gt=truth[m['gt']]
                pred=candidates[m['pred']][1]
                a,b=np.asarray(m['gt_endpoints']),np.asarray(m['pred_endpoints'])
                width=np.linalg.norm(a[0]-a[1])
                m['endpoint_px']=min(np.linalg.norm(a-b,axis=1).mean(),np.linalg.norm(a-b[::-1],axis=1).mean())
                m['center_px']=np.linalg.norm(a.mean(0)-b.mean(0))
                m['width_px']=abs(width-np.linalg.norm(b[0]-b[1]))
                m['wall']=wall_status(gt,pred,walls,ref.minimum_rotated_rectangle.area/np.linalg.norm(gt[1]-gt[0]))['status']
            statuses.setdefault(str(tolerance),{})[key]=metric
    return statuses,doors,truth,len(thick)-len(count),count,pairing_seconds,mask_geometry_seconds


def distributions(matches):
    if not matches:
        return {}
    return {key:dict(mean=float(np.mean(a)),median=float(np.median(a)),p90=float(np.quantile(a,.9)))
            for key in ('endpoint_px','endpoint_ratio','center_px','width_px')
            for a in [[k[key] for k in matches]]}


def aggregate(rows):
    tp=sum(r['found'] for r in rows)
    fp=sum(r['extra'] for r in rows)
    fn=sum(r['missed'] for r in rows)
    matches=[m for r in rows for m in r['matches']]
    wall=Counter(m['wall'] for m in matches)
    resolved=wall['same']+wall['different']
    return dict(found=tp,extra=fp,missed=fn,**rates(tp,fp,fn),
                no_wall=sum(row['rejected'].get('no_wall',0) for row in rows),
                wall_counts=dict(wall),correct_wall_rate=wall['same']/resolved if resolved else None,
                geometry=distributions(matches))


def compare_by_plan(ledger,repeats,seed):
    a,b=[],[]
    gains,losses,common=[],[],[]
    for p in ledger:
        before,after=(p['scores']['0.5'][tag] for tag in ('B','C'))
        a.append([before[k] for k in ('found','extra','missed')])
        b.append([after[k] for k in ('found','extra','missed')])
        bf,af=({e['gt']:e for e in arm['matches']} for arm in (before,after))
        gains.extend(dict(plan=p['id'],door=i) for i in sorted(af.keys()-bf.keys()))
        losses.extend(dict(plan=p['id'],door=i) for i in sorted(bf.keys()-af.keys()))
        common.extend((bf[i],af[i]) for i in sorted(bf.keys()&af.keys()))
    return dict(gained=gains,lost=losses,common_count=len(common),
                common_geometry={k:distributions([pair[i] for pair in common]) for i,k in enumerate(('B','C'))},
                bootstrap95_f1_delta=paired_bootstrap(a,b,repeats,seed))


def link_reference(geometry_truth,pairs):
    # Threshold and direct SVG polygons agree on the original 30 development plans.
    # Where they differ, use a one-to-one nearest ordered/unordered endpoint assignment.
    from scipy.optimize import linear_sum_assignment
    refs=np.array([e for _,e in geometry_truth]).reshape(-1,2,2)
    distance=np.minimum(np.linalg.norm(refs[:,None]-pairs[None,:],axis=-1).mean(-1),
                        np.linalg.norm(refs[:,None]-pairs[None,:,::-1],axis=-1).mean(-1))
    r,c=linear_sum_assignment(distance)
    return {int(i):int(j) for i,j in zip(r,c,strict=True) if distance[i,j]<=2.0}


def render_examples(examples,output):
    if not examples:
        return
    fig,axes=plt.subplots(len(examples),3,figsize=(10,3*len(examples)),squeeze=False)
    for row,(kind,canvas,truth,b,c) in enumerate(examples):
        x0,y0,x1,y1=truth.bounds
        cx,cy=(x0+x1)/2,(y0+y1)/2
        pad=max(12,.8*max(x1-x0,y1-y0))
        for i,(ax,candidates) in enumerate(zip(axes[row],([],b,c),strict=True)):
            ax.imshow(canvas)
            ax.plot(*truth.exterior.xy,color='#176e47',linewidth=2)
            if candidates:
                poly,ends=max(candidates,key=lambda p:polygon_iou(truth,p[0]))
                ax.plot(*poly.exterior.xy,color='#d2561b',linewidth=1.6)
                ax.scatter(*ends.T,color='#d2561b',s=16)
                ax.set_title(f"{('SVG','B','C')[i]} | IoU {polygon_iou(truth,poly):.2f}",fontsize=9)
            else:
                ax.set_title(kind,fontsize=9)
            ax.set(xlim=(cx-pad,cx+pad),ylim=(cy+pad,cy-pad)); ax.axis('off')
    fig.tight_layout()
    fig.savefig(output,dpi=145)
    plt.close(fig)


@torch.no_grad()
def evaluate(data,raw,manifest,labels,config,model,device,cohort,output=None):
    selection=json.loads((ROOT/'configs/endpoint-development-plans.json').read_text())
    frozen={r['id']:r for r in selection['plans']}
    absent={(r['plan'],r['gt']) for r in selection['no_trace']}
    records=[]
    for r in manifest['splits']['val']:
        in_development=r['id'] in frozen
        if in_development:
            assert all(r[key]==frozen[r['id']][key] for key in ('image_sha256','svg_sha256'))
        if in_development==(cohort=='development'):
            records.append(r)
    assert len(records)==(30 if cohort=='development' else 370)
    ds=EndpointPlans(data,records,labels['targets'],config['sigma'])
    ledger,examples=[],{}
    raw_counts={k:Counter() for k in TOLERANCES}
    no_trace={k:Counter({'0_ends':0,'1_ends':0,'2_ends':0,'unlinked':0}) for k in TOLERANCES}
    breakdown={t:{k:Counter() for k in WIDTH_BUCKETS} for t in TOLERANCES}
    object_buckets={tag:{k:Counter() for k in WIDTH_BUCKETS} for tag in ARMS}
    sample_metrics={'rooms':Scores(12,2),'icons':Scores(11,2)}
    model.eval()
    total_model_time=geometry_time=pairing_time=mask_geometry_time=peak_time=0.
    if output is not None:
        (output/'predictions').mkdir()
    for i in range(len(ds)):
        m=ds[i]
        x=m['image'][None].to(device)
        if device.type=='cuda':
            torch.cuda.synchronize()
        start=time.perf_counter()
        logits,heat=model(x)
        if device.type=='cuda':
            torch.cuda.synchronize()
        total_model_time+=time.perf_counter()-start
        reference=model.base(x)
        if not torch.equal(reference,logits):
            raise ValueError('A/B segment logits differ in frozen pilot')
        out=F.interpolate(logits,(512,512),mode='bilinear',align_corners=False)[0]
        masks=np.stack([out[:12].argmax(0).cpu().numpy(),out[12:].argmax(0).cpu().numpy()])
        for name,pred,target in zip(sample_metrics,masks,m['segmentation'].numpy(),strict=True):
            sample_metrics[name].update(pred[None],target[None])
        prob=heat[0].sigmoid().cpu().numpy()
        start=time.perf_counter()
        detected=peaks(prob,m['valid'].numpy(),config['peak_threshold'])
        peak_time+=time.perf_counter()-start
        start=time.perf_counter()
        scores,doors,truth,fallback,assignments,pair_s,mask_s=geometry(masks,m,raw,detected)
        geometry_time+=time.perf_counter()-start
        pairing_time+=pair_s
        mask_geometry_time+=mask_s
        pairs=m['pairs']
        links=link_reference(truth,pairs)
        raw_for_plan={}
        for t in TOLERANCES:
            metric=peak_matches(pairs,detected,t)
            raw_for_plan[str(t)]=metric
            raw_counts[t].update({k:metric[k] for k in ('tp','fp','fn')})
            for pair,hit in zip(pairs,metric['per_door'],strict=True):
                c=breakdown[t][bucket(np.linalg.norm(pair[1]-pair[0]))]
                c.update(doors=1,hits=hit,both=int(hit==2))
            for plan,gt in absent:
                if plan==m['id']:
                    label=str(metric['per_door'][links[gt]])+'_ends' if gt in links else 'unlinked'
                    no_trace[t][label]+=1
        for tag in ARMS:
            matching=scores['0.5'][tag]['matches']
            gt_matches={r['gt'] for r in matching}
            pred_matches={r['pred'] for r in matching}
            for j,(_,line) in enumerate(truth):
                object_buckets[tag][bucket(np.linalg.norm(line[1]-line[0]))]['tp' if j in gt_matches else 'fn']+=1
            for j,(_,line) in enumerate(doors[tag]):
                if j not in pred_matches:
                    object_buckets[tag][bucket(np.linalg.norm(line[1]-line[0]))]['fp']+=1
        if output is not None:
            with (output/'predictions'/f'{i:03d}.npz').open('wb') as stream:
                np.savez_compressed(stream,id=m['id'],heatmap=prob.astype(np.float16),peaks=detected,
                                    A=masks.astype(np.uint8),B=masks.astype(np.uint8))
            b,c=({r['gt'] for r in scores['0.5'][tag]['matches']} for tag in ('B','C'))
            for kind,group in [('Gained',c-b),('Lost',b-c)]:
                if group and kind not in examples:
                    examples[kind]=(kind,m['canvas'],truth[min(group)][0],doors['B'],doors['C'])
        ledger.append(dict(id=m['id'],scores=scores,raw_endpoints=raw_for_plan,
                           fallback=fallback,assignments=assignments,
                           **({'predicted': {k:[list(p.exterior.coords) for p,_ in d] for k,d in doors.items()}}
                              if output is not None else {})))
    raw_summary={str(t):dict(raw_counts[t],**rates(*(raw_counts[t][k] for k in ('tp','fp','fn'))))
                 for t in TOLERANCES}
    widths={str(t):{k:dict(n,endpoint_recall=n['hits']/(2*n['doors']) if n['doors'] else None,
                         both_rate=n['both']/n['doors'] if n['doors'] else None)
                   for k,n in breakdown[t].items()} for t in TOLERANCES}
    by_width={tag:{k:dict(c,**rates(c['tp'],c['fp'],c['fn'])) for k,c in bins.items()}
              for tag,bins in object_buckets.items()}
    result=dict(cohort=cohort,plan_count=len(records),config=config,ab_segmentation_exact=True,
                object={t:{tag:aggregate([p['scores'][t][tag] for p in ledger]) for tag in ARMS}
                        for t in ('0.3','0.5')},
                raw_endpoints=raw_summary,endpoint_width_buckets=widths,object_width_buckets=by_width,
                no_trace={str(k):dict(v) for k,v in no_trace.items()},
                segmentation={k:m.result() for k,m in sample_metrics.items()},
                segmentation_scope='A/B/C share identical logits; D reuses B segmentation',
                fallback=sum(p['fallback'] for p in ledger),
                mean_model_seconds=total_model_time/len(records),
                mean_mask_geometry_seconds=mask_geometry_time/len(records),
                mean_peak_extraction_seconds=peak_time/len(records),
                mean_inference_components_seconds=(total_model_time+mask_geometry_time+peak_time+pairing_time)/len(records),
                mean_validation_geometry_seconds=geometry_time/len(records),
                mean_learned_pairing_seconds=pairing_time/len(records),
                comparison=compare_by_plan(ledger,config['bootstrap_samples'],config['seed']),plans=ledger)
    if output is not None:
        render_examples(list(examples.values()),output/'examples.png')
    return result


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    for name in ('data','raw','labels','checkpoint','head','out'):
        parser.add_argument('--'+name,type=Path,required=True)
    parser.add_argument('--cohort',choices=('development','remaining'),required=True)
    a=parser.parse_args()
    torch.set_num_threads(5)
    state=torch.load(a.head,map_location='cpu',weights_only=True)
    manifest_path=a.data/'manifest.json'
    labels=json.loads(a.labels.read_text())
    if sha(manifest_path)!=FULL_MANIFEST or labels['manifest_sha256']!=FULL_MANIFEST or state['manifest_sha256']!=FULL_MANIFEST:
        raise ValueError('Evaluation requires the original verified dataset')
    manifest=json.loads(manifest_path.read_text())
    base,_,identity=load_base(a.checkpoint,state['config']['checkpoint_sha256'])
    assert identity==FULL_MANIFEST
    device=torch.device('cuda' if torch.cuda.is_available() else 'cpu')
    model=EndpointMiT(base)
    model.endpoint.load_state_dict(state['endpoint'],strict=True)
    model.to(device)
    a.out.mkdir(parents=True,exist_ok=False)
    result=evaluate(a.data,a.raw,manifest,labels,state['config'],model,device,a.cohort,a.out)
    result.update(epoch=state['epoch'],head_sha256=sha(a.head),labels_sha256=sha(a.labels))
    (a.out/'results.json').write_text(json.dumps(result,allow_nan=False,indent=2)+'\n',encoding='utf8')
    print(json.dumps({k:result['object']['0.5'][k]['f1'] for k in ARMS},indent=2))


if __name__=='__main__':
    main()
