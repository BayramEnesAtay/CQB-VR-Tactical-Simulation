"""Geometry cleanup checks in the existing conversion environment."""

from pathlib import Path
import subprocess

from floorplan_app.services.pipeline.cubicasa_runtime import CubiCasaRuntimeAdapter


def test_wall_cleanup_preserves_details():
    runtime = Path(__file__).resolve().parents[1] / "runtime"
    source = """
import shapely
from wall_geometry import simplify_wall_footprint

stairs = shapely.union_all([shapely.box(i, i, i + 8, i + 1) for i in range(30)])
clean = simplify_wall_footprint(stairs)
assert clean.is_valid
assert abs(clean.area - stairs.area) <= stairs.area * .08
assert len(clean.exterior.coords) < len(stairs.exterior.coords)

# Wobbly horizontal wall with 1-2px notches and spikes should straighten cleanly
wobbly = shapely.union_all([
    shapely.box(0, 0, 80, 6),
    shapely.box(10, 6, 12, 7),
    shapely.box(35, -1, 37, 0),
    shapely.box(60, 6, 61, 7),
])
straight = simplify_wall_footprint(wobbly)
assert straight.is_valid
assert len(straight.exterior.coords) < len(wobbly.exterior.coords)
assert abs(straight.area - wobbly.area) <= wobbly.area * .08

ring = shapely.box(0, 0, 20, 20).difference(shapely.box(3, 3, 17, 17))
assert len(simplify_wall_footprint(ring).interiors) == 1
assert simplify_wall_footprint(shapely.Polygon()).is_empty
"""
    python = CubiCasaRuntimeAdapter().find_python_executable()
    result = subprocess.run([str(python), "-c", source], cwd=runtime, capture_output=True,
                            text=True, timeout=30)
    assert result.returncode == 0, result.stderr


def test_rebuild_geometry_applies_draw_and_erase_strokes(tmp_path):
    """Verify fast PyTorch-free rebuild updates OBJ, overlay, and Unity JSON from strokes."""
    runtime = Path(__file__).resolve().parents[1] / "runtime"
    source = f"""
import json
from pathlib import Path
import numpy as np
import cv2
from mesh_builder import ROOM_COLORS, ICON_COLORS, save_png
from rebuild_geometry import rebuild_from_edits

tmp = Path(r"{tmp_path}")
img = np.full((128, 128, 3), 240, dtype=np.uint8)
img_path = tmp / "plan.png"
save_png(img_path, img)

rooms = np.full((128, 128), 4, dtype=np.uint8)
rooms[20:26, 20:50] = 2
rooms[20:26, 60:100] = 2
rooms[80:90, 80:90] = 2  # extra blob to erase
icons = np.zeros((128, 128), dtype=np.uint8)

room_path = tmp / "plan_post_rooms.png"
icon_path = tmp / "plan_post_icons.png"
overlay_path = tmp / "plan_post_overlay.png"
obj_path = tmp / "plan_3d_model.obj"
unity_path = tmp / "plan_unity.json"
annotation_path = tmp / "plan_annotations.json"
summary_path = tmp / "plan_post_summary.json"
edits_path = tmp / "edits.json"

save_png(room_path, ROOM_COLORS[:, ::-1][rooms])
save_png(icon_path, ICON_COLORS[:, ::-1][icons])
annotation_path.write_text(json.dumps({{"initial_prediction": [], "regions": [], "reviewed": True}}), encoding="utf-8")
summary_path.write_text(json.dumps({{
    "image": str(img_path),
    "content_box_xywh": [0, 0, 512, 512],
    "meters_per_grid_pixel": 0.02,
    "pipeline": "hybrid",
    "room_output": str(room_path),
    "icon_output": str(icon_path),
    "overlay_output": str(overlay_path),
    "model_output": str(obj_path),
    "unity_output": str(unity_path),
    "annotation_output": str(annotation_path),
    "prediction": {{}},
}}), encoding="utf-8")

# Draw across the gap (x=48..62, y=23) and erase the extra blob (85, 85)
edits_path.write_text(json.dumps({{"strokes": [
    {{"mode": "draw", "radius": 4, "points": [[48, 23], [62, 23]]}},
    {{"mode": "erase", "radius": 8, "points": [[85, 85]]}},
]}}), encoding="utf-8")

res = rebuild_from_edits(summary_path, edits_path, wall_height=3.6, meters_per_grid_pixel=0.03)
assert obj_path.stat().st_size > 0
assert overlay_path.stat().st_size > 0
scene = json.loads(unity_path.read_text(encoding="utf-8"))
assert scene["stats"]["wallCount"] >= 1
assert scene["settings"]["wallHeight"] == 3.6
assert abs(scene["bounds"]["size"]["x"] - 512 * 0.03) < 1e-8
summary = json.loads(summary_path.read_text(encoding="utf-8"))
annotation = json.loads(annotation_path.read_text(encoding="utf-8"))
assert summary["meters_per_grid_pixel"] == 0.03
assert summary["base_meters_per_grid_pixel"] == 0.02
assert summary["geometry"]["stroke_count"] == 2
assert summary["scene_stats"] == scene["stats"]
assert summary["annotation_region_count"] == len(annotation["regions"]) > 0
assert annotation["initial_prediction"] == [] and not annotation["reviewed"]
vertices = [list(map(float, line.split()[1:])) for line in obj_path.read_text().splitlines() if line.startswith("v ")]
assert abs(max(v[1] for v in vertices) - 3.6) < 1e-8
updated_rooms = cv2.imread(str(room_path))
# Center of bridged gap should now be wall green BGR (75, 180, 60)
assert tuple(int(c) for c in updated_rooms[23, 55]) == (75, 180, 60)
# Center of erased blob should revert to room 4 BGR (200, 130, 0)
assert tuple(int(c) for c in updated_rooms[85, 85]) == (200, 130, 0)

# Dimensions alone must preserve corrected masks and exact polygon identities.
original_annotation = annotation_path.read_bytes()
original_mask = room_path.read_bytes()
original_openings = [item["id"] for item in scene["openings"]]
rebuild_from_edits(summary_path, edits_path, wall_height=4.2, meters_per_grid_pixel=0.04)
new_scene = json.loads(unity_path.read_text(encoding="utf-8"))
assert new_scene["settings"]["wallHeight"] == 4.2
assert abs(new_scene["bounds"]["size"]["x"] - 512 * 0.04) < 1e-8
assert [item["id"] for item in new_scene["openings"]] == original_openings
assert annotation_path.read_bytes() == original_annotation and room_path.read_bytes() == original_mask

# Failed publication must leave every previously written artifact intact.
import rebuild_geometry as module
targets = [room_path, icon_path, overlay_path, obj_path, unity_path, annotation_path, summary_path]
before = {{p: p.read_bytes() for p in targets}}
original_replace = module.os.replace
def fail_once(source, target):
    if Path(target) == unity_path and not str(source).endswith(".backup"):
        raise OSError("simulated publish failure")
    return original_replace(source, target)
module.os.replace = fail_once
try:
    rebuild_from_edits(summary_path, edits_path, wall_height=4.0, meters_per_grid_pixel=0.04)
except OSError:
    pass
else:
    raise AssertionError("Expected publication error")
finally:
    module.os.replace = original_replace
assert all(p.read_bytes() == contents for p, contents in before.items())
"""
    python = CubiCasaRuntimeAdapter().find_python_executable()
    result = subprocess.run([str(python), "-c", source], cwd=runtime, capture_output=True,
                            text=True, timeout=30)
    assert result.returncode == 0, result.stderr
