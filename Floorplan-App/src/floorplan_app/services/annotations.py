"""Versioned annotation documents in original image coordinates."""

from copy import deepcopy
from collections import OrderedDict
from dataclasses import dataclass, field
import hashlib
import json
import math
from pathlib import Path
from uuid import uuid4

from PIL import Image
from PySide6.QtCore import QIODevice, QSaveFile
from PySide6.QtGui import QPainterPath, QPainterPathStroker, QImage, QPainter
from PySide6.QtCore import QPointF, Qt


LABELS = {
    ('room', 0): 'Arka plan', ('room', 1): 'Dış alan / balkon',
    ('room', 3): 'Mutfak', ('room', 4): 'Salon', ('room', 5): 'Yatak odası',
    ('room', 6): 'Banyo / WC', ('room', 7): 'Antre / koridor',
    ('room', 9): 'Depo', ('room', 10): 'Garaj', ('room', 11): 'İşlevi belirsiz oda',
    ('wall', 2): 'Duvar', ('wall', 8): 'Korkuluk',
    ('door', 2): 'Kapı', ('window', 1): 'Pencere',
    ('ignore', 255): 'İncelenecek alan',
}
COLORS = {'room': '#31b6af', 'wall': '#e29545', 'door': '#7957d5',
          'window': '#2589db', 'ignore': '#df4d65'}
CLASS_COLORS = dict(zip(LABELS, ['#7b8794', '#5b9b55', '#e6a125', '#26a69a',
    '#6382df', '#36b8d4', '#ce8bba', '#9b724b', '#849536', '#ab79c7',
    '#df6c36', '#a39a86', '#c64e79', '#2478be', '#e84343']))


def stroke_path(stroke):
    points, diameter = stroke['points'], stroke['diameter']
    center = QPainterPath(QPointF(*points[0]))
    if len(points) == 1:
        center.addEllipse(QPointF(*points[0]), diameter / 2, diameter / 2)
        return center
    for point in points[1:]:
        center.lineTo(QPointF(*point))
    stroker = QPainterPathStroker()
    stroker.setWidth(diameter)
    stroker.setCapStyle(Qt.PenCapStyle.RoundCap)
    stroker.setJoinStyle(Qt.PenJoinStyle.RoundJoin)
    shape = stroker.createStroke(center)
    shape.setFillRule(Qt.FillRule.WindingFill)
    return shape


def semantic_layer(category):
    return 'openings' if category in ('door', 'window') else category


def image_identity(path):
    path = Path(path).resolve()
    with Image.open(path) as image:
        width, height = image.size
    digest = hashlib.sha256()
    with path.open('rb') as stream:
        for chunk in iter(lambda: stream.read(1024*1024), b''):
            digest.update(chunk)
    return {'sha256': digest.hexdigest(),
            'width': width, 'height': height, 'path': str(path)}


_PATH_CACHE = OrderedDict()
_PATH_CACHE_LIMIT = 256


def region_path(region):
    # Geometry keys omit identity/class: metadata changes do not invalidate paths.
    # Keep immutable keys and return a copy so callers cannot mutate cached paths.
    points = tuple(tuple(p) for p in region['points'])
    holes = tuple(tuple(tuple(p) for p in ring) for ring in region.get('holes', []))
    edits = tuple((e['mode'], e['diameter'], tuple(tuple(p) for p in e['points']))
                  for e in region.get('edits', []))
    key = (points, holes, edits)
    cached = _PATH_CACHE.get(key)
    if cached is not None:
        _PATH_CACHE.move_to_end(key)
        return QPainterPath(cached)
    previous = _PATH_CACHE.get((points, holes, edits[:-1])) if edits else None
    path = QPainterPath(previous) if previous is not None else _base_region_path(region)
    pending = region.get('edits', [])[-1:] if previous is not None else region.get('edits', [])
    for edit in pending:
        shape = stroke_path(edit)
        path = path.united(shape) if edit['mode'] == 'add' else path.subtracted(shape)
    _PATH_CACHE[key] = QPainterPath(path)
    if len(_PATH_CACHE) > _PATH_CACHE_LIMIT:
        _PATH_CACHE.popitem(last=False)
    return path


def _base_region_path(region):
    path = QPainterPath()
    path.setFillRule(Qt.FillRule.OddEvenFill)
    for ring in [region['points'], *region.get('holes', [])]:
        if not ring:
            continue
        path.moveTo(QPointF(*ring[0]))
        for point in ring[1:]:
            path.lineTo(QPointF(*point))
        path.closeSubpath()
    return path


