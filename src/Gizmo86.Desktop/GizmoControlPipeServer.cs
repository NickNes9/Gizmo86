using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Gizmo86.Core.Control;

namespace Gizmo86.Desktop;

internal sealed class GizmoControlPipeServer : IAsyncDisposable
{
    private readonly Func<GizmoControlRequest, Task<GizmoControlResponse>> _handler;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly JsonSerializerOptions _json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    private Task? _serveTask;

    public GizmoControlPipeServer(Func<GizmoControlRequest, Task<GizmoControlResponse>> handler) =>
        _handler = handler;

    public void Start() => _serveTask ??= ServeAsync();

    private async Task ServeAsync()
    {
        while (!_shutdown.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(
                    GizmoControlProtocol.PipeName,
                    PipeDirection.InOut,
                    maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(_shutdown.Token);
                using var reader = new StreamReader(pipe, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
                string? line = await reader.ReadLineAsync(_shutdown.Token);
                GizmoControlResponse response;
                try
                {
                    GizmoControlRequest? request = line is null
                        ? null
                        : JsonSerializer.Deserialize<GizmoControlRequest>(line, _json);
                    response = request is null
                        ? new(false, "The control request was empty.")
                        : await _handler(request);
                }
                catch (Exception error) when (error is JsonException or ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
                {
                    response = new(false, error.Message);
                }
                await writer.WriteLineAsync(JsonSerializer.Serialize(response, _json));
            }
            catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
            {
                break;
            }
            catch (IOException) when (_shutdown.IsCancellationRequested)
            {
                break;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _shutdown.Cancel();
        if (_serveTask is not null)
        {
            try { await _serveTask; }
            catch (OperationCanceledException) { }
        }
        _shutdown.Dispose();
    }
}
