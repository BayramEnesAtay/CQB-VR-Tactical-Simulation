"""Test configuration and fixtures."""

import os
import pytest

# Ensure headless offscreen platform for test runs
os.environ["QT_QPA_PLATFORM"] = "offscreen"


@pytest.fixture
def main_window(qtbot):
    """Fixture providing an initialized and shown MainWindow."""
    from floorplan_app.ui.main_window import MainWindow

    window = MainWindow()
    qtbot.addWidget(window)
    window.show()
    return window
