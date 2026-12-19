"""Fast, PyTorch-free geometry rebuilder from edited 2D wall/icon masks.

Applies user draw/erase strokes to the base segmentation masks and regenerates
2D overlay PNGs, 3D OBJ wall mesh, and (when present) the Unity JSON scene in < 1s.
"""

import argparse
from dataclasses import dataclass
import json
import math
import os
from pathlib import Path
import shutil
import sys
import tempfile

import cv2
import numpy as np
import shapely

from mesh_builder import (
    ICON_COLORS,
    ROOM_COLORS,
    decode_label_png,
    save_png,
    wall_footprint,
    wall_mesh_obj,
)
from unity_export import FIXTURE_NAMES, ROOM_NAMES, build_scene
from annotation_export import annotation_draft

MODEL_SIZE = 512


@dataclass
class EditedGeometry:
    polygons: list
    types: list
    room_polygons: list
    room_types: list
    doors: list
    windows: list
    wall_polygons: list
    railing_polygons: list
    fixture_polygons: list


def _rectangles(mask):
    """Lossless decomposition into disjoint, axis-aligned pixel rectangles."""
    active = {}
    result = []
    for y, row in enumerate(mask):
        edges = np.flatnonzero(np.diff(np.r_[False, row, False]))
        runs = set(zip(edges[::2], edges[1::2]))
        for pair in sorted(active.keys() - runs):
            start = active.pop(pair)
            result.append(shapely.box(pair[0] - 0.5, start - 0.5, pair[1] - 0.5, y - 0.5))
        for pair in runs:
            active.setdefault(pair, y)
    for pair, start in sorted(active.items()):
        result.append(shapely.box(pair[0] - 0.5, start - 0.5, pair[1] - 0.5, len(mask) - 0.5))
    return result


def _mask_regions(mask, bounds):
    rects = _rectangles(mask)
    if not rects:
        return []
    geometry = shapely.union_all(rects).intersection(bounds).simplify(0)
    return [p for p in shapely.get_parts(geometry) if p.geom_type == "Polygon" and p.area >= 1]


def apply_wall_strokes(rooms, icons, strokes):
    """Apply ordered draw/erase brush strokes (in image pixel coordinates)."""
    edited_rooms = rooms.copy()
    edited_icons = icons.copy()
    h, w = edited_rooms.shape[:2]

    for stroke in strokes:
        mode = stroke.get("mode", "draw")
        radius = max(1, int(round(float(stroke.get("radius", 6.0)))))
        raw_pts = stroke.get("points") or []
        if not raw_pts:
            continue

        mask = np.zeros((h, w), dtype=np.uint8)
        pts = np.round(np.asarray(raw_pts, dtype=np.float32)).astype(np.int32)
        if len(pts) == 1:
            cv2.circle(mask, (int(pts[0][0]), int(pts[0][1])), radius, 1, thickness=-1)
        else:
            cv2.polylines(mask, [pts.reshape(-1, 1, 2)], isClosed=False, color=1, thickness=radius * 2)
            for px, py in pts:
                cv2.circle(mask, (int(px), int(py)), radius, 1, thickness=-1)

        painted = mask.astype(bool)
        if not painted.any():
            continue

        if mode == "draw":
            edited_rooms[painted] = 2
            # Solid wall drawn by user overrides any stray door/window opening under the stroke.
            edited_icons[painted & np.isin(edited_icons, [1, 2])] = 0
        elif mode == "erase":
            target = painted & np.isin(edited_rooms, [2, 8])
            if target.any():
                # Fill erased wall pixels with the dominant surrounding room class.
                border = cv2.dilate(target.astype(np.uint8), np.ones((7, 7), np.uint8)).astype(bool) & ~target
                neighbors = edited_rooms[border]
                non_wall = neighbors[~np.isin(neighbors, [2, 8])]
                non_bg = non_wall[non_wall > 0]
                if non_bg.size > 0:
                    vals, counts = np.unique(non_bg, return_counts=True)
                    fill_class = int(vals[int(np.argmax(counts))])
                else:
                    fill_class = 0
                edited_rooms[target] = fill_class
            edited_icons[painted & np.isin(edited_icons, [1, 2])] = 0

    return edited_rooms, edited_icons


