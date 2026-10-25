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
    """Restrained light color palette."""
    # Backgrounds
    BG_WINDOW: str = "#F8F9FA"         # Overall window background
    BG_SURFACE: str = "#FFFFFF"        # Main workspace & cards surface
    BG_SIDEBAR: str = "#F3F4F6"        # Side panels background
    BG_HEADER: str = "#ECEFF1"         # Panel header & toolbar background
    BG_SUBTLE: str = "#F1F5F9"         # Subtle item background
    
    # Borders
    BORDER_DEFAULT: str = "#CBD5E1"    # Standard 1px panel/widget border
    BORDER_SUBTLE: str = "#E2E8F0"     # Inner dividers
    BORDER_FOCUS: str = "#3B82F6"      # Input focus highlight
    
    # Typography
    TEXT_PRIMARY: str = "#1E293B"      # High-contrast body text
    TEXT_SECONDARY: str = "#64748B"    # Secondary descriptions and labels
    TEXT_MUTED: str = "#94A3B8"        # Disabled / placeholder text
    TEXT_INVERTED: str = "#FFFFFF"     # Text on dark accents
    
    # Primary Engineering Accent (Deep Slate / Navy)
    PRIMARY: str = "#1E40AF"
    PRIMARY_HOVER: str = "#1D4ED8"
    PRIMARY_PRESSED: str = "#1E3A8A"
    PRIMARY_DISABLED: str = "#93C5FD"

    # Status Indicators
    STATUS_SUCCESS: str = "#16A34A"
    STATUS_WARNING: str = "#D97706"
    STATUS_ERROR: str = "#DC2626"
    STATUS_NEUTRAL: str = "#64748B"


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
