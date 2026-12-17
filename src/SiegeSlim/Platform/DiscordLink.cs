using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using SiegeSlim.Core;

namespace SiegeSlim;

public sealed class DiscordLink : IDisposable
{
    NamedPipeClientStream? _pipe;
    int _nonce;

    public void Update(AppPreferences prefs, string details, string state)
    {
        if (!prefs.DiscordEnabled || string.IsNullOrWhiteSpace(prefs.DiscordApplicationId))
        {
            Dispose();
            return;
        }
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            Ensure(prefs.DiscordApplicationId.Trim());
            var payload = JsonSerializer.Serialize(new
            {
                cmd = "SET_ACTIVITY",
                nonce = (++_nonce).ToString(),
                args = new
                {
                    pid = Environment.ProcessId,
                    activity = new { details, state, assets = new { large_text = "SiegeMaster" } },
                },
            });
            Write(1, payload);
        }
        catch (Exception ex)
        {
            AppLog.Write("Discord: " + ex.Message);
            Dispose();
        }
    }

    void Ensure(string appId)
    {
        if (_pipe is { IsConnected: true }) return;
        Dispose();
        _pipe = new NamedPipeClientStream(".", "discord-ipc-0", PipeDirection.InOut, PipeOptions.Asynchronous);
        _pipe.Connect(250);
        Write(0, JsonSerializer.Serialize(new { v = 1, client_id = appId }));
    }

    void Write(int opcode, string json)
    {
        if (_pipe is null) return;
        var body = Encoding.UTF8.GetBytes(json);
        var header = new byte[8];
        BitConverter.TryWriteBytes(header.AsSpan(0, 4), opcode);
        BitConverter.TryWriteBytes(header.AsSpan(4, 4), body.Length);
        _pipe.Write(header);
        _pipe.Write(body);
        _pipe.Flush();
    }

    public void Dispose()
    {
        _pipe?.Dispose();
        _pipe = null;
    }
}
