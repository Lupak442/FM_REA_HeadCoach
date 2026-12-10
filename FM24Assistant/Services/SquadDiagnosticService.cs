using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using FM24Assistant.Models;
using HtmlAgilityPack;

namespace FM24Assistant.Services;

/// <summary>
/// Parses FM24 Squad Ctrl+P HTML, computes FM-Arena verified meta scores (4.1),
/// and detects official manual Player Trait vs Role/Instruction conflicts (4.2).
/// </summary>
public sealed class SquadDiagnosticService
{
    public List<SquadPlayerRecord> ParseSquadHtmlFile(string filePath)
    {
        var html = File.ReadAllText(filePath, Encoding.UTF8);
        return ParseSquadHtml(html);
    }

    public List<SquadPlayerRecord> ParseSquadHtml(string html)
    {
        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        var result = new List<SquadPlayerRecord>();

        var table = doc.DocumentNode.SelectSingleNode("//table");
        if (table is null) return result;

        var rows = table.SelectNodes(".//tr");
        if (rows is null || rows.Count <= 1) return result;

        var headerCells = rows[0].SelectNodes("./th|./td");
        if (headerCells is null) return result;

        var colMap = new Dictionary<string, int>();
        for (int i = 0; i < headerCells.Count; i++)
        {
            var h = NormalizeHeader(headerCells[i].InnerText);
            if (h is "name" or "player" or "이름" or "선수" or "선수명") colMap["name"] = i;
            else if (h is "pos" or "position" or "포지션" or "위치") colMap["pos"] = i;
            else if (h is "role" or "assignedrole" or "역할" or "롤") colMap["role"] = i;
            else if (h is "con" or "cond" or "condition" or "체력" or "컨디션") colMap["con"] = i;
            else if (h is "shp" or "sharpness" or "matchsharpness" or "경기감각") colMap["shp"] = i;
            else if (h is "mor" or "morale" or "사기") colMap["mor"] = i;
            else if (h is "pac" or "pace" or "주력") colMap["pac"] = i;
            else if (h is "acc" or "acceleration" or "순간속도") colMap["acc"] = i;
            else if (h is "sta" or "stamina" or "지구력") colMap["sta"] = i;
            else if (h is "jum" or "jumpingreach" or "점프거리") colMap["jum"] = i;
            else if (h is "dri" or "dribbling" or "드리블") colMap["dri"] = i;
            else if (h is "cmp" or "composure" or "침착성") colMap["cmp"] = i;
            else if (h is "tea" or "teamwork" or "팀워크") colMap["tea"] = i;
            else if (h is "ref" or "reflexes" or "반사신경") colMap["ref"] = i;
            else if (h is "agi" or "agility" or "민첩성") colMap["agi"] = i;
            else if (h is "1v1" or "oneonones" or "일대일방어") colMap["1v1"] = i;
            else if (h is "aer" or "aerialreach" or "공중볼장악력") colMap["aer"] = i;
            else if (h is "traits" or "playertraits" or "ppm" or "선플" or "선호플레이") colMap["traits"] = i;
        }

        if (!colMap.ContainsKey("name")) return result;

        for (int r = 1; r < rows.Count; r++)
        {
            var cells = rows[r].SelectNodes("./td|./th");
            if (cells is null || cells.Count <= colMap["name"]) continue;

            string Cell(string k) => colMap.TryGetValue(k, out int idx) && idx < cells.Count
                ? HtmlEntity.DeEntitize(cells[idx].InnerText).Trim()
                : string.Empty;

            var name = Cell("name");
            if (string.IsNullOrWhiteSpace(name)) continue;

            var traitsRaw = Cell("traits");
            var traits = string.IsNullOrWhiteSpace(traitsRaw) || traitsRaw == "-"
                ? new List<string>()
                : traitsRaw.Split([',', ';', '/'], StringSplitOptions.RemoveEmptyEntries)
                    .Select(t => t.Trim())
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .ToList();

            var player = new SquadPlayerRecord
            {
                Name = name,
                Position = Cell("pos"),
                AssignedRole = Cell("role"),
                Condition = ParseDouble(Cell("con"), 95.0),
                MatchSharpness = ParseDouble(Cell("shp"), 90.0),
                MoraleScore = ParseMorale(Cell("mor")),
                Pace = ParseDouble(Cell("pac"), 12.0),
                Acceleration = ParseDouble(Cell("acc"), 12.0),
                Stamina = ParseDouble(Cell("sta"), 12.0),
                JumpingReach = ParseDouble(Cell("jum"), 12.0),
                Dribbling = ParseDouble(Cell("dri"), 12.0),
                Composure = ParseDouble(Cell("cmp"), 12.0),
                Teamwork = ParseDouble(Cell("tea"), 13.0),
                Reflexes = ParseDouble(Cell("ref"), 12.0),
                Agility = ParseDouble(Cell("agi"), 12.0),
                OneOnOnes = ParseDouble(Cell("1v1"), 12.0),
                AerialReach = ParseDouble(Cell("aer"), 12.0),
                Traits = traits
            };

            ComputeMetaScore(player);
            result.Add(player);
        }

        return result.OrderByDescending(p => p.MetaScore).ToList();
    }

