"""Report formatting helpers for audit exports."""

from __future__ import annotations

import json
from datetime import datetime, timezone
from typing import Any


def build_audit_report(
    drawing_path: str,
    summary: dict[str, Any],
    layer_audit: dict[str, Any],
    block_schedules: list[dict[str, Any]] | None = None,
) -> dict[str, Any]:
    """Build a structured audit report payload."""
    return {
        "generated_at": datetime.now(timezone.utc).isoformat(),
        "drawing_path": drawing_path,
        "summary": summary,
        "layer_audit": layer_audit,
        "block_schedules": block_schedules or [],
        "pass": layer_audit.get("violation_count", 0) == 0,
    }


def audit_report_to_markdown(report: dict[str, Any]) -> str:
    """Convert an audit report dict to Markdown."""
    lines: list[str] = [
        "# Drawing Intake Audit Report",
        "",
        f"- **Generated:** {report.get('generated_at', 'unknown')}",
        f"- **Drawing:** `{report.get('drawing_path', 'unknown')}`",
        f"- **Status:** {'PASS' if report.get('pass') else 'FAIL'}",
        "",
        "## Drawing Summary",
        "",
    ]

    summary = report.get("summary", {})
    for key, value in summary.items():
        if isinstance(value, list):
            lines.append(f"- **{key}:** {len(value)} item(s)")
        else:
            lines.append(f"- **{key}:** {value}")

    layer_audit = report.get("layer_audit", {})
    lines.extend(
        [
            "",
            "## Layer Audit",
            "",
            f"- **Standard:** {layer_audit.get('standard_name', 'unknown')}",
            f"- **Total layers:** {layer_audit.get('total_layers', 0)}",
            f"- **Violations:** {layer_audit.get('violation_count', 0)}",
            "",
        ]
    )

    violations = layer_audit.get("violations", [])
    if violations:
        lines.append("| Layer | Issue | Suggested Fix |")
        lines.append("| --- | --- | --- |")
        for item in violations:
            lines.append(
                f"| {item.get('layer', '')} | {item.get('issue', '')} | "
                f"{item.get('suggested_mapping', '')} |"
            )
    else:
        lines.append("_No layer violations found._")

    schedules = report.get("block_schedules", [])
    if schedules:
        lines.extend(["", "## Block Schedules", ""])
        for schedule in schedules:
            block_name = schedule.get("block_name", "unknown")
            rows = schedule.get("rows", [])
            lines.append(f"### {block_name} ({len(rows)} instance(s))")
            lines.append("")
            if rows:
                headers = list(rows[0].keys())
                lines.append("| " + " | ".join(headers) + " |")
                lines.append("| " + " | ".join(["---"] * len(headers)) + " |")
                for row in rows:
                    lines.append("| " + " | ".join(str(row.get(h, "")) for h in headers) + " |")
            lines.append("")

    return "\n".join(lines)


def audit_report_to_json(report: dict[str, Any]) -> str:
    """Serialize audit report to JSON."""
    return json.dumps(report, indent=2)
