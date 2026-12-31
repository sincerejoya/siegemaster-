using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;

namespace SiegeSlim.Core;

/// <summary>Keeps one connection to the team planning service open and reconnects when it drops.</summary>
public sealed class PlanRelay : IDisposable
{
    /// <summary>
    /// Address of the team planning service.
    /// Set it to an empty text to keep planning on this PC only, with nothing sent.
    /// </summary>
    public const string ServiceUrl = "wss://siegemaster-plan.siegemaster.workers.dev";

    readonly Uri _url;
    readonly Channel<string> _out = Channel.CreateBounded<string>(new BoundedChannelOptions(500) { FullMode = BoundedChannelFullMode.DropOldest });
    readonly CancellationTokenSource _life = new();

    public event Action<string>? Received;
    public event Action<bool>? Online;

    // The random code lets the service swap a dropped connection for the new one. It is made up fresh for every match.
    public PlanRelay(string service, string room) => _url = new Uri(service.TrimEnd('/') + "/room/" + room + "?me=" + Guid.NewGuid().ToString("N"));

    public void Start() => _ = RunAsync();

    public void Send(string frame) => _out.Writer.TryWrite(frame);

    async Task RunAsync()
    {
        var wait = 2;
        while (!_life.IsCancellationRequested)
        {
            try
            {
                using var socket = new ClientWebSocket();
                socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(30);
                using var opening = CancellationTokenSource.CreateLinkedTokenSource(_life.Token);
                opening.CancelAfter(TimeSpan.FromSeconds(10));
                await socket.ConnectAsync(_url, opening.Token).ConfigureAwait(false);
                // Anything still queued was sealed for the last connection.
                while (_out.Reader.TryRead(out _)) { }
                Online?.Invoke(true);
                wait = 2;
                using var both = CancellationTokenSource.CreateLinkedTokenSource(_life.Token);
                var sending = SendLoop(socket, both.Token);
                try { await ReceiveLoop(socket, both.Token).ConfigureAwait(false); }
                finally
                {
                    both.Cancel();
                    try { await sending.ConfigureAwait(false); }
                    catch (Exception) { /* the receive side already reports the drop */ }
                }
            }
            catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or IOException or HttpRequestException) { }
            Online?.Invoke(false);
            try { await Task.Delay(TimeSpan.FromSeconds(wait), _life.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
            wait = Math.Min(60, wait * 2);
        }
    }

    async Task SendLoop(ClientWebSocket socket, CancellationToken ct)
    {
        await foreach (var frame in _out.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            await socket.SendAsync(Encoding.UTF8.GetBytes(frame), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
    }

    async Task ReceiveLoop(ClientWebSocket socket, CancellationToken ct)
    {
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();
        while (true)
        {
            var part = await socket.ReceiveAsync(buffer, ct).ConfigureAwait(false);
            if (part.MessageType == WebSocketMessageType.Close) return;
            message.Write(buffer, 0, part.Count);
            if (message.Length > 400_000) return;
            if (!part.EndOfMessage) continue;
            Received?.Invoke(Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length));
            message.SetLength(0);
        }
    }

    public void Dispose() => _life.Cancel();
}
