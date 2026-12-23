namespace SiegeSlim.Core;

/// <summary>Runs lobby hydration under a hard timeout and always clears the busy flag.</summary>
public sealed class LobbyLoadGate
{
    public bool Loading { get; private set; }

    public async Task RunAsync(Func<CancellationToken, Task> work, TimeSpan timeout, CancellationToken ct)
    {
        Loading = true;
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(timeout);
        try
        {
            await work(budget.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            /* the lobby timeout fired; callers still leave the busy state */
        }
        finally
        {
            Loading = false;
        }
    }
}
