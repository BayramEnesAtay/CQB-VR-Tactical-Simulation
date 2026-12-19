"""Build editable annotation geometry without loading the neural runtime."""

import hashlib
from uuid import uuid4

import shapely
from shapely.geometry import Polygon


def annotation_draft(polygons, types, room_polygons, room_types, image_path, image_size, content_box,
                     prediction):
    """Keep holes and map decoder geometry back to source-image coordinates."""
    x, y, w, h = content_box
    width, height = image_size
    bounds = shapely.box(x, y, x+w, y+h)
    regions = []

    def add(geometry, category, class_id):
        for part in shapely.get_parts(geometry.intersection(bounds)):
            if part.geom_type != 'Polygon' or part.area < .01:
                continue
            def ring_points(ring):
                return [[min(width, max(0, (px-x)*width/w)),
                         min(height, max(0, (py-y)*height/h))] for px, py in list(ring.coords)[:-1]]
            regions.append(dict(id=uuid4().hex, category=category, class_id=int(class_id),
                                points=ring_points(part.exterior),
                                holes=[ring_points(ring) for ring in part.interiors]))

    for polygon, kind in zip(room_polygons, room_types, strict=True):
        add(polygon, 'room', kind['class'])
    for polygon, kind in zip(polygons, types, strict=True):
        if kind['type'] == 'wall':
            add(Polygon(polygon), 'wall', kind['class'])
        elif kind['class'] in (1, 2):
            add(Polygon(polygon), 'window' if kind['class'] == 1 else 'door', kind['class'])
    digest = hashlib.sha256(image_path.read_bytes()).hexdigest()
    return dict(version=1, image=dict(path=str(image_path.resolve()), sha256=digest,
                width=width, height=height), regions=regions, initial_prediction=regions,
                prediction=prediction,
                reviewed=False, source='', project='')
