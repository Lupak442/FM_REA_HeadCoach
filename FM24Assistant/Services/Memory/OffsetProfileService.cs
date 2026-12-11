using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace FM24Assistant.Services.Memory;

public sealed class PointerChainDef
{
    public string BaseOffsetHex { get; set; } = "0x0";
    public List<string> OffsetsHex { get; set; } = [];

    public long ParseBaseOffset() => ParseHex(BaseOffsetHex);
    public List<long> ParseOffsets() => OffsetsHex.Select(ParseHex).ToList();

    private static long ParseHex(string raw)
    {
        var clean = (raw ?? "0").Trim().Replace("0x", "", StringComparison.OrdinalIgnoreCase);
        return long.TryParse(clean, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long v) ? v : 0;
    }
}

public sealed class FmOffsetProfile
{
    public string BuildName { get; set; } = "FM24_24.4_Final";
    public string ProcessName { get; set; } = "fm";
    public Dictionary<string, string> AobSignatures { get; set; } = new()
    {
        ["match_state_sig"] = "48 8B 05 ?? ?? ?? ?? 48 85 C0 74 ?? 48 8B 40 28",
        ["squad_manager_sig"] = "48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 48 8B D8 48 85 C0"
    };
    public Dictionary<string, PointerChainDef> PointerChains { get; set; } = new()
    {
        ["match_minute"] = new() { BaseOffsetHex = "0x04A8F120", OffsetsHex = ["0x18", "0x40", "0x10C"] },
        ["home_goals"]   = new() { BaseOffsetHex = "0x04A8F120", OffsetsHex = ["0x18", "0x40", "0x114"] },
        ["away_goals"]   = new() { BaseOffsetHex = "0x04A8F120", OffsetsHex = ["0x18", "0x40", "0x118"] },
        ["home_xg"]      = new() { BaseOffsetHex = "0x04A8F120", OffsetsHex = ["0x18", "0x40", "0x120"] },
        ["away_xg"]      = new() { BaseOffsetHex = "0x04A8F120", OffsetsHex = ["0x18", "0x40", "0x124"] },
    };
}

/// <summary>
/// Manages fm24_offsets.json and imports pointer chains directly from Cheat Engine (.CT) XML tables.
/// </summary>
public sealed class OffsetProfileService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private static readonly Regex ModuleOffsetRegex = new(@"\+\s*([0-9A-Fa-f]+)", RegexOptions.Compiled);

    public string ProfilePath { get; }

    public OffsetProfileService(string appDataRoot)
    {
        Directory.CreateDirectory(appDataRoot);
        ProfilePath = Path.Combine(appDataRoot, "fm24_offsets.json");
    }

    public FmOffsetProfile LoadOrCreateDefault()
    {
        if (File.Exists(ProfilePath))
        {
            try
            {
                var json = File.ReadAllText(ProfilePath);
                var loaded = JsonSerializer.Deserialize<FmOffsetProfile>(json);
                if (loaded is not null) return loaded;
            }
            catch
            {
                // Fallback to default
            }
        }

        var def = new FmOffsetProfile();
        Save(def);
        return def;
    }

    public void Save(FmOffsetProfile profile)
    {
        File.WriteAllText(ProfilePath, JsonSerializer.Serialize(profile, JsonOpts));
    }

    /// <summary>
    /// Parses a Cheat Engine .CT file and maps pointer chains (match_minute, home_goals, away_goals, xg, etc.)
    /// into fm24_offsets.json automatically.
    /// </summary>
    public (FmOffsetProfile Profile, int ImportedCount) ImportFromCheatTable(string ctFilePath)
    {
        var doc = XDocument.Load(ctFilePath);
        var profile = LoadOrCreateDefault();
        profile.BuildName = Path.GetFileNameWithoutExtension(ctFilePath);
        int count = 0;

        foreach (var entry in doc.Descendants("CheatEntry"))
        {
            var desc = (entry.Element("Description")?.Value ?? string.Empty).Trim('"', ' ');
            var addr = (entry.Element("Address")?.Value ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(desc) || string.IsNullOrWhiteSpace(addr)) continue;

            var m = ModuleOffsetRegex.Match(addr);
            if (!m.Success) continue;

            var baseHex = $"0x{m.Groups[1].Value}";
            // Cheat Engine stores offsets in reverse order (bottom-up), so reverse them for top-down traversal
            var rawOffsets = entry.Element("Offsets")?
                .Elements("Offset")
                .Select(o => $"0x{o.Value.Trim()}")
                .Reverse()
                .ToList() ?? [];

            var key = MapDescriptionToKey(desc);
            profile.PointerChains[key] = new PointerChainDef
            {
                BaseOffsetHex = baseHex,
                OffsetsHex = rawOffsets
            };
            count++;
        }

        Save(profile);
        return (profile, count);
    }

    private static string MapDescriptionToKey(string desc)
    {
        var d = desc.ToLowerInvariant();
        if (d.Contains("minute") || d.Contains("clock") || d.Contains("시간")) return "match_minute";
        if (d.Contains("home") && (d.Contains("goal") || d.Contains("score"))) return "home_goals";
        if (d.Contains("away") && (d.Contains("goal") || d.Contains("score"))) return "away_goals";
        if (d.Contains("home") && d.Contains("xg")) return "home_xg";
        if (d.Contains("away") && d.Contains("xg")) return "away_xg";
        return Regex.Replace(d, @"[^a-z0-9_]+", "_").Trim('_');
    }
}
