using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;

namespace AutoCADMCPPlugin.Commands;

/// <summary>
/// Generic QA/QI executor. Accepts a list of typed checks from the MCP server
/// (formatted by Claude from natural language) and runs each against the active drawing.
/// </summary>
internal static class QualityCheckCommand
{
    public static JsonObject Execute(JsonObject parameters)
    {
        var checksNode = parameters["checks"]?.AsArray()
            ?? throw new InvalidOperationException("checks array is required");

        var doc = Application.DocumentManager.MdiActiveDocument
            ?? throw new InvalidOperationException("No active document");

        using var docLock = doc.LockDocument();
        var db = doc.Database;

        var results = new JsonArray();
        var totalPassed = 0;
        var hasErrors = false;

        foreach (var node in checksNode)
        {
            if (node is not JsonObject checkObj) continue;

            var id = checkObj["id"]?.GetValue<string>() ?? string.Empty;
            var name = checkObj["name"]?.GetValue<string>() ?? string.Empty;
            var type = checkObj["type"]?.GetValue<string>() ?? string.Empty;
            var severity = checkObj["severity"]?.GetValue<string>() ?? "error";
            var checkParams = checkObj["params"]?.AsObject() ?? new JsonObject();

            List<JsonObject> violations;
            try
            {
                violations = RunCheck(type, checkParams, db);
            }
            catch (Exception ex)
            {
                violations = [new JsonObject { ["entity"] = "(check)", ["detail"] = $"Execution error: {ex.Message}" }];
            }

            var passed = violations.Count == 0;
            if (passed) totalPassed++;
            else if (string.Equals(severity, "error", StringComparison.OrdinalIgnoreCase)) hasErrors = true;

            var violationsArray = new JsonArray();
            foreach (var v in violations) violationsArray.Add(v);

            results.Add(new JsonObject
            {
                ["id"] = id,
                ["name"] = name,
                ["type"] = type,
                ["severity"] = severity,
                ["passed"] = passed,
                ["violation_count"] = violations.Count,
                ["violations"] = violationsArray,
            });
        }

        var total = results.Count;
        return new JsonObject
        {
            ["total_checks"] = total,
            ["passed"] = totalPassed,
            ["failed"] = total - totalPassed,
            ["has_errors"] = hasErrors,
            ["results"] = results,
        };
    }

    // ── dispatcher ────────────────────────────────────────────────────────────

    private static List<JsonObject> RunCheck(string type, JsonObject p, Database db) =>
        type.ToLowerInvariant() switch
        {
            "layer_naming" => CheckLayerNaming(p, db),
            "layer_property" => CheckLayerProperty(p, db),
            "block_attribute" => CheckBlockAttribute(p, db),
            "block_presence" => CheckBlockPresence(p, db),
            "entity_count" => CheckEntityCount(p, db),
            "drawing_property" => CheckDrawingProperty(p, db),
            "xref_integrity" => CheckXrefIntegrity(p, db),
            "text_style" => CheckTextStyle(p, db),
            _ => throw new InvalidOperationException($"Unknown check type: '{type}'"),
        };

    // ── layer_naming ──────────────────────────────────────────────────────────
    // params: allowlist (list<str>), pattern (regex str), prefix (str)

    private static List<JsonObject> CheckLayerNaming(JsonObject p, Database db)
    {
        var allowlist = GetStringList(p, "allowlist");
        var pattern = p["pattern"]?.GetValue<string>();
        var prefix = p["prefix"]?.GetValue<string>();

        var violations = new List<JsonObject>();
        using var t = db.TransactionManager.StartTransaction();
        var lt = (LayerTable)t.GetObject(db.LayerTableId, OpenMode.ForRead);

        foreach (ObjectId id in lt)
        {
            var layer = (LayerTableRecord)t.GetObject(id, OpenMode.ForRead);
            var name = layer.Name;
            bool ok = true;

            if (allowlist.Count > 0 && !allowlist.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase)))
                ok = false;
            if (!string.IsNullOrEmpty(pattern) && !Regex.IsMatch(name, pattern, RegexOptions.IgnoreCase))
                ok = false;
            if (!string.IsNullOrEmpty(prefix) && !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                ok = false;

            if (!ok)
                violations.Add(new JsonObject { ["entity"] = name, ["detail"] = $"Layer '{name}' does not satisfy naming rule" });
        }

