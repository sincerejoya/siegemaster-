namespace SiegeSlim.Core;

/// <summary>
/// Live Match starts on the RNG sample lobby. A stored roster from a previous
/// session must not replace it until this session scans, pastes, or loads a replay.
/// </summary>
public static class LiveMatchStartup
{
    public const string SampleStatus = "Sample lobby · Press Tab in-game or Arm next scan for a live match";

    public static LiveMatch InitialBoard(string? selfName, LiveMatch? stored = null, Random? rng = null)
    {
        _ = stored;
        return SampleLobby.Create(selfName, rng);
    }

    public static bool ShouldKeepSample(bool sessionHasLiveBoard) => !sessionHasLiveBoard;
}
