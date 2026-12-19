"""Central workspace panel with mode bar and interactive 2D plan canvas."""

from pathlib import Path

from PySide6.QtCore import Qt, Signal
from PySide6.QtGui import QDragEnterEvent, QDropEvent, QKeySequence, QShortcut
from PySide6.QtWidgets import (
    QButtonGroup,
    QComboBox,
    QDoubleSpinBox,
    QFrame,
    QGridLayout,
    QHBoxLayout,
    QLabel,
    QPushButton,
    QSizePolicy,
    QSpinBox,
    QStackedWidget,
    QVBoxLayout,
    QWidget,
)

from floorplan_app.core.config import SUPPORTED_IMAGE_EXTENSIONS, WORKSPACE_MIN_WIDTH
from floorplan_app.core.theme import Spacing
from floorplan_app.ui.components.plan_canvas import PlanCanvas
from floorplan_app.ui.components.viewport_3d import Viewport3D


class WorkspacePanel(QFrame):
    """Central view area hosting the 2D interactive canvas and interactive 3D model viewport."""

    file_dropped = Signal(Path)
    zoom_changed = Signal(float)
    wall_edits_changed = Signal(list)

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
        mode_bar.setFixedHeight(40)
        mode_layout = QHBoxLayout(mode_bar)
        mode_layout.setContentsMargins(Spacing.MD, Spacing.XS, Spacing.MD, Spacing.XS)
        mode_layout.setSpacing(Spacing.SM)

        self.btn_mode_2d = QPushButton("2D Kat Planı", mode_bar)
        self.btn_mode_2d.setCheckable(True)
        self.btn_mode_2d.setChecked(True)
        self.btn_mode_2d.setCursor(Qt.CursorShape.PointingHandCursor)
        self.btn_mode_2d.clicked.connect(self.show_2d_mode)
        mode_layout.addWidget(self.btn_mode_2d)

        self.btn_mode_edit = QPushButton("Düzelt", mode_bar)
        self.btn_mode_edit.setToolTip("Duvar boşluklarını fırçayla kapat veya gereksiz parçaları sil.")
        self.btn_mode_edit.setCheckable(True)
        self.btn_mode_edit.setEnabled(False)
        self.btn_mode_edit.setCursor(Qt.CursorShape.PointingHandCursor)
        self.btn_mode_edit.clicked.connect(self.show_edit_mode)
        mode_layout.addWidget(self.btn_mode_edit)

        self.btn_mode_3d = QPushButton("3D Görünüm", mode_bar)
        self.btn_mode_3d.setToolTip('Dönüştürme tamamlandığında 3B modeli inceleyebilirsin.')
        self.btn_mode_3d.setCheckable(True)
        self.btn_mode_3d.setEnabled(False)  # Explicitly pending until conversion
        self.btn_mode_3d.setCursor(Qt.CursorShape.PointingHandCursor)
        self.btn_mode_3d.clicked.connect(self.show_3d_mode)
        mode_layout.addWidget(self.btn_mode_3d)

        mode_layout.addStretch()

        self.viewport_badge = QLabel("Ölçek: 100% | Mod: 2D Plan", mode_bar)
        self.viewport_badge.setObjectName("MutedLabel")
        self.viewport_badge.setSizePolicy(QSizePolicy.Policy.Ignored, QSizePolicy.Policy.Preferred)
        mode_layout.addWidget(self.viewport_badge)

        main_layout.addWidget(mode_bar, stretch=0)

        # 1.5 3D Parameters Bar (Visible only when in 3D Mode)
        self.bar_3d_controls = QFrame(self)
        self.bar_3d_controls.setObjectName("Parameters3DBar")
        self.bar_3d_controls.setFixedHeight(80)
        p_layout = QGridLayout(self.bar_3d_controls)
        p_layout.setContentsMargins(Spacing.MD, Spacing.XS, Spacing.MD, Spacing.XS)
        p_layout.setSpacing(Spacing.MD)

        lbl_h = QLabel("Yükseklik", self.bar_3d_controls)
        self.spin_height = QDoubleSpinBox(self.bar_3d_controls)
        self.spin_height.setRange(1.0, 6.0)
        self.spin_height.setSingleStep(0.1)
        self.spin_height.setValue(2.8)
        self.spin_height.setSuffix(" m")
        self.spin_height.setFixedWidth(104)
        self.spin_height.setToolTip("Duvar yüksekliğini ayarlar (metre)")

        lbl_w = QLabel("Ölçek", self.bar_3d_controls)
        self.spin_scale = QDoubleSpinBox(self.bar_3d_controls)
        self.spin_scale.setRange(0.4, 3.5)
        self.spin_scale.setSingleStep(0.05)
        self.spin_scale.setValue(1.0)
        self.spin_scale.setSuffix(" x")
        self.spin_scale.setFixedWidth(104)
        self.spin_scale.setToolTip("Planın genel taban boyutunu her iki yönde de (en ve boy) dengeli büyütüp küçültür")

        lbl_f = QLabel("Zemin", self.bar_3d_controls)
        self.combo_floor = QComboBox(self.bar_3d_controls)
        self.combo_floor.addItems(["Parke", "Mermer", "Beton"])
        self.combo_floor.setMinimumWidth(100)
        self.combo_floor.setToolTip("Bina zemin döşeme stilini seçin")

        self.btn_reset_cam = QPushButton("Sıfırla", self.bar_3d_controls)
        self.btn_reset_cam.setToolTip("3D kamera açısını ve mesafesini sıfırlar")

        for column, (label, control) in enumerate([(lbl_h, self.spin_height),
            (lbl_w, self.spin_scale), (lbl_f, self.combo_floor)]):
            p_layout.addWidget(label, 0, column)
            p_layout.addWidget(control, 1, column)
        p_layout.addWidget(self.btn_reset_cam, 1, 3)
        p_layout.setColumnStretch(2, 1)

        self.bar_3d_controls.setVisible(False)
        main_layout.addWidget(self.bar_3d_controls, stretch=0)

        # 1.6 Quick Wall Edit Bar (Visible only when in Düzelt Mode)
        self.bar_edit_controls = QFrame(self)
        self.bar_edit_controls.setObjectName("Parameters3DBar")
        self.bar_edit_controls.setFixedHeight(46)
        e_layout = QHBoxLayout(self.bar_edit_controls)
        e_layout.setContentsMargins(Spacing.MD, Spacing.XS, Spacing.MD, Spacing.XS)
        e_layout.setSpacing(Spacing.SM)

        self._edit_tool_group = QButtonGroup(self)
        self._edit_tool_group.setExclusive(True)

        self.btn_tool_draw = QPushButton("Duvar Çiz", self.bar_edit_controls)
        self.btn_tool_draw.setCheckable(True)
        self.btn_tool_draw.setChecked(True)
        self.btn_tool_draw.setCursor(Qt.CursorShape.PointingHandCursor)
        self.btn_tool_draw.setToolTip("Sol tıkla duvar çizerek boşlukları kapat (Sağ tık: kaydır)")
        self._edit_tool_group.addButton(self.btn_tool_draw)
        e_layout.addWidget(self.btn_tool_draw)

        self.btn_tool_erase = QPushButton("Sil", self.bar_edit_controls)
        self.btn_tool_erase.setCheckable(True)
        self.btn_tool_erase.setCursor(Qt.CursorShape.PointingHandCursor)
        self.btn_tool_erase.setToolTip("Sol tıkla gereksiz duvar parçalarını sil (Sağ tık: kaydır)")
        self._edit_tool_group.addButton(self.btn_tool_erase)
        e_layout.addWidget(self.btn_tool_erase)

        lbl_brush = QLabel("Fırça", self.bar_edit_controls)
        e_layout.addWidget(lbl_brush)
        self.spin_brush = QSpinBox(self.bar_edit_controls)
        self.spin_brush.setRange(2, 30)
        self.spin_brush.setValue(8)
        self.spin_brush.setSuffix(" px")
        self.spin_brush.setFixedWidth(78)
        self.spin_brush.setToolTip("Fırça yarıçapı (plan pikseli)")
        e_layout.addWidget(self.spin_brush)

        self.btn_edit_undo = QPushButton("Geri Al", self.bar_edit_controls)
        self.btn_edit_undo.setEnabled(False)
        self.btn_edit_undo.setToolTip("Son çizimi geri al (Ctrl+Z)")
        e_layout.addWidget(self.btn_edit_undo)

        self.btn_edit_reset = QPushButton("Orijinale Dön", self.bar_edit_controls)
        self.btn_edit_reset.setEnabled(False)
        self.btn_edit_reset.setToolTip("Tüm manuel düzeltmeleri temizle")
        e_layout.addWidget(self.btn_edit_reset)

        e_layout.addStretch()
        self.edit_status_label = QLabel("Çizim sonrası 3B otomatik güncellenir", self.bar_edit_controls)
        self.edit_status_label.setObjectName("MutedLabel")
        e_layout.addWidget(self.edit_status_label)

        self.bar_edit_controls.setVisible(False)
        main_layout.addWidget(self.bar_edit_controls, stretch=0)


        # 2. Stacked View Area (Empty State vs. 2D Interactive Canvas vs. 3D Viewport)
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
        description.setWordWrap(True)
        description.setAlignment(Qt.AlignmentFlag.AlignCenter)
        box_layout.addWidget(description)

        empty_layout.addWidget(empty_box)
        self.stack.addWidget(empty_container)

        # Page 1: 2D Plan Canvas
        self.canvas = PlanCanvas(self.stack)
        self.canvas.zoom_changed.connect(self._on_canvas_zoom_changed)
        self.canvas.file_dropped.connect(self.file_dropped.emit)
        self.canvas.strokes_changed.connect(self._on_canvas_strokes_changed)
        self.stack.addWidget(self.canvas)

        # Page 2: 3D Viewport
        self.viewer_3d = Viewport3D(self.stack)
        self.stack.addWidget(self.viewer_3d)

        # Wire quick wall edit controls
        self.btn_tool_draw.clicked.connect(lambda: self.canvas.set_edit_mode("draw"))
        self.btn_tool_erase.clicked.connect(lambda: self.canvas.set_edit_mode("erase"))
        self.spin_brush.valueChanged.connect(self.canvas.set_brush_radius)
        self.btn_edit_undo.clicked.connect(self.canvas.undo_stroke)
        self.btn_edit_reset.clicked.connect(lambda: self.canvas.reset_strokes(True))
        self._undo_shortcut = QShortcut(QKeySequence.StandardKey.Undo, self)
        self._undo_shortcut.activated.connect(self._on_undo_shortcut)

        # Wire 3D parameter controls to viewer
        self.spin_height.valueChanged.connect(self.viewer_3d.set_wall_height)
        self.spin_scale.valueChanged.connect(self.viewer_3d.set_width_scale)
        self.combo_floor.currentIndexChanged.connect(self.viewer_3d.set_floor_style)
        self.btn_reset_cam.clicked.connect(self.viewer_3d.reset_view)

        main_layout.addWidget(self.stack, stretch=1)

    def load_plan(self, file_path: Path) -> bool:
        """Loads plan image into the canvas and displays the canvas view."""
        success = self.canvas.load_image(file_path)
        if not success:
            self.stack.setCurrentIndex(0)
            return False
        self.show_2d_mode()
        self.canvas.fit_in_view()
        return True

    def load_3d_model(self, file_path: Path, baked_width_scale: float = 1.0) -> bool:
        """Loads OBJ model into the 3D viewport and switches to 3D mode."""
        success = self.viewer_3d.load_obj(file_path, baked_width_scale=baked_width_scale)
        if success:
            self.btn_mode_3d.setEnabled(True)
            self.btn_mode_3d.setText("3D Görünüm")
            self.spin_height.blockSignals(True)
            self.spin_height.setValue(self.viewer_3d._wall_height)
            self.spin_height.blockSignals(False)
            self.spin_scale.blockSignals(True)
            self.spin_scale.setValue(self.viewer_3d._width_scale)
            self.spin_scale.blockSignals(False)
            self.show_3d_mode()
            return True
        return False

    def set_edit_available(self, available: bool) -> None:
        """Enables or disables quick Düzelt mode after a conversion finishes."""
        self.btn_mode_edit.setEnabled(bool(available))
        if not available:
            self.canvas.reset_strokes(emit_signal=False)
            self.btn_edit_undo.setEnabled(False)
            self.btn_edit_reset.setEnabled(False)
            if self.btn_mode_edit.isChecked():
                self.show_2d_mode()

    def set_rebuild_busy(self, busy: bool) -> None:
        if busy:
            self.edit_status_label.setText("3B güncelleniyor...")
        else:
            count = len(self.canvas.get_strokes())
            self.edit_status_label.setText(
                f"{count} düzeltme uygulandı • 3B güncel" if count else "Çizim sonrası 3B otomatik güncellenir"
            )

    def _on_canvas_strokes_changed(self, strokes: list) -> None:
        has_strokes = len(strokes) > 0
        self.btn_edit_undo.setEnabled(has_strokes)
        self.btn_edit_reset.setEnabled(has_strokes)
        self.wall_edits_changed.emit(strokes)

    def _on_undo_shortcut(self) -> None:
        if self.btn_mode_edit.isChecked() and self.canvas.get_strokes():
            self.canvas.undo_stroke()

    def show_2d_mode(self) -> None:
        """Switches workspace display to 2D Plan view."""
        self.btn_mode_2d.setChecked(True)
        self.btn_mode_edit.setChecked(False)
        self.btn_mode_3d.setChecked(False)
        self.bar_3d_controls.setVisible(False)
        self.bar_edit_controls.setVisible(False)
        self.canvas.set_edit_mode(None)
        if self.canvas.has_image():
            self.stack.setCurrentIndex(1)
            percent = int(self.canvas._current_zoom * 100)
            self.viewport_badge.setText(f"Ölçek: {percent}% | Mod: 2D Plan")
        else:
            self.stack.setCurrentIndex(0)
            self.viewport_badge.setText("Ölçek: 100% | Mod: 2D Plan")

    def show_edit_mode(self) -> None:
        """Switches workspace display to quick 2D wall edit mode."""
        if not self.btn_mode_edit.isEnabled() or not self.canvas.has_image():
            self.btn_mode_edit.setChecked(False)
            return
        self.btn_mode_2d.setChecked(False)
        self.btn_mode_edit.setChecked(True)
        self.btn_mode_3d.setChecked(False)
        self.bar_3d_controls.setVisible(False)
        self.bar_edit_controls.setVisible(True)
        self.stack.setCurrentIndex(1)
        tool = "erase" if self.btn_tool_erase.isChecked() else "draw"
        self.canvas.set_brush_radius(self.spin_brush.value())
        self.canvas.set_edit_mode(tool)
        percent = int(self.canvas._current_zoom * 100)
        self.viewport_badge.setText(f"Ölçek: {percent}% | Mod: Düzelt")

    def show_3d_mode(self) -> None:
        """Switches workspace display to interactive 3D model view."""
        if not self.viewer_3d.has_model():
            return
        self.btn_mode_2d.setChecked(False)
        self.btn_mode_edit.setChecked(False)
        self.btn_mode_3d.setChecked(True)
        self.bar_3d_controls.setVisible(True)
        self.bar_edit_controls.setVisible(False)
        self.canvas.set_edit_mode(None)
        self.stack.setCurrentIndex(2)
        self.viewer_3d.setFocus(Qt.FocusReason.OtherFocusReason)
        v_count = len(self.viewer_3d._vertices)
        f_count = len(self.viewer_3d._faces)
        self.viewport_badge.setText(f"3D Model ({v_count} köşe, {f_count} yüzey) | Mod: 3D Görünüm")

    def clear_plan(self) -> None:
        """Clears active plan and 3D model, returning to empty state."""
        self.canvas.clear_image()
        self.viewer_3d.clear()
        self.bar_3d_controls.setVisible(False)
        self.bar_edit_controls.setVisible(False)
        self.btn_mode_edit.setEnabled(False)
        self.btn_mode_3d.setEnabled(False)
        self.btn_mode_3d.setText("3D Görünüm")
        self.show_2d_mode()


    def fit_view(self) -> None:
        """Fits current view (2D plan fit or 3D camera reset)."""
        if self.stack.currentIndex() == 1:
            self.canvas.fit_in_view()
        elif self.stack.currentIndex() == 2:
            self.viewer_3d.reset_view()

    def _on_canvas_zoom_changed(self, zoom: float) -> None:
        if self.stack.currentIndex() == 1:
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
