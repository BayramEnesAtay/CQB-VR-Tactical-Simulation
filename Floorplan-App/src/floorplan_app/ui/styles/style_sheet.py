"""Application Qt StyleSheet generator adhering to the design system."""

from floorplan_app.core.theme import Metrics, Palette, Spacing, Typography


def get_application_stylesheet() -> str:
    """Returns the unified QSS stylesheet for the application."""
    return f"""
    /* --- Global Resets & Typography --- */
    QWidget {{
        font-family: {Typography.FONT_FAMILY};
        font-size: {Typography.SIZE_BODY};
        color: {Palette.TEXT_PRIMARY};
        background-color: {Palette.BG_WINDOW};
    }}

    QMainWindow {{
        background-color: {Palette.BG_WINDOW};
    }}

    /* --- Splitters & Dividers --- */
    QSplitter::handle {{
        background-color: {Palette.BORDER_SUBTLE};
    }}

    QSplitter::handle:horizontal {{
        width: 3px;
    }}

    QSplitter::handle:vertical {{
        height: 3px;
    }}

    QSplitter::handle:hover {{
        background-color: {Palette.PRIMARY};
    }}

    /* --- Labels & Headings --- */
    QLabel {{
        background-color: transparent;
        color: {Palette.TEXT_PRIMARY};
    }}

    QLabel#SectionHeader {{
        font-size: {Typography.SIZE_SECTION};
        font-weight: {Typography.WEIGHT_SEMIBOLD};
        color: {Palette.TEXT_PRIMARY};
        padding: 2px 0px;
    }}

    QLabel#HeaderTitle {{
        font-size: {Typography.SIZE_HEADER};
        font-weight: {Typography.WEIGHT_BOLD};
        color: {Palette.TEXT_PRIMARY};
    }}

    QLabel#HeaderSubtitle {{
        font-size: {Typography.SIZE_CAPTION};
        color: {Palette.TEXT_SECONDARY};
    }}

    QLabel#MutedLabel {{
        color: {Palette.TEXT_SECONDARY};
        font-size: {Typography.SIZE_CAPTION};
    }}

    QLabel#StatusLabel {{
        color: {Palette.TEXT_PRIMARY};
        font-size: {Typography.SIZE_STATUS};
        padding: 0px 4px;
    }}

    /* --- Push Buttons --- */
    QPushButton {{
        background-color: {Palette.BG_SURFACE};
        border: {Metrics.BORDER_WIDTH}px solid {Palette.BORDER_DEFAULT};
        border-radius: {Metrics.RADIUS_SM}px;
        padding: 4px 12px;
        min-height: {Metrics.BUTTON_HEIGHT - 10}px;
        font-size: {Typography.SIZE_BODY};
        font-weight: {Typography.WEIGHT_MEDIUM};
        color: {Palette.TEXT_PRIMARY};
    }}

    QPushButton:hover {{
        background-color: {Palette.BG_SUBTLE};
        border-color: {Palette.BORDER_DEFAULT};
    }}

    QPushButton:pressed {{
        background-color: {Palette.BORDER_SUBTLE};
    }}

    QPushButton:disabled {{
        background-color: {Palette.BG_SIDEBAR};
        border-color: {Palette.BORDER_SUBTLE};
        color: {Palette.TEXT_MUTED};
    }}

    QPushButton:checked {{
        background-color: {Palette.ACCENT_EMERALD};
        border-color: {Palette.ACCENT_EMERALD};
        color: {Palette.TEXT_INVERTED};
        font-weight: {Typography.WEIGHT_SEMIBOLD};
    }}

    QPushButton:checked:hover {{
        background-color: {Palette.ACCENT_EMERALD_HOVER};
        border-color: {Palette.ACCENT_EMERALD_HOVER};
    }}

    /* Primary Action Buttons */
    QPushButton#PrimaryButton {{
        background-color: {Palette.PRIMARY};
        border: {Metrics.BORDER_WIDTH}px solid {Palette.PRIMARY};
        color: {Palette.TEXT_INVERTED};
        font-weight: {Typography.WEIGHT_SEMIBOLD};
    }}

    QPushButton#PrimaryButton:hover {{
        background-color: {Palette.PRIMARY_HOVER};
        border-color: {Palette.PRIMARY_HOVER};
    }}

    QPushButton#PrimaryButton:pressed {{
        background-color: {Palette.PRIMARY_PRESSED};
        border-color: {Palette.PRIMARY_PRESSED};
    }}

    QPushButton#PrimaryButton:disabled {{
        background-color: {Palette.PRIMARY_DISABLED};
        border-color: {Palette.PRIMARY_DISABLED};
        color: {Palette.TEXT_INVERTED};
    }}


    /* --- ToolButtons & Header Toolbar --- */
    QToolBar {{
        background-color: {Palette.BG_SURFACE};
        border-bottom: {Metrics.BORDER_WIDTH}px solid {Palette.BORDER_DEFAULT};
        spacing: {Spacing.SM}px;
        padding: 3px 6px;
    }}

    QToolButton {{
        background-color: transparent;
        border: {Metrics.BORDER_WIDTH}px solid transparent;
        border-radius: {Metrics.RADIUS_SM}px;
        padding: 4px 8px;
        color: {Palette.TEXT_PRIMARY};
        font-size: {Typography.SIZE_BODY};
    }}

    QToolButton:hover {{
        background-color: {Palette.BG_SUBTLE};
        border-color: {Palette.BORDER_SUBTLE};
    }}

    QToolButton:pressed {{
        background-color: {Palette.BORDER_SUBTLE};
    }}

    QToolButton:disabled {{
        color: {Palette.TEXT_MUTED};
    }}

    /* --- Panels & Frames --- */
    QFrame#SidePanel {{
        background-color: {Palette.BG_SIDEBAR};
        border: {Metrics.BORDER_WIDTH}px solid {Palette.BORDER_DEFAULT};
        border-radius: {Metrics.RADIUS_NONE}px;
    }}

    QFrame#PanelSection {{
        background-color: {Palette.BG_SURFACE};
        border: {Metrics.BORDER_WIDTH}px solid {Palette.BORDER_SUBTLE};
        border-radius: {Metrics.RADIUS_SM}px;
    }}

    QFrame#WorkspaceFrame {{
        background-color: {Palette.BG_SURFACE};
        border: {Metrics.BORDER_WIDTH}px solid {Palette.BORDER_DEFAULT};
        border-radius: {Metrics.RADIUS_NONE}px;
    }}

    QFrame#EmptyStateContainer {{
        background-color: {Palette.BG_SURFACE};
        border: 1px dashed {Palette.BORDER_DEFAULT};
        border-radius: {Metrics.RADIUS_MD}px;
    }}

    /* --- List Views & Trees --- */
    QListView, QTreeView, QListWidget {{
        background-color: {Palette.BG_SURFACE};
        border: {Metrics.BORDER_WIDTH}px solid {Palette.BORDER_SUBTLE};
        border-radius: {Metrics.RADIUS_SM}px;
        selection-background-color: {Palette.ACCENT_EMERALD_LIGHT};
        selection-color: {Palette.TEXT_PRIMARY};
        outline: none;
    }}

    QListView::item, QListWidget::item {{
        padding: 5px 8px;
        border-bottom: 1px solid {Palette.BG_WINDOW};
    }}

    QListView::item:hover, QListWidget::item:hover {{
        background-color: {Palette.BG_SUBTLE};
    }}

    /* --- Status Bar --- */
    QStatusBar {{
        background-color: {Palette.BG_SURFACE};
        border-top: {Metrics.BORDER_WIDTH}px solid {Palette.BORDER_DEFAULT};
        min-height: {Metrics.STATUS_HEIGHT}px;
        padding: 2px 8px;
    }}

    QStatusBar::item {{
        border: none;
    }}

    /* --- Workspace Mode Bar & Parameters Bar --- */
    QFrame#WorkspaceModeBar {{
        background-color: #F8FAFC;
        border-bottom: 1px solid {Palette.BORDER_DEFAULT};
    }}

    QFrame#WorkspaceModeBar QPushButton {{
        background-color: #FFFFFF;
        color: #334155;
        border: 1px solid #CBD5E1;
        border-radius: 4px;
        padding: 4px 14px;
        font-weight: 600;
        font-size: 12px;
        min-height: 26px;
    }}

    QFrame#WorkspaceModeBar QPushButton:hover {{
        background-color: #F1F5F9;
        border-color: #94A3B8;
        color: #0F172A;
    }}

    QFrame#WorkspaceModeBar QPushButton:checked {{
        background-color: #E6F4F1;
        border: 2px solid #0F766E;
        color: #0D5D56;
        font-weight: 700;
    }}

    QFrame#WorkspaceModeBar QPushButton:checked:hover {{
        background-color: #D1EDE7;
        color: #0D5D56;
    }}

    QFrame#WorkspaceModeBar QPushButton:disabled {{
        background-color: #F1F5F9;
        border: 1px solid #E2E8F0;
        color: #94A3B8;
    }}

    QFrame#Parameters3DBar {{
        background-color: #FFFFFF;
        border-bottom: 1px solid #E2E8F0;
    }}

    QFrame#Parameters3DBar QLabel {{
        font-weight: 600;
        color: #1E293B;
        font-size: 12px;
    }}

    QFrame#Parameters3DBar QDoubleSpinBox,
    QFrame#Parameters3DBar QComboBox {{
        background-color: #F8FAFC;
        border: 1px solid #CBD5E1;
        border-radius: 4px;
        padding: 2px 6px;
        color: #0F172A;
        font-weight: 600;
        min-height: 24px;
    }}

    QFrame#Parameters3DBar QDoubleSpinBox:focus,
    QFrame#Parameters3DBar QComboBox:focus {{
        border-color: #0F766E;
        background-color: #FFFFFF;
    }}

    /* --- Progress Bar --- */
    QProgressBar {{
        background-color: {Palette.BG_SUBTLE};
        border: {Metrics.BORDER_WIDTH}px solid {Palette.BORDER_SUBTLE};
        border-radius: {Metrics.RADIUS_SM}px;
        text-align: center;
        font-size: {Typography.SIZE_CAPTION};
        color: {Palette.TEXT_PRIMARY};
        max-height: 14px;
        min-width: 140px;
    }}

    QProgressBar::chunk {{
        background-color: {Palette.ACCENT_EMERALD};
        border-radius: 2px;
    }}


    /* --- ScrollBars --- */
    QScrollBar:vertical {{
        background: {Palette.BG_WINDOW};
        width: 10px;
        margin: 0px;
        border-left: 1px solid {Palette.BORDER_SUBTLE};
    }}

    QScrollBar::handle:vertical {{
        background: {Palette.BORDER_DEFAULT};
        min-height: 20px;
        border-radius: 4px;
        margin: 2px;
    }}

    QScrollBar::handle:vertical:hover {{
        background: {Palette.TEXT_SECONDARY};
    }}

    QScrollBar::add-line:vertical, QScrollBar::sub-line:vertical {{
        height: 0px;
    }}

    QScrollBar:horizontal {{
        background: {Palette.BG_WINDOW};
        height: 10px;
        margin: 0px;
        border-top: 1px solid {Palette.BORDER_SUBTLE};
    }}

    QScrollBar::handle:horizontal {{
        background: {Palette.BORDER_DEFAULT};
        min-width: 20px;
        border-radius: 4px;
        margin: 2px;
    }}

    QScrollBar::handle:horizontal:hover {{
        background: {Palette.TEXT_SECONDARY};
    }}

    QScrollBar::add-line:horizontal, QScrollBar::sub-line:horizontal {{
        width: 0px;
    }}
    """
