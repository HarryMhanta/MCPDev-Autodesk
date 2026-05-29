"""Validate file paths against an allowlist before any file operations."""

from __future__ import annotations

import os
from pathlib import Path


def get_allowed_roots() -> list[Path]:
    """Return normalized allowlist roots from AUTOCAD_ALLOWED_PATHS."""
    raw = os.environ.get("AUTOCAD_ALLOWED_PATHS", "")
    if not raw.strip():
        # Default: user Documents and the project workspace.
        defaults = [
            Path.home() / "Documents",
            Path(__file__).resolve().parents[2],
        ]
        return [p.resolve() for p in defaults if p.exists()]

    roots: list[Path] = []
    for part in raw.split(os.pathsep):
        part = part.strip()
        if part:
            roots.append(Path(part).resolve())
    return roots


def validate_dwg_path(filepath: str) -> Path:
    """Validate and resolve a DWG path against the allowlist."""
    if not filepath or not isinstance(filepath, str):
        raise ValueError("filepath must be a non-empty string")

    normalized = filepath.strip()
    if ".." in normalized.replace("\\", "/").split("/"):
        raise ValueError("Path traversal is not allowed")

    resolved = Path(normalized).resolve()
    suffix = resolved.suffix.lower()
    if suffix not in {".dwg", ".dwt", ".dws"}:
        raise ValueError("Only .dwg, .dwt, and .dws files are allowed")

    if not resolved.is_file():
        raise ValueError(f"File not found: {resolved}")

    allowed_roots = get_allowed_roots()
    if not any(resolved.is_relative_to(root) for root in allowed_roots):
        roots_display = ", ".join(str(r) for r in allowed_roots)
        raise ValueError(
            f"Path is outside allowed directories. Allowed roots: {roots_display}"
        )

    return resolved


def validate_directory_path(dirpath: str) -> Path:
    """Validate and resolve a directory path against the allowlist."""
    if not dirpath or not isinstance(dirpath, str):
        raise ValueError("dirpath must be a non-empty string")

    normalized = dirpath.strip()
    if ".." in normalized.replace("\\", "/").split("/"):
        raise ValueError("Path traversal is not allowed")

    resolved = Path(normalized).resolve()
    if not resolved.is_dir():
        raise ValueError(f"Directory not found: {resolved}")

    allowed_roots = get_allowed_roots()
    if not any(resolved.is_relative_to(root) for root in allowed_roots):
        roots_display = ", ".join(str(r) for r in allowed_roots)
        raise ValueError(
            f"Path is outside allowed directories. Allowed roots: {roots_display}"
        )

    return resolved
