using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;

namespace AutoCADMCPPlugin.Commands;

internal static class CaptureViewCommand
{
    public static JsonObject Execute(JsonObject parameters)
    {
        var doc = Application.DocumentManager.MdiActiveDocument
            ?? throw new InvalidOperationException("No active document");

        var outputPath = parameters["output_path"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            outputPath = Path.Combine(
                Path.GetTempPath(),
                $"mcp_capture_{Guid.NewGuid():N}.png"
            );
        }

        outputPath = Path.GetFullPath(outputPath);
        var outputDir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        if (File.Exists(outputPath))
        {
            File.Delete(outputPath);
        }

        var layoutName = parameters["layout_name"]?.GetValue<string>();
        using (doc.LockDocument())
        {
            if (!string.IsNullOrWhiteSpace(layoutName))
            {
                LayoutManager.Current.CurrentLayout = layoutName;
            }

            doc.Editor.Command("-PNGOUT", outputPath, "All");
        }

        WaitForFile(outputPath, TimeSpan.FromSeconds(20));

        if (!File.Exists(outputPath))
        {
            throw new InvalidOperationException("PNG capture failed. Verify PNGOUT is available.");
        }

        return new JsonObject
        {
            ["output_path"] = outputPath,
            ["layout"] = layoutName ?? LayoutManager.Current.CurrentLayout,
            ["file_size_bytes"] = new FileInfo(outputPath).Length,
        };
    }

    private static void WaitForFile(string path, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(path) && new FileInfo(path).Length > 0)
            {
                return;
            }

            Thread.Sleep(200);
        }
    }
}
