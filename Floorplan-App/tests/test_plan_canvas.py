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
