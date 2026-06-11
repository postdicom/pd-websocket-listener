using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using pd_websocket_listener.Models;

const string BasicAuthUser = "pdAdmin";
const string BasicAuthPass = "1122aAaA";
const string ListenerPrefix = "http://localhost:8080/";

var jsonOptions = new JsonSerializerOptions
{
    PropertyNameCaseInsensitive = true
};

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

var listener = new HttpListener();
listener.Prefixes.Add(ListenerPrefix);
listener.AuthenticationSchemes = AuthenticationSchemes.Anonymous;
listener.Start();

Console.WriteLine($"WebSocket listener started on ws://localhost:8080");
Console.WriteLine("Endpoints:");
Console.WriteLine("ws://localhost:8080/api/image  -> expects DicomTagInfo JSON");
Console.WriteLine("ws://localhost:8080/api/folder -> expects Folder JSON");
Console.WriteLine("Press Ctrl+C to exit.");

try
{
    while (!cts.IsCancellationRequested)
    {
        HttpListenerContext context;
        try
        {
            context = await listener.GetContextAsync().WaitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            break;
        }

        _ = Task.Run(() => HandleRequestAsync(context, jsonOptions, cts.Token));
    }
}
finally
{
    listener.Stop();
    listener.Close();
}

static async Task HandleRequestAsync(
    HttpListenerContext context,
    JsonSerializerOptions jsonOptions,
    CancellationToken cancellationToken)
{
    try
    {
        var path = context.Request.Url?.AbsolutePath ?? string.Empty;

        if (!IsKnownEndpoint(path))
        {
            context.Response.StatusCode = (int)HttpStatusCode.NotFound;
            context.Response.Close();
            return;
        }

        if (!context.Request.IsWebSocketRequest)
        {
            context.Response.StatusCode = (int)HttpStatusCode.BadRequest;
            await using var writer = new StreamWriter(context.Response.OutputStream);
            await writer.WriteAsync("WebSocket request expected.");
            context.Response.Close();
            return;
        }

        if (!TryAuthenticate(context.Request))
        {
            context.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
            context.Response.AddHeader(
                "WWW-Authenticate",
                "Basic realm=\"pd-websocket-listener\", charset=\"UTF-8\"");
            context.Response.Close();
            return;
        }

        var wsContext = await context.AcceptWebSocketAsync(subProtocol: null);
        Console.WriteLine($"WebSocket connected: {path} from {context.Request.RemoteEndPoint}");

        try
        {
            switch (path)
            {
                case "/api/image":
                    await ListenAsync<DicomTagInfo>(wsContext.WebSocket, jsonOptions, cancellationToken);
                    break;
                case "/api/folder":
                    await ListenAsync<Folder>(wsContext.WebSocket, jsonOptions, cancellationToken);
                    break;
            }
        }
        finally
        {
            wsContext.WebSocket.Dispose();
            Console.WriteLine($"WebSocket disconnected: {path}");
        }
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"Request error: {ex.Message}");
        try
        {
            context.Response.Abort();
        }
        catch
        {
            // ignored
        }
    }
}

static bool IsKnownEndpoint(string path) =>
    path.Equals("/api/image", StringComparison.OrdinalIgnoreCase) ||
    path.Equals("/api/folder", StringComparison.OrdinalIgnoreCase);

static bool TryAuthenticate(HttpListenerRequest request)
{
    var header = request.Headers["Authorization"];
    if (string.IsNullOrWhiteSpace(header) ||
        !header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
    {
        return false;
    }

    var encoded = header["Basic ".Length..].Trim();
    string decoded;
    try
    {
        decoded = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
    }
    catch (FormatException)
    {
        return false;
    }

    var separator = decoded.IndexOf(':');
    if (separator <= 0)
    {
        return false;
    }

    var user = decoded[..separator];
    var pass = decoded[(separator + 1)..];

    return string.Equals(user, BasicAuthUser, StringComparison.Ordinal) &&
           string.Equals(pass, BasicAuthPass, StringComparison.Ordinal);
}

static async Task ListenAsync<T>(
    WebSocket socket,
    JsonSerializerOptions jsonOptions,
    CancellationToken cancellationToken)
{
    using var messageBuffer = new MemoryStream();
    var receiveBuffer = new byte[8 * 1024];

    while (socket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
    {
        messageBuffer.SetLength(0);

        WebSocketReceiveResult result;
        do
        {
            try
            {
                result = await socket.ReceiveAsync(receiveBuffer, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (WebSocketException)
            {
                return;
            }

            if (result.MessageType == WebSocketMessageType.Close)
            {
                await socket.CloseAsync(
                    WebSocketCloseStatus.NormalClosure,
                    result.CloseStatusDescription ?? "Closed by client",
                    cancellationToken);
                return;
            }

            messageBuffer.Write(receiveBuffer, 0, result.Count);
        }
        while (!result.EndOfMessage);

        if (result.MessageType != WebSocketMessageType.Text)
        {
            await SendAckAsync(socket, "error", "Only text JSON messages are supported.", cancellationToken);
            continue;
        }

        var json = Encoding.UTF8.GetString(messageBuffer.GetBuffer(), 0, (int)messageBuffer.Length);

        try
        {
            var payload = JsonSerializer.Deserialize<T>(json, jsonOptions);
            if (payload is null)
            {
                await SendAckAsync(socket, "error", "Payload was null.", cancellationToken);
                continue;
            }

            Console.WriteLine($"[{typeof(T).Name}] received: {json}");
            await SendAckAsync(socket, "ok", $"{typeof(T).Name} received.", cancellationToken);
        }
        catch (JsonException ex)
        {
            Console.Error.WriteLine($"Invalid JSON for {typeof(T).Name}: {ex.Message}");
            await SendAckAsync(socket, "error", $"Invalid JSON: {ex.Message}", cancellationToken);
        }
    }
}

static async Task SendAckAsync(
    WebSocket socket,
    string status,
    string message,
    CancellationToken cancellationToken)
{
    if (socket.State != WebSocketState.Open)
    {
        return;
    }

    var ack = JsonSerializer.Serialize(new { status, message });
    var bytes = Encoding.UTF8.GetBytes(ack);
    await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, cancellationToken);
}
