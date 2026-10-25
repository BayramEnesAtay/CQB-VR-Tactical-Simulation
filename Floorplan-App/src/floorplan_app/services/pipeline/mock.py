"""Mock pipeline adapter simulating conversion workflow while backend is in development."""

from collections.abc import Callable
from datetime import datetime, timezone
import json
from pathlib import Path
import time
from PIL import Image, ImageDraw

from floorplan_app.core.logger import setup_logger
from floorplan_app.services.pipeline.base import (
    PipelineAdapterInterface,
    PipelineResult,
)

logger = setup_logger(__name__)


class MockPipelineAdapter(PipelineAdapterInterface):
    """Simulates conversion process and outputs mock 3D geometry and metadata.

    Clearly marks all generated artifacts as simulated mock data to prevent
    misrepresenting results before the real ML backend is integrated.
    """

    def __init__(self, step_delay: float = 0.4) -> None:
        self.step_delay = step_delay

    @property
    def adapter_name(self) -> str:
        return "Simulation Pipeline Adapter (Mock)"

    @property
    def is_simulation(self) -> bool:
        return True

    def run(
        self,
        input_path: Path,
        output_dir: Path,
        progress_callback: Callable[[int, str], None] | None = None,
        cancel_check: Callable[[], bool] | None = None,
    ) -> PipelineResult:
        """Simulates conversion through staged progress steps and writes mock artifacts."""
        output_dir.mkdir(parents=True, exist_ok=True)
        logger.info(f"[SIMULATION] Starting conversion for '{input_path.name}' into '{output_dir}'")

        stages = [
            (15, "Analyzing wall lines and architectural boundaries..."),
            (40, "Detecting room enclosures and door openings..."),
            (70, "Generating 3D mesh geometry and room heights..."),
            (90, "Writing OBJ mesh and texture metadata..."),
            (100, "Simulation finished successfully."),
        ]

        for percent, message in stages:
            if cancel_check and cancel_check():
                logger.info("[SIMULATION] Conversion cancelled by user.")
                return PipelineResult(
                    success=False,
                    is_mock=True,
                    error_message="Conversion was cancelled by user.",
                )

            if progress_callback:
                progress_callback(percent, f"[Simulation] {message}")

            time.sleep(self.step_delay)

        # Generate realistic mock output files
        try:
            output_files = self._generate_mock_artifacts(input_path, output_dir)
            logger.info(f"[SIMULATION] Successfully generated {len(output_files)} mock artifacts.")
            return PipelineResult(
                success=True,
                output_files=output_files,
                is_mock=True,
            )
        except Exception as exc:
            logger.error(f"[SIMULATION] Failed to write mock artifacts: {exc}", exc_info=True)
            return PipelineResult(
                success=False,
                is_mock=True,
                error_message=f"Failed to write output files: {exc}",
            )

    def _generate_mock_artifacts(self, input_path: Path, output_dir: Path) -> list[Path]:
        """Creates sample output files: 2D analysis image, 3D OBJ file, and JSON metadata."""
        output_files: list[Path] = []
        stem = input_path.stem

        # 1. 2D Wall Analysis / Segmentation Image
        seg_path = output_dir / f"{stem}_simulated_segmentation.png"
        img = Image.new("RGB", (600, 400), color=(255, 255, 255))
        draw = ImageDraw.Draw(img)
        draw.rectangle([20, 20, 580, 380], outline=(30, 41, 59), width=4)
        draw.line([(300, 20), (300, 380)], fill=(37, 99, 235), width=3)
        draw.line([(20, 200), (300, 200)], fill=(37, 99, 235), width=3)
        draw.text((40, 40), "[SIMULATION] Wall Segmentation Overlay", fill=(100, 116, 139))
        draw.text((40, 60), f"Source: {input_path.name}", fill=(100, 116, 139))
        img.save(seg_path, "PNG")
        output_files.append(seg_path)

        # 2. 3D Wavefront OBJ Mesh (Minimal valid 3D room walls cube)
        obj_path = output_dir / f"{stem}_simulated_model.obj"
        obj_content = (
            "# 2D-to-3D Conversion Studio - Simulation Model\n"
            f"# Source: {input_path.name}\n"
            f"# Generated: {datetime.now(timezone.utc).isoformat()}\n"
            "o FloorPlanRoom\n"
            "v 0.0 0.0 0.0\n"
            "v 5.0 0.0 0.0\n"
            "v 5.0 2.8 0.0\n"
            "v 0.0 2.8 0.0\n"
            "v 0.0 0.0 4.0\n"
            "v 5.0 0.0 4.0\n"
            "v 5.0 2.8 4.0\n"
            "v 0.0 2.8 4.0\n"
            "f 1 2 3 4\n"
            "f 5 8 7 6\n"
            "f 1 5 6 2\n"
            "f 2 6 7 3\n"
            "f 3 7 8 4\n"
            "f 4 8 5 1\n"
        )
        obj_path.write_text(obj_content, encoding="utf-8")
        output_files.append(obj_path)

        # 3. Conversion Metadata JSON
        meta_path = output_dir / f"{stem}_conversion_metadata.json"
        metadata_dict = {
            "source_file": input_path.name,
            "timestamp": datetime.now(timezone.utc).isoformat(),
            "pipeline_mode": "simulation_mock",
            "is_simulation": True,
            "engine": "MockPipelineEngine",
            "generated_files": [f.name for f in output_files] + [meta_path.name],
            "units": "meters",
            "estimated_wall_height_meters": 2.8,
        }
        meta_path.write_text(json.dumps(metadata_dict, indent=2), encoding="utf-8")
        output_files.append(meta_path)

        return output_files
