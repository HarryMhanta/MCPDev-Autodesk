#!/usr/bin/env python3
"""AutoCAD Drawing Intake Copilot — MCP server for Architecture/AEC workflows."""

from __future__ import annotations

import json
import os
import sys
from pathlib import Path
from typing import Any

# Ensure mcp_server package root is on sys.path when launched directly.
_SERVER_ROOT = Path(__file__).resolve().parent
if str(_SERVER_ROOT) not in sys.path:
    sys.path.insert(0, str(_SERVER_ROOT))

from mcp.server.fastmcp import FastMCP

from autocad_client import AutoCADClient, AutoCADClientError
from path_validation import validate_dwg_path
from tools.audit import (
    block_mapping_for_plugin,
    load_block_mapping,
    load_layer_standard,
    standard_for_plugin,
)
from tools.batch import run_batch_audit
from tools.quality import validate_check_set
from tools.report import audit_report_to_json, audit_report_to_markdown, build_audit_report

mcp = FastMCP("autocad-intake-copilot")
_client = AutoCADClient()


def _resolve_standards_path(standards_path: str | None) -> str | None:
    if not standards_path:
        return None
    resolved = Path(standards_path).resolve()
    allowed_root = _SERVER_ROOT.parents[1] / "config"
    if not resolved.is_relative_to(allowed_root.resolve()):
        raise ValueError("standards_path must be under config/standards/")
    return str(resolved)


@mcp.tool()
async def connect_autocad() -> str:
    """Connect to the running AutoCAD MCP plugin and verify the link."""
    try:
        result = await _client.ping()
        version = result.get("autocad_version", "unknown")
        return f"Connected to AutoCAD plugin. Version: {version}"
    except AutoCADClientError as exc:
        return f"Connection failed: {exc}"


@mcp.tool()
async def open_dwg(filepath: str) -> str:
    """Open a DWG file in AutoCAD. Path must be under allowed directories."""
    validated = validate_dwg_path(filepath)
    try:
        result = await _client.execute("open_dwg", {"filepath": str(validated)})
        return json.dumps(result, indent=2)
    except AutoCADClientError as exc:
        return f"Failed to open drawing: {exc}"


@mcp.tool()
async def get_drawing_summary() -> str:
    """Return units, extents, layers, blocks, xrefs, styles, and layout names."""
    try:
        result = await _client.execute("get_drawing_summary", {})
        return json.dumps(result, indent=2)
    except AutoCADClientError as exc:
        return f"Failed to get drawing summary: {exc}"


@mcp.tool()
async def audit_layers(standards_path: str | None = None) -> str:
    """Audit drawing layers against the AEC layer standard JSON."""
    try:
        resolved = _resolve_standards_path(standards_path)
        standard = load_layer_standard(resolved)
        result = await _client.execute(
            "audit_layers",
            {"standard": standard_for_plugin(standard)},
        )
        return json.dumps(result, indent=2)
    except (AutoCADClientError, ValueError) as exc:
        return f"Layer audit failed: {exc}"


@mcp.tool()
async def extract_block_attributes(
    block_names: list[str] | None = None,
    mapping_path: str | None = None,
) -> str:
    """Extract door/window (or other) block attribute schedules from the drawing."""
    try:
        mapping = load_block_mapping(
            _resolve_standards_path(mapping_path) if mapping_path else None
        )
        names = block_names
        if not names:
            names = mapping.get("default_blocks", [])

        result = await _client.execute(
            "extract_block_attributes",
            {"block_names": names, "mapping": block_mapping_for_plugin(mapping)},
        )
        return json.dumps(result, indent=2)
    except (AutoCADClientError, ValueError) as exc:
        return f"Block extraction failed: {exc}"


@mcp.tool()
async def capture_view(
    layout_name: str | None = None,
    output_path: str | None = None,
) -> str:
    """Capture the current view or a layout as a PNG screenshot."""
    params: dict[str, Any] = {}
    if layout_name:
        params["layout_name"] = layout_name
    if output_path:
        params["output_path"] = str(Path(output_path).resolve())

    try:
        result = await _client.execute("capture_view", params)
        return json.dumps(result, indent=2)
    except AutoCADClientError as exc:
        return f"Capture failed: {exc}"


@mcp.tool()
async def export_audit_report(
    format: str = "markdown",
    standards_path: str | None = None,
    include_blocks: bool = True,
) -> str:
    """Run summary + layer audit (+ optional block schedules) and export a report."""
    try:
        resolved = _resolve_standards_path(standards_path)
        standard = load_layer_standard(resolved)

        summary = await _client.execute("get_drawing_summary", {})
        layer_audit = await _client.execute(
            "audit_layers",
            {"standard": standard_for_plugin(standard)},
        )

        block_schedules: list[dict[str, Any]] = []
        if include_blocks:
            mapping = load_block_mapping()
            block_result = await _client.execute(
                "extract_block_attributes",
                {
                    "block_names": mapping.get("default_blocks", []),
                    "mapping": block_mapping_for_plugin(mapping),
                },
            )
            block_schedules = block_result.get("schedules", [])

        drawing_path = summary.get("file_path", "active drawing")
        report = build_audit_report(
            drawing_path=drawing_path,
            summary=summary,
            layer_audit=layer_audit,
            block_schedules=block_schedules,
        )

        if format.lower() == "json":
            return audit_report_to_json(report)
        return audit_report_to_markdown(report)
    except (AutoCADClientError, ValueError) as exc:
        return f"Report export failed: {exc}"


@mcp.tool()
async def run_quality_checks(checks: list[dict]) -> str:
    """Run a generic set of QA/QI checks against the active drawing.

    Each check is a dict with:
      id       — unique identifier string
      name     — human-readable description
      type     — one of: layer_naming, layer_property, block_attribute,
                  block_presence, entity_count, drawing_property,
                  xref_integrity, text_style
      severity — error | warning | info  (default: error)
      params   — dict of type-specific parameters (see tools/quality.py)

    Claude formats natural-language rules into this schema automatically
    before calling this tool.
    """
    try:
        check_set = validate_check_set(checks)
        result = await _client.execute(
            "run_quality_checks",
            {"checks": [c.model_dump() for c in check_set.checks]},
        )
        return json.dumps(result, indent=2)
    except (AutoCADClientError, ValueError) as exc:
        return f"Quality check failed: {exc}"


@mcp.tool()
def run_audit_batch(
    directory: str,
    recursive: bool = False,
    standards_path: str | None = None,
) -> str:
    """Headless folder audit using accoreconsole.exe (no live AutoCAD UI required)."""
    try:
        resolved = _resolve_standards_path(standards_path)
        result = run_batch_audit(directory, recursive, resolved)
        return json.dumps(result, indent=2)
    except ValueError as exc:
        return f"Batch audit failed: {exc}"


def main() -> None:
    mcp.run()


if __name__ == "__main__":
    main()
