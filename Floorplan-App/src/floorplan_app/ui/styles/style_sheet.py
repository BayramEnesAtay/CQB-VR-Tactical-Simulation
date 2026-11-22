"""Application Qt StyleSheet generator adhering to the design system."""

from floorplan_app.core.theme import Metrics, Spacing, Typography, get_palette
from floorplan_app.core.config import BASE_DIR


def get_application_stylesheet(mode='light') -> str:
    """Returns the unified QSS stylesheet for the application."""
    palette = get_palette(mode)
    arrow_mode = 'dark' if mode == 'dark' else 'light'
    up_arrow = (BASE_DIR / 'assets' / 'ui' / f'up-{arrow_mode}.png').as_posix()
    down_arrow = (BASE_DIR / 'assets' / 'ui' / f'down-{arrow_mode}.png').as_posix()
    check_mark = (BASE_DIR / 'assets' / 'ui' / f'check-{arrow_mode}.png').as_posix()
    return f"""
    /* --- Global Resets & Typography --- */
    QWidget {{
        font-family: "Segoe UI";
        font-size: {Typography.SIZE_BODY};
        color: {palette.TEXT_PRIMARY};
        background-color: {palette.BG_WINDOW};
    }}

    QMainWindow {{
        background-color: {palette.BG_WINDOW};
    }}

    /* --- Splitters & Dividers --- */
    QSplitter::handle {{
        background-color: {palette.BORDER_SUBTLE};
    }}

    QSplitter::handle:horizontal {{
        width: 3px;
    }}

    QSplitter::handle:vertical {{
        height: 3px;
    }}

    QSplitter::handle:hover {{
        background-color: {palette.PRIMARY};
    }}

    /* --- Labels & Headings --- */
    QLabel {{
        background-color: transparent;
        color: {palette.TEXT_PRIMARY};
    }}

    QLabel#SectionHeader {{
        font-size: {Typography.SIZE_SECTION};
        font-weight: {Typography.WEIGHT_SEMIBOLD};
        color: {palette.TEXT_PRIMARY};
        padding: 2px 0px;
    }}

    QLabel#HeaderTitle {{
        font-size: {Typography.SIZE_HEADER};
        font-weight: {Typography.WEIGHT_BOLD};
        color: {palette.TEXT_PRIMARY};
    }}

    QLabel#HeaderSubtitle {{
        font-size: {Typography.SIZE_CAPTION};
        color: {palette.TEXT_SECONDARY};
    }}

    QLabel#MutedLabel {{
        color: {palette.TEXT_SECONDARY};
        font-size: {Typography.SIZE_CAPTION};
    }}

    QLabel#StatusLabel {{
        color: {palette.TEXT_PRIMARY};
        font-size: {Typography.SIZE_STATUS};
        padding: 0px 4px;
    }}
    QLabel[statusTone="success"] {{ color: {palette.STATUS_SUCCESS}; font-weight: 600; }}
    QLabel[statusTone="error"] {{ color: {palette.STATUS_ERROR}; font-weight: 600; }}
    QLabel[statusTone="warning"] {{ color: {palette.STATUS_WARNING}; font-weight: 600; }}
    QLabel[statusTone="processing"] {{ color: {palette.PRIMARY}; font-weight: 600; }}

    /* --- Push Buttons --- */
    QPushButton {{
        background-color: {palette.BG_SURFACE};
        border: {Metrics.BORDER_WIDTH}px solid {palette.BORDER_DEFAULT};
        border-radius: 7px;
        padding: 4px 12px;
        min-height: {Metrics.BUTTON_HEIGHT - 10}px;
        font-size: {Typography.SIZE_BODY};
        font-weight: {Typography.WEIGHT_MEDIUM};
        color: {palette.TEXT_PRIMARY};
    }}

    QPushButton:hover {{
        background-color: {palette.BG_SUBTLE};
        border-color: {palette.BORDER_DEFAULT};
    }}

    QPushButton:pressed {{
        background-color: {palette.BORDER_SUBTLE};
    }}

    QPushButton:disabled {{
        background-color: {palette.BG_SIDEBAR};
        border-color: {palette.BORDER_SUBTLE};
        color: {palette.TEXT_MUTED};
    }}

    QPushButton:checked {{
        background-color: {palette.ACCENT_EMERALD};
        border-color: {palette.ACCENT_EMERALD};
        color: {palette.TEXT_INVERTED};
        font-weight: {Typography.WEIGHT_SEMIBOLD};
    }}

    QPushButton:checked:hover {{
        background-color: {palette.ACCENT_EMERALD_HOVER};
        border-color: {palette.ACCENT_EMERALD_HOVER};
    }}

    /* Primary Action Buttons */
    QPushButton#PrimaryButton {{
        background-color: {palette.PRIMARY};
        border: {Metrics.BORDER_WIDTH}px solid {palette.PRIMARY};
        color: {palette.TEXT_INVERTED};
        font-weight: {Typography.WEIGHT_SEMIBOLD};
    }}

    QPushButton#PrimaryButton:hover {{
        background-color: {palette.PRIMARY_HOVER};
        border-color: {palette.PRIMARY_HOVER};
    }}

    QPushButton#PrimaryButton:pressed {{
        background-color: {palette.PRIMARY_PRESSED};
        border-color: {palette.PRIMARY_PRESSED};
    }}

    QPushButton#PrimaryButton:disabled {{
        background-color: {palette.PRIMARY_DISABLED};
        border-color: {palette.PRIMARY_DISABLED};
        color: {palette.TEXT_INVERTED};
    }}


    /* --- ToolButtons & Header Toolbar --- */
    QToolBar {{
        background-color: {palette.BG_SURFACE};
        border-bottom: {Metrics.BORDER_WIDTH}px solid {palette.BORDER_DEFAULT};
        spacing: {Spacing.SM}px;
        padding: 3px 6px;
    }}

    QToolButton {{
        background-color: transparent;
        border: {Metrics.BORDER_WIDTH}px solid transparent;
        border-radius: 7px;
        padding: 4px 8px;
        color: {palette.TEXT_PRIMARY};
        font-size: {Typography.SIZE_BODY};
    }}

    QToolButton:hover {{
        background-color: {palette.BG_SUBTLE};
        border-color: {palette.BORDER_SUBTLE};
    }}

    QToolButton:pressed {{
        background-color: {palette.BORDER_SUBTLE};
    }}

    QToolButton:disabled {{
        color: {palette.TEXT_MUTED};
    }}

    /* --- Panels & Frames --- */
    QFrame#SidePanel {{
        background-color: {palette.BG_SIDEBAR};
        border: {Metrics.BORDER_WIDTH}px solid {palette.BORDER_DEFAULT};
        border-radius: {Metrics.RADIUS_NONE}px;
    }}

    QFrame#PanelSection {{
        background-color: {palette.BG_SURFACE};
        border: {Metrics.BORDER_WIDTH}px solid {palette.BORDER_SUBTLE};
        border-radius: 7px;
    }}

    QFrame#WorkspaceFrame {{
        background-color: {palette.BG_SURFACE};
        border: {Metrics.BORDER_WIDTH}px solid {palette.BORDER_DEFAULT};
        border-radius: {Metrics.RADIUS_NONE}px;
    }}

    QFrame#EmptyStateContainer {{
        background-color: {palette.BG_SURFACE};
        border: 1px dashed {palette.BORDER_DEFAULT};
        border-radius: 9px;
    }}

    /* --- List Views & Trees --- */
    QListView, QTreeView, QListWidget {{
        background-color: {palette.BG_SURFACE};
        border: {Metrics.BORDER_WIDTH}px solid {palette.BORDER_SUBTLE};
        border-radius: 7px;
        selection-background-color: {palette.ACCENT_EMERALD_LIGHT};
        selection-color: {palette.TEXT_PRIMARY};
        outline: none;
    }}

    QListView::item, QListWidget::item {{
        padding: 5px 8px;
        border-bottom: 1px solid {palette.BG_WINDOW};
    }}

    QListView::item:hover, QListWidget::item:hover {{
        background-color: {palette.BG_SUBTLE};
    }}

    /* --- Status Bar --- */
    QStatusBar {{
        background-color: {palette.BG_SURFACE};
        border-top: {Metrics.BORDER_WIDTH}px solid {palette.BORDER_DEFAULT};
        min-height: {Metrics.STATUS_HEIGHT}px;
        padding: 2px 8px;
    }}

    QStatusBar::item {{
        border: none;
    }}

    /* --- Workspace Mode Bar & Parameters Bar --- */
    QFrame#WorkspaceModeBar {{
        background-color: {palette.BG_SUBTLE};
        border-bottom: 1px solid {palette.BORDER_DEFAULT};
    }}

    QFrame#WorkspaceModeBar QPushButton {{
        background-color: {palette.BG_SURFACE};
        color: {palette.TEXT_PRIMARY};
        border: 1px solid {palette.BORDER_DEFAULT};
        border-radius: 4px;
        padding: 4px 14px;
        font-weight: 600;
        font-size: 12px;
        min-height: 26px;
    }}

    QFrame#WorkspaceModeBar QPushButton:hover {{
        background-color: {palette.BG_SUBTLE};
        border-color: {palette.TEXT_MUTED};
        color: {palette.TEXT_PRIMARY};
    }}

    QFrame#WorkspaceModeBar QPushButton:checked {{
        background-color: {palette.ACCENT_EMERALD_LIGHT};
        border: 2px solid {palette.PRIMARY};
        color: {palette.PRIMARY};
        font-weight: 700;
    }}

    QFrame#WorkspaceModeBar QPushButton:checked:hover {{
        background-color: {palette.ACCENT_EMERALD_LIGHT};
        color: {palette.PRIMARY};
    }}

    QFrame#WorkspaceModeBar QPushButton:disabled {{
        background-color: {palette.BG_SUBTLE};
        border: 1px solid {palette.BORDER_SUBTLE};
        color: {palette.TEXT_MUTED};
    }}

    QFrame#Parameters3DBar {{
        background-color: {palette.BG_SURFACE};
        border-bottom: 1px solid {palette.BORDER_SUBTLE};
    }}

    QFrame#Parameters3DBar QLabel {{
        font-weight: 600;
        color: {palette.TEXT_PRIMARY};
        font-size: 12px;
    }}

    QFrame#Parameters3DBar QDoubleSpinBox,
    QFrame#Parameters3DBar QComboBox {{
        background-color: {palette.BG_SUBTLE};
        border: 1px solid {palette.BORDER_DEFAULT};
        border-radius: 4px;
        padding: 2px 6px;
        color: {palette.TEXT_PRIMARY};
        font-weight: 600;
        min-height: 24px;
    }}

    QFrame#Parameters3DBar QDoubleSpinBox:focus,
    QFrame#Parameters3DBar QComboBox:focus {{
        border-color: {palette.PRIMARY};
        background-color: {palette.BG_SURFACE};
    }}

    /* --- Progress Bar --- */
    QProgressBar {{
        background-color: {palette.BG_SUBTLE};
        border: {Metrics.BORDER_WIDTH}px solid {palette.BORDER_SUBTLE};
        border-radius: 7px;
        text-align: center;
        font-size: {Typography.SIZE_CAPTION};
        color: {palette.TEXT_PRIMARY};
        max-height: 14px;
        min-width: 140px;
    }}

    QProgressBar::chunk {{
        background-color: {palette.ACCENT_EMERALD};
        border-radius: 2px;
    }}


    /* --- ScrollBars --- */
    QScrollBar:vertical {{
        background: {palette.BG_WINDOW};
        width: 10px;
        margin: 0px;
        border-left: 1px solid {palette.BORDER_SUBTLE};
    }}

    QScrollBar::handle:vertical {{
        background: {palette.BORDER_DEFAULT};
        min-height: 20px;
        border-radius: 4px;
        margin: 2px;
    }}

    QScrollBar::handle:vertical:hover {{
        background: {palette.TEXT_SECONDARY};
    }}

    QScrollBar::add-line:vertical, QScrollBar::sub-line:vertical {{
        height: 0px;
    }}

    QScrollBar:horizontal {{
        background: {palette.BG_WINDOW};
        height: 10px;
        margin: 0px;
        border-top: 1px solid {palette.BORDER_SUBTLE};
    }}

    QScrollBar::handle:horizontal {{
        background: {palette.BORDER_DEFAULT};
        min-width: 20px;
        border-radius: 4px;
        margin: 2px;
    }}

    QScrollBar::handle:horizontal:hover {{
        background: {palette.TEXT_SECONDARY};
    }}

    QScrollBar::add-line:horizontal, QScrollBar::sub-line:horizontal {{
        width: 0px;
    }}
    /* Architectural Studio: shared controls in both color modes. */
    QTabWidget::pane {{ border: none; background: {palette.BG_SURFACE}; }}
    QTabBar::tab {{ background: {palette.BG_SURFACE}; color: {palette.TEXT_SECONDARY};
        padding: 10px 20px; border: none; margin: 4px; border-radius: 7px; }}
    QTabBar::tab:selected {{ background: {palette.ACCENT_EMERALD_LIGHT}; color: {palette.PRIMARY}; font-weight: 600; }}
    QTabBar::tab:hover {{ background: {palette.BG_SUBTLE}; }}
    QTabBar#InspectorTabBar::tab {{ padding: 7px 6px; margin: 1px; font-size: 9pt; }}
    QListWidget::item:selected {{ background: {palette.ACCENT_EMERALD_LIGHT}; color: {palette.TEXT_PRIMARY}; }}
    QLineEdit, QComboBox, QSpinBox, QDoubleSpinBox {{
        background: {palette.BG_SURFACE}; color: {palette.TEXT_PRIMARY};
        border: 1px solid {palette.BORDER_DEFAULT}; border-radius: 6px; padding: 6px 8px; min-height: 20px; }}
    QLineEdit:focus, QComboBox:focus, QSpinBox:focus, QDoubleSpinBox:focus {{ border-color: {palette.PRIMARY}; }}
    QLineEdit:disabled, QComboBox:disabled, QSpinBox:disabled, QDoubleSpinBox:disabled {{ color: {palette.TEXT_MUTED}; background: {palette.BG_SUBTLE}; }}
    QComboBox QAbstractItemView {{ background: {palette.BG_SURFACE}; color: {palette.TEXT_PRIMARY}; selection-background-color: {palette.ACCENT_EMERALD_LIGHT}; selection-color: {palette.TEXT_PRIMARY}; }}
    QSlider::groove:horizontal {{ height: 4px; background: {palette.BORDER_DEFAULT}; border-radius: 2px; }}
    QSlider::sub-page:horizontal {{ background: {palette.PRIMARY}; border-radius: 2px; }}
    QSlider::handle:horizontal {{ width: 14px; background: {palette.PRIMARY}; border-radius: 7px; margin: -5px 0; }}
    QCheckBox {{ spacing: 9px; padding: 5px 0; background: transparent; }}
    QCheckBox::indicator {{ width: 15px; height: 15px; border: 1px solid {palette.BORDER_DEFAULT}; border-radius: 4px; background: {palette.BG_SURFACE}; }}
    QCheckBox::indicator:checked {{ background: {palette.PRIMARY}; border-color: {palette.PRIMARY}; }}
    QToolButton:checked, QPushButton#ToolChoice:checked {{ background: {palette.ACCENT_EMERALD_LIGHT}; color: {palette.PRIMARY}; border: 1px solid {palette.PRIMARY}; }}
    QWidget#EditorSidebar, QWidget#EditorInspector, QWidget#EditorCenter {{ background: {palette.BG_SURFACE}; }}
    QLabel#EditorHint {{ background: {palette.BG_SUBTLE}; color: {palette.TEXT_SECONDARY}; padding: 10px; border-radius: 7px; }}
    QLabel#EditorTitle {{ font-size: 15pt; font-weight: 600; }}
    QLabel#SectionCaption {{ color: {palette.TEXT_SECONDARY}; font-size: 9pt; font-weight: 600; padding: 6px 0; }}
    QToolBar#EditorTools {{ background: {palette.BG_SURFACE}; padding: 6px; border: 1px solid {palette.BORDER_SUBTLE}; border-radius: 8px; }}
    QToolBar#ApplicationHeader {{ padding: 8px 10px; }}
    QToolTip {{ background: {palette.BG_SURFACE}; color: {palette.TEXT_PRIMARY}; border: 1px solid {palette.BORDER_DEFAULT}; padding: 7px; }}
    QMenu {{ background: {palette.BG_SURFACE}; color: {palette.TEXT_PRIMARY}; border: 1px solid {palette.BORDER_DEFAULT}; }}
    QMenu::item {{ padding: 8px 20px; }}
    QMenu::item:selected {{ background: {palette.ACCENT_EMERALD_LIGHT}; }}
    QComboBox::drop-down {{ border: none; width: 22px; }}
    QComboBox::down-arrow {{ image: url("{down_arrow}"); width: 12px; height: 12px; }}
    QSpinBox, QDoubleSpinBox, QFrame#Parameters3DBar QDoubleSpinBox {{ padding-right: 24px; }}
    QSpinBox::up-button, QDoubleSpinBox::up-button {{ subcontrol-origin: border; subcontrol-position: top right;
        width: 18px; border-left: 1px solid {palette.BORDER_DEFAULT}; background: {palette.BG_SUBTLE}; border-top-right-radius: 5px; }}
    QSpinBox::down-button, QDoubleSpinBox::down-button {{ subcontrol-origin: border; subcontrol-position: bottom right;
        width: 18px; border-left: 1px solid {palette.BORDER_DEFAULT}; background: {palette.BG_SUBTLE}; border-bottom-right-radius: 5px; }}
    QSpinBox::up-arrow, QDoubleSpinBox::up-arrow {{ image: url("{up_arrow}"); width: 10px; height: 10px; }}
    QSpinBox::down-arrow, QDoubleSpinBox::down-arrow {{ image: url("{down_arrow}"); width: 10px; height: 10px; }}
    /* Inset content keeps child viewports away from rounded panel corners. */
    QWidget#EditorSidebar, QWidget#EditorInspector, QWidget#EditorCenter {{
        background: {palette.BG_SURFACE}; border: 1px solid {palette.BORDER_SUBTLE}; border-radius: 10px; }}
    QWidget#InspectorPage, QWidget#RegionViewport {{ background: {palette.BG_SURFACE}; border: none; }}
    QToolBar#EditorTools {{ border: none; border-bottom: 1px solid {palette.BORDER_SUBTLE}; border-radius: 0; }}
    QTabBar#InspectorTabBar {{ background: {palette.BG_SURFACE}; }}
    QTabBar#InspectorTabBar::tab {{ padding: 7px 6px; margin: 1px; border-radius: 6px; }}
    QPushButton#ToolChoice {{ padding: 4px 6px; font-size: 9pt; }}
    QScrollBar:vertical {{ background: {palette.BG_SURFACE}; border: none; width: 8px; }}
    QScrollBar:horizontal {{ background: {palette.BG_SURFACE}; border: none; height: 8px; }}
    QScrollBar::add-page:vertical, QScrollBar::sub-page:vertical,
    QScrollBar::add-page:horizontal, QScrollBar::sub-page:horizontal {{ background: transparent; }}
    QAbstractScrollArea::corner {{ background: {palette.BG_SURFACE}; border: none; }}
    QSplitter#EditorSplitter::handle:horizontal {{ width: 12px; background: {palette.BG_WINDOW}; }}
    QSplitter#EditorSplitter::handle:horizontal:hover {{ background: {palette.BORDER_SUBTLE}; }}
    QCheckBox::indicator:checked {{ image: url("{check_mark}"); }}
    """
