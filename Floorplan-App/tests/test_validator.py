"""Tests for ImageValidationService."""

from pathlib import Path
import pytest
from PIL import Image

from floorplan_app.services.validator import ImageValidationService


@pytest.fixture
def sample_image_path(tmp_path: Path) -> Path:
    """Fixture providing a temporary valid PNG image."""
    img_path = tmp_path / "test_plan.png"
    img = Image.new("RGB", (800, 600), color=(255, 255, 255))
    img.save(img_path, "PNG")
    return img_path


def test_validator_success(sample_image_path: Path):
    """Verifies that a valid image passes validation with accurate metadata."""
    result = ImageValidationService.validate_image_file(sample_image_path)
    assert result.is_valid
    assert result.error_message is None
    assert result.metadata is not None
    assert result.metadata.file_name == "test_plan.png"
    assert result.metadata.width == 800
    assert result.metadata.height == 600
    assert result.metadata.format_name == "PNG"
    assert "800 × 600 px" in result.metadata.formatted_dimensions
    assert result.metadata.file_size_bytes > 0


def test_validator_nonexistent_file(tmp_path: Path):
    """Verifies that non-existent paths fail validation with a clear message."""
    missing = tmp_path / "does_not_exist.png"
    result = ImageValidationService.validate_image_file(missing)
    assert not result.is_valid
    assert "not found" in result.error_message.lower()


def test_validator_unsupported_format(tmp_path: Path):
    """Verifies that unsupported file extensions are rejected."""
    txt_file = tmp_path / "plan.txt"
    txt_file.write_text("not an image")
    result = ImageValidationService.validate_image_file(txt_file)
    assert not result.is_valid
    assert "unsupported format" in result.error_message.lower()


def test_validator_empty_file(tmp_path: Path):
    """Verifies that zero-byte files fail validation."""
    empty_file = tmp_path / "empty.png"
    empty_file.touch()
    result = ImageValidationService.validate_image_file(empty_file)
    assert not result.is_valid
    assert "empty" in result.error_message.lower()


def test_validator_corrupt_file(tmp_path: Path):
    """Verifies that non-image content with an image extension is rejected."""
    corrupt_file = tmp_path / "corrupt.png"
    corrupt_file.write_bytes(b"THIS IS NOT A PNG HEADER")
    result = ImageValidationService.validate_image_file(corrupt_file)
    assert not result.is_valid
    assert "corrupt" in result.error_message.lower() or "not a valid image" in result.error_message.lower()


def test_validator_too_small_image(tmp_path: Path):
    """Verifies that tiny images below minimum dimensions are rejected."""
    tiny_file = tmp_path / "tiny.png"
    tiny_img = Image.new("RGB", (16, 16), color=(0, 0, 0))
    tiny_img.save(tiny_file, "PNG")
    result = ImageValidationService.validate_image_file(tiny_file)
    assert not result.is_valid
    assert "too small" in result.error_message.lower()
