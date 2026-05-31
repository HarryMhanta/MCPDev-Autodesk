using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;

namespace AutoCADMCPPlugin.Commands;

internal static class BlockExtractCommand
{
    public static JsonObject Execute(JsonObject parameters)
    {
        var blockNames = parameters["block_names"]?.AsArray()
            ?.Select(node => node?.GetValue<string>() ?? string.Empty)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToList() ?? [];

        var mappingNode = parameters["mapping"];
        var mapping = mappingNode?.Deserialize<BlockMapping>() ?? new BlockMapping();

        if (blockNames.Count == 0)
        {
            blockNames = mapping.DefaultBlocks;
        }

        var targetBlocks = new HashSet<string>(blockNames, StringComparer.OrdinalIgnoreCase);
        var doc = Application.DocumentManager.MdiActiveDocument
            ?? throw new InvalidOperationException("No active document");

        using var docLock = doc.LockDocument();
        var db = doc.Database;
        var schedules = new JsonArray();

        foreach (var blockName in targetBlocks)
        {
            var rows = new JsonArray();
            using (var transaction = db.TransactionManager.StartTransaction())
            {
                var modelSpace = (BlockTableRecord)transaction.GetObject(
                    SymbolUtilityServices.GetBlockModelSpaceId(db),
                    OpenMode.ForRead
                );

                CollectBlockReferences(transaction, modelSpace, blockName, mapping, rows);

                var layoutDict = (DBDictionary)transaction.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
                foreach (DBDictionaryEntry entry in layoutDict)
                {
                    var layout = (Layout)transaction.GetObject(entry.Value, OpenMode.ForRead);
                    var layoutBlock = (BlockTableRecord)transaction.GetObject(layout.BlockTableRecordId, OpenMode.ForRead);
                    CollectBlockReferences(transaction, layoutBlock, blockName, mapping, rows);
                }

                transaction.Commit();
            }

            schedules.Add(new JsonObject
            {
                ["block_name"] = blockName,
                ["count"] = rows.Count,
                ["rows"] = rows,
            });
        }

        return new JsonObject
        {
            ["schedules"] = schedules,
        };
    }

    private static void CollectBlockReferences(
        Transaction transaction,
        BlockTableRecord space,
        string blockName,
        BlockMapping mapping,
        JsonArray rows)
    {
        foreach (ObjectId entityId in space)
        {
            if (transaction.GetObject(entityId, OpenMode.ForRead) is not BlockReference blockRef)
            {
                continue;
            }

            var refBlock = (BlockTableRecord)transaction.GetObject(blockRef.BlockTableRecord, OpenMode.ForRead);
            if (!string.Equals(refBlock.Name, blockName, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(blockRef.Name, blockName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var row = new JsonObject
            {
                ["handle"] = blockRef.Handle.ToString(),
                ["layer"] = blockRef.Layer,
                ["insertion"] = blockRef.Position.ToString(),
            };

            if (blockRef.AttributeCollection.Count > 0)
            {
                foreach (ObjectId attrId in blockRef.AttributeCollection)
                {
                    var attr = (AttributeReference)transaction.GetObject(attrId, OpenMode.ForRead);
                    var normalizedTag = attr.Tag.ToUpperInvariant();
                    var mappedField = MapAttributeField(normalizedTag, mapping.AttributeMap);
                    row[mappedField] = attr.TextString;
                }
            }

            rows.Add(row);
        }
    }

    private static string MapAttributeField(string tag, Dictionary<string, List<string>> attributeMap)
    {
        foreach (var entry in attributeMap)
        {
            foreach (var alias in entry.Value)
            {
                if (string.Equals(alias, tag, StringComparison.OrdinalIgnoreCase))
                {
                    return entry.Key;
                }
            }
        }

        return tag.ToLowerInvariant();
    }

    private sealed class BlockMapping
    {
        [JsonPropertyName("default_blocks")]
        public List<string> DefaultBlocks { get; set; } = [];

        [JsonPropertyName("attribute_map")]
        public Dictionary<string, List<string>> AttributeMap { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
