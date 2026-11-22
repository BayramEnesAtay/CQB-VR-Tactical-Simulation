"""Main application window layout, lifecycle, and asynchronous conversion management."""

from pathlib import Path

from PySide6.QtCore import QThreadPool, Qt, QSettings
from PySide6.QtGui import QDragEnterEvent, QDropEvent
from PySide6.QtWidgets import (
    QFileDialog,
    QMainWindow,
    QMessageBox,
    QSplitter,
    QTabWidget,
    QWidget,
)

from floorplan_app.core.config import (
    APP_NAME,
    APP_ORG,
    LEFT_PANEL_DEFAULT_WIDTH,
    RIGHT_PANEL_DEFAULT_WIDTH,
    SUPPORTED_IMAGE_EXTENSIONS,
    WINDOW_DEFAULT_HEIGHT,
    WINDOW_DEFAULT_WIDTH,
    WINDOW_MIN_HEIGHT,
    WINDOW_MIN_WIDTH,
)
from floorplan_app.core.logger import setup_logger
from floorplan_app.services.file_manager import FileManagerService
from floorplan_app.services.pipeline.base import (
    PipelineAdapterInterface,
    PipelineResult,
)
from floorplan_app.services.pipeline.cubicasa_runtime import CubiCasaRuntimeAdapter
from floorplan_app.services.pipeline.mock import MockPipelineAdapter
from floorplan_app.services.validator import ImageValidationService
from floorplan_app.ui.components.header_toolbar import HeaderToolbar
from floorplan_app.ui.components.left_panel import LeftPanel
from floorplan_app.ui.components.right_panel import RightPanel
from floorplan_app.ui.components.status_bar import AppStatusBar
from floorplan_app.ui.components.workspace_panel import WorkspacePanel
from floorplan_app.ui.styles.style_sheet import get_application_stylesheet
from floorplan_app.workers.pipeline_worker import PipelineWorker
from floorplan_app.ui.annotation_panel import AnnotationPanel
from floorplan_app.core.theme import get_palette, qt_palette

logger = setup_logger(__name__)


