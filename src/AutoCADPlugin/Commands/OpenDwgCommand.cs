using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;

namespace AutoCADMCPPlugin.Commands;

internal static class OpenDwgCommand
{
    public static JsonObject Execute(JsonObject parameters)
    {
        var filepath = parameters["filepath"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(filepath))
        {
            throw new InvalidOperationException("filepath is required");
        }

        if (!File.Exists(filepath))
        {
            throw new InvalidOperationException($"File not found: {filepath}");
        }

        var docManager = Application.DocumentManager;
        var existing = docManager.Cast<Document>()
            .FirstOrDefault(d => string.Equals(d.Name, filepath, StringComparison.OrdinalIgnoreCase));

        Document doc;
        if (existing is not null)
        {
            docManager.MdiActiveDocument = existing;
            doc = existing;
        }
        else
        {
            doc = docManager.Open(filepath, false);
            docManager.MdiActiveDocument = doc;
        }

        return new JsonObject
        {
            ["file_path"] = doc.Name,
            ["is_read_only"] = doc.IsReadOnly,
        };
    }
}
