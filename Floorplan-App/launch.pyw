"""Start the desktop UI with the conversion environment from this checkout."""

import os
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / "src"))
os.environ["CUBICASA_PYTHON"] = str(ROOT / "runtime" / ".venv" / "Scripts" / "python.exe")

from floorplan_app.main import main

if __name__ == "__main__":
    sys.exit(main())
