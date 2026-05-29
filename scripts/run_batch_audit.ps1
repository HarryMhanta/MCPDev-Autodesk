#Requires -Version 5.1
<#
.SYNOPSIS
  Run headless layer audits across DWG files in a folder.

.DESCRIPTION
  Generates per-file accoreconsole scripts and invokes the Python batch tool
  when available, or runs accoreconsole directly.

.PARAMETER Directory
  Folder containing DWG files.

.PARAMETER Recursive
  Include subfolders.

.PARAMETER AutoCADConsolePath
  Path to accoreconsole.exe. Falls back to AUTOCAD_CONSOLE_PATH env var.
#>
param(
    [Parameter(Mandatory = $true)]
    [string] $Directory,

    [switch] $Recursive,

    [string] $AutoCADConsolePath = $env:AUTOCAD_CONSOLE_PATH
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$serverScript = Join-Path $repoRoot "src\mcp_server\server.py"

if (-not (Test-Path -LiteralPath $Directory)) {
    throw "Directory not found: $Directory"
}

# Prefer Python MCP batch tool when Python is available.
$python = Get-Command python -ErrorAction SilentlyContinue
if ($python -and (Test-Path -LiteralPath $serverScript)) {
    $env:AUTOCAD_CONSOLE_PATH = $AutoCADConsolePath
    $recursiveFlag = if ($Recursive) { "True" } else { "False" }
    python -c @"
import json, sys
sys.path.insert(0, r'$($repoRoot -replace "\\", "\\")\\src\\mcp_server')
from tools.batch import run_batch_audit
print(json.dumps(run_batch_audit(r'$($Directory -replace "'", "''")', $($Recursive.ToString().ToLower())), indent=2))
"@
    exit $LASTEXITCODE
}

if (-not $AutoCADConsolePath -or -not (Test-Path -LiteralPath $AutoCADConsolePath)) {
    throw "accoreconsole.exe not found. Set -AutoCADConsolePath or AUTOCAD_CONSOLE_PATH."
}

$pattern = if ($Recursive) { "*.dwg" } else { "*.dwg" }
$files = Get-ChildItem -LiteralPath $Directory -Filter $pattern -File -Recurse:$Recursive
$outputDir = Join-Path $PSScriptRoot "output"
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null

$results = @()
foreach ($file in $files) {
    $scriptPath = Join-Path $outputDir ("batch_{0}.scr" -f $file.BaseName)
    $template = Get-Content -LiteralPath (Join-Path $PSScriptRoot "batch_audit.scr") -Raw
    $script = $template.Replace("__DWG_PATH__", ($file.FullName -replace "\\", "/"))
    Set-Content -LiteralPath $scriptPath -Value $script -Encoding ASCII

    $proc = Start-Process -FilePath $AutoCADConsolePath -ArgumentList @("/i", $scriptPath) -Wait -PassThru -NoNewWindow
    $results += [pscustomobject]@{
        File = $file.FullName
        ExitCode = $proc.ExitCode
    }
}

$results | ConvertTo-Json -Depth 4
