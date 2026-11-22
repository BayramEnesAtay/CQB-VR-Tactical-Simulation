"""Design system tokens and constants.

Follows a restrained, professional engineering desktop aesthetic:
- Clear visual hierarchy
- Neutral light background and surfaces
- Subtle 1px borders
- Consistent spacing and crisp 3px corner radii
- High-contrast, readable typography
"""

from dataclasses import dataclass, replace


@dataclass(frozen=True)
class Palette:
    """Warm architectural terracotta and forest emerald palette (no blue, no purple)."""
    # Backgrounds
    BG_WINDOW: str = "#F6F5F2"         # Warm architectural stone background
    BG_SURFACE: str = "#FFFFFF"        # Clean workspace & cards surface
    BG_SIDEBAR: str = "#EFECE6"        # Warm stone sidebar
    BG_HEADER: str = "#E7E3DA"         # Toolbar & header background
    BG_SUBTLE: str = "#F0EDE6"         # Subtle item background
    
    # Borders
    BORDER_DEFAULT: str = "#D5CFBF"    # Standard 1px panel/widget border
    BORDER_SUBTLE: str = "#E3DED2"     # Inner dividers
    BORDER_FOCUS: str = "#0F766E"      # Emerald focus highlight
    
    # Typography
    TEXT_PRIMARY: str = "#1C2421"      # High-contrast deep graphite text
    TEXT_SECONDARY: str = "#5C6660"    # Secondary descriptions and labels
    TEXT_MUTED: str = "#8E9892"        # Disabled / placeholder text
    TEXT_INVERTED: str = "#FFFFFF"     # Text on dark accents
    
    # Primary Action Accent (Rich Terracotta / Burnt Sienna)
    PRIMARY: str = "#C2410C"
    PRIMARY_HOVER: str = "#EA580C"
    PRIMARY_PRESSED: str = "#9A3412"
    PRIMARY_DISABLED: str = "#FDBA74"

    # Secondary Accent (Deep Forest Emerald)
    ACCENT_EMERALD: str = "#0F766E"
    ACCENT_EMERALD_HOVER: str = "#115E59"
    ACCENT_EMERALD_LIGHT: str = "#E6F4F1"

    # Status Indicators
    STATUS_SUCCESS: str = "#15803D"
    STATUS_WARNING: str = "#D97706"
    STATUS_ERROR: str = "#B91C1C"
    STATUS_NEUTRAL: str = "#5C6660"



@dataclass(frozen=True)
class Typography:
    """Standardized typography hierarchy."""
    FONT_FAMILY: str = 'system-ui, -apple-system, "Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif'
    MONO_FONT_FAMILY: str = '"Consolas", "Cascadia Code", "Courier New", monospace'

    # Font Sizes in points (pt)
    SIZE_HEADER: str = "12pt"
    SIZE_SECTION: str = "11pt"
    SIZE_BODY: str = "10pt"
    SIZE_CAPTION: str = "9pt"
    SIZE_STATUS: str = "9pt"

    # Font Weights
    WEIGHT_NORMAL: str = "normal"
    WEIGHT_MEDIUM: str = "500"
    WEIGHT_SEMIBOLD: str = "600"
    WEIGHT_BOLD: str = "bold"


@dataclass(frozen=True)
class Spacing:
    """Predictable spacing scale in pixels."""
    XS: int = 4
    SM: int = 8
    MD: int = 12
    LG: int = 16
    XL: int = 24


@dataclass(frozen=True)
class Metrics:
    """Border and corner radius rules."""
    BORDER_WIDTH: int = 1
    RADIUS_NONE: int = 0
    RADIUS_SM: int = 3
    RADIUS_MD: int = 4
    BUTTON_HEIGHT: int = 28
    INPUT_HEIGHT: int = 28
    HEADER_HEIGHT: int = 36
    STATUS_HEIGHT: int = 24


def get_palette(mode='light'):
    """Return per-window colors without changing shared global theme state."""
    light = replace(Palette(), BG_WINDOW='#efede7', BG_SURFACE='#fcfbf7',
        BG_SIDEBAR='#fcfbf7', BG_HEADER='#fcfbf7', BG_SUBTLE='#f1eee7',
        BORDER_DEFAULT='#d7d0c2', BORDER_SUBTLE='#e2ddd2', BORDER_FOCUS='#a5583d',
        TEXT_PRIMARY='#343a32', TEXT_SECONDARY='#666c60', TEXT_MUTED='#85897f',
        PRIMARY='#a5583d', PRIMARY_HOVER='#90482f', PRIMARY_PRESSED='#7c3c27',
        PRIMARY_DISABLED='#c9b6a8', ACCENT_EMERALD='#a5583d',
        ACCENT_EMERALD_HOVER='#90482f', ACCENT_EMERALD_LIGHT='#f4e7de')
    if mode != 'dark':
        return light
    return replace(light, BG_WINDOW='#1c201e', BG_SURFACE='#252b27',
        BG_SIDEBAR='#252b27', BG_HEADER='#252b27', BG_SUBTLE='#303832',
        BORDER_DEFAULT='#485047', BORDER_SUBTLE='#3b433c', BORDER_FOCUS='#e4ad8f',
        TEXT_PRIMARY='#f0eee5', TEXT_SECONDARY='#c3c9bc', TEXT_MUTED='#a0a99a',
        TEXT_INVERTED='#241e19', PRIMARY='#e4ad8f', PRIMARY_HOVER='#efc4a9',
        PRIMARY_PRESSED='#d3997a', PRIMARY_DISABLED='#64574b',
        ACCENT_EMERALD='#e4ad8f', ACCENT_EMERALD_HOVER='#efc4a9',
        ACCENT_EMERALD_LIGHT='#49392f', STATUS_SUCCESS='#a5ca9b',
        STATUS_WARNING='#edc17d', STATUS_ERROR='#f39d91', STATUS_NEUTRAL='#bcc5b7')


def qt_palette(colors):
    from PySide6.QtGui import QColor, QPalette
    result = QPalette()
    for role, color in [('Window', colors.BG_WINDOW), ('WindowText', colors.TEXT_PRIMARY),
        ('Base', colors.BG_SURFACE), ('AlternateBase', colors.BG_SUBTLE),
        ('Text', colors.TEXT_PRIMARY), ('Button', colors.BG_SURFACE),
        ('ButtonText', colors.TEXT_PRIMARY), ('Highlight', colors.PRIMARY),
        ('HighlightedText', colors.TEXT_INVERTED), ('ToolTipBase', colors.BG_SURFACE),
        ('ToolTipText', colors.TEXT_PRIMARY), ('PlaceholderText', colors.TEXT_MUTED)]:
        result.setColor(getattr(QPalette.ColorRole, role), QColor(color))
    result.setColor(QPalette.ColorGroup.Disabled, QPalette.ColorRole.Text, QColor(colors.TEXT_MUTED))
    result.setColor(QPalette.ColorGroup.Disabled, QPalette.ColorRole.ButtonText, QColor(colors.TEXT_MUTED))
    return result
