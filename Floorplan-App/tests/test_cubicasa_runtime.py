"""Tests for CubiCasaRuntimeAdapter executing real deep-learning inference."""

from pathlib import Path
import json
import pytest
from PIL import Image

from floorplan_app.services.pipeline.cubicasa_runtime import CubiCasaRuntimeAdapter


def test_cubicasa_runtime_adapter_properties():
    adapter = CubiCasaRuntimeAdapter()
    assert adapter.adapter_name == "MiT-U-Net-B2 Hybrid + Guarded"
    assert not adapter.is_simulation
    with pytest.raises(ValueError, match="Unsupported model"):
        CubiCasaRuntimeAdapter(model="studio")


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
    """End-to-end test running the Hybrid model on kroki.png and asserting 3D OBJ, PNG & Unity JSON outputs."""
    runtime_dir = Path(__file__).resolve().parents[1] / "runtime"
    img_path = runtime_dir / "input" / "kroki.png"
    if not img_path.exists():
        pytest.skip("kroki.png not present in runtime/input")

    weights_dir = runtime_dir / "weights"
    if not (weights_dir / "mit-base.zip").is_file() or not (weights_dir / "best-joint.pt").is_file():
        pytest.skip("Hybrid weights (mit-base.zip / best-joint.pt) not present in runtime/weights")

    adapter = CubiCasaRuntimeAdapter()
    out_dir = tmp_path / "model_outputs"
    result = adapter.run(img_path, out_dir)
    assert result.success
    assert not result.is_mock
    assert len(result.output_files) == 7

    suffixes = {f.suffix.lower() for f in result.output_files}
    assert ".png" in suffixes
    assert ".obj" in suffixes
    assert ".json" in suffixes
    assert (out_dir / "kroki_unity.json") in result.output_files

    summary = json.loads((out_dir / "kroki_post_summary.json").read_text())
    assert summary["model_input_size"] == 512
    assert summary["pipeline"] == "hybrid"
    assert Path(summary["unity_output"]).is_file()
    from floorplan_app.services.annotations import AnnotationDocument
    draft = AnnotationDocument.from_dict(json.loads(
        (out_dir / 'kroki_annotations.json').read_text(encoding='utf-8')), img_path)
    assert draft.regions and draft.initial_prediction == draft.regions
    assert not draft.reviewed
    assert draft.prediction['model_input_size'] == 512
    with Image.open(img_path) as source:
        for artifact in result.output_files:
            if artifact.suffix == ".png":
                with Image.open(artifact) as rendered:
                    assert rendered.size == source.size
    _, _, w, h = summary["content_box_xywh"]
    vertices = [list(map(float, line.split()[1:])) for line in
                (out_dir / "kroki_3d_model.obj").read_text().splitlines() if line.startswith("v ")]
    assert vertices
    assert all(0 <= x <= w * 0.02 + 0.0001 and 0 <= z <= h * 0.02 + 0.0001
               for x, _, z in vertices)

