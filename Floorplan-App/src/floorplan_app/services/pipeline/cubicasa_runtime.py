"""CubiCasa5k runtime pipeline adapter executing real deep-learning inference."""

from collections.abc import Callable
import os
from pathlib import Path
import re
import subprocess
import sys
import time

from floorplan_app.core.logger import setup_logger
from floorplan_app.services.pipeline.base import (
    PipelineAdapterInterface,
    PipelineResult,
)

logger = setup_logger(__name__)

PROGRESS_REGEX = re.compile(r"\[PROGRESS:(\d+)\]\s*(.*)")


class CubiCasaRuntimeAdapter(PipelineAdapterInterface):
    """Adapter executing the real CubiCasa5k neural network inference pipeline.

    Spawns an isolated background process using the runtime environment to predict
    walls, rooms, doors/icons, and generates 2D intermediate overlays as well as
    a 3D Wavefront OBJ mesh.
    """

    def __init__(
        self,
        python_executable: str | Path | None = None,
        runtime_script: Path | None = None,
        threshold: float = 0.2,
        wall_height: float = 2.8,
    ) -> None:
        self._custom_python = Path(python_executable) if python_executable else None
        self._custom_script = Path(runtime_script) if runtime_script else None
        self.threshold = threshold
        self.wall_height = wall_height

    @property
    def adapter_name(self) -> str:
        return "CubiCasa5k Neural Pipeline"

    @property
    def is_simulation(self) -> bool:
        return False

    def find_python_executable(self) -> Path:
        """Finds a viable python executable containing the model dependencies."""
        if self._custom_python and self._custom_python.exists():
            return self._custom_python

        env_override = os.environ.get("CUBICASA_PYTHON")
        if env_override and Path(env_override).exists():
            return Path(env_override)

        candidates = [
            Path("/home/userA/Desktop/Bitirme/FloorplanTransformation/CubiCasa5k/.venv/bin/python"),
            Path(__file__).resolve().parents[4] / "runtime" / ".venv" / "bin" / "python",
            Path(sys.executable),
        ]

        for cand in candidates:
            if cand.exists():
                return cand

        return Path(sys.executable)

    def find_runtime_script(self) -> Path:
        """Locates the run_inference.py script in the project runtime directory."""
        if self._custom_script and self._custom_script.exists():
            return self._custom_script

        # Check project root and parent directories
        for parent_idx in (4, 3):
            project_root = Path(__file__).resolve().parents[parent_idx]
            script = project_root / "runtime" / "run_inference.py"
            if script.exists():
                return script

        default_script = Path(__file__).resolve().parents[4] / "runtime" / "run_inference.py"
        raise FileNotFoundError(f"CubiCasa runtime script not found at expected path: {default_script}")


    def run(
        self,
        input_path: Path,
        output_dir: Path,
        progress_callback: Callable[[int, str], None] | None = None,
        cancel_check: Callable[[], bool] | None = None,
    ) -> PipelineResult:
        """Runs the neural network inference asynchronously on the input floor plan."""
        output_dir.mkdir(parents=True, exist_ok=True)
        logger.info(f"[REAL ENGINE] Starting CubiCasa conversion for '{input_path.name}' into '{output_dir}'")

        if not input_path.exists():
            logger.error(f"[REAL ENGINE] Input file not found: {input_path}")
            return PipelineResult(
                success=False,
                is_mock=False,
                error_message=f"Input image file does not exist: {input_path}",
            )

        try:
            python_exe = self.find_python_executable()
            script_path = self.find_runtime_script()

        except Exception as exc:
            logger.error(f"[REAL ENGINE] Initialization error: {exc}")
            return PipelineResult(
                success=False,
                is_mock=False,
                error_message=str(exc),
            )

        cmd = [
            str(python_exe),
            str(script_path),
            "--image",
            str(input_path.resolve()),
            "--output-dir",
            str(output_dir.resolve()),
            "--threshold",
            str(self.threshold),
            "--wall-height",
            str(self.wall_height),
        ]

        logger.info(f"[REAL ENGINE] Executing: {' '.join(cmd)}")

        if progress_callback:
            progress_callback(5, "Initializing neural pipeline...")

        process = None
        try:
            process = subprocess.Popen(
                cmd,
                stdout=subprocess.PIPE,
                stderr=subprocess.PIPE,
                text=True,
                bufsize=1,
                cwd=str(script_path.parent),
                creationflags=subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0,
            )

            stdout_lines: list[str] = []

            # Poll for completion and cancel checks while streaming progress
            while True:
                if cancel_check and cancel_check():
                    logger.info("[REAL ENGINE] Conversion cancelled by user; terminating process.")
                    process.terminate()
                    try:
                        process.wait(timeout=2.0)
                    except subprocess.TimeoutExpired:
                        process.kill()
                    return PipelineResult(
                        success=False,
                        is_mock=False,
                        error_message="Conversion was cancelled by user.",
                    )

                line = process.stdout.readline() if process.stdout else ""
                if line:
                    stdout_lines.append(line)
                    match = PROGRESS_REGEX.search(line)
                    if match and progress_callback:
                        pct = int(match.group(1))
                        msg = match.group(2).strip()
                        progress_callback(pct, msg)

                if process.poll() is not None:
                    # Drain any remaining lines
                    if process.stdout:
                        for rest in process.stdout:
                            stdout_lines.append(rest)
                            match = PROGRESS_REGEX.search(rest)
                            if match and progress_callback:
                                pct = int(match.group(1))
                                msg = match.group(2).strip()
                                progress_callback(pct, msg)
                    break

                time.sleep(0.05)

            stderr_out = process.stderr.read() if process.stderr else ""
            ret_code = process.returncode

            if ret_code != 0:
                err_detail = stderr_out.strip() or "".join(stdout_lines[-10:])
                logger.error(f"[REAL ENGINE] Inference failed with exit code {ret_code}:\n{err_detail}")
                return PipelineResult(
                    success=False,
                    is_mock=False,
                    error_message=f"Model inference failed (exit code {ret_code}):\n{err_detail[:400]}",
                )

            # Discover generated output artifacts in output directory
            stem = input_path.stem
            expected_patterns = [
                f"{stem}_post_overlay.png",
                f"{stem}_post_rooms.png",
                f"{stem}_post_icons.png",
                f"{stem}_3d_model.obj",
                f"{stem}_post_summary.json",
            ]

            output_files: list[Path] = []
            for pat in expected_patterns:
                p = output_dir / pat
                if p.exists():
                    output_files.append(p)

            # Also include any other matching files created in this session
            for f in output_dir.glob(f"{stem}*"):
                if f not in output_files and f.is_file():
                    output_files.append(f)

            if not output_files:
                return PipelineResult(
                    success=False,
                    is_mock=False,
                    error_message="Model finished but no output files were found in target folder.",
                )

            logger.info(f"[REAL ENGINE] Conversion succeeded with {len(output_files)} output artifacts.")
            return PipelineResult(
                success=True,
                output_files=output_files,
                is_mock=False,
            )

        except Exception as exc:
            logger.error(f"[REAL ENGINE] Unexpected execution exception: {exc}", exc_info=True)
            if process and process.poll() is None:
                try:
                    process.kill()
                except Exception:
                    pass
            return PipelineResult(
                success=False,
                is_mock=False,
                error_message=f"Failed to execute neural pipeline: {exc}",
            )