def validate_ring(points, width, height):
    if not isinstance(points, list) or not 3 <= len(points) <= 2048:
        raise ValueError('Bölge en az üç nokta içermeli.')
    for point in points:
        if not isinstance(point, (list, tuple)) or len(point) != 2:
            raise ValueError('Geçersiz nokta.')
        x, y = point
        if not all(isinstance(v, (int, float)) and math.isfinite(v) for v in point):
            raise ValueError('Koordinatlar sonlu sayı olmalı.')
        if not (0 <= x <= width and 0 <= y <= height):
            raise ValueError('Bölge görsel sınırlarının dışında.')
    area = sum(a[0]*b[1]-b[0]*a[1] for a, b in zip(points, points[1:]+points[:1]))
    if abs(area) < 0.01:
        raise ValueError('Bölge alanı sıfır veya çok küçük.')

    def cross(a, b, c):
        return (b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])

    def touches(a, b, c):
        return abs(cross(a, b, c)) < 1e-8 and min(a[0], b[0]) <= c[0] <= max(a[0], b[0]) and min(a[1], b[1]) <= c[1] <= max(a[1], b[1])

    edges = list(zip(points, points[1:]+points[:1]))
    for i, (a, b) in enumerate(edges):
        if a == b:
            raise ValueError('Ardışık noktalar aynı olamaz.')
        for j in range(i+1, len(edges)):
            if j == i+1 or (i == 0 and j == len(edges)-1):
                continue
            c, d = edges[j]
            intersects = cross(a, b, c)*cross(a, b, d) < 0 and cross(c, d, a)*cross(c, d, b) < 0
            if intersects or touches(a, b, c) or touches(a, b, d) or touches(c, d, a) or touches(c, d, b):
                raise ValueError('Bölge kendi sınırını kesiyor.')