def vectorize_masks(rooms_grid, icons_grid, content_box):
    """Build orthogonal polygons from 512x512 grid label masks."""
    x, y, w, h = content_box
    bounds = shapely.box(x, y, x + w, y + h)

    wall_polygons = _mask_regions(rooms_grid == 2, bounds)
    railing_polygons = _mask_regions(rooms_grid == 8, bounds)
    window_polygons = _mask_regions(icons_grid == 1, bounds)
    door_polygons = _mask_regions(icons_grid == 2, bounds)

    room_polygons, room_types = [], []
    for class_id in ROOM_NAMES:
        for poly in _mask_regions(rooms_grid == class_id, bounds):
            room_polygons.append(poly)
            room_types.append({"type": "room", "class": class_id})

    fixture_polygons = []
    for class_id in FIXTURE_NAMES:
        for poly in _mask_regions(icons_grid == class_id, bounds):
            fixture_polygons.append((class_id, poly))

    shell_parts = wall_polygons + door_polygons + window_polygons
    if shell_parts:
        shell = shapely.union_all(shell_parts).intersection(bounds)
        shell_polygons = [p for p in shapely.get_parts(shell) if p.geom_type == "Polygon" and p.area > 0]
    else:
        shell_polygons = []

    polygons = shell_polygons + railing_polygons + window_polygons + door_polygons
    types = (
        [{"type": "wall", "class": 2}] * len(shell_polygons)
        + [{"type": "wall", "class": 8}] * len(railing_polygons)
        + [{"type": "icon", "class": 1}] * len(window_polygons)
        + [{"type": "icon", "class": 2}] * len(door_polygons)
    )
    return EditedGeometry(
        polygons=polygons,
        types=types,
        room_polygons=room_polygons,
        room_types=room_types,
        doors=door_polygons,
        windows=window_polygons,
        wall_polygons=wall_polygons,
        railing_polygons=railing_polygons,
        fixture_polygons=fixture_polygons,
    )


def publish_artifacts(staged):
    """Publish a fully prepared batch, restoring existing files on a failed replacement."""
    backups = {}
    published = []
    try:
        for target, source in staged.items():
            if target.exists():
                backup = source.with_suffix(source.suffix + ".backup")
                shutil.copy2(target, backup)
                backups[target] = backup
        for target, source in staged.items():
            os.replace(source, target)
            published.append(target)
    except Exception:
        for target in reversed(published):
            if target in backups:
                os.replace(backups[target], target)
            else:
                target.unlink(missing_ok=True)
        raise


def resize_scene(scene, scale_ratio, height_ratio, scale, height):
    """Change metric dimensions while keeping exact opening polygons and wall associations."""
    def point(p):
        for axis in ("x", "z"):
            p[axis] *= scale_ratio

    for key in ("min", "max", "size"):
        point(scene["bounds"][key])
    for group in ("walls", "openings", "rooms", "fixtures"):
        for item in scene[group]:
            for key in ("start", "end", "center"):
                if key in item:
                    point(item[key])
            for p in item["polygon"]:
                point(p)
            for hole in item.get("holes", []):
                for p in hole["points"]:
                    point(p)
            for key in ("length", "thickness", "width", "depth", "perimeter"):
                if key in item:
                    item[key] *= scale_ratio
            if "area" in item:
                item["area"] *= scale_ratio ** 2
            if group == "openings" or (group == "walls" and item["kind"] == "wall"):
                item["height"] *= height_ratio
                if "bottom" in item:
                    item["bottom"] *= height_ratio
    scene["units"]["metersPerPixel"] *= scale_ratio
    scene["settings"].update(wallHeight=height, planScale=scale / .02,
                             doorHeight=height * .82, windowSillHeight=height * .32,
                             windowHeight=height * .50)
    scene["stats"]["totalFloorArea"] *= scale_ratio ** 2
    return scene


def resize_existing_artifacts(summary_path, summary, scale, height):
    """Update dimensions only, without rasterizing the existing corrected geometry."""
    scale_ratio = scale / float(summary["meters_per_grid_pixel"])
    height_ratio = height / float(summary.get("wall_height", 2.8))
    obj_path = Path(summary["model_output"])
    unity_path = Path(summary["unity_output"])
    if any(p.resolve().parent != summary_path.resolve().parent for p in (obj_path, unity_path)):
        raise ValueError("Rebuild artifacts must share the summary output directory")
    lines = []
    for line in obj_path.read_text(encoding="utf-8").splitlines():
        if line.startswith("v "):
            x, y, z = map(float, line.split()[1:4])
            line = f"v {x * scale_ratio:.9g} {y * height_ratio:.9g} {z * scale_ratio:.9g}"
        lines.append(line)
    scene = resize_scene(json.loads(unity_path.read_text(encoding="utf-8")), scale_ratio, height_ratio, scale, height)
    summary.setdefault("base_meters_per_grid_pixel", summary["meters_per_grid_pixel"])
    summary.update(meters_per_grid_pixel=scale, wall_height=height, scene_stats=scene["stats"])
    with tempfile.TemporaryDirectory(prefix=".rebuild-", dir=summary_path.parent) as temp:
        staged = {p: Path(temp) / p.name for p in (obj_path, unity_path, summary_path)}
        staged[obj_path].write_text("\n".join(lines) + "\n", encoding="utf-8")
        staged[unity_path].write_text(json.dumps(scene, ensure_ascii=False, indent=2, allow_nan=False), encoding="utf-8")
        staged[summary_path].write_text(json.dumps(summary, ensure_ascii=False, indent=2, allow_nan=False), encoding="utf-8")
        publish_artifacts(staged)
    return {"model_output": str(obj_path), "overlay_output": summary["overlay_output"],
            "unity_output": str(unity_path), "stroke_count": len(summary.get("manual_strokes", []))}


