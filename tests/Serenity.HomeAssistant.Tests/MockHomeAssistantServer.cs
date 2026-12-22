using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace Serenity.HomeAssistant.Tests;

internal sealed class MockHomeAssistantServer : IAsyncDisposable
{
    private const string EntityStateJson = """
        {"entity_id":"light.kitchen","state":"on","attributes":{"friendly_name":"Kitchen light"}}
        """;

    private const string ConfigJson = """
        {"latitude":1.0,"longitude":2.0,"elevation":3.0,"location_name":"Test Home","time_zone":"UTC","unit_system":{"length":"km","accumulated_precipitation":"mm","area":"m²","mass":"kg","pressure":"Pa","temperature":"°C","volume":"L","wind_speed":"m/s"},"components":["light"],"version":"2026.1.0"}
        """;

    private const string WebSocketGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<HttpRequestRecord> _httpRequests =
        Channel.CreateUnbounded<HttpRequestRecord>();
    private readonly Channel<JsonElement> _webSocketCommands =
        Channel.CreateUnbounded<JsonElement>();
    private readonly ConcurrentBag<Task> _handlers = [];
    private readonly Task _acceptTask;
    private readonly SemaphoreSlim _webSocketSendLock = new(1, 1);
    private WebSocket? _webSocket;
    private readonly TaskCompletionSource<string> _accessToken = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );

    public MockHomeAssistantServer()
    {
        _listener.Start();
        int port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        BaseUri = new Uri($"http://127.0.0.1:{port}/");
        _acceptTask = AcceptConnectionsAsync(_stop.Token);
    }

    public Uri BaseUri { get; }

    public int ConfigStatusCode { get; set; } = (int)HttpStatusCode.OK;

    public Task<string> AccessToken => _accessToken.Task;

    public async Task<HttpRequestRecord> ReadHttpRequestAsync(
        CancellationToken cancellationToken = default
    ) => await _httpRequests.Reader.ReadAsync(cancellationToken);

    public async Task<JsonElement> ReadWebSocketCommandAsync(
        CancellationToken cancellationToken = default
    ) => await _webSocketCommands.Reader.ReadAsync(cancellationToken);

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _listener.Stop();

        try
        {
            await _acceptTask;
        }
        catch (OperationCanceledException) { }

        Task[] handlers = _handlers.ToArray();
        if (handlers.Length > 0)
        {
            await Task.WhenAll(handlers);
        }

        _webSocketSendLock.Dispose();
        _stop.Dispose();
    }

    private async Task AcceptConnectionsAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (SocketException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            _handlers.Add(HandleClientAsync(client, cancellationToken));
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using (client)
        {
            NetworkStream stream = client.GetStream();
            (string requestLine, Dictionary<string, string> headers, string body) =
                await ReadHttpRequestAsync(stream, cancellationToken);
            string[] requestParts = requestLine.Split(
                ' ',
                3,
                StringSplitOptions.RemoveEmptyEntries
            );
            if (requestParts.Length < 2)
            {
                throw new InvalidDataException("Invalid HTTP request line.");
            }

            string rawUrl = requestParts[1];
            if (
                headers.TryGetValue("upgrade", out string? upgrade)
                && string.Equals(upgrade, "websocket", StringComparison.OrdinalIgnoreCase)
            )
            {
                await HandleWebSocketAsync(stream, headers, cancellationToken);
                return;
            }

            string method = requestParts[0];
            await _httpRequests.Writer.WriteAsync(
                new HttpRequestRecord(
                    method,
                    rawUrl,
                    headers.GetValueOrDefault("authorization"),
                    body
                ),
                cancellationToken
            );

            (int statusCode, string responseBody) = (
                method,
                new Uri(BaseUri, rawUrl).AbsolutePath
            ) switch
            {
                ("GET", "/api/config") => (
                    ConfigStatusCode,
                    ConfigStatusCode == (int)HttpStatusCode.OK
                        ? ConfigJson
                        : "Home Assistant mock error"
                ),
                ("GET", "/api/states/light.kitchen") => ((int)HttpStatusCode.OK, EntityStateJson),
                ("GET", "/api/states") or ("POST", "/api/services/light/turn_on") => (
                    (int)HttpStatusCode.OK,
                    $"[{EntityStateJson}]"
                ),
                ("GET", "/info") => (
                    (int)HttpStatusCode.OK,
                    "{\"result\":\"ok\",\"data\":{\"version\":\"1.2.3\",\"healthy\":true}}"
                ),
                _ => ((int)HttpStatusCode.NotFound, "Not found"),
            };

            await WriteHttpResponseAsync(stream, statusCode, responseBody, cancellationToken);
        }
    }

    private async Task HandleWebSocketAsync(
        NetworkStream stream,
        IReadOnlyDictionary<string, string> headers,
        CancellationToken cancellationToken
    )
    {
        if (!headers.TryGetValue("sec-websocket-key", out string? key))
        {
            throw new InvalidDataException("The WebSocket handshake has no key.");
        }

        string accept = Convert.ToBase64String(
            SHA1.HashData(Encoding.ASCII.GetBytes(key + WebSocketGuid))
        );
        string handshake =
            $"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(handshake), cancellationToken);

        using WebSocket socket = WebSocket.CreateFromStream(
            stream,
            isServer: true,
            subProtocol: null,
            keepAliveInterval: Timeout.InfiniteTimeSpan
        );
        _webSocket = socket;

        try
        {
            await SendJsonAsync(socket, new { type = "auth_required" }, cancellationToken);

            using JsonDocument auth = await ReceiveJsonAsync(socket, cancellationToken);
            _accessToken.TrySetResult(
                auth.RootElement.GetProperty("access_token").GetString() ?? string.Empty
            );
            await SendJsonAsync(
                socket,
                new { type = "auth_ok", ha_version = "2026.1.0" },
                cancellationToken
            );

            while (
                !cancellationToken.IsCancellationRequested && socket.State == WebSocketState.Open
            )
            {
                using JsonDocument command = await ReceiveJsonAsync(socket, cancellationToken);
                JsonElement root = command.RootElement;
                long id = root.GetProperty("id").GetInt64();
                string type = root.GetProperty("type").GetString() ?? string.Empty;

                if (type == "ping")
                {
                    await SendJsonAsync(socket, new { id, type = "pong" }, cancellationToken);
                }
                else if (type == "test_failure")
                {
                    await SendJsonAsync(
                        socket,
                        new
                        {
                            id,
                            type = "result",
                            success = false,
                            error = new
                            {
                                code = "invalid_format",
                                message = "Mock command rejected.",
                            },
                        },
                        cancellationToken
                    );
                }
                else
                {
                    object result =
                        type == "get_states"
                            ? JsonSerializer.Deserialize<JsonElement>($"[{EntityStateJson}]")
                            : new { };
                    await SendJsonAsync(
                        socket,
                        new
                        {
                            id,
                            type = "result",
                            success = true,
                            result,
                        },
                        cancellationToken
                    );
                }

                await _webSocketCommands.Writer.WriteAsync(root.Clone(), cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (WebSocketException)
        {
            // ClientWebSocket may abort the transport during disposal if the close handshake times out.
        }
    }

    public async Task SendEventAsync(
        long subscriptionId,
        object eventPayload,
        CancellationToken cancellationToken = default
    )
    {
        WebSocket socket = _webSocket
            ?? throw new InvalidOperationException("The WebSocket client has not connected.");
        await _webSocketSendLock.WaitAsync(cancellationToken);
        try
        {
            await SendJsonAsync(
                socket,
                new
                {
                    id = subscriptionId,
                    type = "event",
                    @event = eventPayload,
                },
                cancellationToken
            );
        }
        finally
        {
            _webSocketSendLock.Release();
        }
    }

    private static async Task<(
        string RequestLine,
        Dictionary<string, string> Headers,
        string Body
    )> ReadHttpRequestAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        using MemoryStream headerData = new();
        byte[] singleByte = new byte[1];
        int matched = 0;
        while (matched < 4)
        {
            int read = await stream.ReadAsync(singleByte, cancellationToken);
            if (read == 0)
            {
                throw new EndOfStreamException("The client closed before sending HTTP headers.");
            }

            byte value = singleByte[0];
            headerData.WriteByte(value);
            matched = (matched, value) switch
            {
                (0, 13) => 1,
                (1, 10) => 2,
                (2, 13) => 3,
                (3, 10) => 4,
                (_, 13) => 1,
                _ => 0,
            };
        }

        string[] lines = Encoding
            .ASCII.GetString(headerData.ToArray())
            .Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);
        foreach (string line in lines.Skip(1))
        {
            int separator = line.IndexOf(':');
            if (separator > 0)
            {
                headers[line[..separator].Trim()] = line[(separator + 1)..].Trim();
            }
        }

        string body = string.Empty;
        if (
            headers.TryGetValue("transfer-encoding", out string? transferEncoding)
            && transferEncoding.Contains("chunked", StringComparison.OrdinalIgnoreCase)
        )
        {
            body = await ReadChunkedBodyAsync(stream, cancellationToken);
        }
        else if (
            headers.TryGetValue("content-length", out string? lengthText)
            && int.TryParse(lengthText, out int bodyLength)
            && bodyLength > 0
        )
        {
            byte[] bodyBytes = new byte[bodyLength];
            await stream.ReadExactlyAsync(bodyBytes, cancellationToken);
            body = Encoding.UTF8.GetString(bodyBytes);
        }

        return (lines[0], headers, body);
    }

    private static async Task<string> ReadChunkedBodyAsync(
        NetworkStream stream,
        CancellationToken cancellationToken
    )
    {
        using MemoryStream body = new();
        while (true)
        {
            string sizeLine = await ReadAsciiLineAsync(stream, cancellationToken);
            int extension = sizeLine.IndexOf(';');
            string sizeText = extension < 0 ? sizeLine : sizeLine[..extension];
            int size = Convert.ToInt32(sizeText, 16);
            if (size == 0)
            {
                while (await ReadAsciiLineAsync(stream, cancellationToken) is { Length: > 0 }) { }

                break;
            }

            byte[] chunk = new byte[size];
            await stream.ReadExactlyAsync(chunk, cancellationToken);
            body.Write(chunk);
            byte[] terminator = new byte[2];
            await stream.ReadExactlyAsync(terminator, cancellationToken);
        }

        return Encoding.UTF8.GetString(body.ToArray());
    }

    private static async Task<string> ReadAsciiLineAsync(
        NetworkStream stream,
        CancellationToken cancellationToken
    )
    {
        using MemoryStream line = new();
        byte[] singleByte = new byte[1];
        while (true)
        {
            int read = await stream.ReadAsync(singleByte, cancellationToken);
            if (read == 0)
            {
                throw new EndOfStreamException(
                    "The client closed before completing the chunked body."
                );
            }

            if (singleByte[0] == '\n')
            {
                byte[] bytes = line.ToArray();
                return Encoding.ASCII.GetString(bytes, 0, bytes.Length - 1);
            }

            line.WriteByte(singleByte[0]);
        }
    }

    private static async Task WriteHttpResponseAsync(
        NetworkStream stream,
        int statusCode,
        string body,
        CancellationToken cancellationToken
    )
    {
        byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
        string reason =
            statusCode == (int)HttpStatusCode.OK ? "OK"
            : statusCode == (int)HttpStatusCode.ServiceUnavailable ? "Service Unavailable"
            : "Not Found";
        string headers =
            $"HTTP/1.1 {statusCode} {reason}\r\nContent-Type: application/json\r\nContent-Length: {bodyBytes.Length}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(headers), cancellationToken);
        await stream.WriteAsync(bodyBytes, cancellationToken);
    }

    private static async Task SendJsonAsync(
        WebSocket socket,
        object message,
        CancellationToken cancellationToken
    )
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(message);
        await socket.SendAsync(
            json,
            WebSocketMessageType.Text,
            endOfMessage: true,
            cancellationToken
        );
    }

    private static async Task<JsonDocument> ReceiveJsonAsync(
        WebSocket socket,
        CancellationToken cancellationToken
    )
    {
        using MemoryStream message = new();
        byte[] buffer = new byte[4096];
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                if (socket.State == WebSocketState.CloseReceived)
                {
                    await socket.CloseOutputAsync(
                        WebSocketCloseStatus.NormalClosure,
                        "Mock server closing",
                        cancellationToken
                    );
                }

                throw new WebSocketException("The mock WebSocket was closed.");
            }

            message.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);

        return JsonDocument.Parse(message.ToArray());
    }
}

internal sealed record HttpRequestRecord(
    string Method,
    string RawUrl,
    string? Authorization,
    string Body
);
