"""Desktop integration checks using the research checkpoint pair when installed."""
import json
from pathlib import Path
import subprocess

import pytest
from floorplan_app.services.annotations import AnnotationDocument
from floorplan_app.services.pipeline.cubicasa_runtime import CubiCasaRuntimeAdapter


ROOT = Path(__file__).resolve().parents[1]


def test_hybrid_geometry_contract():
    """Check the actual runtime environment, with controlled masks and endpoints."""
    python = CubiCasaRuntimeAdapter().find_python_executable()
    source = """
import numpy as np
from shapely.geometry import Polygon
from hybrid_runtime import vectorize, prepare_hybrid
from unity_export import build_scene
rooms = np.zeros((512,512), dtype=np.uint8)
icons = rooms.copy()
rooms[100:106,50:100] = 2
rooms[100:106,120:180] = 2
rooms[110:140,50:180] = 4
icons[99:106,100:120] = 2
peaks = np.array([[99.5,103,.99],[119.5,103,.99]])
g = vectorize(rooms,icons,peaks,(0,0,512,512))
assert len(g.doors)==1
scene=build_scene(g,'synthetic.png',(512,512),(0,0,512,512),.02,2.8,{}, {})
assert scene['stats']['doorCount']==1
door=scene['openings'][0]
assert abs(door['width']-.4)<1e-6
assert abs(door['center']['z']-(103-256)*.02)<1e-6
assert door['hostWallId'] in {w['id'] for w in scene['walls']}
poly=lambda row:Polygon([(p['x'],p['z']) for p in row['polygon']])
assert all(poly(door).intersection(poly(w)).area<1e-9 for w in scene['walls'])
assert abs(scene['bounds']['size']['x']-10.24)<1e-6
image=np.zeros((200,400,3),dtype=np.uint8)
tensor,box,valid=prepare_hybrid(image)
assert tuple(tensor.shape)==(1,3,512,512)
assert box==(0,128,512,256) and valid.sum()==512*256
"""
    result = subprocess.run([str(python), "-c", source], cwd=ROOT / "runtime",
                            capture_output=True, text=True, timeout=90)
    assert result.returncode == 0, result.stderr


def test_hybrid_isolated_wall_confidence_filter():
    """Verify floating low-confidence furniture blobs drop while real columns and walls stay."""
    python = CubiCasaRuntimeAdapter().find_python_executable()
    source = """
import numpy as np
from hybrid_runtime import filter_isolated_walls

rooms = np.zeros((256, 256), dtype=np.uint8)
icons = np.zeros((256, 256), dtype=np.uint8)
wall_prob = np.zeros((256, 256), dtype=np.float32)

# Main building perimeter (room 4 inside)
rooms[20:200, 20:200] = 4
rooms[20:26, 20:200] = 2
rooms[194:200, 20:200] = 2
rooms[20:200, 20:26] = 2
rooms[20:200, 194:200] = 2
wall_prob[rooms == 2] = 0.92

# 1. Floating low-confidence sofa blob (10x10 = 100 px, prob 0.55) -> should be removed to room 4
rooms[60:70, 60:70] = 2
wall_prob[60:70, 60:70] = 0.55

# 2. Floating high-confidence structural column (10x10 = 100 px, prob 0.88) -> must stay wall 2
rooms[120:130, 120:130] = 2
wall_prob[120:130, 120:130] = 0.88

# 3. Large isolated interior wall (6x40 = 240 px > 200, prob 0.60) -> must stay wall 2
rooms[60:100, 150:156] = 2
wall_prob[60:100, 150:156] = 0.60

cleaned = filter_isolated_walls(rooms, icons, wall_prob)
assert np.all(cleaned[60:70, 60:70] == 4), "Low-confidence sofa blob should revert to surrounding room"
assert np.all(cleaned[120:130, 120:130] == 2), "High-confidence column must be preserved"
assert np.all(cleaned[60:100, 150:156] == 2), "Large isolated wall must be preserved"
assert np.all(cleaned[20:26, 20:200] == 2), "Main wall structure must be untouched"
"""
    result = subprocess.run([str(python), "-c", source], cwd=ROOT / "runtime",
                            capture_output=True, text=True, timeout=60)
    assert result.returncode == 0, result.stderr