def rebuild_from_edits(summary_path, edits_path, base_rooms_path=None, base_icons_path=None, wall_height=None,
                       meters_per_grid_pixel=None):
    summary_path = Path(summary_path)
    summary = json.loads(summary_path.read_text(encoding="utf-8-sig"))
    edits = json.loads(Path(edits_path).read_text(encoding="utf-8-sig"))
    strokes = edits.get("strokes") or []
    scale = float(meters_per_grid_pixel if meters_per_grid_pixel is not None else summary.get("meters_per_grid_pixel", 0.02))
    height = float(wall_height if wall_height is not None else summary.get("wall_height", 2.8))
    if not all(math.isfinite(v) and v > 0 for v in (scale, height)):
        raise ValueError("Height and scale must be finite and positive")
    previous_strokes = summary.get("manual_strokes")
    if previous_strokes is None and summary.get("geometry", {}).get("source") != "edited_masks":
        previous_strokes = []
    if (strokes == previous_strokes and summary.get("unity_output") and summary.get("meters_per_grid_pixel")
            and Path(summary["model_output"]).is_file() and Path(summary["unity_output"]).is_file()):
        return resize_existing_artifacts(summary_path, summary, scale, height)

    image_path = Path(summary["image"])
    data = np.fromfile(image_path, dtype=np.uint8)
    image = cv2.imdecode(data, cv2.IMREAD_COLOR) if data.size else None
    if image is None:
        raise RuntimeError(f"Could not read source image: {image_path}")
    orig_h, orig_w = image.shape[:2]

    room_out = Path(summary["room_output"])
    icon_out = Path(summary["icon_output"])
    overlay_out = Path(summary["overlay_output"])
    obj_out = Path(summary["model_output"])
    unity_out = Path(summary["unity_output"]) if summary.get("unity_output") else None

    rooms_src = Path(base_rooms_path) if base_rooms_path else room_out
    icons_src = Path(base_icons_path) if base_icons_path else icon_out

    base_rooms = decode_label_png(rooms_src, ROOM_COLORS)
    base_icons = decode_label_png(icons_src, ICON_COLORS)
    edited_rooms, edited_icons = apply_wall_strokes(base_rooms, base_icons, strokes)

    # Map edited original-resolution masks back into the 512x512 letterboxed content box.
    x, y, w, h = (int(v) for v in summary["content_box_xywh"])
    rooms_grid = np.zeros((MODEL_SIZE, MODEL_SIZE), dtype=np.uint8)
    icons_grid = np.zeros((MODEL_SIZE, MODEL_SIZE), dtype=np.uint8)
    rooms_grid[y:y + h, x:x + w] = cv2.resize(edited_rooms, (w, h), interpolation=cv2.INTER_NEAREST)
    icons_grid[y:y + h, x:x + w] = cv2.resize(edited_icons, (w, h), interpolation=cv2.INTER_NEAREST)

    geometry = vectorize_masks(rooms_grid, icons_grid, (x, y, w, h))

    # Write updated 2D overlays
    room_bgr = ROOM_COLORS[:, ::-1][edited_rooms]
    overlay_colors = room_bgr.copy()
    opening_pixels = np.isin(edited_icons, [1, 2])
    overlay_colors[opening_pixels] = ICON_COLORS[:, ::-1][edited_icons[opening_pixels]]
    overlay = cv2.addWeighted(image, 0.55, overlay_colors, 0.45, 0)

    # Write updated 3D OBJ
    footprint = wall_footprint(geometry.polygons, geometry.types, (x, y, w, h))
    obj_content = wall_mesh_obj(footprint, height, scale)

    # Write updated Unity JSON if present
    prediction_info = summary.get("prediction") or {}
    scene = None
    if unity_out is not None:
        scene = build_scene(
            geometry,
            image_path.name,
            (orig_w, orig_h),
            (x, y, w, h),
            scale,
            height,
            dict(objModel=obj_out.name, overlayImage=overlay_out.name, sourceImage=image_path.name),
            prediction_info,
        )
    annotation_out = Path(summary["annotation_output"]) if summary.get("annotation_output") else None
    annotation = None
    if annotation_out is not None:
        annotation = annotation_draft(geometry.polygons, geometry.types, geometry.room_polygons,
                                      geometry.room_types, image_path, (orig_w, orig_h), (x, y, w, h), prediction_info)
        if annotation_out.exists():
            prior = json.loads(annotation_out.read_text(encoding="utf-8-sig"))
            for key in ("initial_prediction", "source", "project"):
                if key in prior:
                    annotation[key] = prior[key]
        annotation["reviewed"] = False

    previous_scale = summary.get("meters_per_grid_pixel", 0.02)
    summary.setdefault("base_meters_per_grid_pixel", previous_scale)
    summary.setdefault("initial_geometry", summary.get("geometry", {}))
    summary.update(meters_per_grid_pixel=scale, wall_height=height, manual_strokes=strokes,
                   polygon_count=len(geometry.polygons), type_count=len(geometry.types),
                   room_polygon_count=len(geometry.room_polygons), room_type_count=len(geometry.room_types),
                   room_classes_present=sorted(int(v) for v in np.unique(edited_rooms)),
                   icon_classes_present=sorted(int(v) for v in np.unique(edited_icons)),
                   geometry=dict(source="edited_masks", stroke_count=len(strokes),
                                 door_count=len(geometry.doors), window_count=len(geometry.windows)))
    if scene is not None:
        summary["scene_stats"] = scene["stats"]
    if annotation is not None:
        summary["annotation_region_count"] = len(annotation["regions"])

    # Stage all files before touching any existing output. Each job uses the output volume.
    targets = [room_out, icon_out, overlay_out, obj_out, summary_path]
    if unity_out is not None:
        targets.append(unity_out)
    if annotation_out is not None:
        targets.append(annotation_out)
    if any(target.resolve().parent != summary_path.resolve().parent for target in targets):
        raise ValueError("Rebuild artifacts must share the summary output directory")
    with tempfile.TemporaryDirectory(prefix=".rebuild-", dir=summary_path.parent) as temp:
        staged = {target: Path(temp) / f"{index}-{target.name}" for index, target in enumerate(targets)}
        save_png(staged[room_out], room_bgr)
        save_png(staged[icon_out], ICON_COLORS[:, ::-1][edited_icons])
        save_png(staged[overlay_out], overlay)
        staged[obj_out].write_text(obj_content, encoding="utf-8")
        if unity_out is not None:
            staged[unity_out].write_text(json.dumps(scene, ensure_ascii=False, indent=2, allow_nan=False), encoding="utf-8")
        if annotation_out is not None:
            staged[annotation_out].write_text(json.dumps(annotation, ensure_ascii=False, indent=2, allow_nan=False), encoding="utf-8")
        staged[summary_path].write_text(json.dumps(summary, ensure_ascii=False, indent=2, allow_nan=False), encoding="utf-8")
        publish_artifacts(staged)

    return {
        "model_output": str(obj_out),
        "overlay_output": str(overlay_out),
        "unity_output": str(unity_out) if unity_out else None,
        "stroke_count": len(strokes),
    }


def main():
    parser = argparse.ArgumentParser(description="Rebuild 3D OBJ and Unity JSON from edited wall strokes.")
    parser.add_argument("--summary", type=Path, required=True)
    parser.add_argument("--edits", type=Path, required=True)
    parser.add_argument("--base-rooms", type=Path, default=None)
    parser.add_argument("--base-icons", type=Path, default=None)
    parser.add_argument("--wall-height", type=float, default=None)
    parser.add_argument("--meters-per-grid-pixel", type=float, default=None)
    args = parser.parse_args()
    result = rebuild_from_edits(
        args.summary,
        args.edits,
        base_rooms_path=args.base_rooms,
        base_icons_path=args.base_icons,
        wall_height=args.wall_height,
        meters_per_grid_pixel=args.meters_per_grid_pixel,
    )
    print(json.dumps(result, ensure_ascii=False))


if __name__ == "__main__":
    main()
