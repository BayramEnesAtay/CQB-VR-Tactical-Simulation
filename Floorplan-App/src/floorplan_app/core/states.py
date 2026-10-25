"""Application state definitions."""

from enum import Enum


class AppState(str, Enum):
    """Finite application states."""
    EMPTY = "empty"
    INPUT_LOADED = "input_loaded"
    PROCESSING = "processing"
    SUCCESS = "success"
    ERROR = "error"
    CANCELLED = "cancelled"
