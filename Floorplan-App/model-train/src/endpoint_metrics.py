"""Candidate-independent peak scoring and plan-paired counts."""
import numpy as np
from scipy.ndimage import label, maximum_filter
from scipy.optimize import linear_sum_assignment
from scipy.spatial.distance import cdist

WIDTH_BUCKETS = ('<8','8-<16','16-<32','>=32')


def bucket(width):
    return WIDTH_BUCKETS[int(np.searchsorted([8,16,32],width,side='right'))]


def peaks(prob,valid,threshold):
    mask=(prob>=threshold)&valid
    maxima=mask&(prob==maximum_filter(np.where(valid,prob,-1),size=3,mode='constant',cval=-1))
    labels,count=label(maxima,structure=np.ones((3,3),int))
    yy,xx=np.nonzero(maxima)
    ordered=np.lexsort((xx,yy,-prob[yy,xx]))
    seen=set()
    result=[]
    for i in ordered:
        component=labels[yy[i],xx[i]]
        if component not in seen:
            result.append((float(xx[i]),float(yy[i]),float(prob[yy[i],xx[i]])))
            seen.add(component)
    return np.asarray(result).reshape(-1,3)


def peak_matches(pairs,detected,tolerance):
    points=pairs.reshape(-1,2)
    distance=cdist(points,detected[:,:2])
    reward=np.where(distance<=tolerance,1+min(distance.shape)+(1-distance/max(tolerance,1)),0)
    rows,cols=linear_sum_assignment(reward,maximize=True)
    mapping={int(i):int(j) for i,j in zip(rows,cols,strict=True) if reward[i,j]>0}
    per_door=[int(2*i in mapping)+int(2*i+1 in mapping) for i in range(len(pairs))]
    return dict(tp=len(mapping),fp=len(detected)-len(mapping),fn=len(points)-len(mapping),
                per_door=per_door)


def rates(tp,fp,fn):
    def div(a,b): return a/b if b else None
    return dict(precision=div(tp,tp+fp),recall=div(tp,tp+fn),f1=div(2*tp,2*tp+fp+fn))


def paired_bootstrap(before,after,repeats,seed):
    """Resample the same plan indices in both arms and pool object counts."""
    a,b=np.asarray(before),np.asarray(after)
    if a.shape!=b.shape or a.ndim!=2 or a.shape[1]!=3 or not len(a):
        raise ValueError('Expected paired per-plan TP, FP, FN counts')
    rng=np.random.default_rng(seed)
    indices=rng.integers(len(a),size=(repeats,len(a)))
    def f1(counts):
        tp,fp,fn=counts[indices].sum(axis=1).T
        denominator=2*tp+fp+fn
        return np.divide(2*tp,denominator,out=np.zeros_like(tp,dtype=float),where=denominator>0)
    return np.quantile(f1(b)-f1(a),[.025,.975]).tolist()
