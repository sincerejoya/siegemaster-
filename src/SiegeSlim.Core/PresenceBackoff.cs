namespace SiegeSlim.Core;

/// <summary>Stops presence polling for the rest of the session after HTTP 405.</summary>
public sealed class PresenceBackoff
{
    public bool Disabled { get; private set; }
    public int Logged405 { get; private set; }

    public bool ShouldPoll => !Disabled;

    public bool NoteFailure(string? message)
    {
        if (message is null || !message.Contains("405", StringComparison.Ordinal)) return false;
        if (Disabled) return false;
        Disabled = true;
        Logged405++;
        return true;
    }
}
