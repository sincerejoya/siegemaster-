namespace SiegeSlim.Core;

/// <summary>Lobby lookup diagnostics. Never write tickets, cookies, or passwords.</summary>
public static class LobbyLog
{
    public static Action<string>? Write { get; set; }

    public static void Line(string message) => Write?.Invoke(message);
}
