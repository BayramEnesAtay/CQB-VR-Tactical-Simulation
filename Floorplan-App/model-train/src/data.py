"""Prepared CubiCasa masks; fixed letterbox and ImageNet normalization."""
import json
from pathlib import Path
import numpy as np
import torch
from PIL import Image
from torch.utils.data import Dataset

ROOMS = ['Background', 'Outdoor', 'Wall', 'Kitchen', 'Living room', 'Bedroom',
         'Bath', 'Hallway', 'Railing', 'Storage', 'Garage', 'Other']
ICONS = ['Empty', 'Window', 'Door', 'Closet', 'Electrical appliance', 'Toilet',
         'Sink', 'Sauna bench', 'Fireplace', 'Bathtub', 'Chimney']


def letterbox(image, masks, size):
    width, height = image.size
    scale = size / max(width, height)
    shape = (max(1, round(width * scale)), max(1, round(height * scale)))
    offset = ((size - shape[0]) // 2, (size - shape[1]) // 2)
    canvas = Image.new('RGB', (size, size), 'white')
    canvas.paste(image.resize(shape, Image.Resampling.BILINEAR), offset)
    result = []
    for mask in masks:
        target = Image.new('L', (size, size), 255)
        target.paste(mask.resize(shape, Image.Resampling.NEAREST), offset)
        result.append(np.asarray(target).copy())
    return np.asarray(canvas).copy(), np.stack(result)


class Plans(Dataset):
    def __init__(self, root, split, size, augment=False, limit=0):
        self.root, self.size, self.augment = Path(root), size, augment
        self.manifest = json.loads((self.root / 'manifest.json').read_text())
        self.records = self.manifest['splits'][split]
        if limit:
            self.records = self.records[:limit]
        if not self.records:
            raise ValueError('Empty dataset split')

    def __len__(self):
        return len(self.records)

    def __getitem__(self, index):
        record = self.records[index]
        with Image.open(self.root / record['image']) as source:
            image = source.convert('RGB')
        masks = []
        for key in ('rooms', 'icons'):
            with Image.open(self.root / record[key]) as source:
                masks.append(source.copy())
        image, labels = letterbox(image, masks, self.size)
        if self.augment:
            rotation = int(torch.randint(4, ()).item())
            image = np.rot90(image, rotation).copy()
            labels = np.rot90(labels, rotation, axes=(1, 2)).copy()
        x = torch.from_numpy(image).permute(2, 0, 1).float() / 255
        x = (x - torch.tensor([.485, .456, .406])[:, None, None]) / torch.tensor(
            [.229, .224, .225])[:, None, None]
        return x, torch.from_numpy(labels).long()
