using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;

[assembly: ExtensionApplication(typeof(AutoCADMCPPlugin.Plugin))]

namespace AutoCADMCPPlugin;

public sealed class Plugin : IExtensionApplication
{
    private SocketServer? _server;
    private readonly ConcurrentQueue<PendingCommand> _queue = new();

    public void Initialize()
    {
        var host = Environment.GetEnvironmentVariable("AUTOCAD_MCP_HOST") ?? "127.0.0.1";
        var portText = Environment.GetEnvironmentVariable("AUTOCAD_MCP_PORT") ?? "8081";
        if (!int.TryParse(portText, out var port))
        {
            port = 8081;
        }

        _server = new SocketServer(host, port, EnqueueCommand);
        _server.Start();

        Application.Idle += OnIdle;
        WriteMessage($"[MCP] Plugin loaded. Listening on {host}:{port}");
    }

    public void Terminate()
    {
        Application.Idle -= OnIdle;
        _server?.Stop();
        _server = null;
    }

    private void EnqueueCommand(PendingCommand command)
    {
        _queue.Enqueue(command);
    }

    private void OnIdle(object? sender, EventArgs e)
    {
        while (_queue.TryDequeue(out var pending))
        {
            try
            {
                var token = Environment.GetEnvironmentVariable("AUTOCAD_MCP_TOKEN") ?? string.Empty;
                if (!string.IsNullOrEmpty(token) && !string.Equals(pending.Request.Token, token, StringComparison.Ordinal))
                {
                    pending.CompleteFailure("Invalid MCP token");
                    continue;
                }

                var result = CommandDispatcher.Execute(pending.Request.Command, pending.Request.Params);
                pending.CompleteSuccess(result);
            }
            catch (System.Exception ex)
            {
                pending.CompleteFailure(ex.Message);
            }
        }
    }

    private static void WriteMessage(string message)
    {
        try
        {
            Application.DocumentManager.MdiActiveDocument?.Editor.WriteMessage($"\n{message}");
        }
        catch
        {
            // Ignore logging failures during shutdown.
        }
    }
}

public sealed class PendingCommand
{
    private readonly TaskCompletionSource<string> _tcs = new();

    public PendingCommand(McpRequest request)
    {
        Request = request;
    }

    public McpRequest Request { get; }

    public Task<string> Task => _tcs.Task;

    public void CompleteSuccess(JsonObject data)
    {
        var response = new McpResponse
        {
            Id = Request.Id,
            Success = true,
            Data = data,
        };
        _tcs.TrySetResult(JsonSerializer.Serialize(response, McpJson.Options));
    }

    public void CompleteFailure(string error)
    {
        var response = new McpResponse
        {
            Id = Request.Id,
            Success = false,
            Error = error,
        };
        _tcs.TrySetResult(JsonSerializer.Serialize(response, McpJson.Options));
    }
}

public sealed class McpRequest
{
    public string Id { get; set; } = string.Empty;
    public string Command { get; set; } = string.Empty;
    public JsonObject Params { get; set; } = new();
    public string Token { get; set; } = string.Empty;
}

public sealed class McpResponse
{
    public string Id { get; set; } = string.Empty;
    public bool Success { get; set; }
    public JsonObject? Data { get; set; }
    public string? Error { get; set; }
}
