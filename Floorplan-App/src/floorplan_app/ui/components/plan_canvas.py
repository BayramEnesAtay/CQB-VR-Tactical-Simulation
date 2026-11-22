"""Interactive 2D floor-plan graphics canvas with pan and zoom."""

from pathlib import Path

from PySide6.QtCore import Qt, Signal
from PySide6.QtGui import QColor, QDragEnterEvent, QDropEvent, QPainter, QPixmap
from PySide6.QtWidgets import (
    QGraphicsPixmapItem,
    QGraphicsScene,
    QGraphicsView,
    QWidget,
)

from floorplan_app.core.config import SUPPORTED_IMAGE_EXTENSIONS
from floorplan_app.core.logger import setup_logger

logger = setup_logger(__name__)


class PlanCanvas(QGraphicsView):
    """High-performance 2D plan viewer supporting panning, smooth zooming, and drag-and-drop."""

    zoom_changed = Signal(float)       # Emits zoom level (e.g., 1.25 for 125%)
    file_dropped = Signal(Path)        # Emits path when a valid image file is dropped onto canvas

    MIN_ZOOM: float = 0.05             # 5%
    MAX_ZOOM: float = 20.0             # 2000%
    ZOOM_FACTOR: float = 1.15          # Step factor per scroll notch

    def __init__(self, parent: QWidget | None = None) -> None:
        super().__init__(parent)
        self._scene = QGraphicsScene(self)
        self.setScene(self._scene)

        self._pixmap_item: QGraphicsPixmapItem | None = None
        self._current_zoom: float = 1.0

        self._setup_view_properties()

    def _setup_view_properties(self) -> None:
        """Configures graphics view rendering and interaction flags."""
        self.setRenderHint(QPainter.RenderHint.Antialiasing, True)
        self.setRenderHint(QPainter.RenderHint.SmoothPixmapTransform, True)
        self.setDragMode(QGraphicsView.DragMode.ScrollHandDrag)
        self.setTransformationAnchor(QGraphicsView.ViewportAnchor.AnchorUnderMouse)
        self.setResizeAnchor(QGraphicsView.ViewportAnchor.AnchorViewCenter)
        self.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAsNeeded)
        self.setVerticalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAsNeeded)

        # Style canvas background as a clean architectural drafting surface
        self.setBackgroundBrush(QColor("#FFFFFF"))
        self.setFrameShape(QGraphicsView.Shape.NoFrame)
        self.setAcceptDrops(True)

    def load_image(self, file_path: Path) -> bool:
        """Loads and displays the image on the graphics scene."""
        pixmap = QPixmap(str(file_path))
        if pixmap.isNull():
            logger.warning(f"Failed to create QPixmap from: {file_path}")
            return False

        self._scene.clear()
        self._pixmap_item = self._scene.addPixmap(pixmap)
        self._scene.setSceneRect(self._pixmap_item.boundingRect())

        # Reset transformation and fit initial view
        self.resetTransform()
        self._current_zoom = 1.0
        self.fit_in_view()
        logger.info(f"Loaded image into canvas: {file_path.name} ({pixmap.width()}x{pixmap.height()})")
        return True

    def clear_image(self) -> None:
        """Clears the active image from the canvas."""
        self._scene.clear()
        self._pixmap_item = None
        self.resetTransform()
        self._current_zoom = 1.0
        self.zoom_changed.emit(self._current_zoom)

    def set_theme(self, colors):
        self.setBackgroundBrush(QColor(colors.BG_SUBTLE))
        self.viewport().update()

    def has_image(self) -> bool:
        """Checks if a valid image is currently loaded."""
        return self._pixmap_item is not None and not self._pixmap_item.pixmap().isNull()

    def fit_in_view(self) -> None:
        """Fits the loaded plan within the current viewport preserving aspect ratio."""
        if not self.has_image():
            return

        # If viewport has not been laid out yet, defer until geometry is ready
        if self.viewport().width() <= 10 or self.viewport().height() <= 10:
            from PySide6.QtCore import QTimer
            QTimer.singleShot(10, self.fit_in_view)
            return

        self.resetTransform()
        self.fitInView(self._pixmap_item, Qt.AspectRatioMode.KeepAspectRatio)

        # Calculate current scale relative to original image dimensions
        view_scale = self.transform().m11()
        self._current_zoom = max(self.MIN_ZOOM, min(self.MAX_ZOOM, view_scale))
        self.zoom_changed.emit(self._current_zoom)

    def wheelEvent(self, event) -> None:
        """Smoothly zooms in/out centered around the mouse pointer."""
        if not self.has_image():
            super().wheelEvent(event)
            return

        angle = event.angleDelta().y()
        if angle == 0:
            return

        factor = self.ZOOM_FACTOR if angle > 0 else (1.0 / self.ZOOM_FACTOR)
        new_zoom = self._current_zoom * factor

        if self.MIN_ZOOM <= new_zoom <= self.MAX_ZOOM:
            self._current_zoom = new_zoom
            self.scale(factor, factor)
            self.zoom_changed.emit(self._current_zoom)

        event.accept()

    def dragEnterEvent(self, event: QDragEnterEvent) -> None:
        """Accepts drag events containing supported image files."""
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
        """Handles dropped file onto canvas."""
        urls = event.mimeData().urls()
        if urls:
            path = Path(urls[0].toLocalFile())
            if path.suffix.lower() in SUPPORTED_IMAGE_EXTENSIONS:
                event.acceptProposedAction()
                self.file_dropped.emit(path)
                return
        event.ignore()
