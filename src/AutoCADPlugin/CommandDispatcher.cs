using System.Text.Json.Nodes;
using AutoCADMCPPlugin.Commands;

namespace AutoCADMCPPlugin;

public static class CommandDispatcher
{
    public static JsonObject Execute(string command, JsonObject parameters)
    {
        return command.ToLowerInvariant() switch
        {
            "open_dwg" => OpenDwgCommand.Execute(parameters),
            "get_drawing_summary" => DrawingSummaryCommand.Execute(),
            "audit_layers" => LayerAuditCommand.Execute(parameters),
            "extract_block_attributes" => BlockExtractCommand.Execute(parameters),
            "capture_view" => CaptureViewCommand.Execute(parameters),
            "run_quality_checks" => QualityCheckCommand.Execute(parameters),
            _ => throw new InvalidOperationException($"Unknown command: {command}"),
        };
    }

    public static JsonObject BuildPingResponse()
    {
        var doc = Autodesk.AutoCAD.ApplicationServices.Application.Version;
        return new JsonObject
        {
            ["status"] = "ok",
            ["autocad_version"] = doc.ToString(),
        };
    }
}
