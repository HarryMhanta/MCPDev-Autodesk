using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;

namespace AutoCADMCPPlugin.Commands;

internal static class LayerAuditCommand
{
    public static JsonObject Execute(JsonObject parameters)
    {
        var standardNode = parameters["standard"];
        if (standardNode is null)
        {
            throw new InvalidOperationException("standard JSON is required");
        }

        var standard = standardNode.Deserialize<LayerStandard>()
            ?? throw new InvalidOperationException("Invalid standard JSON");

        var doc = Application.DocumentManager.MdiActiveDocument
            ?? throw new InvalidOperationException("No active document");

        using var docLock = doc.LockDocument();
        var db = doc.Database;
        var approved = new HashSet<string>(standard.ApprovedLayers, StringComparer.OrdinalIgnoreCase);
        var violations = new JsonArray();
        var totalLayers = 0;

        using (var transaction = db.TransactionManager.StartTransaction())
        {
            var layerTable = (LayerTable)transaction.GetObject(db.LayerTableId, OpenMode.ForRead);
            foreach (ObjectId layerId in layerTable)
            {
                totalLayers++;
                var layer = (LayerTableRecord)transaction.GetObject(layerId, OpenMode.ForRead);
                if (approved.Contains(layer.Name))
                {
                    continue;
                }

                var suggested = SuggestMapping(layer.Name, standard);
                violations.Add(new JsonObject
                {
                    ["layer"] = layer.Name,
                    ["issue"] = "Non-standard layer name",
                    ["suggested_mapping"] = suggested ?? "Manual review required",
                });
            }

            transaction.Commit();
        }

        return new JsonObject
        {
            ["standard_name"] = standard.Name ?? "AEC Layer Standard",
            ["total_layers"] = totalLayers,
            ["violation_count"] = violations.Count,
            ["violations"] = violations,
        };
    }

    private static string? SuggestMapping(string layerName, LayerStandard standard)
    {
        foreach (var alias in standard.Aliases)
        {
            if (string.Equals(alias.Key, layerName, StringComparison.OrdinalIgnoreCase))
            {
                return alias.Value;
            }
        }

        var upper = layerName.ToUpperInvariant();
        foreach (var alias in standard.Aliases)
        {
            if (upper.Contains(alias.Key.ToUpperInvariant()))
            {
                return alias.Value;
            }
        }

        foreach (var pattern in standard.Patterns)
        {
            if (string.IsNullOrWhiteSpace(pattern.Regex))
            {
                continue;
            }

            if (Regex.IsMatch(layerName, pattern.Regex, RegexOptions.IgnoreCase))
            {
                return pattern.MapsTo;
            }
        }

        return null;
    }

    private sealed class LayerStandard
    {
        public string? Name { get; set; }

        [JsonPropertyName("approved_layers")]
        public List<string> ApprovedLayers { get; set; } = [];

        public Dictionary<string, string> Aliases { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public List<PatternRule> Patterns { get; set; } = [];
    }

    private sealed class PatternRule
    {
        public string Regex { get; set; } = string.Empty;

        [JsonPropertyName("maps_to")]
        public string MapsTo { get; set; } = string.Empty;
    }
}
