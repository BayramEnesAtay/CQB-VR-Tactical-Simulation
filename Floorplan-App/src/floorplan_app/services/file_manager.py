"""Safe file management, export, and desktop integration service."""

from pathlib import Path
import shutil

from PySide6.QtCore import QUrl
from PySide6.QtGui import QDesktopServices

from floorplan_app.core.config import DEFAULT_OUTPUT_DIR
from floorplan_app.core.logger import setup_logger

logger = setup_logger(__name__)


class FileManagerService:
    """Provides safe file operations for output artifacts, export, and OS integration."""

    @staticmethod
    def get_default_output_dir() -> Path:
        """Returns the default output directory and ensures it exists."""
        DEFAULT_OUTPUT_DIR.mkdir(parents=True, exist_ok=True)
        return DEFAULT_OUTPUT_DIR

    @staticmethod
    def format_file_size(size_bytes: int) -> str:
        """Formats byte count into human-readable string."""
        size = float(size_bytes)
        for unit in ["B", "KB", "MB", "GB"]:
            if size < 1024.0:
                return f"{size:.1f} {unit}" if unit != "B" else f"{int(size)} B"
            size /= 1024.0
        return f"{size:.1f} TB"

    @classmethod
    def export_files(
        cls,
        source_files: list[Path],
        destination_dir: Path,
        overwrite: bool = False,
    ) -> list[Path]:
        """Copies generated output files safely to the user-selected destination directory.

        Guarantees that input files are never overwritten and existing files in the
        destination are protected from unintentional clobbering.
        """
        destination_dir.mkdir(parents=True, exist_ok=True)
        exported: list[Path] = []

        for src in source_files:
            if not src.exists():
                logger.warning(f"Source file for export does not exist: {src}")
                continue

            dest_file = destination_dir / src.name
            if dest_file.exists() and not overwrite:
                # Generate unique non-colliding name
                base_stem = src.stem
                suffix = src.suffix
                counter = 1
                while dest_file.exists():
                    dest_file = destination_dir / f"{base_stem} ({counter}){suffix}"
                    counter += 1

            shutil.copy2(src, dest_file)
            exported.append(dest_file)
            logger.info(f"Safely exported: {src.name} -> {dest_file}")

        return exported

    @staticmethod
    def open_in_file_manager(folder_path: Path) -> bool:
        """Opens the specified folder in the platform's default file manager."""
        if not folder_path.exists():
            logger.warning(f"Attempted to open non-existent directory: {folder_path}")
            return False

        url = QUrl.fromLocalFile(str(folder_path.resolve()))
        success = QDesktopServices.openUrl(url)
        logger.info(f"Opening directory in OS file manager: {folder_path} (success: {success})")
        return success
