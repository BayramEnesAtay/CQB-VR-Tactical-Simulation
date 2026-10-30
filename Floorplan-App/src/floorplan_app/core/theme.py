"""Design system tokens and constants.

Follows a restrained, professional engineering desktop aesthetic:
- Clear visual hierarchy
- Neutral light background and surfaces
- Subtle 1px borders
- Consistent spacing and crisp 3px corner radii
- High-contrast, readable typography
"""

from dataclasses import dataclass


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
