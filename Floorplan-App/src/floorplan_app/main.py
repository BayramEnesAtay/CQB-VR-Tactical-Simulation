"""Application entry point."""

import sys

from PySide6.QtWidgets import QApplication

from floorplan_app.core.config import APP_NAME, APP_ORG, APP_VERSION
from floorplan_app.core.logger import setup_logger
from floorplan_app.ui.main_window import MainWindow

logger = setup_logger("floorplan_app")


def main() -> int:
    """Entry point for the floorplan desktop application."""
    logger.info(f"Starting {APP_NAME} v{APP_VERSION}...")

    # Enable High DPI pixmaps if needed
    QApplication.setApplicationName(APP_NAME)
    QApplication.setOrganizationName(APP_ORG)
    QApplication.setApplicationVersion(APP_VERSION)

    app = QApplication(sys.argv)

    window = MainWindow()
    window.show()

    logger.info("Application event loop started.")
    return app.exec()


if __name__ == "__main__":
    sys.exit(main())
