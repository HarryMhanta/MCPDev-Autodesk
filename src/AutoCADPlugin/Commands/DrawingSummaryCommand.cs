using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;

namespace AutoCADMCPPlugin.Commands;

internal static class DrawingSummaryCommand
{
    public static JsonObject Execute()
    {
        var doc = Application.DocumentManager.MdiActiveDocument
            ?? throw new InvalidOperationException("No active document");

        using var docLock = doc.LockDocument();
        var db = doc.Database;

        var layers = new JsonArray();
        var blocks = new JsonArray();
        var xrefs = new JsonArray();
        var textStyles = new JsonArray();
        var dimStyles = new JsonArray();
        var layouts = new JsonArray();

        using (var transaction = db.TransactionManager.StartTransaction())
        {
            var layerTable = (LayerTable)transaction.GetObject(db.LayerTableId, OpenMode.ForRead);
            foreach (ObjectId layerId in layerTable)
            {
                var layer = (LayerTableRecord)transaction.GetObject(layerId, OpenMode.ForRead);
                layers.Add(layer.Name);
            }

            var blockTable = (BlockTable)transaction.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId blockId in blockTable)
            {
                var block = (BlockTableRecord)transaction.GetObject(blockId, OpenMode.ForRead);
                if (!block.IsLayout && !block.IsAnonymous)
                {
                    blocks.Add(block.Name);
                }
            }

            var xrefGraph = db.GetHostDwgXrefGraph(true);
            for (var i = 0; i < xrefGraph.NumNodes; i++)
            {
                var node = xrefGraph.GetXrefNode(i);
                if (node is null || string.IsNullOrWhiteSpace(node.Name))
                {
                    continue;
                }

                if (string.Equals(node.Name, db.Filename, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                xrefs.Add(new JsonObject
                {
                    ["name"] = node.Name,
                    ["path"] = node.BlockTableRecordId.IsValid
                        ? GetXrefPath(transaction, node.BlockTableRecordId)
                        : string.Empty,
                });
            }

            var textStyleTable = (TextStyleTable)transaction.GetObject(db.TextStyleTableId, OpenMode.ForRead);
            foreach (ObjectId styleId in textStyleTable)
            {
                var style = (TextStyleTableRecord)transaction.GetObject(styleId, OpenMode.ForRead);
                textStyles.Add(style.Name);
            }

            var dimStyleTable = (DimStyleTable)transaction.GetObject(db.DimStyleTableId, OpenMode.ForRead);
            foreach (ObjectId styleId in dimStyleTable)
            {
                var style = (DimStyleTableRecord)transaction.GetObject(styleId, OpenMode.ForRead);
                dimStyles.Add(style.Name);
            }

            var layoutDict = (DBDictionary)transaction.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
            foreach (DBDictionaryEntry entry in layoutDict)
            {
                layouts.Add(entry.Key);
            }

            transaction.Commit();
        }

        var extents = db.Extmin.ToString() + " -> " + db.Extmax.ToString();

        return new JsonObject
        {
            ["file_path"] = doc.Name,
            ["units"] = db.Insunits.ToString(),
            ["extents"] = extents,
            ["layer_count"] = layers.Count,
            ["layers"] = layers,
            ["block_count"] = blocks.Count,
            ["blocks"] = blocks,
            ["xrefs"] = xrefs,
            ["text_styles"] = textStyles,
            ["dimension_styles"] = dimStyles,
            ["layouts"] = layouts,
        };
    }

    private static string GetXrefPath(Transaction transaction, ObjectId blockId)
    {
        if (!blockId.IsValid)
        {
            return string.Empty;
        }

        var block = (BlockTableRecord)transaction.GetObject(blockId, OpenMode.ForRead);
        return block.PathName ?? string.Empty;
    }
}
