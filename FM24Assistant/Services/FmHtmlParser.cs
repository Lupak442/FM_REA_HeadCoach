using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using FM24Assistant.Models;
using HtmlAgilityPack;

namespace FM24Assistant.Services;

public sealed class FmHtmlParser
{
    private static readonly Regex ScoreRegex = new(@"\b(\d{1,2})\s*[-:]\s*(\d{1,2})\b", RegexOptions.Compiled);
    private static readonly Regex XgPairRegex = new(@"xG[^\d]{0,12}(\d+\.\d{1,2})\s*[-:/]\s*(\d+\.\d{1,2})", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PossessionRegex = new(@"(?:점유율|Possession)[^\d]{0,12}(\d{1,2}(?:\.\d)?)\s*%", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DateRegex = new(@"\b(20\d{2}[-/.]\d{1,2}[-/.]\d{1,2})\b", RegexOptions.Compiled);

    public ParsedMatchResult ParseFile(string filePath)
    {
        var html = ReadFileWithEncodingFallback(filePath);
        var result = ParseHtml(html);
        result.SourceFilePath = filePath;
        return result;
    }

    public ParsedMatchResult ParseHtml(string html)
    {
        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var result = new ParsedMatchResult
        {
            MatchDate = DateTime.Now.ToString("yyyy-MM-dd")
        };

        ExtractMetaFromDocument(doc, result);

        var tables = doc.DocumentNode.SelectNodes("//table");
        if (tables is null || tables.Count == 0)
        {
            result.Warnings.Add("HTML에서 테이블(<table>)을 찾지 못했습니다.");
            return result;
        }

        var playerTables = new List<(HtmlNode Table, Dictionary<string, int> Columns)>();
        foreach (var table in tables)
        {
            // Check if this is a summary key-value table first
            TryExtractSummaryTable(table, result);

            var colMap = DetectPlayerColumns(table);
            if (colMap.ContainsKey("name") && (colMap.ContainsKey("rating") || colMap.ContainsKey("position")))
            {
                playerTables.Add((table, colMap));
            }
        }

        if (playerTables.Count == 0)
        {
            result.Warnings.Add("선수 스탯 테이블(이름/평점 컬럼)을 찾지 못했습니다.");
            return result;
        }

        for (int i = 0; i < playerTables.Count; i++)
        {
            var (table, colMap) = playerTables[i];
            int defaultIsMyTeam = i == 0 ? 1 : 0;
            var rows = ParsePlayerRows(table, colMap, defaultIsMyTeam);
            result.PlayerStats.AddRange(rows);
        }

        // Fallback: if team xG wasn't in summary text, sum from parsed player stats
        if (result.MyXG == 0.0 && result.PlayerStats.Any(p => p.IsMyTeam == 1 && p.XG > 0))
            result.MyXG = Math.Round(result.PlayerStats.Where(p => p.IsMyTeam == 1).Sum(p => p.XG), 2);
        if (result.OppXG == 0.0 && result.PlayerStats.Any(p => p.IsMyTeam == 0 && p.XG > 0))
            result.OppXG = Math.Round(result.PlayerStats.Where(p => p.IsMyTeam == 0).Sum(p => p.XG), 2);

        // Fallback: if goals weren't found in header, sum from parsed player stats
        if (result.MyGoals == 0 && result.OppGoals == 0 && result.PlayerStats.Any(p => p.Goals > 0))
        {
            result.MyGoals = result.PlayerStats.Where(p => p.IsMyTeam == 1).Sum(p => p.Goals);
            result.OppGoals = result.PlayerStats.Where(p => p.IsMyTeam == 0).Sum(p => p.Goals);
        }

        return result;
    }

    private static string ReadFileWithEncodingFallback(string filePath)
    {
        var bytes = File.ReadAllBytes(filePath);
        return Encoding.UTF8.GetString(bytes);
    }

    private static void ExtractMetaFromDocument(HtmlDocument doc, ParsedMatchResult result)
    {
        // Check optional data-* meta tags (also supported by our sample generator)
        var metaNodes = doc.DocumentNode.SelectNodes("//meta[@name and @content]");
        if (metaNodes is not null)
        {
            foreach (var meta in metaNodes)
            {
                var name = meta.GetAttributeValue("name", "").Trim().ToLowerInvariant();
                var val = HtmlEntity.DeEntitize(meta.GetAttributeValue("content", "")).Trim();
                switch (name)
                {
                    case "fm-opponent-club": result.OpponentClub = val; break;
                    case "fm-opponent-manager": result.OpponentManagerHint = val; break;
                    case "fm-venue": result.Venue = val; break;
                    case "fm-date": result.MatchDate = val; break;
                }
            }
        }

        var fullText = HtmlEntity.DeEntitize(doc.DocumentNode.InnerText ?? string.Empty);

        var dateMatch = DateRegex.Match(fullText);
        if (dateMatch.Success)
        {
            result.MatchDate = dateMatch.Groups[1].Value.Replace('.', '-').Replace('/', '-');
        }

        var xgMatch = XgPairRegex.Match(fullText);
        if (xgMatch.Success)
        {
            result.MyXG = ParseDouble(xgMatch.Groups[1].Value);
            result.OppXG = ParseDouble(xgMatch.Groups[2].Value);
        }

        var possMatch = PossessionRegex.Match(fullText);
        if (possMatch.Success)
        {
            result.MyPossession = ParseDouble(possMatch.Groups[1].Value);
        }

        // Look at headings (h1, h2, h3, title) for score and opponent club
        var headings = doc.DocumentNode.SelectNodes("//title | //h1 | //h2 | //h3");
        if (headings is not null)
        {
            foreach (var h in headings)
            {
                var txt = HtmlEntity.DeEntitize(h.InnerText).Trim();
                var sm = ScoreRegex.Match(txt);
                if (sm.Success && result.MyGoals == 0 && result.OppGoals == 0)
                {
                    result.MyGoals = ParseInt(sm.Groups[1].Value);
                    result.OppGoals = ParseInt(sm.Groups[2].Value);
                }

                if (string.IsNullOrWhiteSpace(result.OpponentClub) && txt.Contains("vs", StringComparison.OrdinalIgnoreCase))
                {
                    var parts = Regex.Split(txt, @"\bvs\.?\b", RegexOptions.IgnoreCase);
                    if (parts.Length >= 2)
                    {
                        var right = Regex.Replace(parts[1], @"\d+\s*[-:]\s*\d+.*$", "").Trim(' ', '-', '(', ')', '|');
                        if (!string.IsNullOrWhiteSpace(right))
                            result.OpponentClub = right;
                    }
                }
            }
        }
    }

    private static void TryExtractSummaryTable(HtmlNode table, ParsedMatchResult result)
    {
        var rows = table.SelectNodes(".//tr");
        if (rows is null || rows.Count > 12) return;

        foreach (var row in rows)
        {
            var cells = row.SelectNodes("./th|./td");
            if (cells is null || cells.Count < 2) continue;

            var label = NormalizeHeader(cells[0].InnerText);
            var val1 = HtmlEntity.DeEntitize(cells[1].InnerText).Trim();
            var val2 = cells.Count >= 3 ? HtmlEntity.DeEntitize(cells[2].InnerText).Trim() : string.Empty;

            if (label.Contains("상대클럽") || label.Contains("opponentclub") || label == "상대팀")
            {
                if (!string.IsNullOrWhiteSpace(val1)) result.OpponentClub = val1;
            }
            else if (label.Contains("상대감독") || label.Contains("opponentmanager") || label == "감독")
            {
                if (!string.IsNullOrWhiteSpace(val1)) result.OpponentManagerHint = val1;
            }
            else if (label == "스코어" || label == "score")
            {
                var sm = ScoreRegex.Match(val1);
                if (sm.Success)
                {
                    result.MyGoals = ParseInt(sm.Groups[1].Value);
                    result.OppGoals = ParseInt(sm.Groups[2].Value);
                }
            }
            else if (label == "xg" || label.Contains("기대득점"))
            {
                if (!string.IsNullOrWhiteSpace(val2))
                {
                    result.MyXG = ParseDouble(val1);
                    result.OppXG = ParseDouble(val2);
                }
            }
            else if (label.Contains("점유율") || label.Contains("possession"))
            {
                result.MyPossession = ParseDouble(val1);
            }
        }
    }

    private static Dictionary<string, int> DetectPlayerColumns(HtmlNode table)
    {
        var map = new Dictionary<string, int>();
        var firstRow = table.SelectSingleNode(".//tr[th]") ?? table.SelectSingleNode(".//tr");
        if (firstRow is null) return map;

        var cells = firstRow.SelectNodes("./th|./td");
        if (cells is null) return map;

        for (int i = 0; i < cells.Count; i++)
        {
            var h = NormalizeHeader(cells[i].InnerText);
            if (string.IsNullOrEmpty(h)) continue;

            if (!map.ContainsKey("name") && (h is "name" or "player" or "이름" or "선수" or "선수명"))
                map["name"] = i;
            else if (!map.ContainsKey("team") && (h is "team" or "팀" or "구분"))
                map["team"] = i;
            else if (!map.ContainsKey("position") && (h is "pos" or "position" or "포지션" or "위치" or "선발"))
                map["position"] = i;
            else if (!map.ContainsKey("minutes") && (h is "mins" or "min" or "minutes" or "출전시간" or "분" or "출전"))
                map["minutes"] = i;
            else if (!map.ContainsKey("rating") && (h is "rat" or "rating" or "평점"))
                map["rating"] = i;
            else if (!map.ContainsKey("goals") && (h is "gls" or "goals" or "골" or "득점"))
                map["goals"] = i;
            else if (!map.ContainsKey("assists") && (h is "ast" or "assists" or "도움" or "어시스트"))
                map["assists"] = i;
            else if (!map.ContainsKey("xg") && (h is "xg" or "기대득점"))
                map["xg"] = i;
            else if (!map.ContainsKey("keypasses") && (h is "kp" or "keypasses" or "키패스" or "결정적패스"))
                map["keypasses"] = i;
            else if (!map.ContainsKey("tackle") && (h is "tckr" or "tackleratio" or "tck%" or "태클성공률" or "태클%"))
                map["tackle"] = i;
            else if (!map.ContainsKey("aerial") && (h is "hdr%" or "aerial%" or "headerswonratio" or "공중볼성공률" or "헤더성공률" or "헤더%"))
                map["aerial"] = i;
        }

        return map;
    }

    private static List<PlayerMatchStat> ParsePlayerRows(
        HtmlNode table,
        Dictionary<string, int> colMap,
        int defaultIsMyTeam)
    {
        var list = new List<PlayerMatchStat>();
        var rows = table.SelectNodes(".//tr");
        if (rows is null || rows.Count <= 1) return list;

        for (int r = 1; r < rows.Count; r++)
        {
            var cells = rows[r].SelectNodes("./td|./th");
            if (cells is null || cells.Count <= colMap["name"]) continue;

            var name = HtmlEntity.DeEntitize(cells[colMap["name"]].InnerText).Trim();
            if (string.IsNullOrWhiteSpace(name) || name is "-" or "합계" or "Total")
                continue;

            int isMyTeam = defaultIsMyTeam;
            if (colMap.TryGetValue("team", out int teamIdx) && teamIdx < cells.Count)
            {
                var teamVal = HtmlEntity.DeEntitize(cells[teamIdx].InnerText).Trim().ToLowerInvariant();
                if (teamVal.Contains("opp") || teamVal.Contains("상대") || teamVal == "0")
                    isMyTeam = 0;
                else if (teamVal.Contains("my") || teamVal.Contains("우리") || teamVal == "1")
                    isMyTeam = 1;
            }

            string GetCell(string key) =>
                colMap.TryGetValue(key, out int idx) && idx < cells.Count
                    ? HtmlEntity.DeEntitize(cells[idx].InnerText).Trim()
                    : string.Empty;

            var stat = new PlayerMatchStat
            {
                IsMyTeam = isMyTeam,
                PlayerName = name,
                Position = GetCell("position"),
                MinutesPlayed = ParseInt(GetCell("minutes"), defaultVal: 90),
                Rating = ParseDouble(GetCell("rating")),
                Goals = ParseInt(GetCell("goals")),
                Assists = ParseInt(GetCell("assists")),
                XG = ParseDouble(GetCell("xg")),
                KeyPasses = ParseInt(GetCell("keypasses")),
                TackleSuccessRate = ParseDouble(GetCell("tackle")),
                AerialSuccessRate = ParseDouble(GetCell("aerial"))
            };

            // Skip unused subs with 0 rating and 0 minutes
            if (stat.Rating <= 0.0 && stat.MinutesPlayed == 0)
                continue;

            list.Add(stat);
        }

        return list;
    }

    private static string NormalizeHeader(string raw)
    {
        var text = HtmlEntity.DeEntitize(raw ?? string.Empty).Trim().ToLowerInvariant();
        return Regex.Replace(text, @"[\s\-_()/]+", "");
    }

    private static int ParseInt(string raw, int defaultVal = 0)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw == "-") return defaultVal;
        var m = Regex.Match(raw, @"-?\d+");
        return m.Success && int.TryParse(m.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)
            ? v
            : defaultVal;
    }

    private static double ParseDouble(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw == "-") return 0.0;
        var m = Regex.Match(raw.Replace(",", "."), @"-?\d+(?:\.\d+)?");
        return m.Success && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
            ? v
            : 0.0;
    }
}
