"""Interactive 2D floor-plan graphics canvas with pan, zoom, and quick wall editing."""

from pathlib import Path

from PySide6.QtCore import QPointF, Qt, Signal
from PySide6.QtGui import QBrush, QColor, QDragEnterEvent, QDropEvent, QPainter, QPainterPath, QPen, QPixmap
from PySide6.QtWidgets import (
    QGraphicsEllipseItem,
    QGraphicsPathItem,
    QGraphicsPixmapItem,
    QGraphicsScene,
    QGraphicsView,
    QWidget,
)

from floorplan_app.core.config import SUPPORTED_IMAGE_EXTENSIONS
from floorplan_app.core.logger import setup_logger

logger = setup_logger(__name__)


class PlanCanvas(QGraphicsView):
    """High-performance 2D plan viewer supporting pan, zoom, drag-and-drop, and wall brush edits."""

    zoom_changed = Signal(float)       # Emits zoom level (e.g., 1.25 for 125%)
    file_dropped = Signal(Path)        # Emits path when a valid image file is dropped onto canvas
    strokes_changed = Signal(list)     # Emits full ordered list of draw/erase wall strokes

    MIN_ZOOM: float = 0.05             # 5%
    MAX_ZOOM: float = 20.0             # 2000%
    ZOOM_FACTOR: float = 1.15          # Step factor per scroll notch

    def __init__(self, parent: QWidget | None = None) -> None:
        super().__init__(parent)
        self._scene = QGraphicsScene(self)
        self.setScene(self._scene)

        self._pixmap_item: QGraphicsPixmapItem | None = None
        self._current_zoom: float = 1.0

        # Opt-in quick wall edit mode (None = pan/view, "draw" = add wall, "erase" = remove wall)
        self._edit_mode: str | None = None
        self._brush_radius: int = 8
        self._strokes: list[dict] = []
        self._active_points: list[list[float]] = []
        self._active_path_item: QGraphicsPathItem | None = None
        self._pending_items: list[QGraphicsPathItem] = []
        self._cursor_ring: QGraphicsEllipseItem | None = None
        self._panning_in_edit: bool = False
        self._last_pan_pos = None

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
        self.setMouseTracking(True)

        self.setBackgroundBrush(QColor("#FFFFFF"))
        self.setFrameShape(QGraphicsView.Shape.NoFrame)
        self.setAcceptDrops(True)

    def load_image(self, file_path: Path) -> bool:
        """Loads and displays the image on the graphics scene, resetting view and transient overlays."""
        pixmap = QPixmap(str(file_path))
        if pixmap.isNull():
            logger.warning(f"Failed to create QPixmap from: {file_path}")
            return False

        self._clear_scene_items()
        self._pixmap_item = self._scene.addPixmap(pixmap)
        self._scene.setSceneRect(self._pixmap_item.boundingRect())
        self._ensure_cursor_ring()

        self.resetTransform()
        self._current_zoom = 1.0
        self.fit_in_view()
        logger.info(f"Loaded image into canvas: {file_path.name} ({pixmap.width()}x{pixmap.height()})")
        return True

    def refresh_image(self, file_path: Path) -> bool:
        """Updates the displayed pixmap in-place without changing zoom or pan, clearing temporary strokes."""
        if not self.has_image():
            return self.load_image(file_path)
        pixmap = QPixmap(str(file_path))
        if pixmap.isNull():
            return False
        assert self._pixmap_item is not None
        self._pixmap_item.setPixmap(pixmap)
        self._clear_pending_stroke_items()
        return True

    def _clear_scene_items(self) -> None:
        self._active_path_item = None
        self._pending_items.clear()
        self._cursor_ring = None
        self._scene.clear()

    def _clear_pending_stroke_items(self) -> None:
        for item in self._pending_items:
            if item.scene() is self._scene:
                self._scene.removeItem(item)
        self._pending_items.clear()

    def clear_image(self) -> None:
        """Clears the active image from the canvas."""
        self._strokes.clear()
        self._active_points.clear()
        self._clear_scene_items()
        self._pixmap_item = None
        self.resetTransform()
        self._current_zoom = 1.0
        self.zoom_changed.emit(self._current_zoom)

    def set_theme(self, colors) -> None:
        self.setBackgroundBrush(QColor(colors.BG_SUBTLE))
        self.viewport().update()

    def has_image(self) -> bool:
        """Checks if a valid image is currently loaded."""
        return self._pixmap_item is not None and not self._pixmap_item.pixmap().isNull()

    # Quick Wall Edit Controls
    def set_edit_mode(self, mode: str | None) -> None:
        """Switches between view/pan (None), wall draw ('draw'), and wall erase ('erase')."""
        self._edit_mode = mode if mode in ("draw", "erase") else None
        self._active_points.clear()
        if self._active_path_item is not None and self._active_path_item.scene() is self._scene:
            self._scene.removeItem(self._active_path_item)
        self._active_path_item = None
        self._panning_in_edit = False

        if self._edit_mode is None:
            self.setDragMode(QGraphicsView.DragMode.ScrollHandDrag)
            self.viewport().unsetCursor()
            if self._cursor_ring is not None:
                self._cursor_ring.setVisible(False)
        else:
            self.setDragMode(QGraphicsView.DragMode.NoDrag)
            self.viewport().setCursor(Qt.CursorShape.CrossCursor)
            self._ensure_cursor_ring()
            self._update_cursor_ring_style()

    def set_brush_radius(self, radius: int) -> None:
        self._brush_radius = max(1, min(40, int(radius)))
        self._update_cursor_ring_style()

    def get_strokes(self) -> list[dict]:
        return list(self._strokes)

    def reset_strokes(self, emit_signal: bool = True) -> None:
        self._strokes.clear()
        self._clear_pending_stroke_items()
        if emit_signal:
            self.strokes_changed.emit(self.get_strokes())

    def undo_stroke(self) -> bool:
        if not self._strokes:
            return False
        self._strokes.pop()
        if self._pending_items:
            item = self._pending_items.pop()
            if item.scene() is self._scene:
                self._scene.removeItem(item)
        self.strokes_changed.emit(self.get_strokes())
        return True

    def _ensure_cursor_ring(self) -> None:
        if self._cursor_ring is None:
            ring = QGraphicsEllipseItem()
            ring.setZValue(100)
            ring.setVisible(False)
            self._scene.addItem(ring)
            self._cursor_ring = ring
            self._update_cursor_ring_style()

    def _update_cursor_ring_style(self) -> None:
        if self._cursor_ring is None:
            return
        color = QColor(42, 168, 72) if self._edit_mode == "draw" else QColor(220, 68, 55)
        pen = QPen(color, 1.2)
        pen.setCosmetic(True)
        fill = QColor(color)
        fill.setAlpha(45)
        self._cursor_ring.setPen(pen)
        self._cursor_ring.setBrush(QBrush(fill))

    def _stroke_pen(self, mode: str, radius: int) -> QPen:
        color = QColor(46, 178, 78, 175) if mode == "draw" else QColor(230, 74, 60, 175)
        pen = QPen(color, radius * 2.0, Qt.PenStyle.SolidLine, Qt.PenCapStyle.RoundCap, Qt.PenJoinStyle.RoundJoin)
        return pen

    def _clamp_to_image(self, pos: QPointF) -> QPointF:
        if self._pixmap_item is None:
            return pos
        rect = self._pixmap_item.boundingRect()
        return QPointF(
            max(rect.left(), min(rect.right(), pos.x())),
            max(rect.top(), min(rect.bottom(), pos.y())),
        )

    def fit_in_view(self) -> None:
        """Fits the loaded plan within the current viewport preserving aspect ratio."""
        if not self.has_image():
            return

        if self.viewport().width() <= 10 or self.viewport().height() <= 10:
            from PySide6.QtCore import QTimer
            QTimer.singleShot(10, self.fit_in_view)
            return

        self.resetTransform()
        self.fitInView(self._pixmap_item, Qt.AspectRatioMode.KeepAspectRatio)

        view_scale = self.transform().m11()
        self._current_zoom = max(self.MIN_ZOOM, min(self.MAX_ZOOM, view_scale))
        self.zoom_changed.emit(self._current_zoom)

    def mousePressEvent(self, event) -> None:
        if self._edit_mode is not None and self.has_image():
            if event.button() == Qt.MouseButton.LeftButton:
                scene_pt = self._clamp_to_image(self.mapToScene(event.position().toPoint()))
                self._active_points = [[float(scene_pt.x()), float(scene_pt.y())]]
                path = QPainterPath(scene_pt)
                # Tiny offset ensures single-click dots render with round caps.
                path.lineTo(scene_pt.x() + 0.01, scene_pt.y())
                item = self._scene.addPath(path, self._stroke_pen(self._edit_mode, self._brush_radius))
                item.setZValue(50)
                self._active_path_item = item
                event.accept()
                return
            if event.button() in (Qt.MouseButton.RightButton, Qt.MouseButton.MiddleButton):
                self._panning_in_edit = True
                self._last_pan_pos = event.position()
                self.viewport().setCursor(Qt.CursorShape.ClosedHandCursor)
                event.accept()
                return
        super().mousePressEvent(event)

    def mouseMoveEvent(self, event) -> None:
        if self._edit_mode is not None and self.has_image():
            scene_pt = self._clamp_to_image(self.mapToScene(event.position().toPoint()))
            if self._cursor_ring is not None:
                r = float(self._brush_radius)
                self._cursor_ring.setRect(scene_pt.x() - r, scene_pt.y() - r, r * 2.0, r * 2.0)
                self._cursor_ring.setVisible(True)

            if self._panning_in_edit and self._last_pan_pos is not None:
                delta = event.position() - self._last_pan_pos
                self._last_pan_pos = event.position()
                self.horizontalScrollBar().setValue(self.horizontalScrollBar().value() - int(delta.x()))
                self.verticalScrollBar().setValue(self.verticalScrollBar().value() - int(delta.y()))
                event.accept()
                return

            if self._active_path_item is not None and self._active_points:
                last_x, last_y = self._active_points[-1]
                if (scene_pt.x() - last_x) ** 2 + (scene_pt.y() - last_y) ** 2 >= 1.0:
                    self._active_points.append([float(scene_pt.x()), float(scene_pt.y())])
                    path = self._active_path_item.path()
                    path.lineTo(scene_pt)
                    self._active_path_item.setPath(path)
                event.accept()
                return
        super().mouseMoveEvent(event)

    def mouseReleaseEvent(self, event) -> None:
        if self._edit_mode is not None and self.has_image():
            if self._panning_in_edit and event.button() in (Qt.MouseButton.RightButton, Qt.MouseButton.MiddleButton):
                self._panning_in_edit = False
                self._last_pan_pos = None
                self.viewport().setCursor(Qt.CursorShape.CrossCursor)
                event.accept()
                return
            if event.button() == Qt.MouseButton.LeftButton and self._active_path_item is not None:
                self._pending_items.append(self._active_path_item)
                self._active_path_item = None
                stroke = {
                    "mode": self._edit_mode,
                    "radius": self._brush_radius,
                    "points": self._active_points,
                }
                self._active_points = []
                self._strokes.append(stroke)
                self.strokes_changed.emit(self.get_strokes())
                event.accept()
                return
        super().mouseReleaseEvent(event)

    def leaveEvent(self, event) -> None:
        if self._cursor_ring is not None:
            self._cursor_ring.setVisible(False)
        super().leaveEvent(event)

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