    /// <summary>
    /// FM-Arena verified meta scoring (Spec 4.1):
    /// Readiness Filter: Condition > Match Sharpness > Morale >> Tactical Familiarity
    /// Tier-1 Attributes: Pace, Acceleration, Stamina + Position-Key (Jumping Reach / Dribbling / GK core)
    /// </summary>
    public static void ComputeMetaScore(SquadPlayerRecord p)
    {
        var pos = p.Position.ToUpperInvariant();
        double attrScore;

        if (pos.Contains("GK"))
        {
            // GK core: Reflexes, Agility, One on Ones, Aerial Reach
            double gkAvg = 0.30 * p.Reflexes + 0.25 * p.Agility + 0.25 * p.OneOnOnes + 0.20 * p.AerialReach;
            attrScore = Math.Clamp((gkAvg / 20.0) * 100.0, 0.0, 100.0);
        }
        else
        {
            // Absolute Tier-1 physical meta: Pace, Acceleration, Stamina
            double tier1 = 0.38 * p.Pace + 0.38 * p.Acceleration + 0.24 * p.Stamina;
            double posCore;
            if (pos.Contains("DC") || pos.Contains("CB"))
                posCore = 0.70 * p.JumpingReach + 0.30 * p.Composure;
            else if (pos.Contains("ST"))
                posCore = 0.45 * p.JumpingReach + 0.55 * p.Dribbling;
            else if (pos.Contains("AML") || pos.Contains("AMR") || pos.Contains("AMC") || pos.Contains("ML") || pos.Contains("MR"))
                posCore = 0.75 * p.Dribbling + 0.25 * p.Composure;
            else
                posCore = 0.50 * p.Dribbling + 0.50 * p.JumpingReach;

            double combined = 0.68 * tier1 + 0.32 * posCore;
            attrScore = Math.Clamp((combined / 20.0) * 100.0, 0.0, 100.0);
        }

        // Readiness multiplier: Condition (highest) > Sharpness > Morale
        double condFactor = p.Condition >= 90 ? 1.0 : (p.Condition >= 80 ? 0.94 : (p.Condition >= 70 ? 0.85 : 0.72));
        double sharpFactor = p.MatchSharpness >= 85 ? 1.0 : (p.MatchSharpness >= 70 ? 0.95 : 0.88);
        double moraleFactor = 0.94 + (Math.Clamp(p.MoraleScore, 0.0, 100.0) / 100.0) * 0.08;

        p.MetaScore = Math.Round(Math.Clamp(attrScore * condFactor * sharpFactor * moraleFactor, 0.0, 100.0), 1);
        p.TierGrade = p.MetaScore >= 80.0 ? "S" : (p.MetaScore >= 70.0 ? "A" : (p.MetaScore >= 60.0 ? "B" : "C"));

        if (p.Condition < 78.0) p.ReadinessTag = "체력 경고";
        else if (p.MatchSharpness < 72.0) p.ReadinessTag = "감각 저하";
        else if (p.MoraleScore < 50.0) p.ReadinessTag = "사기 저하";
        else p.ReadinessTag = "선발 적격";
    }

