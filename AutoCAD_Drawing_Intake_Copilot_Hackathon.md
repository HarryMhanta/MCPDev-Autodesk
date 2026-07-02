# AutoCAD Drawing Intake Copilot — Hackathon Deck
*MCP Server Hackathon 2026 — content & style guide for the evaluation presentation*

**Style direction:** dark navy background (`#141B2E`), teal accent (`#33C9B0`), amber accent (`#F2A53D`), light gray body text (`#E9ECF3`), card panels (`#1E2740`). Sans-serif (Segoe UI / Inter), monospace (Consolas) for tool/code names. One idea per slide, generous whitespace, small numbered kicker in the corner (01–12).

---

## Slide 1 — Title
**Kicker:** MCP SERVER HACKATHON 2026
**Title:** AutoCAD Drawing Intake Copilot
**Subtitle:** An MCP server that lets an AI assistant open, inspect, and quality-check real DWG drawings inside a live AutoCAD session.

Three small pill labels under the subtitle: `Model Context Protocol` · `AutoCAD .NET Plugin` · `AEC Drawing QA`

Footer: Team Presentation · Solution Demo · Q&A

*Style: full-bleed dark slide, thin teal bar down the left edge, large bold title, pills as rounded rectangles.*

---

## Slide 2 — Problem Statement
**Title:** Incoming CAD drawings are a QA bottleneck

**Left column — "Every AEC project ingests DWGs from outside teams":**
- Architects, engineers, and contractors exchange drawings constantly — consultants, subcontractors, vendors
- Each file must be manually checked before it's trusted: layer names, block attributes, xrefs, units, text styles
- Reviewers eyeball drawings layer-by-layer looking for non-conformance
- Inconsistent, slow, and error-prone — issues slip through and surface later as rework

**Right card — "Cost of manual intake QA":**
- **Slow** — hours per drawing set, done by hand
- **Inconsistent** — depends on reviewer attention & experience
- **Late-caught errors** — bad blocks/layers surface deep in the project
- **Not scalable** — can't keep up with high submittal volume

*Style: two-column layout, right side as a filled card panel for contrast.*

---

## Slide 3 — Solution / Approach
**Title:** Give an AI assistant hands-on access to AutoCAD
**Lead line:** An MCP server that connects Claude (or any MCP client) directly to a live AutoCAD session — turning plain-English QA rules into deterministic checks run against real drawing data.

**Three cards side by side:**
1. **Speak, don't script** — Reviewers describe QA rules in natural language — Claude converts them into a structured, typed check.
2. **Deterministic execution** — The LLM never decides pass/fail — checks run inside AutoCAD's own object model for full fidelity.
3. **Two ways to run** — Interactive, live-session checks for one-off review, or headless batch audits for whole folders.

*Style: 3 equal-width cards, teal top accent bar on each.*

---

## Slide 4 — Architecture
**Title:** How the pieces connect

Vertical stack of 5 layers, connected by downward arrows:

1. **Claude / Cursor (MCP Client)** — Natural-language requests: "audit layers", "check door schedules", "export report"
2. **Python MCP Server — `server.py` (FastMCP, stdio)** — Exposes MCP tools · validates paths · builds typed `QualityCheck` requests
3. **TCP Socket · `localhost:8081` · token-authenticated JSON-lines protocol** — `AutoCADClient` ⇄ `SocketServer` (async `TcpListener`)
4. **C# AutoCAD Plugin — `CommandDispatcher.cs` (.NET, NETLOAD)** — Routes commands to handlers · runs on AutoCAD's doc-lock / idle cycle
5. **AutoCAD .NET API — `Database`, `TransactionManager`, `LayerTable`, `BlockTable`** — Live session (interactive) —or— `accoreconsole.exe` + `.scr` script (headless batch)

*Style: stacked rounded-rectangle bands, each with a colored left edge, small down-arrows between bands.*

---

## Slide 5 — Key Features (MCP Tools)
**Title:** MCP tools exposed to the assistant
**Sub-note:** Every tool below is a real, callable MCP tool in `server.py`

3×3 grid of tool cards:

| Tool | Description |
|---|---|
| `connect_autocad` | Establish the token-authenticated socket link to the running AutoCAD plugin |
| `open_dwg` | Open a drawing by path, validated against an allowlist of permitted folders |
| `get_drawing_summary` | Units, layers, blocks, xrefs, and layouts at a glance |
| `audit_layers` | Compare drawing layers against an AIA-inspired standard |
| `extract_block_attributes` | Pull door/window schedule data straight from block attributes |
| `capture_view` | Grab a PNG screenshot of the current view for visual review |
| `run_quality_checks` | Generic NL-driven QA engine — 8 configurable check types |
| `run_audit_batch` | Headless, unattended audit of an entire folder via `accoreconsole` |
| `export_audit_report` | Combined Markdown / JSON report of all findings |

*Style: 3×3 grid of cards, tool name in teal monospace, description in light gray below.*

---

## Slide 6 — Innovation Spotlight: Quality Check Engine
**Title:** The generic Quality Check Engine
**Lead line:** 8 configurable check types — the newest addition — cover the full range of intake QA rules

