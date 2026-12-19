"""Interactive 3D model viewport for inspecting generated architectural geometry."""

import math
from pathlib import Path

from PySide6.QtCore import QElapsedTimer, QPointF, QTimer, Qt, Signal
from PySide6.QtGui import (
    QColor,
    QFocusEvent,
    QFontMetrics,
    QKeyEvent,
    QMouseEvent,
    QPainter,
    QPainterPath,
    QPen,
    QPolygonF,
    QWheelEvent,
)
from PySide6.QtWidgets import QWidget

from floorplan_app.core.logger import setup_logger
from floorplan_app.core.theme import get_palette

logger = setup_logger(__name__)

# Ignore gentle wall bends when outlining adjoining faces; highlight real corners.
_OUTLINE_NORMAL_THRESHOLD = math.cos(math.radians(25))
_NEAR_CLIP = 0.12
_NAV_KEYS = (
    Qt.Key.Key_W,
    Qt.Key.Key_A,
    Qt.Key.Key_S,
    Qt.Key.Key_D,
    Qt.Key.Key_Up,
    Qt.Key.Key_Down,
    Qt.Key.Key_Left,
    Qt.Key.Key_Right,
)
_SHORTCUT_HINT = "Sol tık: Döndür  •  Sağ tık: Kaydır  •  Tekerlek: Yakınlaş  •  WASD: Gezin  •  Çift tık / R: Sıfırla"


def _clip_segment_near(
    p0: tuple[float, float, float],
    p1: tuple[float, float, float],
    near: float = _NEAR_CLIP,
) -> tuple[tuple[float, float, float], tuple[float, float, float]] | None:
    """Clip a 3D camera-space segment against the near plane z >= near."""
    z0, z1 = p0[2], p1[2]
    if z0 < near and z1 < near:
        return None
    if z0 >= near and z1 >= near:
        return p0, p1
    t = (near - z0) / (z1 - z0)
    inter = (p0[0] + t * (p1[0] - p0[0]), p0[1] + t * (p1[1] - p0[1]), near)
    return (inter, p1) if z0 < near else (p0, inter)


def _clip_polygon_near(
    cam_pts: list[tuple[float, float, float]],
    edge_flags: list[bool] | None = None,
    near: float = _NEAR_CLIP,
) -> tuple[list[tuple[float, float, float]], list[bool]]:
    """Sutherland-Hodgman clip a camera-space polygon against z >= near.

    Preserves per-edge outline visibility flags while suppressing synthetic
    edges created directly along the near clipping plane.
    """
    n = len(cam_pts)
    if n < 3:
        return [], []
    flags = edge_flags if edge_flags is not None else [True] * n
    out_pts: list[tuple[float, float, float]] = []
    out_flags: list[bool] = []

    for i in range(n):
        a = cam_pts[i]
        b = cam_pts[(i + 1) % n]
        flag = flags[i]
        a_in = a[2] >= near
        b_in = b[2] >= near

        if a_in and b_in:
            out_pts.append(a)
            out_flags.append(flag)
        elif a_in and not b_in:
            t = (near - a[2]) / (b[2] - a[2])
            inter = (a[0] + t * (b[0] - a[0]), a[1] + t * (b[1] - a[1]), near)
            out_pts.append(a)
            out_flags.append(flag)
            out_pts.append(inter)
            out_flags.append(False)
        elif not a_in and b_in:
            t = (near - a[2]) / (b[2] - a[2])
            inter = (a[0] + t * (b[0] - a[0]), a[1] + t * (b[1] - a[1]), near)
            out_pts.append(inter)
            out_flags.append(flag)

    return out_pts, out_flags


