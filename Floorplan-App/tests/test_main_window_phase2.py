"""Integration tests for Phase 2: File selection, loading, and canvas state transitions."""

from pathlib import Path
import pytest
from PIL import Image

from floorplan_app.ui.main_window import MainWindow


@pytest.fixture
def sample_valid_plan(tmp_path: Path) -> Path:
    plan_path = tmp_path / "apartment_plan.png"
    img = Image.new("RGB", (1000, 750), color=(255, 255, 255))
    img.save(plan_path, "PNG")
    return plan_path


def test_main_window_load_valid_plan(main_window: MainWindow, sample_valid_plan: Path):
    """Verifies complete state transition when a valid plan is loaded."""
    loaded = main_window._handle_file_selected(sample_valid_plan)
    assert loaded is True

    # Left panel metadata & conversion state
    assert main_window.left_panel.val_file.text() == "apartment_plan.png"
    assert "1000 × 750 px" in main_window.left_panel.val_res.text()
    assert main_window.left_panel.convert_btn.isEnabled()
    assert "Plan Verified" in main_window.left_panel.status_val.text()

    # Workspace stacked view transitioned to canvas
    assert main_window.workspace_panel.stack.currentIndex() == 1
    assert main_window.workspace_panel.canvas.has_image()

    # Toolbar reset button enabled
    assert main_window.toolbar.reset_btn.isEnabled()


def test_main_window_reject_invalid_plan(main_window: MainWindow, tmp_path: Path, monkeypatch):
    """Verifies that selecting an invalid plan warns the user and preserves safe state."""
    # Prevent blocking modal dialog in headless test
    from PySide6.QtWidgets import QMessageBox
    monkeypatch.setattr(QMessageBox, "warning", lambda *args, **kwargs: QMessageBox.StandardButton.Ok)

    corrupt_file = tmp_path / "corrupt.png"
    corrupt_file.write_bytes(b"NOT_A_VALID_IMAGE")

    loaded = main_window._handle_file_selected(corrupt_file)
    assert loaded is False

    # Conversion button must remain disabled
    assert not main_window.left_panel.convert_btn.isEnabled()
    assert "Validation Failed" in main_window.left_panel.status_val.text()
    assert main_window.workspace_panel.stack.currentIndex() == 0
