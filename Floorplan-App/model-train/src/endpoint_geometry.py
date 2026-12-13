"""Geometry and one-to-one scoring extracted from the archived 30-plan experiments."""
from collections import Counter
from dataclasses import dataclass
import xml.etree.ElementTree as ET
import cv2
import numpy as np
from PIL import Image
from scipy.optimize import linear_sum_assignment
from shapely import intersects_xy
from shapely.geometry import Polygon
from prepare import House

SIZE=512
THRESHOLD=.5
RELATION_IOU=.10

def door_reference(svg, scale, offset, content):
    references = []
    for node in ET.parse(svg).iter():
        if node.attrib.get('id') != 'Door':
            continue
        child = next(c for c in node if c.tag.split('}')[-1] == 'polygon')
        points = np.array([[float(v) for v in s.split(',')] for s in child.attrib['points'].split()])
        footprint = Polygon(points * scale + offset).intersection(content)
        if footprint.is_empty or footprint.area <= 0:
            continue
        # Retain the annotated orientation, including oblique openings.
        rect = np.array(footprint.minimum_rotated_rectangle.exterior.coords)[:4]
        references.append((footprint, centerline(rect)))
    return references

def centerline(rectangle):
    corners = np.asarray(rectangle)
    a, b, c, d = corners
    if np.linalg.norm(a - b) >= np.linalg.norm(b - c):
        return np.array([(a + d) / 2, (b + c) / 2])
    return np.array([(a + b) / 2, (c + d) / 2])

