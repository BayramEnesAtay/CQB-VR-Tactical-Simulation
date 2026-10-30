"""Right-side panel reserved for conversion outputs and export actions."""

from pathlib import Path

from PySide6.QtCore import Qt, Signal
from PySide6.QtWidgets import (
    QFrame,
    QHBoxLayout,
    QLabel,
    QListWidget,
    QListWidgetItem,
    QPushButton,
    QVBoxLayout,
    QWidget,
)

from floorplan_app.core.config import DEFAULT_OUTPUT_DIR, RIGHT_PANEL_MIN_WIDTH
from floorplan_app.core.theme import Spacing
from floorplan_app.services.file_manager import FileManagerService


class RightPanel(QFrame):
    """Side panel displaying generated outputs and file export options."""

    choose_destination_requested = Signal()
    open_output_dir_requested = Signal()
    export_requested = Signal()
    output_selected = Signal(Path)

    def __init__(self, parent: QWidget | None = None) -> None:
        super().__init__(parent)
        self.setObjectName("SidePanel")
        self.setMinimumWidth(RIGHT_PANEL_MIN_WIDTH)

        self._output_files: list[Path] = []
        self._destination_path: Path = DEFAULT_OUTPUT_DIR

        self._setup_ui()

    def _setup_ui(self) -> None:
        main_layout = QVBoxLayout(self)
        main_layout.setContentsMargins(Spacing.SM, Spacing.SM, Spacing.SM, Spacing.SM)
        main_layout.setSpacing(Spacing.MD)

        # 1. Output Files Section
        output_section = QFrame(self)
        output_section.setObjectName("PanelSection")
        output_layout = QVBoxLayout(output_section)
        output_layout.setContentsMargins(Spacing.MD, Spacing.MD, Spacing.MD, Spacing.MD)
        output_layout.setSpacing(Spacing.SM)

        section_title = QLabel("Generated Outputs", output_section)
        section_title.setObjectName("SectionHeader")
        output_layout.addWidget(section_title)

        self.output_list = QListWidget(output_section)
        self.output_list.setMinimumHeight(150)
        self.output_list.setTextElideMode(Qt.TextElideMode.ElideMiddle)
        self.output_list.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
        self.output_list.itemClicked.connect(self._on_item_clicked)
        output_layout.addWidget(self.output_list)

        self.empty_hint = QLabel("No outputs generated yet.", output_section)
        self.empty_hint.setObjectName("MutedLabel")
        output_layout.addWidget(self.empty_hint)

        main_layout.addWidget(output_section)

        # 2. Destination & Export Section
        export_section = QFrame(self)
        export_section.setObjectName("PanelSection")
        export_layout = QVBoxLayout(export_section)
        export_layout.setContentsMargins(Spacing.MD, Spacing.MD, Spacing.MD, Spacing.MD)
        export_layout.setSpacing(Spacing.SM)

        export_title = QLabel("Export & Storage", export_section)
        export_title.setObjectName("SectionHeader")
        export_layout.addWidget(export_title)

        dest_label = QLabel("Destination Directory:", export_section)
        dest_label.setObjectName("MutedLabel")
        export_layout.addWidget(dest_label)

        self.dest_path_label = QLabel(str(self._destination_path), export_section)
        self.dest_path_label.setWordWrap(True)
        export_layout.addWidget(self.dest_path_label)

        self.btn_change_dest = QPushButton("Change Directory...", export_section)
        self.btn_change_dest.clicked.connect(self.choose_destination_requested.emit)
        export_layout.addWidget(self.btn_change_dest)

        btn_row = QHBoxLayout()
        self.btn_open_folder = QPushButton("Open Folder", export_section)
        self.btn_open_folder.setEnabled(False)  # Disabled until outputs exist
        self.btn_open_folder.clicked.connect(self.open_output_dir_requested.emit)

        self.btn_export = QPushButton("Export All...", export_section)
        self.btn_export.setEnabled(False)  # Disabled until outputs exist
        self.btn_export.clicked.connect(self.export_requested.emit)

        btn_row.addWidget(self.btn_open_folder)
        btn_row.addWidget(self.btn_export)
        export_layout.addLayout(btn_row)

        main_layout.addWidget(export_section)

        # Bottom stretch
        main_layout.addStretch()

    def set_output_files(self, files: list[Path], is_mock: bool = False) -> None:
        """Populates the output files list and enables export actions."""
        self._output_files = list(files)
        self.output_list.clear()

        for file_path in self._output_files:
            size_str = FileManagerService.format_file_size(file_path.stat().st_size) if file_path.exists() else "0 B"
            tag = file_path.suffix.upper().replace(".", "") or "FILE"
            item_text = f"[{tag}] {file_path.name} ({size_str})"
            item = QListWidgetItem(item_text, self.output_list)
            item.setToolTip(str(file_path))
            self.output_list.addItem(item)

        if self._output_files:
            mode_tag = " [Simulation Mode]" if is_mock else ""
            self.empty_hint.setText(f"{len(self._output_files)} files ready{mode_tag}")
            self.btn_open_folder.setEnabled(True)
            self.btn_export.setEnabled(True)
        else:
            self.clear_outputs()

    def clear_outputs(self) -> None:
        """Resets the output panel to empty state."""
        self._output_files = []
        self.output_list.clear()
        self.empty_hint.setText("No outputs generated yet.")
        self.btn_open_folder.setEnabled(False)
        self.btn_export.setEnabled(False)

    def set_destination_path(self, path: Path) -> None:
        """Updates the active destination directory."""
        self._destination_path = Path(path).resolve()
        self.dest_path_label.setText(str(self._destination_path))

    def get_destination_path(self) -> Path:
        """Returns the currently selected destination directory."""
        return self._destination_path

    def get_output_files(self) -> list[Path]:
        """Returns the list of generated output file paths."""
        return list(self._output_files)

    def _on_item_clicked(self, item: QListWidgetItem) -> None:
        """Emits output_selected for the clicked file item."""
        idx = self.output_list.row(item)
        if 0 <= idx < len(self._output_files):
            self.output_selected.emit(self._output_files[idx])

