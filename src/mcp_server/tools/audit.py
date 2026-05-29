"""Layer audit helpers."""

from __future__ import annotations

import json
import re
from pathlib import Path
from typing import Any


def load_layer_standard(standards_path: str | None = None) -> dict[str, Any]:
    """Load the AEC layer standard JSON file."""
    if standards_path:
        path = Path(standards_path)
    else:
        path = (
            Path(__file__).resolve().parents[3]
            / "config"
            / "standards"
            / "aia_layers.json"
        )

    with path.open(encoding="utf-8") as handle:
        data = json.load(handle)
    if not isinstance(data, dict):
        raise ValueError("Layer standard file must contain a JSON object")
    return data


def load_block_mapping(mapping_path: str | None = None) -> dict[str, Any]:
    """Load door/window block mapping configuration."""
    if mapping_path:
        path = Path(mapping_path)
    else:
        path = (
            Path(__file__).resolve().parents[3]
            / "config"
            / "standards"
            / "block_mapping.json"
        )

    with path.open(encoding="utf-8") as handle:
        data = json.load(handle)
    if not isinstance(data, dict):
        raise ValueError("Block mapping file must contain a JSON object")
    return data


def suggest_layer_mapping(layer_name: str, standard: dict[str, Any]) -> str | None:
    """Suggest a standard layer name for a non-compliant layer."""
    approved = standard.get("approved_layers", [])
    aliases = standard.get("aliases", {})
    patterns = standard.get("patterns", [])

    if layer_name in approved:
        return None

    upper_name = layer_name.upper()
    if upper_name in aliases:
        return aliases[upper_name]

    for alias_key, mapped in aliases.items():
        if alias_key.upper() in upper_name or upper_name in alias_key.upper():
            return mapped

    for pattern_entry in patterns:
        pattern = pattern_entry.get("regex", "")
        target = pattern_entry.get("maps_to", "")
        if pattern and target and re.search(pattern, layer_name, re.IGNORECASE):
            return target

    return None


def audit_layers_local(
    layers: list[dict[str, Any]],
    standard: dict[str, Any],
) -> dict[str, Any]:
    """Audit a layer list against the standard (used for headless batch output)."""
    approved = set(standard.get("approved_layers", []))
    violations: list[dict[str, str]] = []

    for layer in layers:
        name = str(layer.get("name", ""))
        if not name or name in approved:
            continue

        suggested = suggest_layer_mapping(name, standard)
        violations.append(
            {
                "layer": name,
                "issue": "Non-standard layer name",
                "suggested_mapping": suggested or "Manual review required",
            }
        )

    return {
        "standard_name": standard.get("name", "AEC Layer Standard"),
        "total_layers": len(layers),
        "violation_count": len(violations),
        "violations": violations,
    }
