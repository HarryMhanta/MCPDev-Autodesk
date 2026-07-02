# Demo Runbook — `Area Grading Test.dwg`

A precise, ordered script for demoing the AutoCAD Drawing Intake Copilot against one real file. Follow it top to bottom during the panel demo — each step has: what to say, what happens, and how to explain the result.

**File:** `C:\Users\Shamshad choudhary\Documents\MCPDev-Autodesk\Area Grading Test.dwg`

---

## Before you go on stage — one-time checklist

- [ ] AutoCAD is open with the plugin `NETLOAD`ed (socket server listening on `localhost:8081`)
- [ ] `AUTOCAD_MCP_TOKEN` is set identically in the plugin and in `config/mcp.json`
- [ ] `AUTOCAD_ALLOWED_PATHS` includes `C:\Users\Shamshad choudhary\Documents\MCPDev-Autodesk`
- [ ] Run steps 1–4 below once *before* the panel arrives, so you know what step 3 actually reveals (real layer/block names) and can swap them into steps 5–6 if they differ from the placeholders here

---

## The demo script

### Step 1 — Connect
**Say:** *"Connect to AutoCAD."*
**Expect:** `Connected to AutoCAD plugin. Version: <version>`
**Explain:** "This opens the token-authenticated socket link between Claude and the live AutoCAD session — everything after this runs against the real drawing, not a cached copy."

### Step 2 — Open the drawing
**Say:** *"Open `C:\Users\Shamshad choudhary\Documents\MCPDev-Autodesk\Area Grading Test.dwg`."*
**Expect:** a JSON confirmation the file is open.
**Explain:** "The path is checked against an allowlist before it ever reaches AutoCAD — anything outside the approved folders, or the wrong extension, gets rejected right here."

### Step 3 — Summarize
**Say:** *"Summarize this drawing — units, layers, blocks, layouts."*
**Expect:** JSON with `units`, `layers` (list), `blocks` (list), `xrefs`, `layouts`.
**Explain:** "This is the raw picture of what's actually inside the file — units, every layer name, every block, before we judge anything." *(Note the real layer/block names that come back — use them in Step 5 if they differ from the placeholders below.)*

### Step 4 — Audit layers against the standard
**Say:** *"Audit the layers in this drawing against our AIA-inspired standard."*
**Expect:**
```json
{
  "standard_name": "AEC Layer Standard (AIA-inspired)",
  "total_layers": 42,
  "violation_count": 7,
  "violations": [
    {"layer": "TerrainMesh", "issue": "Non-standard layer name", "suggested_mapping": "C-TOPO-MESH"},
    {"layer": "Plot Boundary", "issue": "Non-standard layer name", "suggested_mapping": "C-BNDY"}
  ]
}
```
**⚠️ Explain before the panel reacts to it:** every layer not spelled *exactly* like the standard shows up in `violations` — **including ones the tool successfully mapped**, like `TerrainMesh → C-TOPO-MESH`. That's not a bug, it's the point: *"the tool isn't just flagging noise — for every non-conforming layer it's already proposing the fix."* A `suggested_mapping` of `"Manual review required"` is the actual failure case (no alias/pattern matched).

### Step 5 — Run targeted quality checks
**Say:** *"Check that the cut-volume and fill-volume layers actually have geometry, and that there's exactly one plot boundary."*
*(If step 3 revealed different real layer/block names, substitute them below before running.)*

```json
[
  {"id": "grd-1", "name": "Significant cut volume has geometry", "type": "entity_count",
   "severity": "warning", "params": {"layer": "Cut_Volumes_3D_Significant", "entity_type": "*", "min_count": 1}},
  {"id": "grd-2", "name": "Significant fill volume has geometry", "type": "entity_count",
   "severity": "warning", "params": {"layer": "Fill_Volumes_3D_Significant", "entity_type": "*", "min_count": 1}},
  {"id": "grd-3", "name": "Plot boundary appears exactly once", "type": "block_presence",
   "severity": "error", "params": {"block_pattern": "*Boundary*", "min_count": 1, "max_count": 1}}
]
```
**Expect:** per-check `passed`/`failed` with entity-level detail for any failure — not just one aggregate yes/no.
**Explain:** "Claude wrote this JSON from plain English — but the pass/fail verdict comes from AutoCAD's own transaction, not the model. Same input always gives the same answer."

### Step 6 — Export the report
**Say:** *"Export a Markdown audit report of everything we just found."*
**Expect:** a Markdown document with a **PASS/FAIL** status line, a layer-audit table, and block schedules if requested.
**⚠️ Explain:** overall `Status: FAIL` is expected here too, for the same reason as Step 4 — `pass` is only `true` when `violation_count == 0`, and aliased-but-non-exact layer names still count as violations. Frame it as: *"this report is the actionable punch list a drafter would work through, not a grade."*

### Step 7 — Headless batch (optional closer)
**Say:** *"Now run the same audit headlessly, without the live AutoCAD UI, on the whole folder."*
```
Run a headless audit on C:\Users\Shamshad choudhary\Documents\MCPDev-Autodesk\, non-recursive.
```
**Explain:** "Same standards config, same violation logic — but this runs `accoreconsole.exe` with no UI at all, so it scales to a folder of overnight submittals instead of one file at a time."

---

## Fallback / negative tests (only if the panel asks "what if it's wrong?")

| Prompt | Expected outcome |
|---|---|
| "Open `...\Area Grading Test.dxf`" | Rejected — wrong extension (`.dwg/.dwt/.dws` only) |
| "Open `D:\Not_Allowed\Area Grading Test.dwg`" | Rejected — outside `AUTOCAD_ALLOWED_PATHS` |
| "Open `...\..\..\Windows\System32\x.dwg`" | Rejected — path traversal blocked before reaching AutoCAD |
| Run a check with `"type": "not_a_real_type"` | Clean validation error string, not a crash |

---

## If something looks wrong mid-demo

- **`audit_layers` / export shows FAIL even though mappings look correct** → expected (see Step 4/6). Say so before anyone asks.
- **A quality check references a layer/block that doesn't exist in this file** → swap in the real name from Step 3's output; the check itself isn't broken, the guessed name was.
- **Connection error on Step 1** → confirm the plugin is `NETLOAD`ed and the token matches in both places; don't debug live, move to the next rehearsed step if time is tight.
