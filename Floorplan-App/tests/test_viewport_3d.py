"""Tests for Viewport3D interactive 3D model viewer and mode bar switching."""

from pathlib import Path
import pytest
from PySide6.QtCore import Qt
from PySide6.QtGui import QMouseEvent, QWheelEvent

from floorplan_app.ui.components.viewport_3d import Viewport3D
from floorplan_app.ui.components.workspace_panel import WorkspacePanel


@pytest.fixture
def sample_obj_file(tmp_path: Path) -> Path:
    obj_path = tmp_path / "simple_room.obj"
    content = (
        "# Simple 3D box\n"
        "o Room\n"
        "v 0.0 0.0 0.0\n"
        "v 4.0 0.0 0.0\n"
        "v 4.0 2.8 0.0\n"
        "v 0.0 2.8 0.0\n"
        "v 0.0 0.0 3.0\n"
        "v 4.0 0.0 3.0\n"
        "v 4.0 2.8 3.0\n"
        "v 0.0 2.8 3.0\n"
        "f 1 2 3 4\n"
        "f 5 6 7 8\n"
        "f 1 5 8 4\n"
        "f 2 6 7 3\n"
    )
    obj_path.write_text(content, encoding="utf-8")
    return obj_path


def test_viewport_3d_initial_state(qtbot):
    viewer = Viewport3D()
    qtbot.addWidget(viewer)
    assert not viewer.has_model()
    assert len(viewer._vertices) == 0
    assert len(viewer._faces) == 0


def test_viewport_3d_load_obj(qtbot, sample_obj_file: Path):
    viewer = Viewport3D()
    qtbot.addWidget(viewer)

    with qtbot.waitSignal(viewer.model_loaded, timeout=1000) as blocker:
        success = viewer.load_obj(sample_obj_file)

    assert success is True
    assert viewer.has_model() is True
    assert blocker.args == [8, 4]  # 8 vertices, 4 faces
    assert viewer._bounding_radius > 0

    # Test clear
    viewer.clear()
    assert not viewer.has_model()


def test_viewport_3d_nonexistent_file(qtbot, tmp_path: Path):
    viewer = Viewport3D()
    qtbot.addWidget(viewer)
    success = viewer.load_obj(tmp_path / "ghost.obj")
    assert success is False
    assert not viewer.has_model()


def test_workspace_panel_3d_mode_switching(qtbot, sample_obj_file: Path):
    panel = WorkspacePanel()
    qtbot.addWidget(panel)
    panel.resize(800, 600)
    panel.show()

    # Initial state: Mode 2D checked, 3D disabled
    assert panel.btn_mode_2d.isChecked()
    assert not panel.btn_mode_3d.isEnabled()
    assert panel.stack.currentIndex() == 0  # Empty state

    # Load 3D model
    loaded = panel.load_3d_model(sample_obj_file)
    assert loaded is True
    assert panel.btn_mode_3d.isEnabled()
    assert panel.btn_mode_3d.isChecked()
    assert panel.stack.currentIndex() == 2  # 3D viewport active

    # Switch back to 2D
    panel.show_2d_mode()
    assert panel.btn_mode_2d.isChecked()
    assert not panel.btn_mode_3d.isChecked()
    assert panel.stack.currentIndex() == 0  # No 2D image yet

    # Switch back to 3D
    panel.show_3d_mode()
    assert panel.btn_mode_3d.isChecked()
    assert panel.stack.currentIndex() == 2
    assert panel.bar_3d_controls.isVisible()


def test_viewport_3d_dynamic_scaling(qtbot, sample_obj_file: Path):
    """Verifies that changing wall height and width scale updates 3D geometry coordinates."""
    viewer = Viewport3D()
    qtbot.addWidget(viewer)
    viewer.load_obj(sample_obj_file)

    # Initial height is 2.8m
    assert viewer._wall_height == 2.8
    assert viewer._width_scale == 1.0
    ys_init = [v[1] for v in viewer._vertices]
    max_y_init = max(ys_init)
    assert pytest.approx(max_y_init, 0.05) == 2.8

    # Double wall height to 5.6m
    viewer.set_wall_height(5.6)
    assert viewer._wall_height == 5.6
    ys_new = [v[1] for v in viewer._vertices]
    max_y_new = max(ys_new)
    assert pytest.approx(max_y_new, 0.05) == 5.6

    # Scale footprint uniformly (both horizontal axes X and Z) to 2.0x
    xs_init = max(v[0] for v in viewer._vertices) - min(v[0] for v in viewer._vertices)
    zs_init = max(v[2] for v in viewer._vertices) - min(v[2] for v in viewer._vertices)
    viewer.set_width_scale(2.0)
    assert viewer._width_scale == 2.0
    xs_new = max(v[0] for v in viewer._vertices) - min(v[0] for v in viewer._vertices)
    zs_new = max(v[2] for v in viewer._vertices) - min(v[2] for v in viewer._vertices)
    assert pytest.approx(xs_new, 0.1) == xs_init * 2.0
    assert pytest.approx(zs_new, 0.1) == zs_init * 2.0


    # Floor style
    viewer.set_floor_style(1)
    assert viewer._floor_style == 1
    viewer.set_floor_style(2)
    assert viewer._floor_style == 2


def test_workspace_panel_parameter_controls_interaction(qtbot, sample_obj_file: Path):
    """Verifies interaction between spinboxes, floor combo, and 3D viewer."""
    panel = WorkspacePanel()
    qtbot.addWidget(panel)
    panel.show()
    panel.load_3d_model(sample_obj_file)

    assert panel.bar_3d_controls.isVisible()


    # Changing height spinbox updates 3D viewer
    panel.spin_height.setValue(3.5)
    assert pytest.approx(panel.viewer_3d._wall_height, 0.01) == 3.5

    # Changing scale spinbox updates 3D viewer
    panel.spin_scale.setValue(1.5)
    assert pytest.approx(panel.viewer_3d._width_scale, 0.01) == 1.5

    # Changing floor combo updates floor style
    panel.combo_floor.setCurrentIndex(2)
    assert panel.viewer_3d._floor_style == 2

    # Switching to 2D hides parameter bar
    panel.show_2d_mode()
    assert not panel.bar_3d_controls.isVisible()

