# AutoCAD Drawing Intake Copilot (MCP)

MCP server for Architecture/AEC workflows: drawing intake QA, layer audits, block schedules, and headless batch processing.

## Architecture

```
Cursor (MCP client)
  └── Python MCP server (stdio)
        └── C# AutoCAD plugin (localhost TCP :8081)
              └── AutoCAD .NET API
        └── accoreconsole.exe (optional batch, no UI)
```

## Prerequisites

- **Windows** with AutoCAD 2025+ (targets `net8.0-windows`; for 2022–2024 use `net48` and update DLL paths)
- **Python 3.10+**
- **.NET SDK 8.0+**

## Setup

### 1. Python MCP server

```powershell
cd C:\Users\mhantah\MCPDev\src\mcp_server
python -m venv .venv
.\.venv\Scripts\Activate.ps1
pip install -r requirements.txt
```

### 2. Build the AutoCAD plugin

```powershell
cd C:\Users\mhantah\MCPDev\src\AutoCADPlugin
dotnet build -c Release
```

The project uses the **AutoCAD.NET** NuGet package (2025 / .NET 8), so a local AutoCAD install is not required to compile.

Copy `bin\Release\net8.0-windows\AutoCADMCPPlugin.dll` to:
`config\AutoCADMCPPlugin.bundle\Contents\`

Then copy the bundle folder to:
`%APPDATA%\Autodesk\ApplicationPlugins\AutoCADMCPPlugin.bundle\`

Or load manually: AutoCAD → `NETLOAD` → select the DLL.

Set environment variables (restart AutoCAD after `setx`):

```powershell
setx AUTOCAD_MCP_TOKEN "change-me-in-production"
setx AUTOCAD_MCP_PORT "8081"
```

### 3. Cursor MCP config

Copy [config/mcp.json.example](config/mcp.json.example) into your Cursor MCP settings and update paths.

## MCP Tools

| Tool | Description |
|------|-------------|
| `connect_autocad` | Verify plugin connection |
| `open_dwg` | Open a validated DWG path |
| `get_drawing_summary` | Units, layers, blocks, xrefs, layouts |
| `audit_layers` | Compare layers vs AIA-inspired standard |
| `extract_block_attributes` | Door/window schedule extraction |
| `capture_view` | PNG screenshot of current view/layout |
| `export_audit_report` | Combined Markdown/JSON intake report |
| `run_audit_batch` | Headless folder audit via accoreconsole |

## Standards config

- [config/standards/aia_layers.json](config/standards/aia_layers.json) — approved layers and alias mappings
- [config/standards/block_mapping.json](config/standards/block_mapping.json) — block names and attribute fields

## Headless batch audit

```powershell
$env:AUTOCAD_CONSOLE_PATH = "C:\Program Files\Autodesk\AutoCAD 2025\accoreconsole.exe"
.\scripts\run_batch_audit.ps1 -Directory "C:\Projects\Incoming" -Recursive
```

## Security

- DWG paths are validated against `AUTOCAD_ALLOWED_PATHS`
- Plugin requests require `AUTOCAD_MCP_TOKEN` when set
- No secrets are stored in the repository

## AutoCAD version matrix

| AutoCAD | .NET target | Build property |
|---------|-------------|----------------|
| 2022–2024 | net48 | Use `-p:AutoCADDir="...\AutoCAD 2024"` and retarget csproj |
| 2025–2026 | net8.0-windows | Default in this repo |
