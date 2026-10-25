"""Application configuration and constants."""

from pathlib import Path

# Application Metadata
APP_NAME = "Floor Plan 3D Studio"
APP_VERSION = "0.1.0"
APP_ORG = "ArchitecturalEngineering"

# Layout Constants
WINDOW_MIN_WIDTH = 1024
WINDOW_MIN_HEIGHT = 640
WINDOW_DEFAULT_WIDTH = 1280
WINDOW_DEFAULT_HEIGHT = 800

# Panel Sizing Constants
LEFT_PANEL_MIN_WIDTH = 260
LEFT_PANEL_DEFAULT_WIDTH = 310
RIGHT_PANEL_MIN_WIDTH = 260
RIGHT_PANEL_DEFAULT_WIDTH = 310
WORKSPACE_MIN_WIDTH = 450

# Supported Formats
SUPPORTED_IMAGE_EXTENSIONS = [".png", ".jpg", ".jpeg", ".bmp", ".tiff"]

# Application Directories
BASE_DIR = Path(__file__).resolve().parent.parent.parent.parent
LOGS_DIR = BASE_DIR / "logs"
LOGS_DIR.mkdir(parents=True, exist_ok=True)
LOG_FILE_PATH = LOGS_DIR / "app.log"

DEFAULT_OUTPUT_DIR = BASE_DIR / "outputs"
DEFAULT_OUTPUT_DIR.mkdir(parents=True, exist_ok=True)
