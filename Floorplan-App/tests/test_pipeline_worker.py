"""Tests for PipelineWorker threading and signals."""

from pathlib import Path
import pytest
from PySide6.QtCore import QThreadPool

from floorplan_app.services.pipeline.base import PipelineResult
from floorplan_app.services.pipeline.mock import MockPipelineAdapter
from floorplan_app.workers.pipeline_worker import PipelineWorker


def test_pipeline_worker_execution(qtbot, tmp_path: Path):
    """Verifies that PipelineWorker executes on a thread and emits progress and finished signals."""
    input_file = tmp_path / "plan.png"
    input_file.write_bytes(b"data")
    output_dir = tmp_path / "outputs"

    adapter = MockPipelineAdapter(step_delay=0.01)
    worker = PipelineWorker(adapter=adapter, input_path=input_file, output_dir=output_dir)

    progress_events = []
    worker.signals.progress.connect(lambda p, m: progress_events.append((p, m)))

    with qtbot.waitSignal(worker.signals.finished, timeout=3000) as blocker:
        QThreadPool.globalInstance().start(worker)

    result: PipelineResult = blocker.args[0]
    assert result.success is True
    assert len(result.output_files) == 3
    assert len(progress_events) >= 3


def test_pipeline_worker_cancellation(qtbot, tmp_path: Path):
    """Verifies that cancel() causes worker to emit cancelled signal."""
    input_file = tmp_path / "plan.png"
    input_file.write_bytes(b"data")
    output_dir = tmp_path / "outputs"

    adapter = MockPipelineAdapter(step_delay=0.05)
    worker = PipelineWorker(adapter=adapter, input_path=input_file, output_dir=output_dir)

    with qtbot.waitSignal(worker.signals.cancelled, timeout=3000):
        QThreadPool.globalInstance().start(worker)
        # Cancel shortly after starting
        worker.cancel()
