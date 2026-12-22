namespace SiegeSlim.Core;

/// <summary>Whether UI motion may run. Gameplay stays untouched while Siege is in front.</summary>
public static class MotionPolicy
{
    public static bool Allow(bool reduceMotion, bool windowActive, bool gameForeground) =>
        !reduceMotion && windowActive && !gameForeground;
}