def mask_doors(rooms, icons, trace=None):
    door = np.ascontiguousarray(icons == 2, dtype=np.uint8)
    walls = np.ascontiguousarray(rooms == 2, dtype=np.uint8)
    masks = [
        cv2.morphologyEx(walls, cv2.MORPH_OPEN, np.ones((1, 5), np.uint8)),
        cv2.morphologyEx(walls.T.copy(), cv2.MORPH_OPEN, np.ones((1, 5), np.uint8)),
    ]
    count, labels, stats, _ = cv2.connectedComponentsWithStats(door, connectivity=8)
    predictions = []
    rejected = Counter()
    for label in range(1, count):
        x, y, w, h, area = stats[label]
        event = {'component': label, 'state': 'tiny'}
        if trace is not None:
            trace.append(event)
        if area < 4:
            rejected['tiny'] += 1
            continue
        dy, dx = np.nonzero(labels[y:y+h, x:x+w] == label)
        px, py = dx + x, dy + y
        axis = int(h > w)
        along, across = (px, py) if axis == 0 else (py, px)
        lo, hi = int(along.min()), int(along.max())
        center = float(np.median(across))
        radius = max(3, min(12, int(np.ptp(across)) + 2))
        reach = max(4, min(18, (hi - lo + 1) // 2))
        row_lo = max(0, int(round(center)) - radius)
        row_hi = min(SIZE, int(round(center)) + radius + 1)
        wall = masks[axis][row_lo:row_hi]
        left = wall[:, max(0, lo-reach):lo].sum(1)
        right = wall[:, hi+1:hi+1+reach].sum(1)
        middle = wall[:, lo:hi+1].sum(1)
        support = (np.maximum(left, right) >= max(3, reach // 3)) | (
            middle >= max(4, (hi - lo + 1) // 2))
        if not support.any() or hi == lo:
            event['state'] = 'no_wall' if hi != lo else 'degenerate'
            rejected['no_wall'] += 1
            continue
        rows = np.arange(row_lo, row_hi)
        score = left + right + np.minimum(left, right) + np.minimum(middle, reach) / 2
        score = score / (1 + abs(rows - center) / max(2, radius / 2))
        peak = int(np.argmax(np.where(support, score, -1)))
        lower = upper = peak
        while lower and support[lower-1]:
            lower -= 1
        while upper+1 < len(rows) and support[upper+1]:
            upper += 1
        cross_center = float(np.clip((rows[lower]+rows[upper])/2, center-radius, center+radius))
        half = max(0.5, (np.ptp(across)+1)/2)
        rect = np.array([[lo-.5, cross_center-half], [hi+.5, cross_center-half],
                         [hi+.5, cross_center+half], [lo-.5, cross_center+half]])
        ends = np.array([[lo-.5, cross_center], [hi+.5, cross_center]])
        if axis:
            rect, ends = rect[:, ::-1], ends[:, ::-1]
        event.update(state='candidate', prediction=len(predictions),
                     wall_axis=axis, wall_anchor=int(rows[peak]))
        predictions.append((Polygon(rect), ends))
    return predictions, dict(rejected)

def score_doors(truth, predictions, rejected, scale, offset, threshold):
    ious = np.zeros((len(truth), len(predictions)))
    for i, (ref, _) in enumerate(truth):
        for j, (pred, _) in enumerate(predictions):
            intersection = ref.intersection(pred).area
            ious[i, j] = intersection / (ref.area + pred.area - intersection)
    # First maximize number of admissible pairs, then IoU among those pairs.
    reward = np.where(ious >= threshold, 1 + min(ious.shape) + ious, 0)
    row, col = linear_sum_assignment(reward, maximize=True)
    matches = []
    for i, j in zip(row, col):
        if not reward[i,j]:
            continue
        a = (truth[i][1] - offset) / scale
        b = (predictions[j][1] - offset) / scale
        width = np.linalg.norm(a[0] - a[1])
        error = min(np.linalg.norm(a - b, axis=1).mean(), np.linalg.norm(a - b[::-1], axis=1).mean())
        matches.append(dict(gt=int(i), pred=int(j), iou=float(ious[i,j]), endpoint_ratio=float(error/width),
                            gt_endpoints=a.tolist(), pred_endpoints=b.tolist()))
    return dict(found=len(matches), missed=len(truth)-len(matches),
                extra=len(predictions)-len(matches), rejected=rejected, matches=matches)

@dataclass(frozen=True)
class Span:
    axis: int
    lo: float
    hi: float
    center: float
    thickness: float

    @classmethod
    def from_door(cls, door):
        polygon, ends = door
        axis = int(abs(ends[1, 1]-ends[0, 1]) > abs(ends[1, 0]-ends[0, 0]))
        cross = 1-axis
        return cls(axis, float(ends[:, axis].min()), float(ends[:, axis].max()),
                   float(ends[:, cross].mean()), float(np.ptp(np.asarray(polygon.exterior.coords)[:, cross])))

    def door(self):
        y0, y1 = self.center-self.thickness/2, self.center+self.thickness/2
        rect = np.array([(self.lo,y0),(self.hi,y0),(self.hi,y1),(self.lo,y1)])
        ends = np.array([(self.lo,self.center),(self.hi,self.center)])
        return (Polygon(rect), ends) if self.axis == 0 else (Polygon(rect[:,::-1]), ends[:,::-1])

def strip(walls, center, halfwidth=1):
    row = int(round(center))
    return walls[max(0,row-halfwidth):min(512,row+halfwidth+1)].any(axis=0)

def wall_support(span, walls):
    track = strip(walls[span.axis], span.center)
    lo, hi = max(0, int(round(span.lo+.5))), min(512, int(round(span.hi+.5)))
    reach = max(4, min(18, (hi-lo)//2))
    left = int(track[max(0,lo-reach):lo].sum())
    right = int(track[hi:hi+reach].sum())
    inside = int(track[lo:hi].sum())
    return left, right, inside, reach, hi-lo

def filter_doors(doors, walls):
    kept, rejected = [], []
    for i, door in enumerate(doors):
        left,right,inside,reach,length = wall_support(Span.from_door(door),walls)
        two_sides = min(left,right) >= max(2, int(np.ceil(.4*reach)))
        body_and_side = inside >= max(4,int(np.ceil(.6*length))) and max(left,right) >= 3
        if two_sides or body_and_side:
            kept.append(door)
        else:
            rejected.append({'baseline_index':i,'left':left,'right':right,'inside':inside})
    return kept,rejected

def polygon_iou(a, b):
    overlap = a.intersection(b).area
    return float(overlap/(a.area+b.area-overlap))

def wall_id(line, walls):
    points = np.linspace(*line, 21)
    height,width = walls.shape
    x = np.rint(points[:,0]).astype(int).clip(0,width-1)
    y = np.rint(points[:,1]).astype(int).clip(0,height-1)
    votes = Counter(int(value) for value in walls[y,x] if value)
    if not votes:
        return None
    identifier,count = votes.most_common(1)[0]
    return identifier if count >= 11 and count/sum(votes.values()) >= .75 else None

def wall_status(reference, candidate, walls, thickness):
    ref_axis = reference[1]-reference[0]
    pred_axis = candidate[1]-candidate[0]
    ref_axis /= np.linalg.norm(ref_axis)
    pred_axis /= np.linalg.norm(pred_axis)
    ref_id, pred_id = wall_id(reference,walls), wall_id(candidate,walls)
    perpendicular = np.array([-ref_axis[1],ref_axis[0]])
    offset = abs(float((candidate.mean(0)-reference.mean(0)) @ perpendicular))
    aligned = abs(float(ref_axis @ pred_axis)) >= np.cos(np.deg2rad(20))
    if ref_id is None or pred_id is None:
        status = 'unresolved'
    elif ref_id == pred_id and aligned:
        status = 'same'
    elif ref_id != pred_id and (not aligned or offset > thickness/2+1):
        status = 'different'
    else:
        status = 'unresolved'
    return dict(status=status,reference_id=ref_id,candidate_id=pred_id,aligned=bool(aligned),
                cross_offset_512=offset)

def sample_side(wall, track, anchor, columns):
    measurements = []
    for column in columns:
        if not track[anchor,column]:
            continue
        start = stop = anchor
        while start > 0 and wall[start-1,column]:
            start -= 1
        while stop < 511 and wall[stop+1,column]:
            stop += 1
        thickness = stop-start+1
        if start > 0 and stop < 511 and thickness <= 32:
            measurements.append(thickness)
    if len(measurements) < max(4,int(np.ceil(.4*len(columns)))):
        return None
    median = float(np.median(measurements))
    inliers = [x for x in measurements if abs(x-median) <= max(1,.25*median)]
    if len(inliers) < max(4,int(np.ceil(.75*len(measurements)))):
        return None
    return float(np.median(inliers)), len(inliers)

def estimate(span, wall, tracks, anchor):
    wall = wall if span.axis == 0 else wall.T
    track = tracks[span.axis]
    lo,hi = int(round(span.lo+.5)),int(round(span.hi+.5))
    reach = max(6,min(18,(hi-lo)//2))
    left = sample_side(wall,track,anchor,range(max(0,lo-reach-1),max(0,lo-1)))
    right = sample_side(wall,track,anchor,range(min(512,hi+1),min(512,hi+reach+1)))
    if left and right:
        if abs(left[0]-right[0]) > max(2,.35*min(left[0],right[0])):
            return span.thickness, 'inconsistent_sides', left, right
        return (left[0]+right[0])/2, 'both', left, right
    if left or right:
        return (left or right)[0], 'one_side', left, right
    return span.thickness, 'no_reliable_side', left, right

def baseline_stage(s):
    doors = [s['baseline'][i] for i in s['kept_indices']]
    events = {e['prediction']:e for e in s['events'] if e['state']=='candidate'}
    updated, samples = [], []
    for index,original in zip(s['kept_indices'],doors,strict=True):
        span = Span.from_door(original)
        event = events[index]
        assert span.axis == event['wall_axis']
        thickness, reason, left, right = estimate(span,s['predicted_walls'],s['wall_tracks'],
                                                 event['wall_anchor'])
        door = Span(span.axis,span.lo,span.hi,span.center,thickness).door()
        assert np.array_equal(door[1],original[1])
        updated.append(door)
        samples.append(dict(baseline_index=index,reason=reason,old=span.thickness,new=thickness,
                            left=left,right=right,component=event['component'],
                            wall_anchor=event['wall_anchor']))
    return doors, updated, samples

def svg_wall_ids(s):
    w,h = s['size']
    x,y,rw,rh = s['box']
    house = House(str(s['svg']),h,w)
    grid = np.zeros((512,512),np.int32)
    grid[y:y+rh,x:x+rw] = np.asarray(Image.fromarray(house.wall_ids).resize(
        (rw,rh),Image.Resampling.NEAREST))
    return grid

def endpoint_stage(s, current, measurements, score):
    found = {m['gt'] for m in score['matches']}
    occupied = {m['pred'] for m in score['matches']}
    output = current.copy()
    changes = []
    proposals = []
    svg_walls = svg_wall_ids(s)
    for i,(polygon,ends) in enumerate(s['truth']):
        if i in found:
            continue
        x0,y0,x1,y1 = polygon.bounds
        xlo,ylo = max(0,int(np.floor(x0))),max(0,int(np.floor(y0)))
        xhi,yhi = min(512,int(np.ceil(x1))+1),min(512,int(np.ceil(y1))+1)
        yy,xx = np.mgrid[ylo:yhi,xlo:xhi]
        components = set(np.unique(s['labels'][ylo:yhi,xlo:xhi][intersects_xy(polygon,xx,yy)]))
        related = []
        eligible = False
        for j,(geom,_) in enumerate(current):
            overlap = polygon_iou(polygon,geom)
            eligible |= overlap >= THRESHOLD
            if measurements[j]['component'] in components or overlap >= RELATION_IOU:
                related.append((overlap,j))
        if not related or eligible:
            continue
        before,j = max(related,key=lambda row:(row[0],-row[1]))
        span = Span.from_door(current[j])
        left,right = sorted(ends[:,span.axis].tolist())
        thickness = polygon.minimum_rotated_rectangle.area/np.linalg.norm(ends[1]-ends[0])
        wall = wall_status(ends,current[j][1],svg_walls,thickness)
        row = dict(gt=i,pred=j,before=before,wall=wall,related_candidates=len(related))
        if j in occupied or right-left < 1e-8:
            row.update(status='previously_matched_candidate' if j in occupied else 'degenerate_projection')
            changes.append(row)
            continue
        corrected = Span(span.axis,left,right,span.center,span.thickness).door()
        after = polygon_iou(polygon,corrected[0])
        row.update(status='proposed',after=after)
        changes.append(row)
        proposals.append((after,before,i,j,corrected,row))
    claimed = set()
    for _,_,_,j,corrected,row in sorted(proposals,key=lambda q:(-q[0],-q[1],q[2],q[3])):
        if j in claimed:
            row['status'] = 'shared_candidate_not_applied'
            continue
        row['status'] = 'applied'
        claimed.add(j)
        output[j] = corrected
    return output,changes
