"""Left-side input and action panel."""

from PySide6.QtCore import Signal
from PySide6.QtWidgets import (
    QFrame,
    QDoubleSpinBox,
    QGridLayout,
    QHBoxLayout,
    QLabel,
    QPushButton,
    QVBoxLayout,
    QWidget,
)

from floorplan_app.core.config import LEFT_PANEL_MIN_WIDTH, SUPPORTED_IMAGE_EXTENSIONS
from floorplan_app.core.theme import Spacing


class LeftPanel(QFrame):
    """Side panel for input file selection, metadata inspection, and conversion actions."""

    select_file_requested = Signal()
    start_conversion_requested = Signal()
    cancel_conversion_requested = Signal()

    def __init__(self, parent: QWidget | None = None) -> None:
        super().__init__(parent)
        self.setObjectName("SidePanel")
        self.setMinimumWidth(LEFT_PANEL_MIN_WIDTH)
        self._setup_ui()

    def _setup_ui(self) -> None:
        main_layout = QVBoxLayout(self)
        main_layout.setContentsMargins(Spacing.SM, Spacing.SM, Spacing.SM, Spacing.SM)
        main_layout.setSpacing(Spacing.MD)

        # 1. Input Section
        input_section = QFrame(self)
        input_section.setObjectName("PanelSection")
        input_layout = QVBoxLayout(input_section)
        input_layout.setContentsMargins(Spacing.MD, Spacing.MD, Spacing.MD, Spacing.MD)
        input_layout.setSpacing(Spacing.SM)

        section_title = QLabel("Input Floor Plan", input_section)
        section_title.setObjectName("SectionHeader")
        input_layout.addWidget(section_title)

        self.select_btn = QPushButton("Select Floor Plan...", input_section)
        self.select_btn.clicked.connect(self.select_file_requested.emit)
        input_layout.addWidget(self.select_btn)

        supported_ext = ", ".join(ext.upper().replace(".", "") for ext in SUPPORTED_IMAGE_EXTENSIONS)
        format_hint = QLabel(f"Formats: {supported_ext}", input_section)
        format_hint.setObjectName("MutedLabel")
        format_hint.setWordWrap(True)
        input_layout.addWidget(format_hint)

        # File Properties Table
        props_frame = QFrame(input_section)
        props_layout = QGridLayout(props_frame)
        props_layout.setContentsMargins(0, Spacing.XS, 0, 0)
        props_layout.setSpacing(Spacing.XS)

        lbl_file = QLabel("File:", props_frame)
        lbl_file.setObjectName("MutedLabel")
        self.val_file = QLabel("None loaded", props_frame)
        self.val_file.setWordWrap(True)

        lbl_res = QLabel("Dimensions:", props_frame)
        lbl_res.setObjectName("MutedLabel")
        self.val_res = QLabel("—", props_frame)

        lbl_size = QLabel("File Size:", props_frame)
        lbl_size.setObjectName("MutedLabel")
        self.val_size = QLabel("—", props_frame)

        props_layout.addWidget(lbl_file, 0, 0)
        props_layout.addWidget(self.val_file, 0, 1)
        props_layout.addWidget(lbl_res, 1, 0)
        props_layout.addWidget(self.val_res, 1, 1)
        props_layout.addWidget(lbl_size, 2, 0)
        props_layout.addWidget(self.val_size, 2, 1)

        input_layout.addWidget(props_frame)
        main_layout.addWidget(input_section)

        # 2. Conversion Action Section
        action_section = QFrame(self)
        action_section.setObjectName("PanelSection")
        action_layout = QVBoxLayout(action_section)
        action_layout.setContentsMargins(Spacing.MD, Spacing.MD, Spacing.MD, Spacing.MD)
        action_layout.setSpacing(Spacing.SM)

        action_title = QLabel("Conversion Pipeline", action_section)
        action_title.setObjectName("SectionHeader")
        action_layout.addWidget(action_title)

        self.plan_length = QDoubleSpinBox(action_section)
        self.plan_length.setRange(0.5, 200.0)
        self.plan_length.setDecimals(2)
        self.plan_length.setValue(10.24)
        self.plan_length.setSuffix(" m")
        self.plan_length.setToolTip("Planın gerçek uzun kenarını biliyorsanız girin; varsayılan değer tahmindir.")
        action_layout.addWidget(QLabel("Plan uzun kenarı", action_section))
        action_layout.addWidget(self.plan_length)

        action_btn_layout = QHBoxLayout()
        action_btn_layout.setSpacing(Spacing.SM)

        self.convert_btn = QPushButton("Start Conversion", action_section)
        self.convert_btn.setObjectName("PrimaryButton")
        self.convert_btn.setEnabled(False)  # Disabled until valid input is loaded
        self.convert_btn.clicked.connect(self.start_conversion_requested.emit)
        action_btn_layout.addWidget(self.convert_btn, stretch=1)

        self.cancel_btn = QPushButton("Cancel", action_section)
        self.cancel_btn.setVisible(False)
        self.cancel_btn.clicked.connect(self.cancel_conversion_requested.emit)
        action_btn_layout.addWidget(self.cancel_btn)

        action_layout.addLayout(action_btn_layout)

        status_box = QHBoxLayout()
        status_title = QLabel("Status:", action_section)
        status_title.setObjectName("MutedLabel")
        self.status_val = QLabel("Awaiting Input", action_section)
        self.status_val.setObjectName("StatusLabel")
        status_box.addWidget(status_title)
        status_box.addWidget(self.status_val)
        status_box.addStretch()
        action_layout.addLayout(status_box)

        main_layout.addWidget(action_section)

        # Stretch at bottom to keep panels neatly aligned at top
        main_layout.addStretch()

    def set_image_metadata(self, metadata) -> None:
        """Populates file details and enables conversion action."""
        self.val_file.setText(metadata.file_name)
        self.val_res.setText(metadata.formatted_dimensions)
        self.val_size.setText(metadata.formatted_file_size)
        self.status_val.setText("Plan Verified")
        self._set_status_tone("success")
        self.convert_btn.setEnabled(True)
        self.convert_btn.setText("Start Conversion")
        self.cancel_btn.setVisible(False)

    def clear_metadata(self) -> None:
        """Resets the metadata labels to empty state and disables conversion."""
        self.val_file.setText("None loaded")
        self.val_res.setText("—")
        self.val_size.setText("—")
        self.status_val.setText("Awaiting Input")
        self._set_status_tone("")
        self.convert_btn.setEnabled(False)
        self.convert_btn.setText("Start Conversion")
        self.cancel_btn.setVisible(False)

    def set_validation_error(self, error_msg: str) -> None:
        """Displays validation failure state."""
        self.status_val.setText("Validation Failed")
        self._set_status_tone("error")
        self.convert_btn.setEnabled(False)

    def set_processing_state(self, is_processing: bool) -> None:
        """Updates controls when conversion starts or finishes."""
        self.plan_length.setEnabled(not is_processing)
        if is_processing:
            self.select_btn.setEnabled(False)
            self.convert_btn.setEnabled(False)
            self.convert_btn.setText("Converting...")
            self.cancel_btn.setVisible(True)
            self.cancel_btn.setEnabled(True)
            self.status_val.setText("Processing...")
            self._set_status_tone("processing")
        else:
            self.select_btn.setEnabled(True)
            self.convert_btn.setEnabled(True)
            self.convert_btn.setText("Start Conversion")
            self.cancel_btn.setVisible(False)
            self.cancel_btn.setEnabled(False)

    def set_conversion_success(self, is_mock: bool = False) -> None:
        """Updates controls upon successful conversion."""
        self.set_processing_state(False)
        tag = " [Simulation]" if is_mock else ""
        self.status_val.setText(f"Completed{tag}")
        self._set_status_tone("success")

    def set_conversion_error(self, message: str) -> None:
        """Updates controls upon conversion error."""
        self.set_processing_state(False)
        self.status_val.setText("Conversion Failed")
        self._set_status_tone("error")

    def set_conversion_cancelled(self) -> None:
        """Updates controls upon cancellation."""
        self.set_processing_state(False)
        self.status_val.setText("Cancelled")
        self._set_status_tone("warning")

    def _set_status_tone(self, tone):
        self.status_val.setProperty('statusTone', tone)
        self.status_val.style().unpolish(self.status_val)
        self.status_val.style().polish(self.status_val)
        self.status_val.update()
