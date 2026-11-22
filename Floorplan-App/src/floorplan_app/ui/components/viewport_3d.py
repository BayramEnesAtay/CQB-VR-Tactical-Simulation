"""Interactive 3D model viewport for inspecting generated architectural geometry."""

import math
from pathlib import Path

from PySide6.QtCore import QPointF, Qt, Signal
from PySide6.QtGui import (
    QColor,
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


class Viewport3D(QWidget):
    """High-performance software-projected 3D viewport for inspecting OBJ floor plan models.

    Supports interactive orbit rotation, camera panning, smooth zooming,
    directional lighting, depth-sorted polygon rendering, dynamic wall height
    and width scaling, and architectural floor slab with multiple material styles.
    """

    model_loaded = Signal(int, int)  # Emits (vertex_count, face_count)
    geometry_changed = Signal(float, float)  # Emits (wall_height, width_scale)

    def __init__(self, parent: QWidget | None = None) -> None:
        super().__init__(parent)
        self.setObjectName("Viewport3D")
        self.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.setMouseTracking(True)
        self._theme = get_palette()

        self._raw_vertices: list[tuple[float, float, float]] = []
        self._vertices: list[tuple[float, float, float]] = []
        self._faces: list[list[int]] = []
        self._center: tuple[float, float, float] = (0.0, 0.0, 0.0)
        self._bounding_radius: float = 10.0
        self._base_height: float = 2.8
        self._model_path: Path | None = None

        # Interactive Geometry Parameters
        self._wall_height: float = 2.8
        self._width_scale: float = 1.0
        self._floor_style: int = 0  # 0: Ahşap Parke, 1: Mermer/Karo, 2: Modern Beton

        self._last_mouse_pos = None
        self._dragging_button = None
        self.reset_view()

    def has_model(self) -> bool:
        """Returns True if a 3D model is currently loaded."""
        return len(self._vertices) > 0 and len(self._faces) > 0

    def set_theme(self, colors):
        self._theme = colors
        self.update()

    def load_obj(self, file_path: Path) -> bool:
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
                        # OBJ indices are 1-based, convert to 0-based
                        face = [int(p.split("/")[0]) - 1 for p in parts[1:]]
                        faces.append(face)

            if not vertices or not faces:
                logger.warning(f"No valid vertices or faces found in {path.name}")
                return False

            self._raw_vertices = vertices
            self._oriented_shell = oriented_shell
            self._faces = faces
            # Omit only edges shared by faces lying in the same plane.
            edge_normals = {}
            self._internal_edges = set()
            for face in faces:
                if len(face) < 3:
                    continue
                a, b, c = (vertices[i] for i in face[:3])
                u = [b[i] - a[i] for i in range(3)]
                v = [c[i] - a[i] for i in range(3)]
                normal = (u[1]*v[2]-u[2]*v[1], u[2]*v[0]-u[0]*v[2], u[0]*v[1]-u[1]*v[0])
                length = math.hypot(*normal)
                if length == 0:
                    continue
                unit = tuple(n / length for n in normal)
                for i, j in zip(face, face[1:] + face[:1]):
                    edge = (min(i, j), max(i, j))
                    other = edge_normals.get(edge)
                    if other and sum(n*m for n, m in zip(unit, other)) > 0.999999:
                        self._internal_edges.add(edge)
                    edge_normals[edge] = unit
            self._model_path = path

            # Detect original wall height
            ys = [v[1] for v in vertices]
            measured_h = max(ys) - min(ys)
            self._base_height = measured_h if measured_h > 0.1 else 2.8

            self._recalculate_geometry()
            self.reset_view()
            self.model_loaded.emit(len(self._vertices), len(self._faces))
            logger.info(f"Loaded 3D model: {path.name} ({len(vertices)} vertices, {len(faces)} faces)")
            return True

        except Exception as exc:
            logger.error(f"Failed to load OBJ file '{path.name}': {exc}", exc_info=True)
            return False

    def _recalculate_geometry(self) -> None:
        """Scales vertices according to wall_height and width_scale."""
        if not self._raw_vertices:
            return

        height_ratio = self._wall_height / max(self._base_height, 0.1)

        raw_xs = [v[0] for v in self._raw_vertices]
        raw_zs = [v[2] for v in self._raw_vertices]
        cx_raw = (min(raw_xs) + max(raw_xs)) / 2.0
        cz_raw = (min(raw_zs) + max(raw_zs)) / 2.0

        scaled_verts: list[tuple[float, float, float]] = []
        for x, y, z in self._raw_vertices:
            # Scale footprint in both horizontal directions (X and Z) from center
            sx = cx_raw + (x - cx_raw) * self._width_scale
            sz = cz_raw + (z - cz_raw) * self._width_scale
            # Scale height vertically from baseline y=0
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
        self._raw_vertices = []
        self._vertices = []
        self._faces = []
        self._model_path = None
        self.update()

    def reset_view(self) -> None:
        """Look down at the plan with image right (+X) and down (+Z) preserved."""
        self._yaw = 0.0
        self._pitch = math.radians(70)
        self._distance = max(self._bounding_radius * 2.6, 12.0)
        self._pan_x = 0.0
        self._pan_y = 0.0
        self.update()

    # Mouse & Interactive Controls
    def mousePressEvent(self, event: QMouseEvent) -> None:
        self._last_mouse_pos = event.position()
        self._dragging_button = event.button()
        super().mousePressEvent(event)

    def mouseMoveEvent(self, event: QMouseEvent) -> None:
        if self._last_mouse_pos is not None and self._dragging_button is not None:
            delta = event.position() - self._last_mouse_pos
            self._last_mouse_pos = event.position()

            if self._dragging_button == Qt.MouseButton.LeftButton:
                # Orbit rotation
                self._yaw += delta.x() * 0.01
                self._pitch -= delta.y() * 0.01
                # Clamp pitch to avoid gimbal lock / flipping upside down
                self._pitch = max(math.radians(-80), min(math.radians(80), self._pitch))
                self.update()
            elif self._dragging_button in (Qt.MouseButton.RightButton, Qt.MouseButton.MiddleButton):
                # Pan translation
                scale_factor = self._distance * 0.002
                self._pan_x += delta.x() * scale_factor
                self._pan_y -= delta.y() * scale_factor
                self.update()

        super().mouseMoveEvent(event)

    def mouseReleaseEvent(self, event: QMouseEvent) -> None:
        self._last_mouse_pos = None
        self._dragging_button = None
        super().mouseReleaseEvent(event)

    def mouseDoubleClickEvent(self, event: QMouseEvent) -> None:
        self.reset_view()
        super().mouseDoubleClickEvent(event)

    def wheelEvent(self, event: QWheelEvent) -> None:
        angle = event.angleDelta().y()
        if angle > 0:
            self._distance = max(self._distance * 0.88, 1.5)
        elif angle < 0:
            self._distance = min(self._distance * 1.12, 200.0)
        self.update()
        event.accept()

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

        cx, cy, cz = self._center
        cos_yaw, sin_yaw = math.cos(self._yaw), math.sin(self._yaw)
        cos_pitch, sin_pitch = math.cos(self._pitch), math.sin(self._pitch)
        eye_x = cx + self._pan_x - self._distance * sin_yaw * cos_pitch
        eye_y = cy + self._pan_y + self._distance * sin_pitch
        eye_z = cz + self._distance * cos_yaw * cos_pitch
        focal = min(w, h) * 1.25

        def project_world_point(wx: float, wy: float, wz: float):
            dx = (wx - cx) - self._pan_x
            dy = (wy - cy) - self._pan_y
            dz = (wz - cz)

            x1 = dx * cos_yaw + dz * sin_yaw
            y1 = dy
            z1 = -dx * sin_yaw + dz * cos_yaw

            x2 = x1
            y2 = y1 * cos_pitch - z1 * sin_pitch
            z2 = y1 * sin_pitch + z1 * cos_pitch

            # Positive z2 points toward the eye, so nearer faces have smaller depth.
            z_cam = self._distance - z2
            if z_cam > 0.1:
                factor = focal / z_cam
                sx = w / 2.0 + x2 * factor
                sy = h / 2.0 - y2 * factor
                return sx, sy, z_cam
            return None

        # 2. Draw Outside Environment Ground Reference Grid
        self._draw_ground_grid(painter, w, h, project_world_point)

        # 3. Draw Building Floor Slab (Podium with distinct floor material)
        self._draw_building_floor_slab(painter, project_world_point)

        # 4. Transform vertices to camera view space
        cam_vertices: list[tuple[float, float, float]] = []
        screen_points: list[tuple[float, float] | None] = []

        for vx, vy, vz in self._vertices:
            pt = project_world_point(vx, vy, vz)
            if pt:
                screen_points.append((pt[0], pt[1]))
                cam_vertices.append((0.0, 0.0, pt[2]))
            else:
                screen_points.append(None)
                cam_vertices.append((0.0, 0.0, 9999.0))

        # 5. Depth-Sort Faces (Painter's Algorithm)
        face_depths: list[tuple[float, int]] = []
        for idx, face in enumerate(self._faces):
            depths = [cam_vertices[vi][2] for vi in face if vi < len(cam_vertices)]
            if depths:
                avg_depth = sum(depths) / len(depths)
                face_depths.append((avg_depth, idx))

        face_depths.sort(key=lambda item: item[0], reverse=True)

        # Light Direction: coming from top-right-front
        light_dir = (0.45, 0.85, 0.28)
        norm_l = math.sqrt(sum(k * k for k in light_dir))
        lx, ly, lz = [k / norm_l for k in light_dir]

        # 6. Render Faces with Warm Architectural Styling
        edge_pen = QPen(QColor(55, 38, 28, 220), 1.25)
        edge_pen.setJoinStyle(Qt.PenJoinStyle.RoundJoin)
        painter.setPen(edge_pen)

        for _, f_idx in face_depths:
            face = self._faces[f_idx]
            pts = [screen_points[vi] for vi in face if vi < len(screen_points)]
            if any(p is None for p in pts) or len(pts) < 3:
                continue

            # Compute Face Normal in world coordinates
            v0 = self._vertices[face[0]]
            v1 = self._vertices[face[1]]
            v2 = self._vertices[face[2]]

            ux, uy, uz = v1[0] - v0[0], v1[1] - v0[1], v1[2] - v0[2]
            vx_vec, vy_vec, vz_vec = v2[0] - v0[0], v2[1] - v0[1], v2[2] - v0[2]

            nx = uy * vz_vec - uz * vy_vec
            ny = uz * vx_vec - ux * vz_vec
            nz = ux * vy_vec - uy * vx_vec
            if self._oriented_shell and nx*(eye_x-v0[0]) + ny*(eye_y-v0[1]) + nz*(eye_z-v0[2]) <= 0:
                continue
            norm_mag = math.sqrt(nx * nx + ny * ny + nz * nz)

            if norm_mag > 1e-6:
                nx, ny, nz = nx / norm_mag, ny / norm_mag, nz / norm_mag
                diffuse = max(0.0, nx * lx + ny * ly + nz * lz)
            else:
                diffuse = 0.5

            is_top = (norm_mag > 1e-6 and ny > 0.7)
            if is_top:
                # Top wall cut cap: refined light limestone / travertine cap
                base_r, base_g, base_b = 248, 238, 222
                intensity = 0.75 + 0.25 * diffuse
            else:
                # Vertical side walls: warm modern architectural terracotta clay
                base_r, base_g, base_b = 214, 134, 98
                intensity = 0.55 + 0.45 * diffuse

            r = int(min(255, base_r * intensity))
            g = int(min(255, base_g * intensity))
            b = int(min(255, base_b * intensity))

            color = QColor(r, g, b)
            painter.setBrush(color)
            poly = QPolygonF([QPointF(p[0], p[1]) for p in pts])
            painter.setPen(QPen(color, 0.75))
            painter.drawPolygon(poly)
            painter.setPen(edge_pen)
            for i, a in enumerate(face):
                j = (i + 1) % len(face)
                b = face[j]
                if (min(a, b), max(a, b)) not in self._internal_edges:
                    painter.drawLine(poly[i], poly[j])

        # 7. Render HUD Overlay Badges
        self._draw_hud_badges(painter, w, h)

    def _draw_building_floor_slab(self, painter: QPainter, project_func) -> None:
        """Renders an architectural floor slab specifically under the house footprint."""
        if not self._vertices:
            return

        xs = [v[0] for v in self._vertices]
        zs = [v[2] for v in self._vertices]
        pad = 0.45 * self._width_scale
        min_x, max_x = min(xs) - pad, max(xs) + pad
        min_z, max_z = min(zs) - pad, max(zs) + pad
        y_top = 0.0
        y_bot = -0.18

        # Slab Top Corners
        c1 = project_func(min_x, y_top, min_z)
        c2 = project_func(max_x, y_top, min_z)
        c3 = project_func(max_x, y_top, max_z)
        c4 = project_func(min_x, y_top, max_z)

        if not (c1 and c2 and c3 and c4):
            return

        # Material colors based on style
        if self._floor_style == 0:
            # Warm Oak Parquet
            slab_color = QColor(234, 220, 202)
            grid_pen_color = QColor(210, 194, 174)
            rim_color = QColor(156, 138, 118)
        elif self._floor_style == 1:
            # Polished Marble / Ceramic Tile
            slab_color = QColor(250, 250, 252)
            grid_pen_color = QColor(218, 226, 234)
            rim_color = QColor(138, 150, 166)
        else:
            # Modern Architectural Concrete
            slab_color = QColor(226, 230, 234)
            grid_pen_color = QColor(190, 198, 208)
            rim_color = QColor(92, 106, 124)

        # Draw Side Rim (Thickness) of Slab
        b1 = project_func(min_x, y_bot, min_z)
        b2 = project_func(max_x, y_bot, min_z)
        b3 = project_func(max_x, y_bot, max_z)
        b4 = project_func(min_x, y_bot, max_z)

        if b1 and b2 and b3 and b4:
            painter.setPen(QPen(rim_color.darker(110), 1.0))
            painter.setBrush(rim_color)
            rim_poly1 = QPolygonF([QPointF(c4[0], c4[1]), QPointF(c3[0], c3[1]), QPointF(b3[0], b3[1]), QPointF(b4[0], b4[1])])
            painter.drawPolygon(rim_poly1)
            rim_poly2 = QPolygonF([QPointF(c3[0], c3[1]), QPointF(c2[0], c2[1]), QPointF(b2[0], b2[1]), QPointF(b3[0], b3[1])])
            painter.drawPolygon(rim_poly2)

        # Draw Slab Top Surface
        painter.setPen(QPen(rim_color, 1.2))
        painter.setBrush(slab_color)
        top_poly = QPolygonF([QPointF(c1[0], c1[1]), QPointF(c2[0], c2[1]), QPointF(c3[0], c3[1]), QPointF(c4[0], c4[1])])
        painter.drawPolygon(top_poly)

        # Draw Architectural Parquet/Tile Lines across the interior floor slab
        tile_pen = QPen(grid_pen_color, 1.0)
        painter.setPen(tile_pen)

        step = 1.0 * self._width_scale
        # Lines along X
        curr_z = min_z + step
        while curr_z < max_z:
            p_start = project_func(min_x, y_top, curr_z)
            p_end = project_func(max_x, y_top, curr_z)
            if p_start and p_end:
                painter.drawLine(int(p_start[0]), int(p_start[1]), int(p_end[0]), int(p_end[1]))
            curr_z += step

        # Lines along Z
        curr_x = min_x + step
        while curr_x < max_x:
            p_start = project_func(curr_x, y_top, min_z)
            p_end = project_func(curr_x, y_top, max_z)
            if p_start and p_end:
                painter.drawLine(int(p_start[0]), int(p_start[1]), int(p_end[0]), int(p_end[1]))
            curr_x += step

    def _draw_ground_grid(self, painter: QPainter, w: int, h: int, project_func) -> None:
        """Draws subtle exterior drafting grid lines at y = -0.2 for environment reference."""
        grid_pen = QPen(QColor(self._theme.BORDER_SUBTLE), 1.0)
        grid_pen.setStyle(Qt.PenStyle.DashLine)
        painter.setPen(grid_pen)

        r = max(self._bounding_radius * 1.6, 10.0)
        steps = 12
        step_size = (2 * r) / steps
        ground_y = -0.20

        # Lines along X
        for i in range(steps + 1):
            val = -r + i * step_size
            p1 = project_func(-r, ground_y, val)
            p2 = project_func(r, ground_y, val)
            if p1 and p2:
                painter.drawLine(int(p1[0]), int(p1[1]), int(p2[0]), int(p2[1]))

            p1 = project_func(val, ground_y, -r)
            p2 = project_func(val, ground_y, r)
            if p1 and p2:
                painter.drawLine(int(p1[0]), int(p1[1]), int(p2[0]), int(p2[1]))

    def _draw_hud_badges(self, painter: QPainter, w: int, h: int) -> None:
        """Renders clean floating HUD badges with interaction tips and model stats."""
        # Bottom-Left Guide Badge
        guide_text = "Orbit: Sol Tık • Pan: Sağ Tık • Zoom: Tekerlek • Sıfırla: Çift Tık"
        guide_w = 420
        guide_h = 28
        guide_x = 16
        guide_y = h - guide_h - 14

        painter.setPen(QPen(QColor(self._theme.BORDER_DEFAULT), 1.0))
        painter.setBrush(QColor(self._theme.BG_SURFACE))
        guide_path = QPainterPath()
        guide_path.addRoundedRect(guide_x, guide_y, guide_w, guide_h, 6, 6)
        painter.drawPath(guide_path)

        painter.setPen(QColor(self._theme.TEXT_PRIMARY))
        font = painter.font()
        font.setPointSize(9)
        font.setBold(True)
        painter.setFont(font)
        painter.drawText(guide_x + 14, guide_y + 19, guide_text)

        # Top-Right Model Stats Badge
        stats_text = (
            f"3D Model: {len(self._vertices)} Köşe | "
            f"Duvar: {self._wall_height:.1f}m | "
            f"Plan Boyutu: {self._width_scale:.2f}x"
        )
        stats_w = 370
        stats_h = 28
        stats_x = w - stats_w - 16
        stats_y = 14

        stats_path = QPainterPath()
        stats_path.addRoundedRect(stats_x, stats_y, stats_w, stats_h, 6, 6)
        painter.drawPath(stats_path)
        painter.drawText(stats_x + 14, stats_y + 19, stats_text)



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
