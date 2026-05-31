using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace AutoCADMCPPlugin;

public sealed class SocketServer
{
    private readonly string _host;
    private readonly int _port;
    private readonly Action<PendingCommand> _enqueue;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;

    public SocketServer(string host, int port, Action<PendingCommand> enqueue)
    {
        _host = host;
        _port = port;
        _enqueue = enqueue;
    }

    public void Start()
    {
        _cts = new CancellationTokenSource();
        _listener = new TcpListener(IPAddress.Parse(_host), _port);
        _listener.Start();
        _ = AcceptLoopAsync(_cts.Token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _listener?.Stop();
    }

    private async Task AcceptLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _listener is not null)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
                _ = HandleClientAsync(client, token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken token)
    {
        await using var stream = client.GetStream();
        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        using var reader = new StreamReader(stream, utf8NoBom, leaveOpen: true);
        await using var writer = new StreamWriter(stream, utf8NoBom, leaveOpen: true)
        {
            AutoFlush = true,
        };

        while (!token.IsCancellationRequested && client.Connected)
        {
            var line = await reader.ReadLineAsync(token).ConfigureAwait(false);
            if (line is null)
            {
                break;
            }

            McpRequest? request;
            try
            {
                request = JsonSerializer.Deserialize<McpRequest>(line, McpJson.Options);
            }
            catch (JsonException)
            {
                await writer.WriteLineAsync(
                    JsonSerializer.Serialize(new McpResponse
                    {
                        Success = false,
                        Error = "Invalid JSON request",
                    }, McpJson.Options)
                ).ConfigureAwait(false);
                continue;
            }

            if (request is null || string.IsNullOrWhiteSpace(request.Command))
            {
                await writer.WriteLineAsync(
                    JsonSerializer.Serialize(new McpResponse
                    {
                        Success = false,
                        Error = "Missing command",
                    }, McpJson.Options)
                ).ConfigureAwait(false);
                continue;
            }

            if (string.Equals(request.Command, "ping", StringComparison.OrdinalIgnoreCase))
            {
                var pingData = CommandDispatcher.BuildPingResponse();
                await writer.WriteLineAsync(
                    JsonSerializer.Serialize(new McpResponse
                    {
                        Id = request.Id,
                        Success = true,
                        Data = pingData,
                    }, McpJson.Options)
                ).ConfigureAwait(false);
                continue;
            }

            var pending = new PendingCommand(request);
            _enqueue(pending);

            try
            {
                var responseJson = await pending.Task.WaitAsync(TimeSpan.FromSeconds(60), token)
                    .ConfigureAwait(false);
                await writer.WriteLineAsync(responseJson).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                await writer.WriteLineAsync(
                    JsonSerializer.Serialize(new McpResponse
                    {
                        Id = request.Id,
                        Success = false,
                        Error = "Command timed out waiting for AutoCAD idle cycle",
                    }, McpJson.Options)
                ).ConfigureAwait(false);
            }
        }
    }
}