def test_close_wall_gaps_bridges_small_breaks_without_closing_doors():
    """Verify small through-wall breaks close while doors and wide openings stay open."""
    python = CubiCasaRuntimeAdapter().find_python_executable()
    source = """
import numpy as np
from hybrid_runtime import close_wall_gaps

rooms = np.full((128, 128), 4, dtype=np.uint8)
icons = np.zeros((128, 128), dtype=np.uint8)

# Horizontal wall with a 4px accidental gap (x=40..44) -> should be bridged
rooms[30:36, 10:40] = 2
rooms[30:36, 44:100] = 2

# Horizontal wall with a 4px gap WITH a door icon -> must stay open
rooms[60:66, 10:40] = 2
rooms[60:66, 44:100] = 2
icons[60:66, 40:44] = 2

# Horizontal wall with a 18px wide doorway (no icon) -> must stay open
rooms[90:96, 10:40] = 2
rooms[90:96, 58:100] = 2

closed = close_wall_gaps(rooms, icons)
assert np.all(closed[30:36, 40:44] == 2), "Small accidental wall break should be bridged"
assert np.all(closed[60:66, 40:44] == 4), "Gap with door icon must remain open"
assert np.all(closed[90:96, 40:58] == 4), "Wide doorway must remain open"
"""
    result = subprocess.run([str(python), "-c", source], cwd=ROOT / "runtime",
                            capture_output=True, text=True, timeout=60)
    assert result.returncode == 0, result.stderr


def test_hybrid_real_conversion(tmp_path, qtbot):
    weights = ROOT / "runtime" / "weights"
    if not all((weights / name).is_file() for name in ("mit-base.zip", "best-joint.pt")):
        pytest.skip("Validated Hybrid weights are installed locally.")
    image = ROOT / "sample_data" / "kroki.png"
    if not image.is_file():
        pytest.skip("No local sample floor plan.")
    adapter = CubiCasaRuntimeAdapter(model="hybrid", meters_per_grid_pixel=.025)
    progress = []
    result = adapter.run(image, tmp_path, lambda p,m: progress.append(p))
    assert result.success, result.error_message
    assert 100 in progress
    summary = json.loads((tmp_path / "kroki_post_summary.json").read_text(encoding="utf-8"))
    scene = json.loads((tmp_path / "kroki_unity.json").read_text(encoding="utf-8"))
    assert summary["pipeline"] == "hybrid"
    assert summary["checkpoint_epoch"] == 14
    assert scene["schemaVersion"] == "1.0"
    assert scene["walls"]
    assert scene["openings"]
    assert (tmp_path / "kroki_3d_model.obj").stat().st_size > 0
    assert max(scene["bounds"]["size"].values()) == pytest.approx(512*.025)
    wall_ids = {w["id"] for w in scene["walls"]}
    assert all(not op["hostWallId"] or op["hostWallId"] in wall_ids for op in scene["openings"])
    assert all(w["length"] > 0 and w["thickness"] > 0 for w in scene["walls"])
    annotation = json.loads((tmp_path / "kroki_annotations.json").read_text(encoding="utf-8"))
    assert AnnotationDocument.from_dict(annotation, image).regions
    assert any(p.name == "kroki_unity.json" for p in result.output_files)

    # Exercise the same UI worker and queued dimension controls used in the desktop.
    from floorplan_app.ui.main_window import MainWindow
    window = MainWindow(adapter=adapter)
    qtbot.addWidget(window)
    assert window._handle_file_selected(image)
    window._on_pipeline_finished(result)
    original_regions = (tmp_path / "kroki_annotations.json").read_bytes()
    window.workspace_panel.spin_height.setValue(3.5)
    window.workspace_panel.spin_scale.setValue(1.5)
    assert not window.right_panel.btn_export.isEnabled()
    qtbot.waitUntil(lambda: not window._conversion_busy(), timeout=40000)
    assert not window._rebuild_failed
    scaled = json.loads((tmp_path / "kroki_unity.json").read_text(encoding="utf-8"))
    assert scaled["settings"]["wallHeight"] == 3.5
    assert max(scaled["bounds"]["size"].values()) == pytest.approx(512 * .025 * 1.5)
    assert (tmp_path / "kroki_annotations.json").read_bytes() == original_regions
    assert window.right_panel.btn_export.isEnabled()
    assert window.workspace_panel.viewer_3d._baked_width_scale == 1.5

    # A real brush edit must publish mutually consistent annotations and geometry.
    stroke = {"mode": "draw", "radius": 3, "points": [[30, 30], [50, 30]]}
    window.workspace_panel.canvas._strokes.append(stroke)
    window._on_wall_edits_changed([stroke])
    qtbot.waitUntil(lambda: not window._conversion_busy(), timeout=40000)
    assert not window._rebuild_failed
    updated = json.loads((tmp_path / "kroki_post_summary.json").read_text(encoding="utf-8"))
    new_annotation = json.loads((tmp_path / "kroki_annotations.json").read_text(encoding="utf-8"))
    assert updated["geometry"]["stroke_count"] == 1
    assert updated["annotation_region_count"] == len(new_annotation["regions"])
    assert new_annotation["initial_prediction"] == annotation["initial_prediction"]
    assert AnnotationDocument.from_dict(new_annotation, image).regions
