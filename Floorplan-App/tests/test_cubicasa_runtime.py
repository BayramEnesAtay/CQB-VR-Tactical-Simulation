"""Tests for CubiCasaRuntimeAdapter executing real deep-learning inference."""

from pathlib import Path
import pytest

from floorplan_app.services.pipeline.cubicasa_runtime import CubiCasaRuntimeAdapter


def test_cubicasa_runtime_adapter_properties():
    adapter = CubiCasaRuntimeAdapter()
    assert adapter.adapter_name == "CubiCasa5k Neural Pipeline"
    assert not adapter.is_simulation


def test_cubicasa_runtime_adapter_executable_and_script_discovery():
    adapter = CubiCasaRuntimeAdapter()
    python_exe = adapter.find_python_executable()
    assert python_exe.exists()

    script = adapter.find_runtime_script()
    assert script.exists()
    assert script.name == "run_inference.py"


def test_cubicasa_runtime_adapter_nonexistent_image(tmp_path: Path):
    adapter = CubiCasaRuntimeAdapter()
    nonexistent = tmp_path / "does_not_exist.png"
    result = adapter.run(nonexistent, tmp_path / "out")
    assert not result.success
    msg = (result.error_message or "").lower()
    assert "not exist" in msg or "error" in msg or "not read" in msg



def test_cubicasa_runtime_adapter_cancellation(tmp_path: Path):
    adapter = CubiCasaRuntimeAdapter()
    img_path = Path(__file__).resolve().parents[1] / "runtime" / "input" / "kroki.png"
    if not img_path.exists():
        pytest.skip("kroki.png not present in runtime/input")

    # Cancel immediately
    result = adapter.run(
        input_path=img_path,
        output_dir=tmp_path / "out",
        cancel_check=lambda: True,
    )
    assert not result.success
    assert "cancelled" in (result.error_message or "").lower()


def test_cubicasa_runtime_adapter_full_run(tmp_path: Path):
    """End-to-end test running the neural model on kroki.png and asserting 3D OBJ & PNG outputs."""
    img_path = Path(__file__).resolve().parents[1] / "runtime" / "input" / "kroki.png"
    if not img_path.exists():
        pytest.skip("kroki.png not present in runtime/input")

    adapter = CubiCasaRuntimeAdapter()
    out_dir = tmp_path / "model_outputs"
    result = adapter.run(img_path, out_dir)
    assert result.success
    assert not result.is_mock
    assert len(result.output_files) >= 4

    suffixes = {f.suffix.lower() for f in result.output_files}
    assert ".png" in suffixes
    assert ".obj" in suffixes
    assert ".json" in suffixes