        t.Commit();
        return violations;
    }

    // ── layer_property ────────────────────────────────────────────────────────
    // params: layer_pattern (regex, optional), property (color|linetype|frozen|locked|off), expected (str)

    private static List<JsonObject> CheckLayerProperty(JsonObject p, Database db)
    {
        var layerPattern = p["layer_pattern"]?.GetValue<string>();
        var property = p["property"]?.GetValue<string>()?.ToLowerInvariant()
            ?? throw new InvalidOperationException("layer_property requires 'property'");
        var expected = p["expected"]?.GetValue<string>()
            ?? throw new InvalidOperationException("layer_property requires 'expected'");

        var violations = new List<JsonObject>();
        using var t = db.TransactionManager.StartTransaction();
        var lt = (LayerTable)t.GetObject(db.LayerTableId, OpenMode.ForRead);

        foreach (ObjectId id in lt)
        {
            var layer = (LayerTableRecord)t.GetObject(id, OpenMode.ForRead);
            if (!string.IsNullOrEmpty(layerPattern) && !Regex.IsMatch(layer.Name, layerPattern, RegexOptions.IgnoreCase))
                continue;

            var actual = property switch
            {
                "color" => layer.Color.ColorIndex.ToString(),
                "linetype" => GetLinetypeName(t, layer.LinetypeObjectId),
                "frozen" => layer.IsFrozen.ToString().ToLowerInvariant(),
                "locked" => layer.IsLocked.ToString().ToLowerInvariant(),
                "off" => layer.IsOff.ToString().ToLowerInvariant(),
                _ => null,
            };

            if (actual is null)
            {
                violations.Add(new JsonObject { ["entity"] = layer.Name, ["detail"] = $"Unknown layer property '{property}'" });
                break;
            }

            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                violations.Add(new JsonObject
                {
                    ["entity"] = layer.Name,
                    ["detail"] = $"Layer '{layer.Name}' {property}='{actual}', expected '{expected}'",
                });
        }

        t.Commit();
        return violations;
    }

    private static string GetLinetypeName(Transaction t, ObjectId linetypeId)
    {
        if (linetypeId == ObjectId.Null) return "Continuous";
        var ltr = (LinetypeTableRecord)t.GetObject(linetypeId, OpenMode.ForRead);
        return ltr.Name;
    }

    // ── block_attribute ───────────────────────────────────────────────────────
    // params: block_pattern (wildcard/regex), attribute (tag), required (bool),
    //         allowed_values (list<str>), pattern (regex for value)

    private static List<JsonObject> CheckBlockAttribute(JsonObject p, Database db)
    {
        var blockPattern = p["block_pattern"]?.GetValue<string>()
            ?? throw new InvalidOperationException("block_attribute requires 'block_pattern'");
        var attrTag = p["attribute"]?.GetValue<string>()
            ?? throw new InvalidOperationException("block_attribute requires 'attribute'");
        var required = p["required"]?.GetValue<bool>() ?? true;
        var allowedValues = GetStringList(p, "allowed_values");
        var valuePattern = p["pattern"]?.GetValue<string>();

        var violations = new List<JsonObject>();
        using var t = db.TransactionManager.StartTransaction();

        foreach (var space in GetAllSpaces(t, db))
        {
            foreach (ObjectId entityId in space)
            {
                if (t.GetObject(entityId, OpenMode.ForRead) is not BlockReference blockRef) continue;

                var btr = (BlockTableRecord)t.GetObject(blockRef.BlockTableRecord, OpenMode.ForRead);
                if (!MatchesPattern(btr.Name, blockPattern)) continue;

                var label = $"{btr.Name}@{blockRef.Handle}";
                var attrFound = false;

                foreach (ObjectId attrId in blockRef.AttributeCollection)
                {
                    var attr = (AttributeReference)t.GetObject(attrId, OpenMode.ForRead);
                    if (!string.Equals(attr.Tag, attrTag, StringComparison.OrdinalIgnoreCase)) continue;

                    attrFound = true;
                    var val = attr.TextString;

                    if (required && string.IsNullOrWhiteSpace(val))
                        violations.Add(new JsonObject { ["entity"] = label, ["detail"] = $"Attribute '{attrTag}' is empty" });
                    else if (allowedValues.Count > 0 && !allowedValues.Any(v => string.Equals(v, val, StringComparison.OrdinalIgnoreCase)))
                        violations.Add(new JsonObject { ["entity"] = label, ["detail"] = $"Attribute '{attrTag}' value '{val}' not in allowed list [{string.Join(", ", allowedValues)}]" });
                    else if (!string.IsNullOrEmpty(valuePattern) && !Regex.IsMatch(val, valuePattern, RegexOptions.IgnoreCase))
                        violations.Add(new JsonObject { ["entity"] = label, ["detail"] = $"Attribute '{attrTag}' value '{val}' does not match pattern '{valuePattern}'" });

                    break;
                }

                if (!attrFound && required)
                    violations.Add(new JsonObject { ["entity"] = label, ["detail"] = $"Attribute '{attrTag}' not found on block" });
            }
        }

        t.Commit();
        return violations;
    }

    // ── block_presence ────────────────────────────────────────────────────────
    // params: block_pattern (wildcard/regex), min_count (int, default 1), max_count (int, -1=unlimited)

    private static List<JsonObject> CheckBlockPresence(JsonObject p, Database db)
    {
        var blockPattern = p["block_pattern"]?.GetValue<string>()
            ?? throw new InvalidOperationException("block_presence requires 'block_pattern'");
        var minCount = p["min_count"]?.GetValue<int>() ?? 1;
        var maxCount = p["max_count"]?.GetValue<int>() ?? -1;

        var count = 0;
        using var t = db.TransactionManager.StartTransaction();

        foreach (var space in GetAllSpaces(t, db))
        {
            foreach (ObjectId entityId in space)
            {
                if (t.GetObject(entityId, OpenMode.ForRead) is not BlockReference blockRef) continue;
                var btr = (BlockTableRecord)t.GetObject(blockRef.BlockTableRecord, OpenMode.ForRead);
                if (MatchesPattern(btr.Name, blockPattern)) count++;
            }
        }

        t.Commit();

        var violations = new List<JsonObject>();
        if (count < minCount)
            violations.Add(new JsonObject { ["entity"] = blockPattern, ["detail"] = $"Found {count} instance(s), need at least {minCount}" });
        if (maxCount >= 0 && count > maxCount)
            violations.Add(new JsonObject { ["entity"] = blockPattern, ["detail"] = $"Found {count} instance(s), max allowed is {maxCount}" });

        return violations;
    }

    // ── entity_count ──────────────────────────────────────────────────────────
    // params: layer (str, optional), entity_type (str, default *), min_count (int), max_count (int, -1=unlimited)

    private static List<JsonObject> CheckEntityCount(JsonObject p, Database db)
    {
        var layer = p["layer"]?.GetValue<string>();
        var entityType = p["entity_type"]?.GetValue<string>() ?? "*";
        var minCount = p["min_count"]?.GetValue<int>() ?? 0;
        var maxCount = p["max_count"]?.GetValue<int>() ?? -1;

        var count = 0;
        using var t = db.TransactionManager.StartTransaction();
        var modelSpace = (BlockTableRecord)t.GetObject(
            SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);

        foreach (ObjectId entityId in modelSpace)
        {
            var entity = t.GetObject(entityId, OpenMode.ForRead) as Entity;
            if (entity is null) continue;
            if (!string.IsNullOrEmpty(layer) && !string.Equals(entity.Layer, layer, StringComparison.OrdinalIgnoreCase)) continue;
            if (entityType != "*" && !string.Equals(entity.GetType().Name, entityType, StringComparison.OrdinalIgnoreCase)) continue;
            count++;
        }

        t.Commit();

        var label = string.IsNullOrEmpty(layer) ? entityType : $"{entityType} on '{layer}'";
        var violations = new List<JsonObject>();

        if (count < minCount)
            violations.Add(new JsonObject { ["entity"] = label, ["detail"] = $"Found {count}, expected at least {minCount}" });
        if (maxCount >= 0 && count > maxCount)
            violations.Add(new JsonObject { ["entity"] = label, ["detail"] = $"Found {count}, max allowed is {maxCount}" });

        return violations;
    }

    // ── drawing_property ──────────────────────────────────────────────────────
    // params: property (units|linear_units|precision|angle_units|filename), expected (str), operator (eq|neq|contains)

    private static List<JsonObject> CheckDrawingProperty(JsonObject p, Database db)
    {
        var property = p["property"]?.GetValue<string>()?.ToLowerInvariant()
            ?? throw new InvalidOperationException("drawing_property requires 'property'");
        var expected = p["expected"]?.GetValue<string>()
            ?? throw new InvalidOperationException("drawing_property requires 'expected'");
        var op = p["operator"]?.GetValue<string>() ?? "eq";

        var actual = property switch
        {
            "units" => GetUnitsName(db.Insunits),
            "linear_units" => db.Lunits.ToString(),
            "precision" => db.Luprec.ToString(),
            "angle_units" => db.Aunits.ToString(),
            "filename" => System.IO.Path.GetFileName(db.Filename),
            _ => null,
        };

        var violations = new List<JsonObject>();

        if (actual is null)
        {
            violations.Add(new JsonObject { ["entity"] = property, ["detail"] = $"Unknown drawing property '{property}'" });
            return violations;
        }

        var passes = op.ToLowerInvariant() switch
        {
            "neq" => !string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase),
            "contains" => actual.Contains(expected, StringComparison.OrdinalIgnoreCase),
            _ => string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase),
        };

        if (!passes)
            violations.Add(new JsonObject { ["entity"] = property, ["detail"] = $"{property}='{actual}', expected '{expected}'" });

        return violations;
    }

    private static string GetUnitsName(UnitsValue units) => units switch
    {
        UnitsValue.Undefined => "Unitless",
        UnitsValue.Inches => "Inches",
        UnitsValue.Feet => "Feet",
        UnitsValue.Miles => "Miles",
        UnitsValue.Millimeters => "Millimeters",
        UnitsValue.Centimeters => "Centimeters",
        UnitsValue.Meters => "Meters",
        UnitsValue.Kilometers => "Kilometers",
        _ => units.ToString(),
    };

    // ── xref_integrity ────────────────────────────────────────────────────────
    // params: required_xrefs (list<str>), check_loaded (bool, default true), check_paths_valid (bool, default true)

    private static List<JsonObject> CheckXrefIntegrity(JsonObject p, Database db)
    {
        var requiredXrefs = GetStringList(p, "required_xrefs");
        var checkLoaded = p["check_loaded"]?.GetValue<bool>() ?? true;
        var checkPathsValid = p["check_paths_valid"]?.GetValue<bool>() ?? true;

        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var violations = new List<JsonObject>();

        using var t = db.TransactionManager.StartTransaction();
        var bt = (BlockTable)t.GetObject(db.BlockTableId, OpenMode.ForRead);

        foreach (ObjectId id in bt)
        {
            var btr = (BlockTableRecord)t.GetObject(id, OpenMode.ForRead);
            if (!btr.IsFromExternalReference) continue;

            found.Add(btr.Name);

            if (checkLoaded && btr.IsUnloaded)
                violations.Add(new JsonObject { ["entity"] = btr.Name, ["detail"] = $"Xref '{btr.Name}' is unloaded" });

            if (checkPathsValid && !string.IsNullOrEmpty(btr.PathName) && !System.IO.File.Exists(btr.PathName))
                violations.Add(new JsonObject { ["entity"] = btr.Name, ["detail"] = $"Xref path not found: {btr.PathName}" });
        }

        foreach (var required in requiredXrefs)
        {
            if (!found.Contains(required))
                violations.Add(new JsonObject { ["entity"] = required, ["detail"] = $"Required xref '{required}' is not attached" });
        }

        t.Commit();
        return violations;
    }

    // ── text_style ────────────────────────────────────────────────────────────
    // params: required_styles (list<str>), style_pattern (regex all style names must match)

    private static List<JsonObject> CheckTextStyle(JsonObject p, Database db)
    {
        var requiredStyles = GetStringList(p, "required_styles");
        var stylePattern = p["style_pattern"]?.GetValue<string>();

        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var violations = new List<JsonObject>();

        using var t = db.TransactionManager.StartTransaction();
        var tst = (TextStyleTable)t.GetObject(db.TextStyleTableId, OpenMode.ForRead);

        foreach (ObjectId id in tst)
        {
            var style = (TextStyleTableRecord)t.GetObject(id, OpenMode.ForRead);
            found.Add(style.Name);

            if (!string.IsNullOrEmpty(stylePattern) && !Regex.IsMatch(style.Name, stylePattern, RegexOptions.IgnoreCase))
                violations.Add(new JsonObject { ["entity"] = style.Name, ["detail"] = $"Text style '{style.Name}' does not match required pattern '{stylePattern}'" });
        }

        foreach (var required in requiredStyles)
        {
            if (!found.Contains(required))
                violations.Add(new JsonObject { ["entity"] = required, ["detail"] = $"Required text style '{required}' not found in drawing" });
        }

        t.Commit();
        return violations;
    }

    // ── helpers ───────────────────────────────────────────────────────────────

    private static List<BlockTableRecord> GetAllSpaces(Transaction t, Database db)
    {
        var spaces = new List<BlockTableRecord>
        {
            (BlockTableRecord)t.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead),
        };

        var layoutDict = (DBDictionary)t.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
        foreach (DBDictionaryEntry entry in layoutDict)
        {
            var layout = (Layout)t.GetObject(entry.Value, OpenMode.ForRead);
            spaces.Add((BlockTableRecord)t.GetObject(layout.BlockTableRecordId, OpenMode.ForRead));
        }

        return spaces;
    }

    /// <summary>Matches a block name against an AutoCAD-style wildcard or a regex pattern.</summary>
    private static bool MatchesPattern(string name, string pattern)
    {
        if (pattern.Contains('*') || pattern.Contains('?'))
        {
            var regexPattern = "^" + Regex.Escape(pattern)
                .Replace("\\*", ".*")
                .Replace("\\?", ".") + "$";
            return Regex.IsMatch(name, regexPattern, RegexOptions.IgnoreCase);
        }

        try
        {
            return Regex.IsMatch(name, pattern, RegexOptions.IgnoreCase);
        }
        catch
        {
            return string.Equals(name, pattern, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static List<string> GetStringList(JsonObject p, string key) =>
        p[key]?.AsArray()
            ?.Select(n => n?.GetValue<string>() ?? string.Empty)
            .Where(s => !string.IsNullOrEmpty(s))
            .ToList() ?? [];
}
