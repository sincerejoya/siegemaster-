namespace SiegeSlim.Core;

public sealed class ApiException : Exception
{
    public int Status { get; }
    public string? Kind { get; }
    public TimeSpan? RetryAfter { get; }

    public ApiException(string message, int status, string? kind = null, TimeSpan? retryAfter = null) : base(message)
    {
        Status = status;
        Kind = kind;
        RetryAfter = retryAfter;
    }

    public string Friendly
    {
        get
        {
            if (Status == 401) return "The request was rejected. Check the Ubisoft session or the API key in Settings.";
            if (Kind == "missing_scope") return "This stats.cc key is missing a permission this view needs (profiles, matches, or leaderboards).";
            if (Kind == "profile_not_allowed") return "This stats.cc key is limited to its sandbox test profiles.";
            if (Status == 429) return RetryAfter is null
                ? "The stats service asked us to slow down. Wait a moment and try again."
                : $"The stats service asked us to slow down. Try again in {Math.Ceiling(RetryAfter.Value.TotalSeconds)} seconds.";
            return Message;
        }
    }
}
