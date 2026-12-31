namespace SiegeSlim.Core;

/// <summary>
/// Shown before the first Ubisoft sign-in on this PC. Every line has to match what the code does:
/// UbiClient sends the login, DpapiSecretStore saves the session, SignOutAsync removes it.
/// </summary>
public static class SignInNotice
{
    public const string CodeUrl = "https://github.com/sincerejoya/siegemaster-";

    public static IReadOnlyList<string> Lines { get; } =
    [
        "SiegeMaster is a fan-made app. Ubisoft did not make it.",
        "Your email, password and 2FA code go straight to Ubisoft, and nowhere else.",
        "Your password is never saved.",
        "To keep you signed in, your email and Ubisoft session are saved on this PC only. Windows encrypts them for your Windows account.",
        "Sign out removes them from this PC.",
        "Team planning shares your player name and plan with teammates who use SiegeMaster. They are encrypted on the way, and you can turn this off in the Planning tab.",
    ];

    public static bool ShouldShow(AppPreferences preferences, bool signedIn) =>
        !signedIn && !preferences.SignInNoticeAccepted;
}