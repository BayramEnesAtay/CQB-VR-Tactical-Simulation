"""Bottom status bar with application state and engine indicators."""

from PySide6.QtWidgets import (
    QLabel,
    QProgressBar,
    QStatusBar,
    QWidget,
)


class AppStatusBar(QStatusBar):
    """Clean, engineering-focused status bar."""

    def __init__(self, parent: QWidget | None = None) -> None:
        super().__init__(parent)
        self._setup_ui()

    def _setup_ui(self) -> None:
        # Main status message on the left
        self.status_message = QLabel("Application Ready", self)
        self.status_message.setObjectName("StatusLabel")
        self.addWidget(self.status_message, stretch=1)

        # Progress bar (hidden by default when idle)
        self.progress_bar = QProgressBar(self)
        self.progress_bar.setVisible(False)
        self.addPermanentWidget(self.progress_bar)

        # Pipeline Engine State indicator
        self.engine_status = QLabel("Engine: Idle", self)
        self.engine_status.setObjectName("StatusLabel")
        self.addPermanentWidget(self.engine_status)

        # Viewport zoom indicator
        self.zoom_status = QLabel("Scale: 100%", self)
        self.zoom_status.setObjectName("MutedLabel")
        self.addPermanentWidget(self.zoom_status)

    def set_message(self, message: str) -> None:
        """Updates the primary status message."""
        self.status_message.setText(message)

    def set_engine_state(self, state: str) -> None:
        """Updates the engine status label."""
        self.engine_status.setText(f"Engine: {state}")

    def set_progress(self, percent: int, visible: bool = True) -> None:
        """Updates and displays progress percentage."""
        self.progress_bar.setVisible(visible)
        self.progress_bar.setValue(percent)

    def hide_progress(self) -> None:
        """Hides the progress indicator."""
        self.progress_bar.setVisible(False)
        self.progress_bar.setValue(0)