class Viewport3D(QWidget):
    """Software-projected 3D viewport for inspecting OBJ floor plan models.

    Supports intuitive orbit rotation, floor-plane panning, close-range zooming
    with near-plane clipping, smooth WASD/arrow indoor navigation, dynamic wall
    height and scale controls, and architectural floor slab styles.
    """

    model_loaded = Signal(int, int)  # Emits (vertex_count, face_count)
    geometry_changed = Signal(float, float)  # Emits (wall_height, width_scale)

    def __init__(self, parent: QWidget | None = None) -> None:
        super().__init__(parent)
        self.setObjectName("Viewport3D")
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.setMouseTracking(True)
        self.setCursor(Qt.CursorShape.OpenHandCursor)
        self._theme = get_palette()

        self._raw_vertices: list[tuple[float, float, float]] = []
        self._vertices: list[tuple[float, float, float]] = []
        self._faces: list[list[int]] = []
        self._oriented_shell: bool = False
        self._internal_position_edges: set[tuple[tuple[float, float, float], tuple[float, float, float]]] = set()
        # Subdivided display primitives: (pts_3d, normal, is_top, edge_outline_flags)
        self._render_faces: list[
            tuple[list[tuple[float, float, float]], tuple[float, float, float], bool, list[bool]]
        ] = []
        self._center: tuple[float, float, float] = (0.0, 0.0, 0.0)
        self._bounding_radius: float = 10.0
        self._base_height: float = 2.8
        self._model_path: Path | None = None

        # Interactive Geometry Parameters
        self._wall_height: float = 2.8
        self._width_scale: float = 1.0
        self._baked_width_scale: float = 1.0
        self._floor_style: int = 0  # 0: Ahşap Parke, 1: Mermer/Karo, 2: Modern Beton

        self._last_mouse_pos = None
        self._dragging_mode: str | None = None
        self._navigation_keys: set[int] = set()
        self._navigation_timer = QTimer(self)
        self._navigation_timer.setInterval(16)
        self._navigation_timer.timeout.connect(self._advance_navigation)
        self._navigation_clock = QElapsedTimer()
        self.reset_view()

    def has_model(self) -> bool:
        """Returns True if a 3D model is currently loaded."""
        return len(self._vertices) > 0 and len(self._faces) > 0

    def set_theme(self, colors) -> None:
        self._theme = colors
        self.update()

    def load_obj(self, file_path: Path, preserve_camera: bool = False, baked_width_scale: float = 1.0) -> bool:
        """Parses a Wavefront OBJ file and initializes 3D camera bounds."""
        path = Path(file_path).resolve()
        if not path.exists():
            logger.warning(f"OBJ file not found: {path}")
            return False

        try:
            vertices: list[tuple[float, float, float]] = []
            faces: list[list[int]] = []
            oriented_shell = False

            with open(path, "r", encoding="utf-8") as f:
                for line in f:
                    line = line.strip()
                    if line == "# FloorPlan3D oriented wall shell":
                        oriented_shell = True
                    if not line or line.startswith("#"):
                        continue
                    parts = line.split()
                    if parts[0] == "v" and len(parts) >= 4:
                        vertices.append((float(parts[1]), float(parts[2]), float(parts[3])))
                    elif parts[0] == "f" and len(parts) >= 4:
                        face = [int(p.split("/")[0]) - 1 for p in parts[1:]]
                        faces.append(face)

            if not vertices or not faces:
                logger.warning(f"No valid vertices or faces found in {path.name}")
                return False

            self._raw_vertices = vertices
            self._oriented_shell = oriented_shell
            self._faces = faces
            # Omit shared edges on flat or gently curving surfaces.
            edge_normals: dict[tuple[tuple[float, float, float], tuple[float, float, float]], tuple[float, float, float]] = {}
            self._internal_position_edges = set()
            for face in faces:
                if len(face) < 3:
                    continue
                a, b, c = (vertices[i] for i in face[:3])
                u = (b[0] - a[0], b[1] - a[1], b[2] - a[2])
                v = (c[0] - a[0], c[1] - a[1], c[2] - a[2])
                normal = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])
                length = math.hypot(*normal)
                if length == 0:
                    continue
                unit = (normal[0] / length, normal[1] / length, normal[2] / length)
                for i, j in zip(face, face[1:] + face[:1]):
                    position_edge = tuple(sorted((vertices[i], vertices[j])))
                    other = edge_normals.get(position_edge)
                    if other and (unit[0] * other[0] + unit[1] * other[1] + unit[2] * other[2]) > _OUTLINE_NORMAL_THRESHOLD:
                        self._internal_position_edges.add(position_edge)
                    edge_normals[position_edge] = unit
            self._model_path = path

            ys = [v[1] for v in vertices]
            measured_h = max(ys) - min(ys)
            self._base_height = measured_h if measured_h > 0.1 else 2.8
            self._baked_width_scale = baked_width_scale

            self._recalculate_geometry()
            if not preserve_camera:
                self.reset_view()
            else:
                self.update()
            self.model_loaded.emit(len(self._vertices), len(self._faces))
            logger.info(f"Loaded 3D model: {path.name} ({len(vertices)} vertices, {len(faces)} faces)")
            return True

        except Exception as exc:
            logger.error(f"Failed to load OBJ file '{path.name}': {exc}", exc_info=True)
            return False

    def _rebuild_render_faces(self) -> None:
        """Precompute normals, outline flags, and split wide wall quads for cleaner depth sorting."""
        render_faces: list[
            tuple[list[tuple[float, float, float]], tuple[float, float, float], bool, list[bool]]
        ] = []
        max_span = max(0.65, self._bounding_radius * 0.10)

        for face in self._faces:
            if len(face) < 3 or any(vi >= len(self._vertices) for vi in face):
                continue
            pts = [self._vertices[vi] for vi in face]
            v0, v1, v2 = pts[0], pts[1], pts[2]
            ux, uy, uz = v1[0] - v0[0], v1[1] - v0[1], v1[2] - v0[2]
            vx, vy, vz = v2[0] - v0[0], v2[1] - v0[1], v2[2] - v0[2]
            nx = uy * vz - uz * vy
            ny = uz * vx - ux * vz
            nz = ux * vy - uy * vx
            norm_mag = math.hypot(nx, ny, nz)
            if norm_mag <= 1e-7:
                continue
            normal = (nx / norm_mag, ny / norm_mag, nz / norm_mag)
            is_top = normal[1] > 0.7

            flags = []
            for i, a in enumerate(face):
                b = face[(i + 1) % len(face)]
                pos_edge = tuple(sorted((self._raw_vertices[a], self._raw_vertices[b])))
                flags.append(pos_edge not in self._internal_position_edges)

            # Subdivide wide vertical quads into narrower strips to minimize Painter's algorithm overlaps.
            if not is_top and len(pts) == 4:
                d01 = math.hypot(pts[1][0] - pts[0][0], pts[1][2] - pts[0][2])
                d12 = math.hypot(pts[2][0] - pts[1][0], pts[2][2] - pts[1][2])
                if d01 > max_span and d01 > d12 * 1.2 and abs(pts[0][1] - pts[1][1]) < 1e-4 and abs(pts[2][1] - pts[3][1]) < 1e-4:
                    steps = min(12, max(2, int(math.ceil(d01 / max_span))))
                    for k in range(steps):
                        t0 = k / steps
                        t1 = (k + 1) / steps
                        p0 = self._lerp3(pts[0], pts[1], t0)
                        p1 = self._lerp3(pts[0], pts[1], t1)
                        p2 = self._lerp3(pts[3], pts[2], t1)
                        p3 = self._lerp3(pts[3], pts[2], t0)
                        sub_flags = [flags[0], flags[1] if k == steps - 1 else False, flags[2], flags[3] if k == 0 else False]
                        render_faces.append(([p0, p1, p2, p3], normal, False, sub_flags))
                    continue
                if d12 > max_span and d12 > d01 * 1.2 and abs(pts[1][1] - pts[2][1]) < 1e-4 and abs(pts[3][1] - pts[0][1]) < 1e-4:
                    steps = min(12, max(2, int(math.ceil(d12 / max_span))))
                    for k in range(steps):
                        t0 = k / steps
                        t1 = (k + 1) / steps
                        p0 = self._lerp3(pts[0], pts[3], t0)
                        p1 = self._lerp3(pts[1], pts[2], t0)
                        p2 = self._lerp3(pts[1], pts[2], t1)
                        p3 = self._lerp3(pts[0], pts[3], t1)
                        sub_flags = [flags[0] if k == 0 else False, flags[1], flags[2] if k == steps - 1 else False, flags[3]]
                        render_faces.append(([p0, p1, p2, p3], normal, False, sub_flags))
                    continue

            if len(pts) == 3:
                self._append_subdivided_triangle(
                    render_faces, pts, normal, is_top, flags, max_span, depth=3 if not is_top else 2
                )
                continue

            render_faces.append((pts, normal, is_top, flags))

        self._render_faces = render_faces

    @classmethod
    def _append_subdivided_triangle(
        cls,
        target: list,
        pts: list[tuple[float, float, float]],
        normal: tuple[float, float, float],
        is_top: bool,
        flags: list[bool],
        max_span: float,
        depth: int,
    ) -> None:
        """Split large triangles so vertical windowed facades and caps depth-sort accurately."""
        p0, p1, p2 = pts
        d01 = math.dist(p0, p1)
        d12 = math.dist(p1, p2)
        d20 = math.dist(p2, p0)
        if depth <= 0 or max(d01, d12, d20) <= max_span:
            target.append((pts, normal, is_top, flags))
            return
        m01 = cls._lerp3(p0, p1, 0.5)
        m12 = cls._lerp3(p1, p2, 0.5)
        m20 = cls._lerp3(p2, p0, 0.5)
        f0, f1, f2 = flags
        for sub_pts, sub_flags in (
            ([p0, m01, m20], [f0, False, f2]),
            ([m01, p1, m12], [f0, f1, False]),
            ([m20, m12, p2], [False, f1, f2]),
            ([m01, m12, m20], [False, False, False]),
        ):
            cls._append_subdivided_triangle(target, sub_pts, normal, is_top, sub_flags, max_span, depth - 1)

    @staticmethod
    def _lerp3(
        a: tuple[float, float, float],
        b: tuple[float, float, float],
        t: float,
    ) -> tuple[float, float, float]:
        return (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t)

    def _recalculate_geometry(self) -> None:
        """Scales vertices according to wall_height and width_scale."""
        if not self._raw_vertices:
            return

        height_ratio = self._wall_height / max(self._base_height, 0.1)
        width_ratio = self._width_scale / self._baked_width_scale

        raw_xs = [v[0] for v in self._raw_vertices]
        raw_zs = [v[2] for v in self._raw_vertices]
        cx_raw = (min(raw_xs) + max(raw_xs)) / 2.0
        cz_raw = (min(raw_zs) + max(raw_zs)) / 2.0

        scaled_verts: list[tuple[float, float, float]] = []
        for x, y, z in self._raw_vertices:
            sx = cx_raw + (x - cx_raw) * width_ratio
            sz = cz_raw + (z - cz_raw) * width_ratio
            sy = y * height_ratio
            scaled_verts.append((sx, sy, sz))

        self._vertices = scaled_verts

        xs = [v[0] for v in scaled_verts]
        ys = [v[1] for v in scaled_verts]
        zs = [v[2] for v in scaled_verts]

        min_x, max_x = min(xs), max(xs)
        min_y, max_y = min(ys), max(ys)
        min_z, max_z = min(zs), max(zs)

        self._center = ((min_x + max_x) / 2.0, (min_y + max_y) / 2.0, (min_z + max_z) / 2.0)
        diag = math.sqrt((max_x - min_x) ** 2 + (max_y - min_y) ** 2 + (max_z - min_z) ** 2)
        self._bounding_radius = max(diag / 2.0, 1.0)
        self._rebuild_render_faces()

        self.geometry_changed.emit(self._wall_height, self._width_scale)
        self.update()

    def set_wall_height(self, height_meters: float) -> None:
        """Dynamically adjusts 3D wall height in meters."""
        self._wall_height = max(0.5, min(8.0, float(height_meters)))
        self._recalculate_geometry()

    def set_width_scale(self, scale_multiplier: float) -> None:
        """Dynamically adjusts 3D building horizontal width and scale."""
        self._width_scale = max(0.3, min(4.0, float(scale_multiplier)))
        self._recalculate_geometry()

    def set_floor_style(self, style_idx: int) -> None:
        """Switches interior floor material style (0: Wood, 1: Marble, 2: Concrete)."""
        self._floor_style = int(style_idx)
        self.update()

    def clear(self) -> None:
        """Clears the active 3D model and resets state."""
        self._stop_navigation()
        self._raw_vertices = []
        self._vertices = []
        self._faces = []
        self._render_faces = []
        self._model_path = None
        self.update()

    def reset_view(self) -> None:
        """Reset to a comfortable overview angle preserving +X right and +Z down."""
        self._yaw = 0.0
        self._pitch = math.radians(62)
        self._distance = max(self._bounding_radius * 2.4, 8.0)
        self._navigation_x = 0.0
        self._navigation_z = 0.0
        self._stop_navigation()
        self.update()

    def _stop_navigation(self) -> None:
        self._navigation_keys.clear()
        self._navigation_timer.stop()

    def _advance_navigation(self) -> None:
        """Move the orbit target smoothly along horizontal camera axes, scaled by zoom distance."""
        elapsed = min(self._navigation_clock.restart() / 1000.0, 0.05)
        forward = int(
            Qt.Key.Key_W in self._navigation_keys or Qt.Key.Key_Up in self._navigation_keys
        ) - int(
            Qt.Key.Key_S in self._navigation_keys or Qt.Key.Key_Down in self._navigation_keys
        )
        right = int(
            Qt.Key.Key_D in self._navigation_keys or Qt.Key.Key_Right in self._navigation_keys
        ) - int(
            Qt.Key.Key_A in self._navigation_keys or Qt.Key.Key_Left in self._navigation_keys
        )
        length = math.hypot(forward, right)
        if not length or not self.has_model():
            return
        # Move slower when zoomed inside rooms, faster when zoomed out over the full building.
        base_speed = max(0.9, min(self._distance * 0.85, max(self._bounding_radius, 1.0) * 0.9))
        step = base_speed * elapsed / length
        self._navigation_x += (forward * math.sin(self._yaw) + right * math.cos(self._yaw)) * step
        self._navigation_z += (-forward * math.cos(self._yaw) + right * math.sin(self._yaw)) * step
        self.update()

    def keyPressEvent(self, event: QKeyEvent) -> None:
        if self.has_model():
            if event.key() == Qt.Key.Key_R:
                self.reset_view()
                event.accept()
                return
            if event.key() in _NAV_KEYS:
                if not event.isAutoRepeat():
                    self._navigation_keys.add(event.key())
                    if not self._navigation_timer.isActive():
                        self._navigation_clock.start()
                        self._navigation_timer.start()
                event.accept()
                return
        super().keyPressEvent(event)

    def keyReleaseEvent(self, event: QKeyEvent) -> None:
        if event.key() in _NAV_KEYS:
            if not event.isAutoRepeat():
                self._navigation_keys.discard(event.key())
                if not self._navigation_keys:
                    self._navigation_timer.stop()
            event.accept()
            return
        super().keyReleaseEvent(event)

    def focusOutEvent(self, event: QFocusEvent) -> None:
        self._stop_navigation()
        super().focusOutEvent(event)

    # Mouse & Interactive Controls
    def mousePressEvent(self, event: QMouseEvent) -> None:
        self.setFocus(Qt.FocusReason.MouseFocusReason)
        self._last_mouse_pos = event.position()
        btn = event.button()
        shift_held = bool(event.modifiers() & Qt.KeyboardModifier.ShiftModifier)
        if btn == Qt.MouseButton.LeftButton and not shift_held:
            self._dragging_mode = "orbit"
            self.setCursor(Qt.CursorShape.ClosedHandCursor)
        elif btn in (Qt.MouseButton.RightButton, Qt.MouseButton.MiddleButton) or (
            btn == Qt.MouseButton.LeftButton and shift_held
        ):
            self._dragging_mode = "pan"
            self.setCursor(Qt.CursorShape.SizeAllCursor)
        else:
            self._dragging_mode = None
        super().mousePressEvent(event)

    def mouseMoveEvent(self, event: QMouseEvent) -> None:
        if self._last_mouse_pos is not None and self._dragging_mode is not None:
            delta = event.position() - self._last_mouse_pos
            self._last_mouse_pos = event.position()

            if self._dragging_mode == "orbit":
                self._yaw += delta.x() * 0.0085
                self._pitch -= delta.y() * 0.0085
                # Stay cleanly above the floor slab while allowing low eye-level indoor views.
                self._pitch = max(math.radians(6), min(math.radians(88), self._pitch))
                self.update()
            elif self._dragging_mode == "pan":
                # Move the orbit target directly along the horizontal floor plane.
                focal = max(min(self.width(), self.height()) * 1.25, 1.0)
                world_per_px = self._distance / focal
                pitch_comp = 1.0 / max(math.sin(self._pitch), 0.35)
                right_move = -delta.x() * world_per_px
                forward_move = delta.y() * world_per_px * min(pitch_comp, 2.5)
                self._navigation_x += forward_move * math.sin(self._yaw) + right_move * math.cos(self._yaw)
                self._navigation_z += -forward_move * math.cos(self._yaw) + right_move * math.sin(self._yaw)
                self.update()

        super().mouseMoveEvent(event)

    def mouseReleaseEvent(self, event: QMouseEvent) -> None:
        self._last_mouse_pos = None
        self._dragging_mode = None
        self.setCursor(Qt.CursorShape.OpenHandCursor)
        super().mouseReleaseEvent(event)

    def mouseDoubleClickEvent(self, event: QMouseEvent) -> None:
        if self.has_model():
            self.reset_view()
        super().mouseDoubleClickEvent(event)

    def wheelEvent(self, event: QWheelEvent) -> None:
        angle = event.angleDelta().y()
        if angle:
            self._zoom(0.90 ** (angle / 120.0))
        event.accept()

    def _zoom(self, factor: float) -> None:
        self._distance = max(0.35, min(self._distance * factor, max(200.0, self._bounding_radius * 5.0)))
        self.update()

    # Rendering Pipeline
    def paintEvent(self, event) -> None:
        painter = QPainter(self)
        painter.setRenderHint(QPainter.RenderHint.Antialiasing, True)
        painter.setRenderHint(QPainter.RenderHint.SmoothPixmapTransform, True)

        w = self.width()
        h = self.height()

        # 1. Background Studio Canvas
        painter.fillRect(0, 0, w, h, QColor(self._theme.BG_SUBTLE))

        if not self.has_model():
            self._draw_empty_state(painter, w, h)
            return

        cx = self._center[0] + self._navigation_x
        cy = self._center[1]
        cz = self._center[2] + self._navigation_z
        cos_yaw, sin_yaw = math.cos(self._yaw), math.sin(self._yaw)
        cos_pitch, sin_pitch = math.cos(self._pitch), math.sin(self._pitch)

        eye_x = cx - self._distance * sin_yaw * cos_pitch
        eye_y = cy + self._distance * sin_pitch
        eye_z = cz + self._distance * cos_yaw * cos_pitch
        focal = min(w, h) * 1.25
        half_w = w / 2.0
        half_h = h / 2.0

        def to_camera(wx: float, wy: float, wz: float) -> tuple[float, float, float]:
            dx = wx - cx
            dy = wy - cy
            dz = wz - cz

            x1 = dx * cos_yaw + dz * sin_yaw
            z1 = -dx * sin_yaw + dz * cos_yaw

            y2 = dy * cos_pitch - z1 * sin_pitch
            z2 = dy * sin_pitch + z1 * cos_pitch
            return x1, y2, self._distance - z2

        def cam_to_screen(pt: tuple[float, float, float]) -> QPointF:
            factor = focal / pt[2]
            return QPointF(half_w + pt[0] * factor, half_h - pt[1] * factor)

        # 2. Outside Ground Reference Grid (near-plane clipped)
        self._draw_ground_grid(painter, to_camera, cam_to_screen)

        # 3. Building Floor Slab (near-plane clipped so it never vanishes indoors)
        self._draw_building_floor_slab(painter, to_camera, cam_to_screen)

        # 4. Clip & Depth-Sort Wall Primitives
        draw_list: list[
            tuple[float, float, list[QPointF], tuple[float, float, float], bool, list[bool]]
        ] = []
        for pts_3d, normal, is_top, edge_flags in self._render_faces:
            if self._oriented_shell:
                v0 = pts_3d[0]
                if (
                    normal[0] * (eye_x - v0[0])
                    + normal[1] * (eye_y - v0[1])
                    + normal[2] * (eye_z - v0[2])
                    <= 0.0
                ):
                    continue

            cam_pts = [to_camera(p[0], p[1], p[2]) for p in pts_3d]
            if all(p[2] < _NEAR_CLIP for p in cam_pts):
                continue
            if any(p[2] < _NEAR_CLIP for p in cam_pts):
                cam_pts, clipped_flags = _clip_polygon_near(cam_pts, edge_flags, _NEAR_CLIP)
                if len(cam_pts) < 3:
                    continue
            else:
                clipped_flags = edge_flags

            avg_z = sum(p[2] for p in cam_pts) / len(cam_pts)
            max_z = max(p[2] for p in cam_pts)
            screen_pts = [cam_to_screen(p) for p in cam_pts]
            draw_list.append((avg_z, max_z, screen_pts, normal, is_top, clipped_flags))

        draw_list.sort(key=lambda item: (item[0], item[1]), reverse=True)

        # Dual-light architectural shading (warm key light + subtle opposing fill)
        key_dir = (0.45, 0.85, 0.28)
        key_len = math.sqrt(sum(k * k for k in key_dir))
        lx, ly, lz = (k / key_len for k in key_dir)
        fill_dir = (-0.55, 0.50, -0.65)
        fill_len = math.sqrt(sum(k * k for k in fill_dir))
        fx, fy, fz = (k / fill_len for k in fill_dir)

        edge_pen = QPen(QColor(72, 49, 37, 115), 0.6)
        edge_pen.setJoinStyle(Qt.PenJoinStyle.RoundJoin)

        # 5. Render Faces
        for _, _, screen_pts, normal, is_top, outline_flags in draw_list:
            nx, ny, nz = normal
            key_diff = max(0.0, nx * lx + ny * ly + nz * lz)
            fill_diff = max(0.0, nx * fx + ny * fy + nz * fz)

            if is_top:
                base_r, base_g, base_b = 248, 238, 222
                intensity = 0.78 + 0.22 * key_diff
            else:
                base_r, base_g, base_b = 214, 136, 100
                intensity = 0.56 + 0.36 * key_diff + 0.14 * fill_diff

            color = QColor(
                int(min(255, base_r * intensity)),
                int(min(255, base_g * intensity)),
                int(min(255, base_b * intensity)),
            )
            poly = QPolygonF(screen_pts)
            painter.setBrush(color)
            painter.setPen(QPen(color, 0.65))
            painter.drawPolygon(poly)

            painter.setPen(edge_pen)
            count = len(screen_pts)
            for i in range(count):
                if outline_flags[i]:
                    painter.drawLine(screen_pts[i], screen_pts[(i + 1) % count])

        # 6. Render Minimal HUD Badges & Shortcut Hint
        self._draw_hud_badges(painter, w, h)

    def _draw_building_floor_slab(self, painter: QPainter, to_camera, cam_to_screen) -> None:
        """Renders an architectural floor slab under the building footprint."""
        if not self._vertices:
            return

        xs = [v[0] for v in self._vertices]
        zs = [v[2] for v in self._vertices]
        pad = 0.45 * self._width_scale
        min_x, max_x = min(xs) - pad, max(xs) + pad
        min_z, max_z = min(zs) - pad, max(zs) + pad
        y_top = 0.0
        y_bot = -0.18

        top_cam = [
            to_camera(min_x, y_top, min_z),
            to_camera(max_x, y_top, min_z),
            to_camera(max_x, y_top, max_z),
            to_camera(min_x, y_top, max_z),
        ]
        clipped_top, _ = _clip_polygon_near(top_cam, None, _NEAR_CLIP)
        if len(clipped_top) < 3:
            return

        if self._floor_style == 0:
            slab_color = QColor(234, 220, 202)
            grid_pen_color = QColor(210, 194, 174)
            rim_color = QColor(156, 138, 118)
        elif self._floor_style == 1:
            slab_color = QColor(250, 250, 252)
            grid_pen_color = QColor(218, 226, 234)
            rim_color = QColor(138, 150, 166)
        else:
            slab_color = QColor(226, 230, 234)
            grid_pen_color = QColor(190, 198, 208)
            rim_color = QColor(92, 106, 124)

        bot_cam = [
            to_camera(min_x, y_bot, min_z),
            to_camera(max_x, y_bot, min_z),
            to_camera(max_x, y_bot, max_z),
            to_camera(min_x, y_bot, max_z),
        ]
        painter.setPen(QPen(rim_color.darker(110), 1.0))
        painter.setBrush(rim_color)
        for i0, i1 in ((3, 2), (2, 1), (1, 0), (0, 3)):
            rim_clipped, _ = _clip_polygon_near(
                [top_cam[i0], top_cam[i1], bot_cam[i1], bot_cam[i0]], None, _NEAR_CLIP
            )
            if len(rim_clipped) >= 3:
                painter.drawPolygon(QPolygonF([cam_to_screen(p) for p in rim_clipped]))

        painter.setPen(QPen(rim_color, 1.2))
        painter.setBrush(slab_color)
        painter.drawPolygon(QPolygonF([cam_to_screen(p) for p in clipped_top]))

        painter.setPen(QPen(grid_pen_color, 1.0))
        step = 1.0 * self._width_scale
        curr_z = min_z + step
        while curr_z < max_z:
            seg = _clip_segment_near(to_camera(min_x, y_top, curr_z), to_camera(max_x, y_top, curr_z))
            if seg:
                painter.drawLine(cam_to_screen(seg[0]), cam_to_screen(seg[1]))
            curr_z += step

        curr_x = min_x + step
        while curr_x < max_x:
            seg = _clip_segment_near(to_camera(curr_x, y_top, min_z), to_camera(curr_x, y_top, max_z))
            if seg:
                painter.drawLine(cam_to_screen(seg[0]), cam_to_screen(seg[1]))
            curr_x += step

    def _draw_ground_grid(self, painter: QPainter, to_camera, cam_to_screen) -> None:
        """Draws subtle exterior drafting grid lines at y = -0.2."""
        grid_pen = QPen(QColor(self._theme.BORDER_SUBTLE), 1.0)
        grid_pen.setStyle(Qt.PenStyle.DashLine)
        painter.setPen(grid_pen)

        r = max(self._bounding_radius * 1.6, 10.0)
        steps = 12
        step_size = (2 * r) / steps
        ground_y = -0.20

        for i in range(steps + 1):
            val = -r + i * step_size
            seg_x = _clip_segment_near(to_camera(-r, ground_y, val), to_camera(r, ground_y, val))
            if seg_x:
                painter.drawLine(cam_to_screen(seg_x[0]), cam_to_screen(seg_x[1]))

            seg_z = _clip_segment_near(to_camera(val, ground_y, -r), to_camera(val, ground_y, r))
            if seg_z:
                painter.drawLine(cam_to_screen(seg_z[0]), cam_to_screen(seg_z[1]))

    def _draw_hud_badges(self, painter: QPainter, w: int, h: int) -> None:
        """Render top-right model summary and a subtle single-line shortcut hint at bottom-left."""
        # Top-Right Model Stats Badge
        font = painter.font()
        font.setPointSize(9)
        font.setBold(True)
        painter.setFont(font)

        stats_text = (
            f"3D Model: {len(self._vertices)} Köşe | "
            f"Duvar: {self._wall_height:.1f}m | "
            f"Plan Boyutu: {self._width_scale:.2f}x"
        )
        metrics = QFontMetrics(font)
        stats_w = min(w - 32, metrics.horizontalAdvance(stats_text) + 28)
        stats_h = 28
        stats_x = max(16, w - stats_w - 16)
        stats_y = 14

        stats_path = QPainterPath()
        painter.setPen(QPen(QColor(self._theme.BORDER_DEFAULT), 1.0))
        painter.setBrush(QColor(self._theme.BG_SURFACE))
        stats_path.addRoundedRect(stats_x, stats_y, stats_w, stats_h, 6, 6)
        painter.drawPath(stats_path)
        painter.setPen(QColor(self._theme.TEXT_PRIMARY))
        painter.drawText(
            stats_x + 12,
            stats_y,
            stats_w - 24,
            stats_h,
            Qt.AlignmentFlag.AlignVCenter | Qt.AlignmentFlag.AlignLeft,
            metrics.elidedText(stats_text, Qt.TextElideMode.ElideRight, max(20, stats_w - 24)),
        )

        # Bottom-Left Subtle Non-Interactive Shortcut Hint
        hint_font = painter.font()
        hint_font.setPointSize(8)
        hint_font.setBold(False)
        painter.setFont(hint_font)
        hint_metrics = QFontMetrics(hint_font)
        max_hint_w = max(80, w - 28)
        elided_hint = hint_metrics.elidedText(_SHORTCUT_HINT, Qt.TextElideMode.ElideRight, max_hint_w - 20)
        hint_w = min(max_hint_w, hint_metrics.horizontalAdvance(elided_hint) + 20)
        hint_h = 24
        hint_x = 14
        hint_y = max(48, h - hint_h - 12)

        bg = QColor(self._theme.BG_SURFACE)
        bg.setAlpha(215)
        border = QColor(self._theme.BORDER_DEFAULT)
        border.setAlpha(180)
        hint_path = QPainterPath()
        painter.setPen(QPen(border, 1.0))
        painter.setBrush(bg)
        hint_path.addRoundedRect(hint_x, hint_y, hint_w, hint_h, 5, 5)
        painter.drawPath(hint_path)
        painter.setPen(QColor(self._theme.TEXT_SECONDARY))
        painter.drawText(
            hint_x + 10,
            hint_y,
            hint_w - 20,
            hint_h,
            Qt.AlignmentFlag.AlignVCenter | Qt.AlignmentFlag.AlignLeft,
            elided_hint,
        )

    def _draw_empty_state(self, painter: QPainter, w: int, h: int) -> None:
        """Renders placeholder when no 3D model is active."""
        painter.setPen(QColor(self._theme.TEXT_SECONDARY))
        font = painter.font()
        font.setPointSize(12)
        font.setBold(True)
        painter.setFont(font)
        painter.drawText(0, 0, w, h - 20, Qt.AlignmentFlag.AlignCenter, "No 3D Model Loaded")

        font.setPointSize(9)
        font.setBold(False)
        painter.setFont(font)
        painter.drawText(
            0,
            0,
            w,
            h + 30,
            Qt.AlignmentFlag.AlignCenter,
            "Run conversion on a 2D floor plan to view the generated 3D walls here.",
        )
