"""Tests for Phase 1: Main window layout, components, and initial states."""

import pytest
from PySide6.QtCore import Qt

from floorplan_app.core.config import (
    APP_NAME,
    LEFT_PANEL_MIN_WIDTH,
    RIGHT_PANEL_MIN_WIDTH,
    WINDOW_MIN_HEIGHT,
    WINDOW_MIN_WIDTH,
    WORKSPACE_MIN_WIDTH,
)


def test_main_window_initialization(main_window):
    """Verifies that the main window initializes with appropriate title and dimensions."""
    assert main_window.windowTitle() == APP_NAME
    assert main_window.minimumWidth() >= WINDOW_MIN_WIDTH
    assert main_window.minimumHeight() >= WINDOW_MIN_HEIGHT
    assert main_window.isVisible()


def test_splitter_and_panel_hierarchy(main_window):
    """Verifies that the central splitter contains the three required panels."""
    splitter = main_window.splitter
    assert splitter is not None
    assert splitter.orientation() == Qt.Orientation.Horizontal
    assert not splitter.childrenCollapsible()
    assert splitter.count() == 3

    # Check panel instances
    assert main_window.left_panel is not None
    assert main_window.workspace_panel is not None
    assert main_window.right_panel is not None

    # Check minimum widths
    assert main_window.left_panel.minimumWidth() == LEFT_PANEL_MIN_WIDTH
    assert main_window.workspace_panel.minimumWidth() == WORKSPACE_MIN_WIDTH
    assert main_window.right_panel.minimumWidth() == RIGHT_PANEL_MIN_WIDTH


def test_left_panel_initial_state(main_window):
    """Verifies that left panel actions are appropriately constrained initially."""
    left = main_window.left_panel
    assert left.select_btn.isEnabled()
    # Conversion should be disabled until a valid plan is selected
    assert not left.convert_btn.isEnabled()
    assert left.val_file.text() == "None loaded"
    assert "Awaiting Input" in left.status_val.text()


def test_workspace_panel_initial_state(main_window):
    """Verifies that the workspace displays the 2D mode and pending 3D state."""
    workspace = main_window.workspace_panel
    assert workspace.btn_mode_2d.isChecked()
    # 3D view must be disabled in Phase 1 (no fake 3D viewer)
    assert not workspace.btn_mode_3d.isEnabled()


def test_right_panel_initial_state(main_window):
    """Verifies that output export actions are disabled initially."""
    right = main_window.right_panel
    assert right.output_list.count() == 0
    assert not right.btn_open_folder.isEnabled()
    assert not right.btn_export.isEnabled()
    assert right.btn_change_dest.isEnabled()


def test_status_bar_initial_state(main_window):
    """Verifies status bar initialization and messages."""
    status_bar = main_window.status_bar
    assert "Application Ready" in status_bar.status_message.text()
    assert "Engine: Idle" in status_bar.engine_status.text()
    assert not status_bar.progress_bar.isVisible()


def test_toolbar_signal_handling(qtbot, main_window, monkeypatch):
    """Verifies toolbar signal handling without blocking on modal dialog."""
    from PySide6.QtWidgets import QFileDialog
    monkeypatch.setattr(QFileDialog, "getOpenFileName", lambda *args, **kwargs: ("", ""))

    with qtbot.waitSignal(main_window.toolbar.open_image_requested, timeout=1000):
        main_window.toolbar.open_btn.click()