class MainWindow(QMainWindow):
    """Primary desktop application window."""

    def __init__(
        self,
        adapter: PipelineAdapterInterface | None = None,
        parent: QWidget | None = None,
        settings: QSettings | None = None,
    ) -> None:
        super().__init__(parent)
        self.setWindowTitle(APP_NAME)
        self.setMinimumSize(WINDOW_MIN_WIDTH, WINDOW_MIN_HEIGHT)
        self.resize(WINDOW_DEFAULT_WIDTH, WINDOW_DEFAULT_HEIGHT)
        self._settings = settings if settings is not None else QSettings(APP_ORG, APP_NAME)
        self.setAcceptDrops(True)

        self._active_file_path: Path | None = None
        self._thread_pool = QThreadPool.globalInstance()
        self._current_worker: PipelineWorker | None = None

        # Configurable conversion adapter (Real CubiCasa pipeline by default)
        self._adapter: PipelineAdapterInterface = (
            adapter if adapter is not None else CubiCasaRuntimeAdapter()
        )

        self._setup_layout()
        self._wire_signals()
        self.apply_theme(self._settings.value('appearance/theme', 'light'), persist=False)
        self._on_tab_changed(0)
        logger.info(f"MainWindow initialized with adapter: {self._adapter.adapter_name}")

    def _setup_layout(self) -> None:
        # 1. Header Toolbar
        self.toolbar = HeaderToolbar(self)
        self.addToolBar(Qt.ToolBarArea.TopToolBarArea, self.toolbar)

        # 2. Resizable Three-Panel Horizontal Splitter
        self.splitter = QSplitter(Qt.Orientation.Horizontal, self)
        self.splitter.setChildrenCollapsible(False)

        self.left_panel = LeftPanel(self.splitter)
        self.workspace_panel = WorkspacePanel(self.splitter)
        self.right_panel = RightPanel(self.splitter)

        self.splitter.addWidget(self.left_panel)
        self.splitter.addWidget(self.workspace_panel)
        self.splitter.addWidget(self.right_panel)

        # Distribute sensible initial sizes: [Left, Workspace, Right]
        workspace_width = WINDOW_DEFAULT_WIDTH - LEFT_PANEL_DEFAULT_WIDTH - RIGHT_PANEL_DEFAULT_WIDTH
        self.splitter.setSizes([
            LEFT_PANEL_DEFAULT_WIDTH,
            workspace_width,
            RIGHT_PANEL_DEFAULT_WIDTH,
        ])

        # Ensure central workspace takes priority when resizing window
        self.splitter.setStretchFactor(0, 0)
        self.splitter.setStretchFactor(1, 1)
        self.splitter.setStretchFactor(2, 0)

        self.tabs = QTabWidget(self)
        self.tabs.addTab(self.splitter, 'Dönüştürme')
        self.annotation_panel = AnnotationPanel(self.tabs)
        self.tabs.addTab(self.annotation_panel, 'Etiketleme')
        self.tabs.currentChanged.connect(self._on_tab_changed)
        self.setCentralWidget(self.tabs)

        # 3. Status Bar
        self.status_bar = AppStatusBar(self)
        self.setStatusBar(self.status_bar)

    def _wire_signals(self) -> None:
        """Connects toolbar, side panels, and canvas events."""
        # Open file triggers
        self.toolbar.open_image_requested.connect(self._on_open_image_requested)
        self.left_panel.select_file_requested.connect(self._on_open_image_requested)

        # View actions
        self.toolbar.reset_view_requested.connect(self._reset_active_view)
        self.toolbar.theme_changed.connect(self.apply_theme)
        self.toolbar.save_requested.connect(self.annotation_panel.save)
        self.annotation_panel.workspace_changed.connect(lambda: self._on_tab_changed(self.tabs.currentIndex()))
        self.workspace_panel.zoom_changed.connect(self._on_zoom_changed)
        self.workspace_panel.file_dropped.connect(self._handle_file_selected)

        # Pipeline actions
        self.left_panel.start_conversion_requested.connect(self._on_start_conversion)
        self.left_panel.cancel_conversion_requested.connect(self._on_cancel_conversion)

        # Output & Export actions
        self.right_panel.choose_destination_requested.connect(self._on_choose_destination)
        self.right_panel.open_output_dir_requested.connect(self._on_open_output_dir_requested)
        self.right_panel.export_requested.connect(self._on_export_requested)
        self.right_panel.output_selected.connect(self._on_output_selected)

    def _on_open_image_requested(self) -> None:
        """Opens native file dialog for selecting a 2D floor-plan image."""
        if self.tabs.currentIndex() == 1:
            self.annotation_panel.open_image()
            self.toolbar.reset_btn.setEnabled(self.annotation_panel.document is not None)
            return
        formats_filter = " ".join(f"*{ext}" for ext in SUPPORTED_IMAGE_EXTENSIONS)
        file_filter = f"Floor Plan Images ({formats_filter});;All Files (*)"

        file_path_str, _ = QFileDialog.getOpenFileName(
            self,
            "Select 2D Floor Plan Image",
            "",
            file_filter,
        )

        if file_path_str:
            self._handle_file_selected(Path(file_path_str))

    def _handle_file_selected(self, file_path: Path) -> bool:
        """Validates and loads the chosen floor-plan image."""
        if self.tabs.currentIndex() == 1:
            return self.annotation_panel.load_image(file_path)
        logger.info(f"Processing selected file: {file_path}")
        self.status_bar.set_message(f"Validating {file_path.name}...")

        result = ImageValidationService.validate_image_file(file_path)

        if not result.is_valid:
            logger.warning(f"File validation failed: {result.error_message}")
            self.left_panel.set_validation_error(result.error_message or "Validation failed")
            self.status_bar.set_message("Validation failed.")
            QMessageBox.warning(
                self,
                "Invalid Floor Plan Image",
                f"Could not load '{file_path.name}':\n\n{result.error_message}",
            )
            return False

        assert result.metadata is not None
        metadata = result.metadata

        # Load image into interactive canvas
        loaded = self.workspace_panel.load_plan(metadata.file_path)
        if not loaded:
            self.status_bar.set_message("Error rendering image on canvas.")
            QMessageBox.critical(
                self,
                "Render Error",
                f"Failed to display '{metadata.file_name}' on the canvas.",
            )
            return False

        self._active_file_path = metadata.file_path
        self.left_panel.set_image_metadata(metadata)
        self.toolbar.reset_btn.setEnabled(True)
        self.right_panel.clear_outputs()
        self.status_bar.set_message(
            f"Loaded: {metadata.file_name} ({metadata.formatted_dimensions}, {metadata.formatted_file_size})"
        )
        return True

    def _on_zoom_changed(self, zoom: float) -> None:
        """Updates status bar zoom indicator."""
        percent = int(zoom * 100)
        self.status_bar.zoom_status.setText(f"Scale: {percent}%")

    def _on_start_conversion(self) -> None:
        """Launches asynchronous conversion on a background thread."""
        if not self._active_file_path:
            QMessageBox.warning(self, "No Input", "Please select a 2D floor-plan image first.")
            return

        if self._current_worker is not None and not self._current_worker.is_cancelled():
            logger.warning("Conversion job already in progress; ignoring duplicate request.")
            return

        dest_dir = self.right_panel.get_destination_path()
        dest_dir.mkdir(parents=True, exist_ok=True)

        logger.info(f"Starting conversion job for: {self._active_file_path.name}")
        self.left_panel.set_processing_state(True)
        self.status_bar.set_progress(0, visible=True)
        self.status_bar.set_engine_state("Processing [Mock]" if self._adapter.is_simulation else "Processing")
        self.status_bar.set_message("Initiating conversion pipeline...")

        worker = PipelineWorker(
            adapter=self._adapter,
            input_path=self._active_file_path,
            output_dir=dest_dir,
        )
        self._current_worker = worker

        worker.signals.progress.connect(self._on_pipeline_progress)
        worker.signals.finished.connect(self._on_pipeline_finished)
        worker.signals.error.connect(self._on_pipeline_error)
        worker.signals.cancelled.connect(self._on_pipeline_cancelled)

        self._thread_pool.start(worker)

    def _on_cancel_conversion(self) -> None:
        """Requests cooperative cancellation of the running conversion."""
        if self._current_worker:
            logger.info("User requested conversion cancellation.")
            self.status_bar.set_message("Cancelling conversion job...")
            self._current_worker.cancel()

    def _on_pipeline_progress(self, percent: int, stage_name: str) -> None:
        """Receives incremental progress from background worker."""
        self.status_bar.set_progress(percent, visible=True)
        self.status_bar.set_message(stage_name)

    def _on_pipeline_finished(self, result: PipelineResult) -> None:
        """Handles successful pipeline completion."""
        self._current_worker = None
        self.status_bar.hide_progress()
        self.status_bar.set_engine_state("Idle")
        self.left_panel.set_conversion_success(is_mock=result.is_mock)
        self.right_panel.set_output_files(result.output_files, is_mock=result.is_mock)

        # Check if 3D model was produced and prepare 3D viewport
        obj_candidates = [f for f in result.output_files if f.suffix.lower() == ".obj"]
        viewer = self.workspace_panel.viewer_3d
        has_geometry = bool(obj_candidates and viewer.load_obj(obj_candidates[0]))
        self.workspace_panel.btn_mode_3d.setEnabled(has_geometry)
        if has_geometry:
            self.workspace_panel.btn_mode_3d.setText("3D Görünüm")
        else:
            viewer.clear()

        # Automatically display neural overlay on 2D canvas if generated
        overlay_candidates = [
            f for f in result.output_files
            if ("overlay" in f.name.lower() or "rooms" in f.name.lower() or "segmentation" in f.name.lower())
            and f.suffix.lower() in [".png", ".jpg", ".jpeg"]
        ]
        if overlay_candidates:
            self.workspace_panel.load_plan(overlay_candidates[0])

        mode_str = " (Simulation Mode)" if result.is_mock else ""
        self.status_bar.set_message(f"Conversion complete{mode_str}. {len(result.output_files)} files ready.")
        if obj_candidates and not has_geometry:
            self.status_bar.set_message("2B çıktı hazır. Görüntülenecek 3B duvar bulunamadı.")

    def _on_output_selected(self, file_path: Path) -> None:
        """Displays chosen output image on canvas or 3D model in viewport."""
        if file_path.suffix.lower() in [".png", ".jpg", ".jpeg"]:
            loaded = self.workspace_panel.load_plan(file_path)
            if loaded:
                self.status_bar.set_message(f"Displaying 2D layer: {file_path.name}")
        elif file_path.suffix.lower() == ".obj":
            loaded = self.workspace_panel.load_3d_model(file_path)
            if loaded:
                self.status_bar.set_message(f"Displaying 3D Model: {file_path.name}")
        elif file_path.suffix.lower() == ".json":
            self.status_bar.set_message(f"Summary Report: {file_path.name}")



    def _on_pipeline_error(self, error_message: str) -> None:
        """Handles pipeline failure."""
        self._current_worker = None
        self.status_bar.hide_progress()
        self.status_bar.set_engine_state("Error")
        self.left_panel.set_conversion_error(error_message)
        self.status_bar.set_message("Conversion failed.")
        QMessageBox.critical(self, "Conversion Failed", error_message)

    def _on_pipeline_cancelled(self) -> None:
        """Handles pipeline cancellation."""
        self._current_worker = None
        self.status_bar.hide_progress()
        self.status_bar.set_engine_state("Idle")
        self.left_panel.set_conversion_cancelled()
        self.status_bar.set_message("Conversion was cancelled by user.")

    def _on_choose_destination(self) -> None:
        """Opens directory picker to choose output destination folder."""
        folder = QFileDialog.getExistingDirectory(self, "Select Output Destination")
        if folder:
            dest_path = Path(folder)
            self.right_panel.set_destination_path(dest_path)
            self.status_bar.set_message(f"Output folder set to: {dest_path.name}")

    def _on_open_output_dir_requested(self) -> None:
        """Opens output directory in the host OS file manager."""
        folder = self.right_panel.get_destination_path()
        opened = FileManagerService.open_in_file_manager(folder)
        if not opened:
            QMessageBox.warning(self, "Directory Error", f"Could not open directory:\n{folder}")

    def _on_export_requested(self) -> None:
        """Copies generated files to a user-chosen export directory."""
        output_files = self.right_panel.get_output_files()
        if not output_files:
            QMessageBox.information(self, "No Outputs", "No generated output files available to export.")
            return

        export_folder = QFileDialog.getExistingDirectory(self, "Select Export Target Folder")
        if not export_folder:
            return

        target_dir = Path(export_folder)
        exported = FileManagerService.export_files(output_files, target_dir)
        self.status_bar.set_message(f"Exported {len(exported)} files to: {target_dir.name}")
        QMessageBox.information(
            self,
            "Export Complete",
            f"Successfully exported {len(exported)} files to:\n{target_dir}",
        )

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
                self._handle_file_selected(path)
                return
        event.ignore()

    def _on_tab_changed(self, index):
        self.toolbar.reset_btn.setEnabled(self.annotation_panel.document is not None if index == 1
                                         else self._active_file_path is not None)
        self.toolbar.open_btn.setVisible(index == 0)
        self.toolbar.reset_btn.setVisible(index == 0)
        self.toolbar.save_btn.setVisible(index == 1)
        self.toolbar.save_btn.setEnabled(self.annotation_panel.document is not None and self.annotation_panel.worker is None)

    def createPopupMenu(self):
        # Fixed application header: do not expose Qt's toolbar visibility menu.
        return None

    def apply_theme(self, mode, persist=True):
        self.theme_mode = mode if mode in ('light', 'dark') else 'light'
        colors = get_palette(self.theme_mode)
        self.setPalette(qt_palette(colors))
        self.setStyleSheet(get_application_stylesheet(self.theme_mode))
        self.toolbar.theme_combo.blockSignals(True)
        self.toolbar.theme_combo.setCurrentIndex(self.toolbar.theme_combo.findData(self.theme_mode))
        self.toolbar.theme_combo.blockSignals(False)
        from floorplan_app.ui.components.plan_canvas import PlanCanvas
        from floorplan_app.ui.components.viewport_3d import Viewport3D
        for canvas in self.findChildren(PlanCanvas):
            canvas.set_theme(colors)
        for viewport in self.findChildren(Viewport3D):
            viewport.set_theme(colors)
        from floorplan_app.ui.components.editor_icons import tool_icon
        for key, button in self.annotation_panel.tool_buttons.items():
            button.setIcon(tool_icon(key, colors.TEXT_PRIMARY))
        if persist:
            self._settings.setValue('appearance/theme', self.theme_mode)
            self._settings.sync()

    def _reset_active_view(self):
        if self.tabs.currentIndex() == 1:
            self.annotation_panel.canvas.fit_in_view()
        else:
            self.workspace_panel.fit_view()

    def closeEvent(self, event):
        if not self.annotation_panel.can_leave():
            event.ignore()
            return
        super().closeEvent(event)
