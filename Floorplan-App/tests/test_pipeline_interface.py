"""Tests for PipelineAdapterInterface and MockPipelineAdapter."""

import json
from pathlib import Path
import pytest

from floorplan_app.services.pipeline.mock import MockPipelineAdapter


@pytest.fixture
def mock_adapter() -> MockPipelineAdapter:
    """Fixture providing a mock adapter with minimal delay for fast test execution."""
    return MockPipelineAdapter(step_delay=0.01)


def test_mock_adapter_properties(mock_adapter: MockPipelineAdapter):
    """Verifies that the mock adapter reports itself as simulation."""
    assert mock_adapter.is_simulation is True
    assert "Simulation" in mock_adapter.adapter_name


def test_mock_adapter_execution(tmp_path: Path, mock_adapter: MockPipelineAdapter):
    """Verifies complete execution of mock conversion pipeline."""
    input_file = tmp_path / "plan.png"
    input_file.write_bytes(b"dummy_data")
    output_dir = tmp_path / "outputs"

    progress_history: list[tuple[int, str]] = []

    def on_progress(percent: int, message: str) -> None:
        progress_history.append((percent, message))

    result = mock_adapter.run(
        input_path=input_file,
        output_dir=output_dir,
        progress_callback=on_progress,
    )

    assert result.success is True
    assert result.is_mock is True
    assert len(result.output_files) == 3
    assert len(progress_history) == 5

    # Check progress progression
    percentages = [p[0] for p in progress_history]
    assert percentages == [15, 40, 70, 90, 100]

    # Verify generated artifact files
    obj_files = [f for f in result.output_files if f.suffix == ".obj"]
    png_files = [f for f in result.output_files if f.suffix == ".png"]
    json_files = [f for f in result.output_files if f.suffix == ".json"]

    assert len(obj_files) == 1
    assert len(png_files) == 1
    assert len(json_files) == 1

    # Verify OBJ content has geometry
    obj_text = obj_files[0].read_text(encoding="utf-8")
    assert "v 0.0 0.0 0.0" in obj_text
    assert "f 1 2 3 4" in obj_text

    # Verify JSON metadata marks simulation
    meta_json = json.loads(json_files[0].read_text(encoding="utf-8"))
    assert meta_json["is_simulation"] is True
    assert meta_json["source_file"] == "plan.png"


def test_mock_adapter_cancellation(tmp_path: Path, mock_adapter: MockPipelineAdapter):
    """Verifies that cancellation halts execution early."""
    input_file = tmp_path / "plan.png"
    input_file.write_bytes(b"dummy_data")
    output_dir = tmp_path / "outputs"

    call_count = 0

    def cancel_after_first_step() -> bool:
        nonlocal call_count
        call_count += 1
        return call_count > 1

    result = mock_adapter.run(
        input_path=input_file,
        output_dir=output_dir,
        cancel_check=cancel_after_first_step,
    )

    assert result.success is False
    assert result.is_mock is True
    assert "cancelled" in (result.error_message or "").lower()
