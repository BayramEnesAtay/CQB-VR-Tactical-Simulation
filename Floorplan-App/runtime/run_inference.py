"""Run CubiCasa's official polygon post-processing on one image."""

from pathlib import Path
import argparse
import json
import os
import sys
import hashlib
from uuid import uuid4

import cv2
import numpy as np
import torch
import shapely
from shapely.geometry import Polygon
import torch.nn.functional as F


ROOT = Path(__file__).resolve().parent
OFFICIAL = ROOT / "official"
os.chdir(OFFICIAL)
sys.path.insert(0, str(OFFICIAL))

from floortrans.models import get_model  # noqa: E402
from floortrans.loaders.augmentations import RotateNTurns  # noqa: E402
from floortrans.post_prosessing import split_prediction, get_polygons  # noqa: E402
from floortrans.plotting import polygons_to_image  # noqa: E402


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

MODEL_SIZE = 512
# Preserve the previous scene width (256 grid units at 0.04 per unit).
OBJ_SCALE = 256 * 0.04 / MODEL_SIZE


def prepare_input(image):
    height, width = image.shape[:2]
    ratio = MODEL_SIZE / max(height, width)
    w, h = max(1, round(width * ratio)), max(1, round(height * ratio))
    left, top = (MODEL_SIZE - w) // 2, (MODEL_SIZE - h) // 2
    canvas = np.full((MODEL_SIZE, MODEL_SIZE, 3), 255, dtype=np.uint8)
    canvas[top:top+h, left:left+w] = cv2.resize(image, (w, h), interpolation=cv2.INTER_AREA)
    rgb = canvas[:, :, ::-1].astype(np.float32) / 255
    tensor = torch.from_numpy((2 * rgb - 1).transpose(2, 0, 1))[None]
    return tensor, (left, top, w, h)


def restore_mask(mask, box, original_size):
    x, y, w, h = box
    labels = mask[y:y+h, x:x+w].astype(np.uint8)
    return cv2.resize(labels, original_size, interpolation=cv2.INTER_NEAREST)


def save_png(path, pixels):
    ok, encoded = cv2.imencode(".png", pixels)
    if not ok:
        raise OSError(f"Could not encode {path.name}")
    encoded.tofile(path)


def load_model():
    checkpoint = torch.load("model_best_val_loss_var.pkl", map_location="cpu")
    model = get_model("hg_furukawa_original", 51)
    model.conv4_ = torch.nn.Conv2d(256, 44, bias=True, kernel_size=1)
    model.upsample = torch.nn.ConvTranspose2d(44, 44, kernel_size=4, stride=4)
    model.load_state_dict(checkpoint["model_state"])
    model.eval()
    return model, checkpoint["epoch"]


def wall_footprint(polygons, types, content_box):
    x, y, w, h = content_box
    bounds = shapely.box(0, 0, w, h)
    walls, windows, doors = [], [], []
    for points, kind in zip(polygons, types, strict=True):
        footprint = Polygon(np.asarray(points) - [x, y])
        if footprint.is_empty or footprint.area == 0:
            continue
        if kind["type"] == "wall":
            walls.append(footprint)
        elif kind["type"] == "icon" and kind["class"] in (1, 2):
            (windows if kind["class"] == 1 else doors).append(footprint)

    combined = shapely.union_all(walls).intersection(bounds)
    return combined.simplify(0), shapely.union_all(windows), shapely.union_all(doors)


def annotation_draft(polygons, types, room_polygons, room_types, image_path, image_size, content_box):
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
                prediction=dict(checkpoint_sha256=hashlib.sha256((OFFICIAL / 'model_best_val_loss_var.pkl').read_bytes()).hexdigest(),
                                model_input_size=MODEL_SIZE, normalization='2*x/255-1', rotations=4),
                reviewed=False, source='', project='')


