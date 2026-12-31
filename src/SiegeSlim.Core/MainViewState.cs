namespace SiegeSlim.Core;

/// <summary>Main window shows exactly one of Home, Live Match, Planning, or Notifications.</summary>
public static class MainViewState
{
    public const string Home = "season";
    public const string Live = "live";
    public const string Plan = "plan";
    public const string Notifications = "notifications";

    public static bool IsHome(string? nav) => nav == Home;
    public static bool IsLive(string? nav) => nav == Live;
    public static bool IsPlan(string? nav) => nav == Plan;
    public static bool IsNotifications(string? nav) => nav == Notifications;

    public static int VisibleCount(string? nav) =>
        (IsHome(nav) ? 1 : 0) + (IsLive(nav) ? 1 : 0) + (IsPlan(nav) ? 1 : 0) + (IsNotifications(nav) ? 1 : 0);

    public static string ToggleNotifications(string? current, string? previous)
    {
        if (current != Notifications) return Notifications;
        if (string.IsNullOrWhiteSpace(previous) || previous == Notifications) return Live;
        return previous;
    }
}
