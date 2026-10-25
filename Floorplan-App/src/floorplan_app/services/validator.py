"""Image validation and metadata extraction service."""

from dataclasses import dataclass
from pathlib import Path
from PIL import Image, UnidentifiedImageError

from floorplan_app.core.config import SUPPORTED_IMAGE_EXTENSIONS
from floorplan_app.core.logger import setup_logger

logger = setup_logger(__name__)


@dataclass(frozen=True)
class ImageMetadata:
    """Structured information extracted from a validated image file."""
    file_path: Path
    file_name: str
    width: int
    height: int
    file_size_bytes: int
    format_name: str

    @property
    def formatted_dimensions(self) -> str:
        """Returns readable dimensions (e.g., '1920 × 1080 px')."""
        return f"{self.width} × {self.height} px"

    @property
    def formatted_file_size(self) -> str:
        """Returns human-readable file size string."""
        size = self.file_size_bytes
        for unit in ["B", "KB", "MB", "GB"]:
            if size < 1024.0:
                return f"{size:.1f} {unit}" if unit != "B" else f"{size} B"
            size /= 1024.0
        return f"{size:.1f} TB"


@dataclass(frozen=True)
class ValidationResult:
    """Outcome of an image validation request."""
    is_valid: bool
    error_message: str | None = None
    metadata: ImageMetadata | None = None


class ImageValidationService:
    """Validates 2D floor-plan and sketch image files."""

    MIN_DIMENSION: int = 64
    MAX_DIMENSION: int = 16384

    @classmethod
    def validate_image_file(cls, path_input: str | Path) -> ValidationResult:
        """Validates that the given path exists, is readable, and is a valid image."""
        try:
            path = Path(path_input).resolve()
        except Exception as exc:
            logger.warning(f"Invalid path input provided: {path_input} ({exc})")
            return ValidationResult(is_valid=False, error_message="Invalid file path provided.")

        if not path.exists():
            return ValidationResult(is_valid=False, error_message=f"File not found: {path.name}")

        if not path.is_file():
            return ValidationResult(is_valid=False, error_message=f"The selected item is not a file: {path.name}")

        # Check supported file extension
        suffix = path.suffix.lower()
        if suffix not in SUPPORTED_IMAGE_EXTENSIONS:
            allowed = ", ".join(ext.upper().replace(".", "") for ext in SUPPORTED_IMAGE_EXTENSIONS)
            return ValidationResult(
                is_valid=False,
                error_message=f"Unsupported format '{suffix}'. Supported formats: {allowed}",
            )

        file_size = path.stat().st_size
        if file_size == 0:
            return ValidationResult(is_valid=False, error_message="Selected file is empty (0 bytes).")

        # Verify image using Pillow
        try:
            with Image.open(path) as img:
                img.verify()

            # Re-open to read properties (verify closes or invalidates the internal pointer)
            with Image.open(path) as img:
                width, height = img.size
                format_name = img.format or suffix.replace(".", "").upper()

            if width < cls.MIN_DIMENSION or height < cls.MIN_DIMENSION:
                return ValidationResult(
                    is_valid=False,
                    error_message=f"Image resolution too small ({width}×{height} px). Minimum required: {cls.MIN_DIMENSION}×{cls.MIN_DIMENSION} px.",
                )

            if width > cls.MAX_DIMENSION or height > cls.MAX_DIMENSION:
                return ValidationResult(
                    is_valid=False,
                    error_message=f"Image resolution exceeds supported maximum ({cls.MAX_DIMENSION} px).",
                )

            metadata = ImageMetadata(
                file_path=path,
                file_name=path.name,
                width=width,
                height=height,
                file_size_bytes=file_size,
                format_name=format_name,
            )
            logger.info(f"Successfully validated image: {path.name} ({metadata.formatted_dimensions}, {metadata.formatted_file_size})")
            return ValidationResult(is_valid=True, metadata=metadata)

        except (UnidentifiedImageError, OSError) as exc:
            logger.warning(f"Corrupt or unreadable image file '{path.name}': {exc}")
            return ValidationResult(is_valid=False, error_message=f"The file is corrupt or not a valid image: {exc}")
        except Exception as exc:
            logger.error(f"Unexpected error while validating '{path.name}': {exc}", exc_info=True)
            return ValidationResult(is_valid=False, error_message=f"Could not read image file: {exc}")
