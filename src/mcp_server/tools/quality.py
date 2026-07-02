"""Generic quality check models for NLP-driven QA/QI on AutoCAD drawings.

Supported check types
---------------------
layer_naming     — layer names match allowlist / regex pattern / prefix
layer_property   — layer color, linetype, frozen, locked, off
block_attribute  — block attribute required / allowed_values / regex
block_presence   — block must exist, with optional min/max instance count
entity_count     — entity count on a layer within min/max bounds
drawing_property — drawing-level property equals expected value
xref_integrity   — xrefs are loaded, paths exist, required ones attached
text_style       — required text styles present / names match pattern
"""

from __future__ import annotations

from enum import Enum
from typing import Any

from pydantic import BaseModel, Field


class CheckType(str, Enum):
    LAYER_NAMING = "layer_naming"
    LAYER_PROPERTY = "layer_property"
    BLOCK_ATTRIBUTE = "block_attribute"
    BLOCK_PRESENCE = "block_presence"
    ENTITY_COUNT = "entity_count"
    DRAWING_PROPERTY = "drawing_property"
    XREF_INTEGRITY = "xref_integrity"
    TEXT_STYLE = "text_style"


class Severity(str, Enum):
    ERROR = "error"
    WARNING = "warning"
    INFO = "info"


class QualityCheck(BaseModel):
    id: str
    name: str
    type: CheckType
    severity: Severity = Severity.ERROR
    params: dict[str, Any] = Field(default_factory=dict)


class QualityCheckSet(BaseModel):
    checks: list[QualityCheck]


# ---------------------------------------------------------------------------
# Params reference (for Claude's tool-call context)
# ---------------------------------------------------------------------------

PARAMS_REFERENCE: dict[str, dict[str, str]] = {
    "layer_naming": {
        "allowlist": "list[str] — exact layer names that are allowed",
        "pattern": "str — regex the layer name must match",
        "prefix": "str — layer name must start with this string",
    },
    "layer_property": {
        "layer_pattern": "str — regex to select which layers to check (default: all)",
        "property": "str — one of: color, linetype, frozen, locked, off",
        "expected": "str — expected value (e.g. '7', 'Continuous', 'false')",
    },
    "block_attribute": {
        "block_pattern": "str — wildcard (*) or regex matching block name",
        "attribute": "str — attribute tag to check",
        "required": "bool — attribute must be non-empty (default true)",
        "allowed_values": "list[str] — if set, value must be one of these",
        "pattern": "str — regex the attribute value must match",
    },
    "block_presence": {
        "block_pattern": "str — wildcard or regex matching block name",
        "min_count": "int — minimum instances required (default 1)",
        "max_count": "int — maximum instances allowed (-1 = unlimited)",
    },
    "entity_count": {
        "layer": "str — layer to count entities on (optional)",
        "entity_type": "str — AutoCAD entity class e.g. LINE, TEXT, INSERT (* = any)",
        "min_count": "int — minimum count",
        "max_count": "int — maximum count (-1 = unlimited)",
    },
    "drawing_property": {
        "property": "str — one of: units, linear_units, precision, angle_units, filename",
        "expected": "str — expected value",
        "operator": "str — eq | neq | contains (default eq)",
    },
    "xref_integrity": {
        "required_xrefs": "list[str] — xref names that must be attached",
        "check_loaded": "bool — flag unloaded xrefs (default true)",
        "check_paths_valid": "bool — flag broken xref paths (default true)",
    },
    "text_style": {
        "required_styles": "list[str] — style names that must exist",
        "style_pattern": "str — regex all style names must match",
    },
}


def validate_check_set(raw_checks: list[dict[str, Any]]) -> QualityCheckSet:
    """Validate a list of raw dicts into a QualityCheckSet, raising ValueError on bad input."""
    try:
        checks = [QualityCheck(**c) for c in raw_checks]
        return QualityCheckSet(checks=checks)
    except Exception as exc:
        raise ValueError(f"Invalid quality check definition: {exc}") from exc
