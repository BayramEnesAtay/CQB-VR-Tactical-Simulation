"""Compact application header and toolbar."""

from PySide6.QtCore import Signal, Qt
from PySide6.QtWidgets import (
    QHBoxLayout,
    QLabel,
    QPushButton,
    QSizePolicy,
    QToolBar,
    QWidget,
    QComboBox,
)

from floorplan_app.core.config import APP_NAME, APP_VERSION
from floorplan_app.core.theme import Spacing


class HeaderToolbar(QToolBar):
    """Compact application toolbar with branding and quick actions."""

    open_image_requested = Signal()
    reset_view_requested = Signal()
    theme_changed = Signal(str)
    save_requested = Signal()

    def __init__(self, parent: QWidget | None = None) -> None:
        super().__init__(parent)
        self.setMovable(False)
        self.setObjectName('ApplicationHeader')
        self.setFloatable(False)
        self.setContextMenuPolicy(Qt.ContextMenuPolicy.PreventContextMenu)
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

        # Quick Actions
        self.open_btn = QPushButton("Plan aç", container)
        self.open_btn.clicked.connect(self.open_image_requested.emit)
        layout.addWidget(self.open_btn)

        self.reset_btn = QPushButton("Görünüme sığdır", container)
        self.reset_btn.setEnabled(False)  # Disabled until a file is loaded
        self.reset_btn.clicked.connect(self.reset_view_requested.emit)
        layout.addWidget(self.reset_btn)

        # Spacer to push any right-side items
        spacer = QWidget(container)
        spacer.setSizePolicy(QSizePolicy.Policy.Expanding, QSizePolicy.Policy.Preferred)
        layout.addWidget(spacer)
        self.save_btn = QPushButton('Kaydet', container)
        self.save_btn.setObjectName('PrimaryButton')
        self.save_btn.clicked.connect(self.save_requested.emit)
        self.save_btn.hide()
        layout.addWidget(self.save_btn)
        self.theme_combo = QComboBox(container)
        self.theme_combo.setAccessibleName('Görünüm teması')
        self.theme_combo.addItem('Açık tema', 'light')
        self.theme_combo.addItem('Koyu tema', 'dark')
        self.theme_combo.currentIndexChanged.connect(lambda: self.theme_changed.emit(self.theme_combo.currentData()))
        layout.addWidget(self.theme_combo)

        self.addWidget(container)