def wall_mesh_obj(footprints, height, scale):
    """Build a cutaway wall shell with continuous facades and open doorways."""
    walls, windows, doors = footprints
    above_floor = walls.difference(doors)
    at_window = above_floor.difference(windows)
    # The 2D decoder supplies footprints only. These relative elevations are display defaults.
    layers = [(above_floor, 0, height * 0.32),
              (at_window, height * 0.32, height * 0.82),
              (walls, height * 0.82, height)]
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
            # Preserve rectangles as one face; triangulate concave faces and holes.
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
                    length = np.hypot(xx-x, zz-z)
                    if not length:
                        continue
                    tx, tz = (xx-x)/length, (zz-z)/length
                    offset = -tz*x + tx*z
                    key = tuple(round(float(v), 9) for v in (tx, tz, offset))
                    start = tx*x + tz*z
                    facades.setdefault(key, []).append(shapely.box(start, low, start+length, high))
    cap(previous, height, True)
    for (tx, tz, offset), strips in facades.items():
        facade = shapely.union_all(strips).simplify(0)
        for coords in triangles(facade):
            faces.append(tuple(vertex(tx*u-tz*offset, y, tz*u+tx*offset) for u, y in reversed(coords)))

    lines = ["# FloorPlan3D oriented wall shell", "o FloorPlan3DWalls"]
    lines.extend(f"v {x:.9g} {y:.9g} {z:.9g}" for x, y, z in vertices)
    lines.extend("f " + " ".join(map(str, face)) for face in faces)
    return "\n".join(lines) + "\n"


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--image", type=Path, required=True)
    parser.add_argument("--output-dir", type=Path, default=None)
    parser.add_argument("--threshold", type=float, default=0.2)
    parser.add_argument("--wall-height", type=float, default=2.8)
    args = parser.parse_args()

    sys.stdout.write("[PROGRESS:10] Loading and pre-processing input floor plan...\n")
    sys.stdout.flush()

    image_path = args.image if args.image.is_absolute() else ROOT / args.image
    data = np.fromfile(image_path, dtype=np.uint8)
    image = cv2.imdecode(data, cv2.IMREAD_COLOR) if data.size else None
    if image is None:
        raise RuntimeError(f"Could not read input image: {image_path}")
    tensor, content_box = prepare_input(image)
    grid = (MODEL_SIZE, MODEL_SIZE)

    sys.stdout.write("[PROGRESS:25] Loading neural network checkpoint weights...\n")
    sys.stdout.flush()
    model, epoch = load_model()

    sys.stdout.write("[PROGRESS:45] Running multi-orientation neural inference...\n")
    sys.stdout.flush()
    rot = RotateNTurns()
    rotations = [(0, 0), (1, -1), (2, 2), (-1, 1)]
    predictions = []
    with torch.no_grad():
        for forward, back in rotations:
            rotated = rot(tensor, "tensor", forward)
            pred = model(rotated)
            pred = rot(pred, "tensor", back)
            pred = rot(pred, "points", back)
            pred = F.interpolate(pred, size=grid, mode="bilinear", align_corners=True)
            predictions.append(pred[0])
    prediction = torch.mean(torch.stack(predictions), 0, True)

    sys.stdout.write("[PROGRESS:70] Extracting wall, room and icon polygons...\n")
    sys.stdout.flush()
    heatmaps, rooms, icons = split_prediction(prediction, grid, [21, 12, 11])
    polygons, types, room_polygons, room_types = get_polygons(
        (heatmaps, rooms, icons), args.threshold, [1, 2]
    )
    room_seg, icon_seg = polygons_to_image(
        polygons, types, room_polygons, room_types, *grid
    )
    original_size = (image.shape[1], image.shape[0])
    room_seg = restore_mask(room_seg, content_box, original_size)
    icon_seg = restore_mask(icon_seg, content_box, original_size)

    sys.stdout.write("[PROGRESS:85] Generating visual overlays and 3D mesh geometry...\n")
    sys.stdout.flush()

    if args.output_dir is not None:
        output_dir = args.output_dir if args.output_dir.is_absolute() else ROOT / args.output_dir
    else:
        output_dir = ROOT / "output"
    output_dir.mkdir(parents=True, exist_ok=True)

    stem = image_path.stem
    room_path = output_dir / f"{stem}_post_rooms.png"
    icon_path = output_dir / f"{stem}_post_icons.png"
    overlay_path = output_dir / f"{stem}_post_overlay.png"
    obj_path = output_dir / f"{stem}_3d_model.obj"
    summary_path = output_dir / f"{stem}_post_summary.json"
    annotation_path = output_dir / f"{stem}_annotations.json"
    annotation_path.write_text(json.dumps(annotation_draft(
        polygons, types, room_polygons, room_types, image_path, original_size, content_box
    ), ensure_ascii=False, indent=2), encoding='utf-8')

    room_bgr = ROOM_COLORS[:, ::-1][room_seg]
    save_png(room_path, room_bgr)
    save_png(icon_path, ICON_COLORS[:, ::-1][icon_seg])
    overlay = cv2.addWeighted(image, 0.55, room_bgr, 0.45, 0)
    save_png(overlay_path, overlay)

    # Generate 3D Wavefront OBJ mesh from predicted wall polygons
    footprint = wall_footprint(polygons, types, content_box)
    obj_content = wall_mesh_obj(footprint, args.wall_height, OBJ_SCALE)
    obj_path.write_text(obj_content, encoding="utf-8")

    sys.stdout.write("[PROGRESS:95] Compiling conversion summary...\n")
    sys.stdout.flush()

    summary = {
        "image": str(image_path),
        "model_input_size": MODEL_SIZE,
        "content_box_xywh": content_box,
        "checkpoint_epoch": int(epoch),
        "threshold": args.threshold,
        "polygon_count": int(len(polygons)),
        "room_polygon_count": int(len(room_polygons)),
        "type_count": int(len(types)),
        "room_type_count": int(len(room_types)),
        "room_classes_present": sorted(set(int(x) for x in np.unique(room_seg))),
        "icon_classes_present": sorted(set(int(x) for x in np.unique(icon_seg))),
        "room_output": str(room_path),
        "icon_output": str(icon_path),
        "overlay_output": str(overlay_path),
        "model_output": str(obj_path),
        "annotation_output": str(annotation_path),
    }
    summary_path.write_text(json.dumps(summary, indent=2))

    sys.stdout.write("[PROGRESS:100] Inference complete.\n")
    sys.stdout.flush()
    print(json.dumps(summary, indent=2))


if __name__ == "__main__":
    main()