    /// <summary>
    /// Official FM Manual Player Trait Conflict Detector (Spec 4.2).
    /// Low Teamwork (< 12) elevates severity because the player prioritizes traits over instructions.
    /// </summary>
    public List<TraitConflictWarning> DetectTraitConflicts(
        IEnumerable<SquadPlayerRecord> players,
        TeamTacticalContext ctx)
    {
        var warnings = new List<TraitConflictWarning>();

        foreach (var p in players)
        {
            if (p.Traits.Count == 0) continue;

            var pos = p.Position.ToUpperInvariant();
            var role = p.AssignedRole.ToUpperInvariant();
            bool lowTeamwork = p.Teamwork < 12.0;
            string twNote = lowTeamwork ? $" (팀워크 {p.Teamwork:0}로 낮아 전술 지침보다 선플을 우선 실행!)" : string.Empty;
            string baseSev = lowTeamwork ? "CRITICAL" : "HIGH";

            bool HasTrait(params string[] keywords) =>
                p.Traits.Any(t => keywords.Any(k => t.Contains(k, StringComparison.OrdinalIgnoreCase)));

            // 1. ST: Comes Deep To Get Ball + Makes Runs In Behind or AF role
            if (pos.Contains("ST") && HasTrait("Comes Deep To Get Ball", "깊게 내려"))
            {
                if (HasTrait("Makes Runs In Behind", "뒷공간") || role.Contains("AF") || role.Contains("전진형"))
                {
                    warnings.Add(new TraitConflictWarning
                    {
                        Severity = baseSev,
                        PlayerName = p.Name,
                        Position = p.Position,
                        TraitName = "Comes Deep To Get Ball",
                        ConflictTarget = role.Contains("AF") ? "AF(전진형 포워드) 롤" : "Makes Runs In Behind 선플",
                        Explanation = $"전방 침투를 해야 할 스트라이커가 미드필드로 내려와 최전방이 비어 버립니다.{twNote}",
                        Recommendation = "DLF/CF 롤로 변경하거나 '깊게 내려옴' 선플 제거 훈련을 권장합니다."
                    });
                }
            }

            // 2. AML/AMR: Hugs Line + Cuts Inside or IF/IW role
            if ((pos.Contains("AML") || pos.Contains("AMR") || pos.Contains("ML") || pos.Contains("MR"))
                && HasTrait("Hugs Line", "터치라인"))
            {
                if (HasTrait("Cuts Inside", "안쪽", "파고") || role.Contains("IF") || role.Contains("IW") || role.Contains("인사이드") || role.Contains("인버티드"))
                {
                    warnings.Add(new TraitConflictWarning
                    {
                        Severity = baseSev,
                        PlayerName = p.Name,
                        Position = p.Position,
                        TraitName = "Hugs Line",
                        ConflictTarget = "IF/IW 롤 또는 Cuts Inside",
                        Explanation = $"안으로 접어 들어가야 할 윙어가 터치라인에 붙어 있어 풀백 오버래핑 동선과 겹칩니다.{twNote}",
                        Recommendation = "정통 윙어(W) 롤로 바꾸거나 선플 제거를 고려하세요."
                    });
                }
            }

            // 3. AML/AMR: Crosses Early + Short Pass / Work Ball Into Box
            if ((pos.Contains("AML") || pos.Contains("AMR") || pos.Contains("ML") || pos.Contains("MR"))
                && HasTrait("Crosses Early", "일찍 크로스")
                && ctx.ShortPassWorkIntoBox)
            {
                warnings.Add(new TraitConflictWarning
                {
                    Severity = baseSev,
                    PlayerName = p.Name,
                    Position = p.Position,
                    TraitName = "Crosses Early",
                    ConflictTarget = "짧은 패스 / 박스 안 배급 지침",
                    Explanation = $"팀은 박스 안까지 짧게 전개하려는데 윙어가 성급하게 얼리 크로스를 올려 소유권을 잃습니다.{twNote}",
                    Recommendation = "해당 선수 개인 지침에 '크로스 빈도 줄이기'를 적용하거나 역할 조정이 필요합니다."
                });
            }

            // 4. MC/DM: Gets Forward Whenever Possible + Holding Role / Hold Position
            if ((pos.Contains("DM") || pos.Contains("MC"))
                && HasTrait("Gets Forward Whenever Possible", "기회마다 전방", "전방 침투"))
            {
                bool isHolding = role.Contains("ANCHOR") || role.Contains("앵커")
                    || role.Contains("DM-D") || role.Contains("DLP-D")
                    || role.Contains("방어") || ctx.HoldPositionOnDm;
                if (isHolding)
                {
                    warnings.Add(new TraitConflictWarning
                    {
                        Severity = baseSev,
                        PlayerName = p.Name,
                        Position = p.Position,
                        TraitName = "Gets Forward Whenever Possible",
                        ConflictTarget = "홀딩 롤(Anchor/DM-D/DLP-D) / Hold Position",
                        Explanation = $"수비 보호를 맡은 3선 미드필더가 빈번히 전진해 역습 시 중앙이 텅 비게 됩니다.{twNote}",
                        Recommendation = "BBM/메짤라 등 전진 롤로 배치하거나 선플이 없는 전문 홀딩 미드필더를 기용하세요."
                    });
                }
            }

            // 5. MC/DM: Dwells On Ball + High Tempo Gegenpress
            if ((pos.Contains("DM") || pos.Contains("MC") || pos.Contains("AMC"))
                && HasTrait("Dwells On Ball", "공을 오래", "볼을 오래")
                && ctx.HighTempoGegenpress)
            {
                warnings.Add(new TraitConflictWarning
                {
                    Severity = baseSev,
                    PlayerName = p.Name,
                    Position = p.Position,
                    TraitName = "Dwells On Ball",
                    ConflictTarget = "고템포 게겐프레스 전술",
                    Explanation = $"빠른 패스 전환이 생명인 고템포 전술에서 판단 지연으로 중원 턴오버·역습 실점을 유발합니다.{twNote}",
                    Recommendation = "개인 지침에 '위험을 줄인 패스'를 켜거나 '공을 오래 끔' 선플 제거 훈련을 실행하세요."
                });
            }

            // 6. DC/WB: Stays Back At All Times + Attacking Wingback (WB-A, CWB)
            if ((pos.Contains("DL") || pos.Contains("DR") || pos.Contains("WB") || pos.Contains("DC"))
                && HasTrait("Stays Back At All Times", "항상 후방", "후방 대기"))
            {
                if (role.Contains("WB-A") || role.Contains("CWB") || role.Contains("완성형") || role.Contains("공격"))
                {
                    warnings.Add(new TraitConflictWarning
                    {
                        Severity = baseSev,
                        PlayerName = p.Name,
                        Position = p.Position,
                        TraitName = "Stays Back At All Times",
                        ConflictTarget = "공격형 윙백(WB-A / CWB)",
                        Explanation = $"공격 가담을 지시한 윙백이 후방에 머물러 측면 수적 우위(오버로드)가 작동하지 않습니다.{twNote}",
                        Recommendation = "FB-D/IFB 등 수비적 역할로 맞추거나 공격형 윙백 자원으로 교체하세요."
                    });
                }
            }

            // 7. Defense common: Dives Into Tackles + Tackle Harder PI
            bool isDefender = pos.Contains("DC") || pos.Contains("DL") || pos.Contains("DR") || pos.Contains("WB") || pos.Contains("DM");
            if (isDefender && HasTrait("Dives Into Tackles", "태클을 자주", "슬라이딩") && ctx.TackleHarderActive)
            {
                warnings.Add(new TraitConflictWarning
                {
                    Severity = "CRITICAL",
                    PlayerName = p.Name,
                    Position = p.Position,
                    TraitName = "Dives Into Tackles",
                    ConflictTarget = "Tackle Harder (태클 강하게) 지침",
                    Explanation = $"태클 시도 빈도가 이미 높은 선수에게 강하게 태클을 지시해 경고 누적·퇴장 및 PK 헌납 위험이 매우 높습니다.{twNote}",
                    Recommendation = "해당 선수 개인 지침에서 '태클 자제(Ease Off Tackles)'로 상쇄하세요."
                });
            }

            // 8. Defense common: Tries To Play Way Out Of Trouble + Low Composure / Dribbling
            if (isDefender && HasTrait("Tries To Play Way Out Of Trouble", "위기에서", "탈출")
                && (p.Composure < 12.0 || p.Dribbling < 11.0))
            {
                warnings.Add(new TraitConflictWarning
                {
                    Severity = "CRITICAL",
                    PlayerName = p.Name,
                    Position = p.Position,
                    TraitName = "Tries To Play Way Out Of Trouble",
                    ConflictTarget = $"낮은 침착성({p.Composure:0}) / 드리블({p.Dribbling:0})",
                    Explanation = $"압박 저항 스탯이 부족한 수비수가 위험 지역에서 무리한 탈압박을 시도해 치명적 실점으로 직결됩니다.{twNote}",
                    Recommendation = "NCB(단순한 중앙 수비수) 롤 부여 또는 선플 제거 훈련이 시급합니다."
                });
            }
        }

        return warnings
            .OrderBy(w => w.Severity == "CRITICAL" ? 0 : (w.Severity == "HIGH" ? 1 : 2))
            .ToList();
    }

    private static string NormalizeHeader(string raw)
    {
        var text = HtmlEntity.DeEntitize(raw ?? string.Empty).Trim().ToLowerInvariant();
        return Regex.Replace(text, @"[\s\-_()/]+", "");
    }

    private static double ParseDouble(string raw, double defaultVal)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw == "-") return defaultVal;
        var m = Regex.Match(raw.Replace(",", "."), @"-?\d+(?:\.\d+)?");
        return m.Success && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
            ? v
            : defaultVal;
    }

    private static double ParseMorale(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 80.0;
        if (double.TryParse(Regex.Match(raw, @"\d+").Value, out double num))
            return Math.Clamp(num, 0.0, 100.0);

        var t = raw.ToLowerInvariant();
        if (t.Contains("superb") || t.Contains("최상")) return 95.0;
        if (t.Contains("very good") || t.Contains("매우 좋")) return 85.0;
        if (t.Contains("good") || t.Contains("좋")) return 75.0;
        if (t.Contains("okay") || t.Contains("보통")) return 60.0;
        if (t.Contains("poor") || t.Contains("나쁨")) return 35.0;
        return 75.0;
    }
}
