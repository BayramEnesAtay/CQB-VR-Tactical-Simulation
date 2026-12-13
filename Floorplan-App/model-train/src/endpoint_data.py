"""Door-only endpoint targets coupled to the existing CubiCasa image loader."""
import hashlib
import json
from pathlib import Path
import xml.etree.ElementTree as ET

import numpy as np
from PIL import Image
from scipy.spatial.distance import cdist
from shapely.geometry import Polygon
from shapely import make_valid
from svgpathtools.parser import parse_transform
import torch
from torch.utils.data import Dataset

from data import letterbox

SIZE = 512
FULL_MANIFEST = 'd83b7aadc4fda4e1d24b813057d0fedde6fde76b8da91d94ae522c8dfd242d9b'


def sha(path):
    with Path(path).open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def layout(size):
    w, h = size
    scale = SIZE/max(w,h)
    rw,rh = max(1,round(w*scale)),max(1,round(h*scale))
    return np.array([rw/w,rh/h]), np.array([(SIZE-rw)//2,(SIZE-rh)//2])


def polygon_points(element, matrix):
    points = np.asarray([float(x) for x in element.get('points','').replace(',',' ').split()])
    if points.size < 6 or points.size % 2 or not np.isfinite(points).all():
        raise ValueError('Invalid door polygon')
    coords = points.reshape(-1,2)
    return (np.column_stack((coords,np.ones(len(coords)))) @ matrix.T)[:,:2]


def parse_doors(svg):
    tree = ET.parse(svg)
    parents = {child: parent for parent in tree.iter() for child in parent}
    matrices = {}
    counts = {'threshold':0,'fallback':0,'skipped':0,'disagrees':0}

    def matrix(node):
        if node not in matrices:
            previous = matrix(parents[node]) if node in parents else np.eye(3)
            matrices[node] = previous @ parse_transform(node.get('transform', ''))
        return matrices[node]

    def polygons(node):
        return [p for p in node if p.tag.rsplit('}',1)[-1]=='polygon']

    doors = []
    for door in tree.iter():
        if door.get('id') != 'Door':
            continue
        direct = polygons(door)
        threshold = [p for g in door if g.get('id')=='Threshold' for p in polygons(g)]
        source = threshold if threshold else direct
        if len(source) != 1:
            counts['skipped'] += 1
            continue
        try:
            coords = polygon_points(source[0],matrix(source[0]))
            shape = make_valid(Polygon(coords))
            if shape.geom_type!='Polygon' or shape.area <= 0:
                raise ValueError('Unusable opening')
            if threshold and len(direct)==1:
                alternate = make_valid(Polygon(polygon_points(direct[0],matrix(direct[0]))))
                if shape.intersection(alternate).area/shape.union(alternate).area < .8:
                    counts['disagrees'] += 1
        except (ValueError,TypeError):
            counts['skipped'] += 1
            continue
        counts['threshold' if threshold else 'fallback'] += 1
        doors.append(np.asarray(shape.exterior.coords)[:-1].tolist())
    return doors, counts


def rectangle_ends(points):
    rectangle = Polygon(points).minimum_rotated_rectangle
    a,b,c,d = np.asarray(rectangle.exterior.coords)[:4]
    if np.linalg.norm(b-a) >= np.linalg.norm(c-b):
        return np.array([(a+d)/2,(b+c)/2])
    return np.array([(a+b)/2,(c+d)/2])


def target_pairs(doors, size):
    scale, offset = layout(size)
    output = []
    for poly in doors:
        rect = rectangle_ends(np.asarray(poly)*scale+offset)
        output.append(rect)
    return np.asarray(output,dtype=np.float32).reshape(-1,2,2)


def rotate_pairs(pairs, turns):
    output = pairs.copy()
    for _ in range(turns):
        output = np.stack((output[...,1],SIZE-1-output[...,0]),axis=-1)
    return output


def rasterize(pairs, valid, sigma=1.5):
    heatmap = np.zeros(valid.shape,np.float32)
    flattened = pairs.reshape(-1,2)
    points = np.rint(flattened).astype(int)
    inside = (points>=0).all(1)&(points<SIZE).all(1)
    indices = np.flatnonzero(inside)
    inside[indices] &= valid[points[indices,1],points[indices,0]]
    points = points[inside]
    coords = flattened[inside]
    distances = cdist(coords,coords)
    np.fill_diagonal(distances,np.inf)
    sigmas = np.clip(distances.min(axis=1),2.4,4*sigma)/4 if len(points) else []
    for (x,y),spread in zip(points,sigmas,strict=True):
        radius = int(np.ceil(3*spread))
        x0,x1 = max(0,x-radius),min(SIZE,x+radius+1)
        y0,y1 = max(0,y-radius),min(SIZE,y+radius+1)
        yy,xx = np.ogrid[y0:y1,x0:x1]
        values = np.exp(-((xx-x)**2+(yy-y)**2)/(2*spread**2))
        patch = heatmap[y0:y1,x0:x1]
        np.maximum(patch,values,out=patch)
    heatmap[~valid]=0
    counts = {'outside':int((~inside).sum()),'collisions':len(points)-len(np.unique(points,axis=0))}
    return heatmap, counts


class EndpointPlans(Dataset):
    def __init__(self, root, records, targets, sigma=1.5, augment=False):
        self.root,self.records,self.targets = Path(root),records,targets
        self.sigma,self.augment = sigma,augment

    def __len__(self):
        return len(self.records)

    def __getitem__(self,index):
        record = self.records[index]
        with Image.open(self.root/record['image']) as f:
            image = f.convert('RGB')
        masks = []
        for key in ('rooms','icons'):
            with Image.open(self.root/record[key]) as f:
                masks.append(f.copy())
        canvas, labels = letterbox(image,masks,SIZE)
        pairs = target_pairs(self.targets[record['id']],image.size)
        if self.augment:
            turn = int(torch.randint(4,()).item())
            canvas, labels = np.rot90(canvas,turn).copy(), np.rot90(labels,turn,axes=(1,2)).copy()
            pairs = rotate_pairs(pairs,turn)
        valid = (labels!=255).all(axis=0)
        heat, counts = rasterize(pairs,valid,self.sigma)
        x = torch.from_numpy(canvas).permute(2,0,1).float()/255
        x = (x-torch.tensor([.485,.456,.406])[:,None,None])/torch.tensor([.229,.224,.225])[:,None,None]
        return dict(id=record['id'],image=x, segmentation=torch.from_numpy(labels).long(),
                    heat=torch.from_numpy(heat), valid=torch.from_numpy(valid),
                    pairs=pairs, counts=counts, size=image.size, canvas=canvas)


def collate(rows):
    return {**{k:torch.stack([r[k] for r in rows]) for k in ('image','segmentation','heat','valid')},
            'meta':rows}
