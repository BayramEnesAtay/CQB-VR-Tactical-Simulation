"""Full integration tests for Phase 3: Asynchronous conversion flow, outputs, and export."""

from pathlib import Path
import pytest
from PIL import Image
from PySide6.QtWidgets import QFileDialog, QMessageBox

from floorplan_app.services.pipeline.mock import MockPipelineAdapter
from floorplan_app.ui.main_window import MainWindow


@pytest.fixture
def fast_main_window(qtbot, tmp_path: Path) -> MainWindow:
    """Provides a MainWindow configured with a fast mock adapter for testing."""
    adapter = MockPipelineAdapter(step_delay=0.02)
    window = MainWindow(adapter=adapter)
    qtbot.addWidget(window)
    window.resize(1280, 800)
    window.show()

    # Set custom destination path to avoid polluting project directory during tests
    dest = tmp_path / "test_outputs"
    window.right_panel.set_destination_path(dest)
    return window


@pytest.fixture
def valid_plan_image(tmp_path: Path) -> Path:
    img_path = tmp_path / "apartment.png"
    img = Image.new("RGB", (800, 600), color=(255, 255, 255))
    img.save(img_path, "PNG")
    return img_path


def test_complete_conversion_flow(qtbot, fast_main_window: MainWindow, valid_plan_image: Path):
    """Verifies complete end-to-end flow: load plan, run conversion, list outputs, and enable export."""
    window = fast_main_window

    # 1. Load Plan
    loaded = window._handle_file_selected(valid_plan_image)
    assert loaded is True
    assert window.left_panel.convert_btn.isEnabled()
    assert window.right_panel.output_list.count() == 0

    # 2. Start Conversion
    window._on_start_conversion()
    assert window.left_panel.convert_btn.text() == "Converting..."
    assert window.left_panel.cancel_btn.isVisible()
    assert not window.left_panel.select_btn.isEnabled()

    # 3. Wait for background thread completion
    qtbot.waitUntil(lambda: window._current_worker is None, timeout=5000)

    # 4. Verify Success State & Outputs
    assert "Completed" in window.left_panel.status_val.text()
    assert window.left_panel.convert_btn.isEnabled()
    assert not window.left_panel.cancel_btn.isVisible()

    # Right panel populated
    assert window.right_panel.output_list.count() == 3
    assert window.right_panel.btn_open_folder.isEnabled()
    assert window.right_panel.btn_export.isEnabled()
    assert len(window.right_panel.get_output_files()) == 3

    # Status bar reflects completion
    assert "Conversion complete" in window.status_bar.status_message.text()
    assert window.status_bar.engine_status.text() == "Engine: Idle"


def test_conversion_cancellation_flow(qtbot, fast_main_window: MainWindow, valid_plan_image: Path):
    """Verifies that user can cancel an in-progress conversion job."""
    window = fast_main_window
    window._handle_file_selected(valid_plan_image)

    # Use slower adapter to guarantee cancellation window
    window._adapter = MockPipelineAdapter(step_delay=0.1)

    window._on_start_conversion()
    assert window._current_worker is not None
    assert not window.right_panel.btn_export.isEnabled()
    assert not window.toolbar.open_btn.isEnabled()
    assert window._handle_file_selected(valid_plan_image) is False

    # Cancel immediately
    window.left_panel.cancel_btn.click()

    # Wait for cancellation handling
    qtbot.waitUntil(lambda: window._current_worker is None, timeout=5000)

    assert "Cancelled" in window.left_panel.status_val.text()
    assert window.right_panel.output_list.count() == 0
    assert not window.right_panel.btn_export.isEnabled()


def test_rebuild_guards_export_and_input(fast_main_window, valid_plan_image, tmp_path, monkeypatch):
    window = fast_main_window
    assert window._handle_file_selected(valid_plan_image)
    output = tmp_path / "scene.json"
    output.write_text("{}")
    window.right_panel.set_output_files([output])
    window._rebuild_in_flight = True
    window._set_output_busy(True)
    monkeypatch.setattr(QFileDialog, "getExistingDirectory", lambda *args: pytest.fail("export during rebuild"))
    assert not window.right_panel.btn_export.isEnabled()
    assert not window.right_panel.btn_open_folder.isEnabled()
    assert not window._handle_file_selected(valid_plan_image)
    window._on_export_requested()
    window._rebuild_in_flight = False
    window._set_output_busy(False)
    assert window.right_panel.btn_export.isEnabled()


def test_export_action_flow(qtbot, fast_main_window: MainWindow, valid_plan_image: Path, tmp_path: Path, monkeypatch):
    """Verifies that Export All copies generated files to user-chosen destination."""
    window = fast_main_window
    window._handle_file_selected(valid_plan_image)
    window._on_start_conversion()
    qtbot.waitUntil(lambda: window._current_worker is None, timeout=5000)

    # Mock directory picker and message box to prevent modal freeze
    export_target = tmp_path / "final_export"
    monkeypatch.setattr(QFileDialog, "getExistingDirectory", lambda *args, **kwargs: str(export_target))
    monkeypatch.setattr(QMessageBox, "information", lambda *args, **kwargs: QMessageBox.StandardButton.Ok)

    window.right_panel.btn_export.click()

    assert export_target.exists()
    exported_files = list(export_target.iterdir())
    assert len(exported_files) == 3
    assert any(f.suffix == ".obj" for f in exported_files)
    assert any(f.suffix == ".png" for f in exported_files)
    assert any(f.suffix == ".json" for f in exported_files)
