"""Asynchronous background worker executing conversion tasks on a thread pool."""

from pathlib import Path

from PySide6.QtCore import QObject, QRunnable, Signal

from floorplan_app.core.logger import setup_logger
from floorplan_app.services.pipeline.base import PipelineAdapterInterface

logger = setup_logger(__name__)


class PipelineWorkerSignals(QObject):
    """Signals emitted by PipelineWorker across thread boundaries."""
    started = Signal()
    progress = Signal(int, str)
    finished = Signal(object)      # Transmits PipelineResult
    error = Signal(str)
    cancelled = Signal()


class PipelineWorker(QRunnable):
    """QRunnable task that executes a conversion pipeline adapter without blocking the UI thread."""

    def __init__(
        self,
        adapter: PipelineAdapterInterface,
        input_path: Path,
        output_dir: Path,
    ) -> None:
        super().__init__()
        self.adapter = adapter
        self.input_path = input_path
        self.output_dir = output_dir

        self.signals = PipelineWorkerSignals()
        self._is_cancelled = False

    def cancel(self) -> None:
        """Requests cooperative cancellation of the running pipeline."""
        self._is_cancelled = True
        logger.info(f"Cancellation requested for worker processing: {self.input_path.name}")

    def is_cancelled(self) -> bool:
        """Returns True if worker cancellation was requested."""
        return self._is_cancelled

    def run(self) -> None:
        """Runs the adapter on a background thread and emits status signals."""
        logger.info(f"Worker started with adapter: {self.adapter.adapter_name}")
        self.signals.started.emit()

        def on_progress(percent: int, message: str) -> None:
            if not self._is_cancelled:
                self.signals.progress.emit(percent, message)

        try:
            result = self.adapter.run(
                input_path=self.input_path,
                output_dir=self.output_dir,
                progress_callback=on_progress,
                cancel_check=self.is_cancelled,
            )

            if self._is_cancelled or (not result.success and "cancelled" in (result.error_message or "").lower()):
                logger.info("Worker completed with cancellation.")
                self.signals.cancelled.emit()
            elif result.success:
                logger.info(f"Worker completed successfully with {len(result.output_files)} files.")
                self.signals.finished.emit(result)
            else:
                err_msg = result.error_message or "Unknown conversion error occurred."
                logger.warning(f"Worker reported error: {err_msg}")
                self.signals.error.emit(err_msg)

        except Exception as exc:
            logger.error(f"Worker encountered unexpected exception: {exc}", exc_info=True)
            self.signals.error.emit(f"Unexpected pipeline error: {exc}")
