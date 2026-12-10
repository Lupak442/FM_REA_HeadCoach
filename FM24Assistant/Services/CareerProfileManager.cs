using System.IO;
using System.Text.RegularExpressions;

namespace FM24Assistant.Services;

/// <summary>
/// Isolates each FM24 save/career into its own SQLite database file (careers/<Name>.db)
/// so starting a new career or managing a different club never mixes player/match records.
/// </summary>
public sealed class CareerProfileManager
{
    public string CareersDirectory { get; }

    public CareerProfileManager(string appDataRoot)
    {
        CareersDirectory = Path.Combine(appDataRoot, "careers");
        Directory.CreateDirectory(CareersDirectory);
    }

    public List<string> ListProfiles()
    {
        var files = Directory.GetFiles(CareersDirectory, "*.db")
            .Select(f => Path.GetFileNameWithoutExtension(f) ?? string.Empty)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (files.Count == 0)
        {
            files.Add("Default_Career");
        }
        return files;
    }

    public string GetDatabasePath(string profileName)
    {
        var safe = SanitizeName(profileName);
        return Path.Combine(CareersDirectory, $"{safe}.db");
    }

    public string CreateProfile(string rawName)
    {
        var safe = SanitizeName(rawName);
        if (string.IsNullOrWhiteSpace(safe))
            throw new ArgumentException("커리어 이름을 입력해 주세요.", nameof(rawName));
        return safe;
    }

    private static string SanitizeName(string raw)
    {
        var trimmed = (raw ?? string.Empty).Trim();
        var cleaned = Regex.Replace(trimmed, @"[^a-zA-Z0-9가-힣_\- ]+", "");
        cleaned = Regex.Replace(cleaned, @"\s+", "_");
        return string.IsNullOrWhiteSpace(cleaned) ? "Default_Career" : cleaned;
    }
}
