"""Tests for FileManagerService."""

from pathlib import Path
import pytest

from floorplan_app.services.file_manager import FileManagerService


def test_format_file_size():
    """Verifies human-readable size formatting."""
    assert FileManagerService.format_file_size(500) == "500 B"
    assert "1.0 KB" in FileManagerService.format_file_size(1024)
    assert "2.5 MB" in FileManagerService.format_file_size(int(2.5 * 1024 * 1024))


def test_export_files_safe_copy(tmp_path: Path):
    """Verifies that export copies files safely without overwriting unless specified."""
    src_dir = tmp_path / "src"
    src_dir.mkdir()
    file1 = src_dir / "mesh.obj"
    file1.write_text("OBJ_DATA")

    dest_dir = tmp_path / "dest"
    dest_dir.mkdir()

    # First export
    exported = FileManagerService.export_files([file1], dest_dir)
    assert len(exported) == 1
    assert exported[0].exists()
    assert exported[0].name == "mesh.obj"
    assert exported[0].read_text() == "OBJ_DATA"

    # Second export with same name (without overwrite): should create mesh (1).obj
    exported_2 = FileManagerService.export_files([file1], dest_dir, overwrite=False)
    assert len(exported_2) == 1
    assert exported_2[0].name == "mesh (1).obj"
    assert exported_2[0].exists()

    # Ensure original source file is untouched
    assert file1.exists()
    assert file1.read_text() == "OBJ_DATA"
