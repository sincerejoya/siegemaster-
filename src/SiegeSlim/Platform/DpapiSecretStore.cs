using System.Security.Cryptography;
using System.Text.Json;
using SiegeSlim.Core;

namespace SiegeSlim;

/// <summary>
/// On Windows the blob is sealed with DPAPI for the current user. The password is never stored.
/// Off Windows (the screenshot host) secrets stay in memory and are not written to disk.
/// </summary>
public sealed class DpapiSecretStore : ISecretStore
{
    readonly string _path;
    SecretBlob _memory = new();

    public DpapiSecretStore(string directory)
    {
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "secrets.bin");
    }

    public SecretBlob Load()
    {
        if (!OperatingSystem.IsWindows()) return _memory;
        if (!File.Exists(_path)) return new SecretBlob();
        try
        {
            var raw = File.ReadAllBytes(_path);
            var json = ProtectedData.Unprotect(raw, null, DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<SecretBlob>(json) ?? new SecretBlob();
        }
        catch (Exception)
        {
            return new SecretBlob();
        }
    }

    public void Save(SecretBlob blob)
    {
        if (!OperatingSystem.IsWindows())
        {
            _memory = blob;
            return;
        }
        var json = JsonSerializer.SerializeToUtf8Bytes(blob);
        var raw = ProtectedData.Protect(json, null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(_path, raw);
    }
}
