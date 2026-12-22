namespace SiegeSlim.Core;

public sealed class SecretBlob
{
    public string? StatsCcApiKey { get; set; }
    public string? ArenyzeApiKey { get; set; }
    public string? UbiTicket { get; set; }
    public string? UbiSessionId { get; set; }
    public string? UbiRemember { get; set; }
    public string? UbiUserId { get; set; }
    public string? UbiProfileId { get; set; }
    public string? UbiName { get; set; }
    public string? UbiEmail { get; set; }
    public DateTimeOffset? UbiExpiration { get; set; }
    public string? UpdateToken { get; set; }
}

public interface ISecretStore
{
    SecretBlob Load();
    void Save(SecretBlob blob);
}

public sealed class MemorySecretStore : ISecretStore
{
    SecretBlob _blob = new();
    public SecretBlob Load() => _blob;
    public void Save(SecretBlob blob) => _blob = blob;
}
