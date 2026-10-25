"""Application logging configuration."""

import logging
from logging.handlers import RotatingFileHandler
import sys

from floorplan_app.core.config import LOG_FILE_PATH


def setup_logger(name: str = "floorplan_app", level: int = logging.INFO) -> logging.Logger:
    """Configures and returns a centralized application logger.

    Writes formatted logs to both stdout and a rotating log file.
    """
    logger = logging.getLogger(name)
    logger.setLevel(level)

    # If this is a child logger under floorplan_app, avoid duplicate handlers
    # Parent logger 'floorplan_app' handles formatting and outputs
    root_app_logger = logging.getLogger("floorplan_app")
    if name != "floorplan_app" and root_app_logger.handlers:
        return logger

    # Avoid adding duplicate handlers if already configured on this logger
    if logger.handlers:
        return logger

    # Ensure this top-level logger does not duplicate to root
    logger.propagate = False

    formatter = logging.Formatter(
        fmt="%(asctime)s [%(levelname)s] [%(name)s:%(lineno)d] %(message)s",
        datefmt="%Y-%m-%d %H:%M:%S",
    )

    # Console Handler
    console_handler = logging.StreamHandler(sys.stdout)
    console_handler.setFormatter(formatter)
    console_handler.setLevel(level)
    logger.addHandler(console_handler)

    # Rotating File Handler (up to 5 MB per file, 3 backups)
    try:
        file_handler = RotatingFileHandler(
            LOG_FILE_PATH,
            maxBytes=5 * 1024 * 1024,
            backupCount=3,
            encoding="utf-8",
        )
        file_handler.setFormatter(formatter)
        file_handler.setLevel(level)
        logger.addHandler(file_handler)
    except Exception as exc:
        logger.warning(f"Failed to initialize file logger at {LOG_FILE_PATH}: {exc}")

    return logger
