"""Central workspace panel with mode bar and interactive 2D plan canvas."""

from pathlib import Path

from PySide6.QtCore import Qt, Signal
from PySide6.QtGui import QDragEnterEvent, QDropEvent
from PySide6.QtWidgets import (
    QFrame,
    QHBoxLayout,
    QLabel,
    QPushButton,
    QSizePolicy,
    QStackedWidget,
    QVBoxLayout,
    QWidget,
)

from floorplan_app.core.config import SUPPORTED_IMAGE_EXTENSIONS, WORKSPACE_MIN_WIDTH
from floorplan_app.core.theme import Spacing
from floorplan_app.ui.components.plan_canvas import PlanCanvas


class WorkspacePanel(QFrame):
    """Central view area hosting the 2D interactive canvas and pending 3D view placeholder."""

    file_dropped = Signal(Path)
    zoom_changed = Signal(float)

    def __init__(self, parent: QWidget | None = None) -> None:
        super().__init__(parent)
        self.setObjectName("WorkspaceFrame")
        self.setMinimumWidth(WORKSPACE_MIN_WIDTH)
        self.setSizePolicy(QSizePolicy.Policy.Expanding, QSizePolicy.Policy.Expanding)
        self.setAcceptDrops(True)

        self._setup_ui()

    def _setup_ui(self) -> None:
        main_layout = QVBoxLayout(self)
        main_layout.setContentsMargins(0, 0, 0, 0)
        main_layout.setSpacing(0)

        # 1. Mode Bar (Top of Workspace)
        mode_bar = QFrame(self)
        mode_bar.setObjectName("WorkspaceModeBar")
        mode_bar.setFixedHeight(38)
        mode_bar.setStyleSheet("background-color: #F8F9FA; border-bottom: 1px solid #CBD5E1;")
        mode_layout = QHBoxLayout(mode_bar)
        mode_layout.setContentsMargins(Spacing.SM, Spacing.XS, Spacing.SM, Spacing.XS)
        mode_layout.setSpacing(Spacing.SM)

        self.btn_mode_2d = QPushButton("2D Floor Plan", mode_bar)
        self.btn_mode_2d.setCheckable(True)
        self.btn_mode_2d.setChecked(True)
        mode_layout.addWidget(self.btn_mode_2d)

        self.btn_mode_3d = QPushButton("3D View (Pending Conversion)", mode_bar)
        self.btn_mode_3d.setEnabled(False)  # Explicitly pending
        mode_layout.addWidget(self.btn_mode_3d)

        mode_layout.addStretch()

        self.viewport_badge = QLabel("Scale: 100% | Mode: 2D Plan", mode_bar)
        self.viewport_badge.setObjectName("MutedLabel")
        mode_layout.addWidget(self.viewport_badge)

        main_layout.addWidget(mode_bar, stretch=0)

        # 2. Stacked View Area (Empty State vs. 2D Interactive Canvas)
        self.stack = QStackedWidget(self)

        # Page 0: Empty State
        empty_container = QWidget(self.stack)
        empty_layout = QVBoxLayout(empty_container)
        empty_layout.setContentsMargins(Spacing.XL, Spacing.XL, Spacing.XL, Spacing.XL)
        empty_layout.setAlignment(Qt.AlignmentFlag.AlignCenter)

        empty_box = QFrame(empty_container)
        empty_box.setObjectName("EmptyStateContainer")
        empty_box.setMaximumWidth(520)
        box_layout = QVBoxLayout(empty_box)
        box_layout.setContentsMargins(Spacing.XL, Spacing.XL, Spacing.XL, Spacing.XL)
        box_layout.setSpacing(Spacing.SM)
        box_layout.setAlignment(Qt.AlignmentFlag.AlignCenter)

        title = QLabel("Workspace Ready", empty_box)
        title.setObjectName("SectionHeader")
        title.setAlignment(Qt.AlignmentFlag.AlignCenter)
        box_layout.addWidget(title)

        description = QLabel(
            "Select or drop a 2D floor-plan image to inspect.\n"
            "The plan will be displayed here with pan and zoom capabilities.",
            empty_box,
        )
        description.setObjectName("MutedLabel")
        description.setAlignment(Qt.AlignmentFlag.AlignCenter)
        box_layout.addWidget(description)

        empty_layout.addWidget(empty_box)
        self.stack.addWidget(empty_container)

        # Page 1: 2D Plan Canvas
        self.canvas = PlanCanvas(self.stack)
        self.canvas.zoom_changed.connect(self._on_canvas_zoom_changed)
        self.canvas.file_dropped.connect(self.file_dropped.emit)
        self.stack.addWidget(self.canvas)

        main_layout.addWidget(self.stack, stretch=1)

    def load_plan(self, file_path: Path) -> bool:
        """Loads plan image into the canvas and displays the canvas view."""
        self.stack.setCurrentIndex(1)
        success = self.canvas.load_image(file_path)
        if not success:
            self.stack.setCurrentIndex(0)
            return False
        self.canvas.fit_in_view()
        return True

    def clear_plan(self) -> None:
        """Clears active plan and returns to empty state."""
        self.canvas.clear_image()
        self.stack.setCurrentIndex(0)
        self.viewport_badge.setText("Scale: 100% | Mode: 2D Plan")

    def fit_view(self) -> None:
        """Fits current plan to the visible canvas."""
        if self.stack.currentIndex() == 1:
            self.canvas.fit_in_view()

    def _on_canvas_zoom_changed(self, zoom: float) -> None:
        percent = int(zoom * 100)
        self.viewport_badge.setText(f"Scale: {percent}% | Mode: 2D Plan")
        self.zoom_changed.emit(zoom)

    def dragEnterEvent(self, event: QDragEnterEvent) -> None:
        if event.mimeData().hasUrls():
            urls = event.mimeData().urls()
            if urls:
                path = Path(urls[0].toLocalFile())
                if path.suffix.lower() in SUPPORTED_IMAGE_EXTENSIONS:
                    event.acceptProposedAction()
                    return
        event.ignore()

    def dragMoveEvent(self, event) -> None:
        if event.mimeData().hasUrls():
            event.acceptProposedAction()
        else:
            event.ignore()

    def dropEvent(self, event: QDropEvent) -> None:
        urls = event.mimeData().urls()
        if urls:
            path = Path(urls[0].toLocalFile())
            if path.suffix.lower() in SUPPORTED_IMAGE_EXTENSIONS:
                event.acceptProposedAction()
                self.file_dropped.emit(path)
                return
        event.ignore()