@dataclass
class AnnotationDocument:
    image: dict
    regions: list = field(default_factory=list)
    initial_prediction: list = field(default_factory=list)
    prediction: dict = field(default_factory=dict)
    reviewed: bool = False
    source: str = ''
    project: str = ''

    @classmethod
    def create(cls, path):
        return cls(image_identity(path))

    @classmethod
    def from_dict(cls, data, image_path):
        if not isinstance(data, dict) or data.get('version') not in (1, 2):
            raise ValueError('Desteklenmeyen etiket sürümü.')
        actual = image_identity(image_path)
        for key in ('sha256', 'width', 'height'):
            if data['image'][key] != actual[key]:
                raise ValueError('Etiket dosyası seçilen görselle eşleşmiyor.')
        doc = cls(actual, deepcopy(data['regions']), deepcopy(data.get('initial_prediction', [])),
                  deepcopy(data.get('prediction', {})), data.get('reviewed') is True,
                  str(data.get('source', '')), str(data.get('project', '')))
        doc.validate()
        # Validate the preserved model output as well as edited labels.
        cls(actual, deepcopy(doc.initial_prediction)).validate()
        return doc

    def to_dict(self):
        return dict(version=2 if any(r.get('edits') for r in self.regions) else 1, image=self.image, regions=self.regions,
                    initial_prediction=self.initial_prediction, prediction=self.prediction,
                    reviewed=self.reviewed, source=self.source, project=self.project)

    def validate(self):
        if not isinstance(self.regions, list) or len(self.regions) > 10000:
            raise ValueError('Geçersiz veya çok büyük bölge listesi.')
        ids = set()
        for region in self.regions:
            if not isinstance(region, dict) or not isinstance(region.get('category'), str) or not isinstance(region.get('class_id'), int):
                raise ValueError('Geçersiz bölge kaydı.')
            if not isinstance(region.get('holes', []), list):
                raise ValueError('Geçersiz iç boşluk listesi.')
            key = (region['category'], region['class_id'])
            if key not in LABELS or not isinstance(region['id'], str) or region['id'] in ids:
                raise ValueError('Geçersiz etiket veya tekrarlanan bölge kimliği.')
            ids.add(region['id'])
            edits = region.get('edits', [])
            if not isinstance(edits, list) or len(edits) > 10000:
                raise ValueError('Geçersiz fırça kayıtları.')
            for edit in edits:
                if not isinstance(edit, dict) or edit.get('mode') not in ('add', 'subtract'):
                    raise ValueError('Geçersiz fırça işlemi.')
                diameter = edit.get('diameter')
                points = edit.get('points')
                if not isinstance(diameter, (int, float)) or not math.isfinite(diameter) or not 1 <= diameter <= 200:
                    raise ValueError('Fırça çapı 1–200 piksel olmalı.')
                if not isinstance(points, list) or not 1 <= len(points) <= 50000:
                    raise ValueError('Geçersiz fırça noktaları.')
                for point in points:
                    if not isinstance(point, (list, tuple)) or len(point) != 2 or not all(isinstance(v, (int, float)) and math.isfinite(v) for v in point):
                        raise ValueError('Geçersiz fırça koordinatı.')
                    if not (0 <= point[0] <= self.image['width'] and 0 <= point[1] <= self.image['height']):
                        raise ValueError('Fırça görsel sınırlarının dışında.')
            if not region['points'] and not any(e['mode'] == 'add' for e in edits):
                raise ValueError('Bölge boş olamaz.')
            for ring in ([region['points']] if region['points'] else []) + region.get('holes', []):
                validate_ring(ring, self.image['width'], self.image['height'])
            outer = region_path(dict(points=region['points']))
            holes = []
            for ring in region.get('holes', []):
                hole = region_path(dict(points=ring))
                if not outer.contains(hole) or any(hole.intersects(other) for other in holes):
                    raise ValueError('İç boşluk bölgenin içinde ve diğer boşluklardan ayrı olmalı.')
                holes.append(hole)

    def review_errors(self):
        self.validate()
        errors = []
        if not self.regions:
            errors.append('Henüz etiket yok.')
        if any(r['category'] == 'ignore' for r in self.regions):
            errors.append('İncelenecek alanlar var.')
        rooms = [r for r in self.regions if r['category'] == 'room']
        for i, room in enumerate(rooms):
            for other in rooms[i+1:]:
                overlap = region_path(room).intersected(region_path(other))
                if not overlap.isEmpty() and overlap.boundingRect().width() > .01 and overlap.boundingRect().height() > .01:
                    errors.append('Oda bölgeleri örtüşüyor. Sınırları düzeltin.')
                    return errors
        return errors

    def save(self, path):
        self.validate()
        if self.reviewed and self.review_errors():
            raise ValueError('İnceleme onayı için belirsiz veya örtüşen bölgeleri düzeltin.')
        path = Path(path)
        if path.resolve() == Path(self.image['path']).resolve():
            raise ValueError('Etiket dosyası görselin üzerine yazılamaz.')
        encoded = json.dumps(self.to_dict(), ensure_ascii=False, indent=2).encode('utf-8')
        output = QSaveFile(str(path))
        if not output.open(QIODevice.OpenModeFlag.WriteOnly):
            raise OSError(output.errorString())
        if output.write(encoded) != len(encoded) or not output.commit():
            raise OSError(output.errorString())

    def export_masks(self, destination):
        if not self.reviewed or self.review_errors():
            raise ValueError('Maskeler için önce planı inceleyip onaylayın.')
        destination = Path(destination)
        # A fresh folder keeps multi-file exports separate from previous versions.
        destination.mkdir(parents=True, exist_ok=False)
        size = (self.image['width'], self.image['height'])
        masks = {name: Image.new('L', size, 255) for name in ('rooms', 'walls', 'openings')}
        instances = Image.new('I', size, 0)
        counter = 0
        mapping = {}
        for region in self.regions:
            # Rasterize the same effective path shown by the editor, including brush corrections.
            raster = QImage(*size, QImage.Format.Format_Grayscale8)
            raster.fill(0)
            painter = QPainter(raster)
            painter.setPen(Qt.PenStyle.NoPen)
            painter.setBrush(Qt.GlobalColor.white)
            painter.drawPath(region_path(region))
            painter.end()
            coverage = Image.frombytes('L', size, bytes(raster.constBits()), 'raw', 'L', raster.bytesPerLine())
            category = region['category']
            target = 'rooms' if category == 'room' else 'walls' if category == 'wall' else 'openings'
            masks[target].paste(region['class_id'], mask=coverage)
            if category == 'room':
                counter += 1
                if counter > 65535:
                    raise ValueError('Çok fazla oda.')
                instances.paste(counter, mask=coverage)
                mapping[str(counter)] = region['id']
        for name, mask in masks.items():
            mask.save(destination / (name + '.png'))
        instances.convert('I;16').save(destination / 'room_instances.png')
        self.save(destination / 'annotations.json')
        (destination / 'manifest.json').write_text(json.dumps({
            'version': 1, 'ignore_value': 255, 'room_instances': mapping,
            'note': 'Unmarked pixels are ignored. Junction heatmaps and training loader are pending.'
        }, indent=2), encoding='utf-8')


def new_region(category, class_id, points):
    return dict(id=uuid4().hex, category=category, class_id=class_id, points=points, holes=[])
