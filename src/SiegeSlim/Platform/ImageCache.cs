using System.Security.Cryptography;
using System.Text;

namespace SiegeSlim;

public sealed class ImageCache
{
    public static ImageCache Shared { get; } = new(Path.Combine(LocalDir(), "images"), 40 * 1024 * 1024);
    readonly string _dir;
    readonly long _cap;
    readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(12) };

    public ImageCache(string directory, long capBytes)
    {
        _dir = directory;
        _cap = capBytes;
        Directory.CreateDirectory(_dir);
    }

    public async Task<byte[]?> GetAsync(string url, CancellationToken ct)
    {
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;
        var path = Path.Combine(_dir, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url))) + ".img");
        if (File.Exists(path))
        {
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            return await File.ReadAllBytesAsync(path, ct).ConfigureAwait(false);
        }
        try
        {
            var bytes = await _http.GetByteArrayAsync(url, ct).ConfigureAwait(false);
            if (bytes.Length is 0 or > 1_500_000) return null;
            await File.WriteAllBytesAsync(path, bytes, ct).ConfigureAwait(false);
            Trim();
            return bytes;
        }
        catch (Exception)
        {
            return null;
        }
    }

    void Trim()
    {
        var files = new DirectoryInfo(_dir).GetFiles("*.img").OrderBy(f => f.LastWriteTimeUtc).ToList();
        long total = files.Sum(f => f.Length);
        foreach (var file in files)
        {
            if (total <= _cap) break;
            total -= file.Length;
            file.Delete();
        }
    }

    public static string LocalDir() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SiegeSlim");
}
