namespace SiegeSlim.Core;

public sealed class LocalGameProfile
{
    public string Id { get; init; } = "";
    public string DirectoryPath { get; init; } = "";
    public string IniPath { get; init; } = "";
    public DateTimeOffset LastWriteUtc { get; init; }
    public bool HasIni { get; init; }
}

public static class GameProfiles
{
    public static string DefaultRoot() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "Rainbow Six - Siege");

    public static IReadOnlyList<LocalGameProfile> Discover(string? root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return [];
        var list = new List<LocalGameProfile>();
        foreach (var dir in Directory.EnumerateDirectories(root))
        {
            var name = Path.GetFileName(dir);
            if (!Guid.TryParse(name, out _)) continue;
            var ini = Path.Combine(dir, "GameSettings.ini");
            var hasIni = File.Exists(ini);
            list.Add(new LocalGameProfile
            {
                Id = name.ToLowerInvariant(),
                DirectoryPath = dir,
                IniPath = ini,
                HasIni = hasIni,
                LastWriteUtc = hasIni ? File.GetLastWriteTimeUtc(ini) : Directory.GetLastWriteTimeUtc(dir),
            });
        }
        return list.OrderByDescending(p => p.LastWriteUtc).ToList();
    }

    public static string ReadIni(string iniPath, int maxChars = 200_000)
    {
        if (!File.Exists(iniPath)) return "";
        using var stream = File.Open(iniPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        var buffer = new char[Math.Min(maxChars, 200_000)];
        var read = reader.Read(buffer, 0, buffer.Length);
        return new string(buffer, 0, read);
    }

    public static void CopyIni(string sourceIni, string targetDirectory)
    {
        if (!File.Exists(sourceIni)) throw new FileNotFoundException("That profile has no GameSettings.ini.", sourceIni);
        var fullTarget = Path.GetFullPath(targetDirectory);
        Directory.CreateDirectory(fullTarget);
        var target = Path.Combine(fullTarget, "GameSettings.ini");
        if (File.Exists(target))
        {
            var backup = target + ".bak-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
            File.Copy(target, backup, overwrite: false);
        }
        File.Copy(sourceIni, target, overwrite: true);
    }

    public static bool IsInsideRoot(string root, string candidate)
    {
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(candidate);
        return full.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase);
    }

    public static string ButtonLabel(string? displayName, string? profileId)
    {
        if (!string.IsNullOrWhiteSpace(displayName)) return displayName.Trim();
        if (Guid.TryParse(profileId, out var id))
            return id.ToString("D")[..8] + "…";
        return "Account";
    }

    public static bool TryUsername(string? raw, out string name)
    {
        name = raw?.Trim() ?? "";
        if (name.Length is < 2 or > 24 || name.Contains('@')) return false;
        foreach (var c in name)
        {
            if (char.IsLetterOrDigit(c) || c is '.' or '_' or '-') continue;
            return false;
        }
        return true;
    }
}
