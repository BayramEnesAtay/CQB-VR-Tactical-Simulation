"""Run MiT-U-Net-B2 Hybrid floor plan inference on one image."""

from pathlib import Path
import argparse
import math
import json
import os
import sys

import cv2
import numpy as np
import torch
from annotation_export import annotation_draft
from mesh_builder import (
    ICON_COLORS,
    ROOM_COLORS,
    save_png,
    wall_footprint,
    wall_mesh_obj,
)


ROOT = Path(__file__).resolve().parent


MODEL_SIZE = 512
# Preserve the previous scene width (256 grid units at 0.04 per unit).
OBJ_SCALE = 256 * 0.04 / MODEL_SIZE


def restore_mask(mask, box, original_size):
    x, y, w, h = box
    labels = mask[y:y+h, x:x+w].astype(np.uint8)
    return cv2.resize(labels, original_size, interpolation=cv2.INTER_NEAREST)



def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--image", type=Path, required=True)
    parser.add_argument("--output-dir", type=Path, default=None)
    parser.add_argument("--threshold", type=float, default=0.2)
    parser.add_argument("--wall-height", type=float, default=2.8)
    parser.add_argument("--model", choices=("hybrid",), default="hybrid")
    parser.add_argument("--meters-per-grid-pixel", type=float, default=OBJ_SCALE)
    parser.add_argument("--weights-dir", type=Path, default=ROOT/"weights")
    args = parser.parse_args()
    if not math.isfinite(args.meters_per_grid_pixel) or args.meters_per_grid_pixel<=0:
        parser.error("Scale must be finite and positive")
    if not math.isfinite(args.wall_height) or args.wall_height<=0:
        parser.error("Wall height must be finite and positive")

    sys.stdout.write("[PROGRESS:10] Loading and pre-processing input floor plan...\n")
    sys.stdout.flush()

    image_path = args.image if args.image.is_absolute() else ROOT / args.image
    data = np.fromfile(image_path, dtype=np.uint8)
    image = cv2.imdecode(data, cv2.IMREAD_COLOR) if data.size else None
    if image is None:
        raise RuntimeError(f"Could not read input image: {image_path}")

    sys.stdout.write("[PROGRESS:25] Loading neural network checkpoint weights...\n")
    sys.stdout.flush()
    from hybrid_runtime import load_hybrid, predict, vectorize, BASE_SHA, JOINT_SHA
    torch.set_num_threads(min(5, os.cpu_count() or 1))
    models = load_hybrid(args.weights_dir)
    print(f"[PROGRESS:45] Hybrid model inference ({models[-1]})...", flush=True)
    rooms, icons, detected, content_box = predict(image, models)
    print("[PROGRESS:70] Applying wall thickness and guarded door center correction...", flush=True)
    hybrid_geometry = vectorize(rooms, icons, detected, content_box)
    polygons, types = hybrid_geometry.polygons, hybrid_geometry.types
    room_polygons, room_types = hybrid_geometry.room_polygons, hybrid_geometry.room_types
    room_seg, icon_seg = hybrid_geometry.rooms, hybrid_geometry.icons
    epoch = 14
    prediction_info = dict(checkpoint_sha256=JOINT_SHA, base_checkpoint_sha256=BASE_SHA,
        model_input_size=MODEL_SIZE, normalization="ImageNet", rotations=1,
        model="MiT-U-Net-B2 Hybrid + Guarded", device=str(models[-1]))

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
        polygons, types, room_polygons, room_types, image_path, original_size, content_box, prediction_info
    ), ensure_ascii=False, indent=2), encoding='utf-8')

    room_bgr = ROOM_COLORS[:, ::-1][room_seg]
    save_png(room_path, room_bgr)
    save_png(icon_path, ICON_COLORS[:, ::-1][icon_seg])
    overlay_colors = room_bgr.copy()
    opening_pixels = np.isin(icon_seg, [1, 2])
    overlay_colors[opening_pixels] = ICON_COLORS[:, ::-1][icon_seg[opening_pixels]]
    overlay = cv2.addWeighted(image, 0.55, overlay_colors, 0.45, 0)
    save_png(overlay_path, overlay)

    # Generate 3D Wavefront OBJ mesh from predicted wall polygons
    footprint = wall_footprint(polygons, types, content_box)
    obj_content = wall_mesh_obj(footprint, args.wall_height, args.meters_per_grid_pixel)
    obj_path.write_text(obj_content, encoding="utf-8")

    from unity_export import build_scene
    unity_path = output_dir / f"{stem}_unity.json"
    scene = build_scene(hybrid_geometry, image_path.name, original_size, content_box,
        args.meters_per_grid_pixel, args.wall_height,
        dict(objModel=obj_path.name, overlayImage=overlay_path.name, sourceImage=image_path.name), prediction_info)
    unity_path.write_text(json.dumps(scene, ensure_ascii=False, indent=2, allow_nan=False), encoding="utf-8")

    sys.stdout.write("[PROGRESS:95] Compiling conversion summary...\n")
    sys.stdout.flush()

    summary = {
        "image": str(image_path),
        "model_input_size": MODEL_SIZE,
        "content_box_xywh": content_box,
        "checkpoint_epoch": int(epoch),
        "threshold": 0.25,
        "pipeline": "hybrid",
        "meters_per_grid_pixel": args.meters_per_grid_pixel,
        "base_meters_per_grid_pixel": args.meters_per_grid_pixel,
        "wall_height": args.wall_height,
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
        "unity_output": str(unity_path),
        "prediction": prediction_info,
        "geometry": hybrid_geometry.stats,
    }
    summary_path.write_text(json.dumps(summary, indent=2))

    sys.stdout.write("[PROGRESS:100] Inference complete.\n")
    sys.stdout.flush()
    print(json.dumps(summary, indent=2))


if __name__ == "__main__":
    main()
