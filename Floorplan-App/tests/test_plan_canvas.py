"""Tests for PlanCanvas component."""

from pathlib import Path
import pytest
from PIL import Image

from floorplan_app.ui.components.plan_canvas import PlanCanvas


@pytest.fixture
def plan_canvas(qtbot):
    """Fixture providing an initialized PlanCanvas."""
    canvas = PlanCanvas()
    qtbot.addWidget(canvas)
    canvas.resize(800, 600)
    canvas.show()
    return canvas


@pytest.fixture
def test_image_file(tmp_path: Path) -> Path:
    """Fixture creating a test image."""
    img_path = tmp_path / "canvas_test.png"
    img = Image.new("RGB", (600, 400), color=(240, 240, 240))
    img.save(img_path, "PNG")
    return img_path


def test_canvas_initial_state(plan_canvas):
    """Verifies initial canvas state without image."""
    assert not plan_canvas.has_image()
    assert plan_canvas._pixmap_item is None


def test_canvas_load_and_clear_image(plan_canvas, test_image_file: Path):
    """Verifies loading and clearing an image."""
    success = plan_canvas.load_image(test_image_file)
    assert success
    assert plan_canvas.has_image()

    plan_canvas.clear_image()
    assert not plan_canvas.has_image()


def test_canvas_zoom_signal(qtbot, plan_canvas, test_image_file: Path):
    """Verifies that fit_in_view and zoom emit zoom_changed signals."""
    plan_canvas.load_image(test_image_file)

    with qtbot.waitSignal(plan_canvas.zoom_changed, timeout=1000):
        plan_canvas.fit_in_view()


def test_workspace_quick_edit_mode_draw_undo_reset(qtbot, test_image_file: Path):
    """Verifies Düzelt mode controls, drawing strokes, undo, and reset inside WorkspacePanel."""
    from PySide6.QtCore import QPoint, Qt
    from floorplan_app.ui.components.workspace_panel import WorkspacePanel

    panel = WorkspacePanel()
    qtbot.addWidget(panel)
    panel.resize(900, 640)
    panel.show()

    assert not panel.btn_mode_edit.isEnabled()
    assert panel.load_plan(test_image_file)
    panel.set_edit_available(True)
    assert panel.btn_mode_edit.isEnabled()

    panel.show_edit_mode()
    assert panel.btn_mode_edit.isChecked()
    assert panel.bar_edit_controls.isVisible()
    assert panel.canvas._edit_mode == "draw"

    emitted = []
    panel.wall_edits_changed.connect(emitted.append)

    vp = panel.canvas.viewport()
    qtbot.mousePress(vp, Qt.MouseButton.LeftButton, pos=QPoint(120, 120))
    qtbot.mouseRelease(vp, Qt.MouseButton.LeftButton, pos=QPoint(120, 120))

    assert len(panel.canvas.get_strokes()) == 1
    assert panel.canvas.get_strokes()[0]["mode"] == "draw"
    assert panel.btn_edit_undo.isEnabled()
    assert panel.btn_edit_reset.isEnabled()
    assert len(emitted) == 1

    # Switch to erase tool and draw another stroke
    panel.btn_tool_erase.click()
    assert panel.canvas._edit_mode == "erase"
    qtbot.mousePress(vp, Qt.MouseButton.LeftButton, pos=QPoint(160, 160))
    qtbot.mouseRelease(vp, Qt.MouseButton.LeftButton, pos=QPoint(160, 160))
    assert len(panel.canvas.get_strokes()) == 2
    assert panel.canvas.get_strokes()[1]["mode"] == "erase"

    # Undo pops last stroke
    panel.btn_edit_undo.click()
    assert len(panel.canvas.get_strokes()) == 1

    # Reset clears all strokes
    panel.btn_edit_reset.click()
    assert len(panel.canvas.get_strokes()) == 0
    assert not panel.btn_edit_undo.isEnabled()

    # Leaving edit mode hides bar and restores pan mode
    panel.show_2d_mode()
    assert not panel.bar_edit_controls.isVisible()
    assert panel.canvas._edit_mode is None
