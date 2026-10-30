"""Conversion pipeline abstractions and adapter implementations."""

from floorplan_app.services.pipeline.base import (
    PipelineAdapterInterface,
    PipelineProgress,
    PipelineResult,
)
from floorplan_app.services.pipeline.cubicasa_runtime import CubiCasaRuntimeAdapter
from floorplan_app.services.pipeline.mock import MockPipelineAdapter

__all__ = [
    "PipelineAdapterInterface",
    "PipelineProgress",
    "PipelineResult",
    "CubiCasaRuntimeAdapter",
    "MockPipelineAdapter",
]

