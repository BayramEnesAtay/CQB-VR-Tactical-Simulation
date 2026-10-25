"""Compact application header and toolbar."""

from PySide6.QtCore import Signal
from PySide6.QtWidgets import (
    QFrame,
    QHBoxLayout,
    QLabel,
    QPushButton,
    QSizePolicy,
    QToolBar,
    QWidget,
)

from floorplan_app.core.config import APP_NAME, APP_VERSION
from floorplan_app.core.theme import Spacing


class HeaderToolbar(QToolBar):
    """Compact application toolbar with branding and quick actions."""

    open_image_requested = Signal()
    reset_view_requested = Signal()

    def __init__(self, parent: QWidget | None = None) -> None:
        super().__init__(parent)
        self.setMovable(False)
        self.setFloatable(False)
        self._setup_ui()

    def _setup_ui(self) -> None:
        container = QWidget(self)
        layout = QHBoxLayout(container)
        layout.setContentsMargins(Spacing.SM, Spacing.XS, Spacing.SM, Spacing.XS)
        layout.setSpacing(Spacing.MD)

        # Branding
        title_label = QLabel(APP_NAME, container)
        title_label.setObjectName("HeaderTitle")
        layout.addWidget(title_label)

        version_badge = QLabel(f"v{APP_VERSION}", container)
        version_badge.setObjectName("MutedLabel")
        layout.addWidget(version_badge)

        # Divider line
        divider = QFrame(container)
        divider.setFrameShape(QFrame.Shape.VLine)
        divider.setFrameShadow(QFrame.Shadow.Plain)
        divider.setStyleSheet("color: #CBD5E1;")
        layout.addWidget(divider)

        # Quick Actions
        self.open_btn = QPushButton("Open Floor Plan...", container)
        self.open_btn.clicked.connect(self.open_image_requested.emit)
        layout.addWidget(self.open_btn)

        self.reset_btn = QPushButton("Reset View", container)
        self.reset_btn.setEnabled(False)  # Disabled until a file is loaded
        self.reset_btn.clicked.connect(self.reset_view_requested.emit)
        layout.addWidget(self.reset_btn)

        # Spacer to push any right-side items
        spacer = QWidget(container)
        spacer.setSizePolicy(QSizePolicy.Policy.Expanding, QSizePolicy.Policy.Preferred)
        layout.addWidget(spacer)

        self.addWidget(container)
