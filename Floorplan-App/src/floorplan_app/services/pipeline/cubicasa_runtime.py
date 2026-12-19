"""CubiCasa5k runtime pipeline adapter executing real deep-learning inference."""

from collections.abc import Callable
import os
from pathlib import Path
from collections import deque
from queue import Empty, Queue
import re
import subprocess
import sys
from threading import Thread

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
        model: str = "hybrid",
        meters_per_grid_pixel: float = 0.02,
    ) -> None:
        if model != "hybrid":
            raise ValueError(f"Unsupported model '{model}'. Only 'hybrid' is supported.")
        self._custom_python = Path(python_executable) if python_executable else None
        self._custom_script = Path(runtime_script) if runtime_script else None
        self.threshold = threshold
        self.wall_height = wall_height
        self.model = model
        self.meters_per_grid_pixel = meters_per_grid_pixel

    @property
    def adapter_name(self) -> str:
        return "MiT-U-Net-B2 Hybrid + Guarded"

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
            Path(__file__).resolve().parents[4] / "runtime" / ".venv" / "Scripts" / "python.exe",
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
            "--model",
            self.model,
            "--meters-per-grid-pixel",
            str(self.meters_per_grid_pixel),
        ]

        logger.info(f"[REAL ENGINE] Executing: {' '.join(cmd)}")

        if progress_callback:
            progress_callback(5, "Initializing neural pipeline...")

        process = None
        try:
            process = subprocess.Popen(
                cmd,
                stdout=subprocess.PIPE,
                stderr=subprocess.STDOUT,
                text=True,
                encoding="utf-8",
                errors="replace",
                bufsize=1,
                cwd=str(script_path.parent),
                env={**os.environ, "PYTHONIOENCODING": "utf-8"},
                creationflags=subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0,
            )

            stdout_lines = deque(maxlen=30)
            lines: Queue[str | None] = Queue()

            def drain_output():
                try:
                    if process.stdout:
                        for line in process.stdout:
                            lines.put(line)
                finally:
                    lines.put(None)

            reader = Thread(target=drain_output, daemon=True)
            reader.start()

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

                try:
                    line = lines.get(timeout=.1)
                except Empty:
                    continue
                if line is None:
                    break
                stdout_lines.append(line)
                match = PROGRESS_REGEX.search(line)
                if match and progress_callback:
                    progress_callback(int(match.group(1)), match.group(2).strip())
            ret_code = process.wait()

            if ret_code != 0:
                err_detail = "".join(stdout_lines).strip()
                logger.error(f"[REAL ENGINE] Inference failed with exit code {ret_code}:\n{err_detail}")
                return PipelineResult(
                    success=False,
                    is_mock=False,
                    error_message=f"Model inference failed (exit code {ret_code}):\n{err_detail[-900:]}",
                )

            # Discover generated output artifacts in output directory
            stem = input_path.stem
            expected_patterns = [
                f"{stem}_post_overlay.png",
                f"{stem}_post_rooms.png",
                f"{stem}_post_icons.png",
                f"{stem}_3d_model.obj",
                f"{stem}_post_summary.json",
                f"{stem}_annotations.json",
                f"{stem}_unity.json",
            ]

            output_files: list[Path] = []
            for pat in expected_patterns:
                p = output_dir / pat
                if p.exists():
                    output_files.append(p)

            if len(output_files) != len(expected_patterns):
                return PipelineResult(
                    success=False,
                    is_mock=False,
                    error_message="Model finished but one or more expected output files are missing.",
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

    def rebuild_geometry(
        self,
        summary_path: Path,
        edits_path: Path,
        base_rooms_path: Path | None = None,
        base_icons_path: Path | None = None,
        wall_height: float = 2.8,
        meters_per_grid_pixel: float | None = None,
    ) -> tuple[bool, str]:
        """Rebuilds 2D overlay, 3D OBJ, and Unity JSON from wall edits without re-running ML."""
        try:
            python_exe = self.find_python_executable()
            runtime_dir = self.find_runtime_script().parent
            rebuild_script = runtime_dir / "rebuild_geometry.py"
            if not rebuild_script.exists():
                return False, f"Rebuild script not found: {rebuild_script}"
        except Exception as exc:
            return False, str(exc)

        cmd = [
            str(python_exe),
            str(rebuild_script),
            "--summary",
            str(summary_path.resolve()),
            "--edits",
            str(edits_path.resolve()),
            "--wall-height",
            str(wall_height),
        ]
        if meters_per_grid_pixel is not None:
            cmd.extend(["--meters-per-grid-pixel", str(meters_per_grid_pixel)])
        if base_rooms_path is not None:
            cmd.extend(["--base-rooms", str(base_rooms_path.resolve())])
        if base_icons_path is not None:
            cmd.extend(["--base-icons", str(base_icons_path.resolve())])

        try:
            res = subprocess.run(
                cmd,
                capture_output=True,
                text=True,
                encoding="utf-8",
                errors="replace",
                cwd=str(runtime_dir),
                env={**os.environ, "PYTHONIOENCODING": "utf-8"},
                creationflags=subprocess.CREATE_NO_WINDOW if os.name == "nt" else 0,
                timeout=30,
            )
            if res.returncode != 0:
                detail = (res.stderr or res.stdout).strip()
                logger.error(f"[REBUILD] Failed (code {res.returncode}): {detail}")
                return False, detail[-500:] or f"Exit code {res.returncode}"
            return True, ""
        except Exception as exc:
            logger.error(f"[REBUILD] Unexpected error: {exc}", exc_info=True)
            return False, str(exc)
