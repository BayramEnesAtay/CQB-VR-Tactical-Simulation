"""Abstract base class and contracts for 2D-to-3D conversion adapters."""

from abc import ABC, abstractmethod
from collections.abc import Callable
from dataclasses import dataclass, field
from pathlib import Path


@dataclass(frozen=True)
class PipelineProgress:
    """Represents a discrete progress update during conversion."""
    percent: int
    stage_name: str


@dataclass(frozen=True)
class PipelineResult:
    """Outcome of a conversion run."""
    success: bool
    output_files: list[Path] = field(default_factory=list)
    is_mock: bool = False
    error_message: str | None = None


class PipelineAdapterInterface(ABC):
    """Abstract interface defining the contract between desktop UI and backend models."""

    @property
    @abstractmethod
    def adapter_name(self) -> str:
        """Returns the human-readable identifier for this pipeline adapter."""
        pass

    @property
    @abstractmethod
    def is_simulation(self) -> bool:
        """Indicates whether this adapter produces simulated mock outputs."""
        pass

    @abstractmethod
    def run(
        self,
        input_path: Path,
        output_dir: Path,
        progress_callback: Callable[[int, str], None] | None = None,
        cancel_check: Callable[[], bool] | None = None,
    ) -> PipelineResult:
        """Executes the conversion pipeline.

        Args:
            input_path: Path to the validated 2D floor-plan image.
            output_dir: Directory where generated 3D files and metadata should be written.
            progress_callback: Optional callable receiving (percent: int, stage_name: str).
            cancel_check: Optional callable returning True if cancellation was requested.

        Returns:
            PipelineResult indicating success, output file paths, or error explanation.
        """
        pass
