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


def _path_candidates(filepath: str) -> list[Path]:
    """Return likely path variants for synced Documents/OneDrive folders."""
    primary = Path(filepath.strip())
    candidates: list[Path] = [primary]

    home = Path.home()
    local_docs = home / "Documents"
    onedrive_docs: Path | None = None
    for child in home.glob("OneDrive*"):
        docs = child / "Documents"
        if docs.is_dir():
            onedrive_docs = docs
            break

    if onedrive_docs is None:
        return candidates

    for base in (local_docs, onedrive_docs):
        try:
            relative = primary.resolve().relative_to(base.resolve())
        except ValueError:
            continue

        alternate = (onedrive_docs if base == local_docs else local_docs) / relative
        if alternate not in candidates:
            candidates.append(alternate)

    return candidates


def validate_dwg_path(filepath: str) -> Path:
    """Validate and resolve a DWG path against the allowlist."""
    if not filepath or not isinstance(filepath, str):
        raise ValueError("filepath must be a non-empty string")

    normalized = filepath.strip()
    if ".." in normalized.replace("\\", "/").split("/"):
        raise ValueError("Path traversal is not allowed")

    allowed_roots = get_allowed_roots()
    checked: list[str] = []

    for candidate in _path_candidates(normalized):
        resolved = candidate.resolve()
        checked.append(str(resolved))
        suffix = resolved.suffix.lower()
        if suffix not in {".dwg", ".dwt", ".dws"}:
            raise ValueError("Only .dwg, .dwt, and .dws files are allowed")

        if not resolved.is_file():
            continue

        if not any(resolved.is_relative_to(root) for root in allowed_roots):
            roots_display = ", ".join(str(r) for r in allowed_roots)
            raise ValueError(
                f"Path is outside allowed directories. Allowed roots: {roots_display}"
            )

        return resolved

    roots_display = ", ".join(str(r) for r in allowed_roots)
    raise ValueError(
        "File not found. Checked: "
        + "; ".join(checked)
        + f". Allowed roots: {roots_display}"
    )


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
