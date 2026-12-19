"""Shared 3D wall mesh extrusion and label-color palette helpers (no PyTorch dependency)."""

import cv2
import numpy as np
import shapely
from shapely.affinity import translate
from shapely.geometry import Polygon

from wall_geometry import simplify_wall_footprint

ROOM_COLORS = np.array([
    [0, 0, 0], [230, 25, 75], [60, 180, 75], [255, 225, 25],
    [0, 130, 200], [245, 130, 48], [145, 30, 180], [70, 240, 240],
    [240, 50, 230], [210, 245, 60], [250, 190, 190], [0, 128, 128],
], dtype=np.uint8)

ICON_COLORS = np.array([
    [0, 0, 0], [255, 0, 0], [0, 0, 255], [255, 165, 0],
    [128, 0, 128], [0, 128, 0], [255, 192, 203], [128, 128, 0],
    [0, 128, 128], [128, 64, 0], [255, 255, 255],
], dtype=np.uint8)


def save_png(path, pixels):
    ok, encoded = cv2.imencode(".png", pixels)
    if not ok:
        raise OSError(f"Could not encode {path.name}")
    encoded.tofile(path)


def decode_label_png(path, rgb_palette):
    """Decode a color-coded label PNG (saved in BGR) back to uint8 class IDs."""
    data = np.fromfile(path, dtype=np.uint8)
    bgr = cv2.imdecode(data, cv2.IMREAD_COLOR) if data.size else None
    if bgr is None:
        raise RuntimeError(f"Could not read label image: {path}")
    rgb = bgr[:, :, ::-1]
    labels = np.zeros(rgb.shape[:2], dtype=np.uint8)
    for class_id, color in enumerate(rgb_palette):
        if class_id == 0:
            continue
        match = (rgb[:, :, 0] == color[0]) & (rgb[:, :, 1] == color[1]) & (rgb[:, :, 2] == color[2])
        labels[match] = class_id
    return labels


def wall_footprint(polygons, types, content_box):
    x, y, w, h = content_box
    bounds = shapely.box(0, 0, w, h)
    walls, windows, doors = [], [], []
    for points, kind in zip(polygons, types, strict=True):
        footprint = (
            translate(points, -x, -y)
            if isinstance(points, Polygon)
            else Polygon(np.asarray(points) - [x, y])
        )
        if footprint.is_empty or footprint.area == 0:
            continue
        if kind["type"] == "wall":
            walls.append(footprint)
        elif kind["type"] == "icon" and kind["class"] in (1, 2):
            (windows if kind["class"] == 1 else doors).append(footprint)

    combined = shapely.union_all(walls).intersection(bounds) if walls else Polygon()
    win_geom = shapely.union_all(windows) if windows else Polygon()
    door_geom = shapely.union_all(doors) if doors else Polygon()
    return simplify_wall_footprint(combined), win_geom, door_geom


def wall_mesh_obj(footprints, height, scale):
    """Build a cutaway wall shell with continuous facades and open doorways."""
    walls, windows, doors = footprints
    above_floor = walls.difference(doors)
    at_window = above_floor.difference(windows)
    # The 2D decoder supplies footprints only. These relative elevations are display defaults.
    layers = [
        (above_floor, 0, height * 0.32),
        (at_window, height * 0.32, height * 0.82),
        (walls, height * 0.82, height),
    ]
    vertices, faces, facades = {}, [], {}

    def vertex(x, y, z):
        key = (round(x * scale, 9), y, round(z * scale, 9))
        if key not in vertices:
            vertices[key] = len(vertices) + 1
        return vertices[key]

    def surfaces(geometry):
        return (part for part in shapely.get_parts(geometry) if part.geom_type == "Polygon" and part.area > 0)

    def triangles(region):
        for part in surfaces(region):
            if not part.interiors and part.equals(part.convex_hull):
                yield list(shapely.orient_polygons(part).exterior.coords)[:-1]
            else:
                for tri in shapely.constrained_delaunay_triangles(part).geoms:
                    yield list(shapely.orient_polygons(tri).exterior.coords)[:-1]

    def cap(region, y, upward):
        for coords in triangles(region):
            faces.append(tuple(vertex(x, y, z) for x, z in (reversed(coords) if upward else coords)))

    previous = Polygon()
    for region, low, high in layers:
        cap(previous.difference(region), low, True)
        cap(region.difference(previous), low, False)
        previous = region
        for part in surfaces(region):
            oriented = shapely.orient_polygons(part)
            for ring in [oriented.exterior, *oriented.interiors]:
                coords = list(ring.coords)
                for (x, z), (xx, zz) in zip(coords, coords[1:]):
                    length = np.hypot(xx - x, zz - z)
                    if not length:
                        continue
                    tx, tz = (xx - x) / length, (zz - z) / length
                    offset = -tz * x + tx * z
                    key = tuple(round(float(v), 9) for v in (tx, tz, offset))
                    start = tx * x + tz * z
                    facades.setdefault(key, []).append(shapely.box(start, low, start + length, high))
    cap(previous, height, True)
    for (tx, tz, offset), strips in facades.items():
        facade = shapely.union_all(strips).simplify(0)
        for coords in triangles(facade):
            faces.append(tuple(vertex(tx * u - tz * offset, y, tz * u + tx * offset) for u, y in reversed(coords)))

    lines = ["# FloorPlan3D oriented wall shell", "o FloorPlan3DWalls"]
    lines.extend(f"v {x:.9g} {y:.9g} {z:.9g}" for x, y, z in vertices)
    lines.extend("f " + " ".join(map(str, face)) for face in faces)
    return "\n".join(lines) + "\n"
