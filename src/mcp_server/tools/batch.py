"""Headless batch audit via accoreconsole.exe."""

from __future__ import annotations

import json
import os
import subprocess
from pathlib import Path
from typing import Any

from path_validation import validate_directory_path
from tools.audit import audit_layers_local, load_layer_standard


def find_accoreconsole() -> Path:
    """Locate accoreconsole.exe from env or common install paths."""
    env_path = os.environ.get("AUTOCAD_CONSOLE_PATH", "").strip()
    if env_path:
        path = Path(env_path)
        if path.is_file():
            return path.resolve()
        raise ValueError(f"AUTOCAD_CONSOLE_PATH does not exist: {path}")

    search_roots = [
        Path(r"C:\Program Files\Autodesk"),
        Path(r"C:\Program Files (x86)\Autodesk"),
    ]
    for root in search_roots:
        if not root.is_dir():
            continue
        matches = sorted(root.glob("AutoCAD */accoreconsole.exe"))
        if matches:
            return matches[-1].resolve()

    raise ValueError(
        "accoreconsole.exe not found. Set AUTOCAD_CONSOLE_PATH to your AutoCAD install."
    )


def _write_batch_script(script_path: Path, dwg_path: Path) -> None:
    """Write a per-drawing accoreconsole script."""
    dwg = str(dwg_path).replace("\\", "/")
    content = "\n".join(
        [
            f'OPEN "{dwg}"',
            "-LAYER",
            "?",
            "QUIT",
            "Y",
            "",
        ]
    )
    script_path.write_text(content, encoding="utf-8")


def _parse_layer_listing(stdout: str) -> list[dict[str, str]]:
    """Parse layer names from accoreconsole -LAYER ? output."""
    layers: list[dict[str, str]] = []
    for line in stdout.splitlines():
        stripped = line.strip()
        if not stripped or stripped.startswith("Enter") or stripped.startswith("Layer"):
            continue
        if stripped.startswith("Current layer:"):
            continue
        # Layer listing lines are typically the layer name at line start.
        token = stripped.split()[0]
        if token and token not in {"Name", "Status", "On", "Frozen", "Locked"}:
            layers.append({"name": token})
    return layers


def run_batch_audit(
    directory: str,
    recursive: bool = False,
    standards_path: str | None = None,
) -> dict[str, Any]:
    """Run headless layer audit across DWG files in a directory."""
    dir_path = validate_directory_path(directory)
    console = find_accoreconsole()
    standard = load_layer_standard(standards_path)

    pattern = "**/*.dwg" if recursive else "*.dwg"
    dwg_files = sorted(dir_path.glob(pattern))
    if not dwg_files:
        return {
            "directory": str(dir_path),
            "files_processed": 0,
            "results": [],
            "message": "No DWG files found.",
        }

    scripts_dir = Path(__file__).resolve().parents[3] / "scripts" / "output"
    scripts_dir.mkdir(parents=True, exist_ok=True)

    results: list[dict[str, Any]] = []
    for dwg in dwg_files:
        script_file = scripts_dir / f"batch_{dwg.stem}.scr"
        _write_batch_script(script_file, dwg)

        completed = subprocess.run(
            [str(console), "/i", str(script_file)],
            capture_output=True,
            text=True,
            check=False,
            timeout=120,
        )

        layers = _parse_layer_listing(completed.stdout)
        audit = audit_layers_local(layers, standard)
        results.append(
            {
                "file": str(dwg),
                "exit_code": completed.returncode,
                "layer_audit": audit,
                "console_stderr": completed.stderr.strip() or None,
            }
        )

    return {
        "directory": str(dir_path),
        "files_processed": len(results),
        "results": results,
    }