4×2 grid of check-type cards:

| Check type | What it validates |
|---|---|
| `layer_naming` | Allowlist / regex / prefix rules |
| `layer_property` | Color, linetype, frozen, locked, off |
| `block_attribute` | Required / allowed values / regex on tags |
| `block_presence` | Min / max instance counts, wildcard match |
| `entity_count` | Per-layer / per-type count bounds |
| `drawing_property` | Units, precision, angle units, filename |
| `xref_integrity` | Loaded state + broken path detection |
| `text_style` | Required styles / pattern conformance |

**Callout line (italic, below grid):** Each check runs live inside an AutoCAD transaction and reports pass/fail per entity — the LLM authors the rule, AutoCAD's own object model is the source of truth for the verdict.

*Style: amber top-accent on each card to distinguish from the tools slide; italic gray callout beneath.*

---

## Slide 7 — Tech Stack
**Title:** Under the hood

Three columns:

**MCP Server**
- Python 3.10+
- MCP SDK (FastMCP)
- Pydantic 2 schemas
- stdio transport to client

**AutoCAD Plugin**
- .NET 8.0-windows (net48 path for AutoCAD 2022–24)
- AutoCAD.NET NuGet 25.0.1
- System.Text.Json
- NETLOAD-able bundle

**Integration Layer**
- Line-delimited JSON over raw TCP
- Token-authenticated (`AUTOCAD_MCP_TOKEN`)
- Path allowlist + traversal checks
- `accoreconsole.exe` for headless batch

*Style: 3 tall cards, teal top bar, bulleted list inside each.*

---

## Slide 8 — Innovation & Differentiators
**Title:** Why it's different

Four horizontal rows, each with an amber left accent:

- **Live session, not file parsing** — Drives AutoCAD's real object model instead of offline DWG parsing — full fidelity, no format guesswork.
- **NL-to-structured-check pipeline** — Claude turns plain-English QA rules into a typed, deterministic check — the model authors, AutoCAD decides.
- **Dual execution modes** — The same standards config drives interactive live-session checks and unattended headless batch audits.
- **Security by default** — Path allowlisting, extension checks, and token auth guard every command reaching AutoCAD.

*Style: 4 stacked full-width rows, title left / description right, split roughly 1/3–2/3.*

---

## Slide 9 — Business Value / Impact
**Title:** Impact on the drawing intake workflow

2×2 grid of numbered impact cards:

1. **Faster intake** — Automated layer/attribute/xref checks replace manual, drawing-by-drawing visual review.
2. **Standardized acceptance** — One AIA-inspired layer standard and attribute schema applied consistently to every submittal.
3. **Less downstream rework** — Non-conforming drawings are caught at intake, before they propagate into the live project.
4. **Scales with volume** — Headless batch mode audits an entire incoming folder unattended — built for high-volume submittal days.

*Style: numbered teal circle badge (1–4) in the top-left of each card.*

---

## Slide 10 — Live Demo Flow
**Title:** What we'll show the panel

Numbered vertical steps (alternate teal/amber number chips):

1. Connect Claude to a running AutoCAD session via the MCP server
2. Open an incoming DWG and pull `get_drawing_summary` — units, layers, blocks, xrefs
3. Run `audit_layers` against the AIA-inspired standard and flag non-conforming layers
4. Ask Claude, in plain English, to check that every door block has a `FIRE_RATING` attribute — `run_quality_checks` executes it live
5. Export a combined Markdown/JSON audit report with `export_audit_report`
6. Point `run_audit_batch` at a folder of drawings for an unattended, headless intake sweep

*Style: numbered chip + single-line description per row, generous vertical spacing so it reads well during a live walkthrough.*

---

## Slide 11 — Roadmap
**Title:** What's next

Three columns labeled **Now / Next / Later**, each a full-height card with a colored header band (teal / amber / gray):

- **Now** — Layer audits, block attribute extraction, 8-type quality check engine, headless batch mode
- **Next** — Richer standards library (MEP/structural layer sets), PDF report export, auto-fix suggestions
- **Later** — Multi-CAD support, CI/CD-style intake gate for project submittal pipelines, historical trend dashboards

*Style: 3 equal columns, colored header band naming the horizon, body text below.*

---

## Slide 12 — Thank You / Q&A
**Title:** Thank You
**Subtitle:** AutoCAD Drawing Intake Copilot — MCP Server Hackathon 2026
**Line:** Questions & Discussion

*Style: same minimal dark layout as the title slide, teal left edge bar, large centered-left text block.*

---

### Notes on sourcing
All feature/tool/architecture claims above are pulled directly from the current codebase: `src/mcp_server/server.py`, `src/mcp_server/tools/quality.py`, `src/AutoCADPlugin/CommandDispatcher.cs`, `src/AutoCADPlugin/Commands/QualityCheckCommand.cs`, and `config/mcp.json.example`. The quality-check engine (`tools/quality.py` + `QualityCheckCommand.cs`) is new/uncommitted work extending the original layer/block-audit feature set — call this out live as the most recent addition if the panel asks about project timeline.
