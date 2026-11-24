import numpy as np
from scipy.ndimage import binary_dilation


def boundary(mask, valid):
    result = np.zeros_like(mask, dtype=bool)
    for axis in (0, 1):
        a = [slice(None), slice(None)]
        b = list(a)
        a[axis], b[axis] = slice(1, None), slice(None, -1)
        difference = (mask[tuple(a)] != mask[tuple(b)]) & valid[tuple(a)] & valid[tuple(b)]
        result[tuple(a)] |= difference
        result[tuple(b)] |= difference
    return result


class Scores:
    def __init__(self, classes, tolerance=2):
        self.cm = np.zeros((classes, classes), dtype=np.int64)
        self.tolerance = tolerance
        self.edges = np.zeros(4, dtype=np.int64)

    def update(self, prediction, truth):
        for pred, target in zip(prediction, truth):
            valid = target != 255
            n = len(self.cm)
            self.cm += np.bincount(n * target[valid] + pred[valid], minlength=n*n).reshape(n, n)
            p, t = boundary(pred, valid), boundary(target, valid)
            pd = binary_dilation(p, iterations=self.tolerance) if self.tolerance else p
            td = binary_dilation(t, iterations=self.tolerance) if self.tolerance else t
            self.edges += [np.count_nonzero(p & td), p.sum(), np.count_nonzero(t & pd), t.sum()]

    def result(self):
        tp = self.cm.diagonal().astype(float)
        union = self.cm.sum(0) + self.cm.sum(1) - tp
        denominator = self.cm.sum(0) + self.cm.sum(1)
        iou = np.divide(tp, union, out=np.full_like(tp, np.nan), where=union > 0)
        f1 = np.divide(2*tp, denominator, out=np.full_like(tp, np.nan), where=denominator > 0)
        p = self.edges[0] / max(self.edges[1], 1)
        r = self.edges[2] / max(self.edges[3], 1)
        return {'miou': float(np.nanmean(iou)), 'macro_f1': float(np.nanmean(f1)),
            'iou': [None if np.isnan(v) else float(v) for v in iou],
            'f1': [None if np.isnan(v) else float(v) for v in f1],
            'boundary_f1': float(2*p*r/(p+r)) if p+r else 0.,
            'confusion': self.cm.tolist()}
