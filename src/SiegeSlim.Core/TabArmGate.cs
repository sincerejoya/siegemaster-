namespace SiegeSlim.Core;

/// <summary>
/// Arm next scan waits for a fresh Tab press while Rainbow Six Siege is in front.
/// A Tab press that happens before arming, or while another window is focused, does not scan.
/// </summary>
public sealed class TabArmGate
{
    public bool Armed { get; private set; }
    public bool TabWasDown { get; private set; }
    public int ScanRequests { get; private set; }

    public void Arm(bool tabIsDownNow)
    {
        Armed = true;
        TabWasDown = tabIsDownNow;
    }

    public void Cancel()
    {
        Armed = false;
    }

    public bool Toggle(bool tabIsDownNow)
    {
        if (Armed)
        {
            Cancel();
            return false;
        }
        Arm(tabIsDownNow);
        return true;
    }

    public bool Observe(bool siegeForeground, bool tabIsDownNow)
    {
        var rising = tabIsDownNow && !TabWasDown;
        TabWasDown = tabIsDownNow;
        if (!Armed || !rising || !siegeForeground) return false;
        ScanRequests++;
        return true;
    }
}
