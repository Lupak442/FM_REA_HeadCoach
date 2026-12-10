using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using FM24Assistant.Models;
using HtmlAgilityPack;

namespace FM24Assistant.Services;

/// <summary>
/// Core Tactical Advisor:
/// 1) Finds OUR TEAM's optimal tactic from FM24 [Team Report -> Comparison] league ranks.
/// 2) Diagnoses WHY we lost/drew a match and outputs concrete next-match fixes.
/// </summary>
public sealed class TacticalCoreAdvisorService
{
    public LeagueComparisonProfile ParseComparisonHtmlFile(string filePath)
    {
        var html = File.ReadAllText(filePath, Encoding.UTF8);
        return ParseComparisonHtml(html);
    }

    public LeagueComparisonProfile ParseComparisonHtml(string html)
    {
        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        var profile = new LeagueComparisonProfile();

        var rows = doc.DocumentNode.SelectNodes("//tr");
        if (rows is null) return profile;

        foreach (var row in rows)
        {
            var cells = row.SelectNodes("./th|./td");
            if (cells is null || cells.Count < 2) continue;

            var label = HtmlEntity.DeEntitize(cells[0].InnerText).Trim().ToLowerInvariant();
            var rankText = HtmlEntity.DeEntitize(cells[1].InnerText).Trim();
            var m = Regex.Match(rankText, @"\d+");
            if (!m.Success || !int.TryParse(m.Value, out int rank)) continue;

            if (label.Contains("리그 팀 수") || label.Contains("league size")) profile.LeagueSize = Math.Max(4, rank);
            else if (label.Contains("수비 주력") || label.Contains("def pace") || label.Contains("defence pace")) profile.DefensePaceRank = rank;
            else if (label.Contains("주력") || label.Contains("pace") || label.Contains("가속")) profile.PaceRank = rank;
            else if (label.Contains("지구력") || label.Contains("stamina") || label.Contains("활동량")) profile.StaminaWorkRateRank = rank;
            else if (label.Contains("패스") || label.Contains("시야") || label.Contains("passing") || label.Contains("vision")) profile.PassingVisionRank = rank;
            else if (label.Contains("점프") || label.Contains("헤딩") || label.Contains("공중") || label.Contains("jumping") || label.Contains("aerial")) profile.JumpingAerialRank = rank;
            else if (label.Contains("드리블") || label.Contains("개인기") || label.Contains("dribbling")) profile.DribblingTechRank = rank;
            else if (label.Contains("태클") || label.Contains("마크") || label.Contains("marking") || label.Contains("tackling")) profile.DefenseMarkingRank = rank;
            else if (label.Contains("결정력") || label.Contains("finishing")) profile.FinishingRank = rank;
        }

        return profile;
    }

    /// <summary>
    /// Derives our team's statistically optimal FM24 tactic by maximizing top-quartile league weapons
    /// and shielding bottom-third league weaknesses.
    /// </summary>
    public OptimalTacticBlueprint RecommendOptimalTactic(LeagueComparisonProfile p)
    {
        int n = Math.Max(6, p.LeagueSize);
        bool IsTop(int rank) => rank <= Math.Max(2, (int)Math.Ceiling(n * 0.25));
        bool IsWeak(int rank) => rank >= (int)Math.Ceiling(n * 0.65);

        var strengths = new List<string>();
        var weaknesses = new List<string>();
        var instructions = new List<string>();
        var avoids = new List<string>();

        if (IsTop(p.PaceRank)) strengths.Add($"공격·전반 주력 (리그 {p.PaceRank}위)");
        if (IsTop(p.StaminaWorkRateRank)) strengths.Add($"지구력·활동량 (리그 {p.StaminaWorkRateRank}위)");
        if (IsTop(p.PassingVisionRank)) strengths.Add($"패스·시야 (리그 {p.PassingVisionRank}위)");
        if (IsTop(p.JumpingAerialRank)) strengths.Add($"점프·제공권 (리그 {p.JumpingAerialRank}위)");
        if (IsTop(p.DribblingTechRank)) strengths.Add($"드리블·개인기 (리그 {p.DribblingTechRank}위)");
        if (IsTop(p.DefenseMarkingRank)) strengths.Add($"수비 조직·태클 (리그 {p.DefenseMarkingRank}위)");

        if (IsWeak(p.DefensePaceRank)) weaknesses.Add($"수비진 주력 열세 (리그 {p.DefensePaceRank}위)");
        if (IsWeak(p.PassingVisionRank)) weaknesses.Add($"패스·빌드업 열세 (리그 {p.PassingVisionRank}위)");
        if (IsWeak(p.JumpingAerialRank)) weaknesses.Add($"공중볼·제공권 열세 (리그 {p.JumpingAerialRank}위)");
        if (IsWeak(p.StaminaWorkRateRank)) weaknesses.Add($"지구력·체력 열세 (리그 {p.StaminaWorkRateRank}위)");
        if (IsWeak(p.PaceRank)) weaknesses.Add($"전반 주력 열세 (리그 {p.PaceRank}위)");

        string style, formation, mentality, lineAndPress, why;

        // 1. Primary Style Selection based on League Comparative Advantage
        if (IsTop(p.PaceRank) && IsTop(p.StaminaWorkRateRank) && !IsWeak(p.DefensePaceRank))
        {
            style = "게겐프레스 (Gegenpress — FM24 최강 피지컬 메타)";
            formation = IsTop(p.DribblingTechRank) ? "4-2-3-1 Wide 또는 4-3-3 DM" : "4-3-3 DM";
            mentality = "긍정적 (Positive)";
            lineAndPress = "높은 수비 라인 + 전방 압박 매우 강함 + 역습 압박(Counter-Press)";
            instructions.Add("템포: 다소 빠르게");
            instructions.Add("공간으로 패스하라 (Pass Into Space)");
            instructions.Add("역습(Counter) + 역습 압박(Counter-Press)");
            why = $"주력(리그 {p.PaceRank}위)과 지구력(리그 {p.StaminaWorkRateRank}위)이 리그 최상위권이며 수비 속도도 뒷받침됩니다. FM24 엔진에서 가장 승률이 높은 하이템포 게겐프레스를 완벽히 소화할 수 있는 스쿼드입니다.";
        }
        else if (IsTop(p.PaceRank) && (IsWeak(p.PassingVisionRank) || IsWeak(p.DefensePaceRank)))
        {
            style = "직접 역습 (Direct / Fluid Counter-Attack)";
            formation = IsTop(p.JumpingAerialRank) ? "4-4-2 또는 5-3-2 투톱 역습" : "4-3-3 DM 중블록 역습";
            mentality = "균형 (Balanced) 또는 긍정적";
            lineAndPress = IsWeak(p.DefensePaceRank)
                ? "표준/낮은 수비 라인 (수비 주력 약점 보호!) + 중블록 압박"
                : "표준 수비 라인 + 역습 시 빠른 전환";
            instructions.Add("패스 길이: 혼합/다소 길게");
            instructions.Add("공간으로 패스하라 (Pass Into Space)");
            instructions.Add("빠른 역습 (Counter)");
            avoids.Add("짧은 티키타카·수비 진영 짧은 빌드업 금지 (패스 순위 하위권 → 빌드업 실책 위험)");
            if (IsWeak(p.DefensePaceRank))
                avoids.Add($"높은 수비 라인 금지 (수비 주력 리그 {p.DefensePaceRank}위 → 뒷공간 침투 실점 직결)");
            why = $"공격 주력(리그 {p.PaceRank}위)이라는 확실한 무기가 있지만, 패스({p.PassingVisionRank}위)나 수비 주력({p.DefensePaceRank}위)에 약점이 있습니다. 라인을 내려 상대를 끌어낸 뒤 뒷공간 역습으로 치는 것이 기대 승률이 가장 높습니다.";
        }
        else if (IsTop(p.PassingVisionRank))
        {
            style = "컨트롤 포제션 (Control Possession / 점유율 지배)";
            formation = "4-3-3 DM 또는 3-2-4-1 박스 미드필드";
            mentality = "긍정적 (Positive)";
            lineAndPress = IsWeak(p.DefensePaceRank)
                ? "표준 수비 라인 + 전환 시 재정비 (Regroup)"
                : "높은 수비 라인 + 역습 압박";
            instructions.Add("패스 길이: 짧게");
            instructions.Add("수비 진영에서 짧게 빌드업");
            instructions.Add("페널티 박스 안으로 공 투입");
            if (IsWeak(p.StaminaWorkRateRank))
                avoids.Add($"극단적 전방 압박 금지 (지구력 리그 {p.StaminaWorkRateRank}위 → 후반 65분 체력 붕괴)");
            why = $"패스·시야(리그 {p.PassingVisionRank}위)가 리그 최상위입니다. 무리한 달리기 싸움 대신 중원 수적 우위와 점유율로 상대를 질식시키는 전술이 최적입니다.";
        }
        else
        {
            style = "실용적 밸런스 중블록 (Structured Mid-Block)";
            formation = "4-3-3 DM 또는 4-1-4-1";
            mentality = "균형 (Balanced)";
            lineAndPress = "표준 수비 라인 + 표준 압박";
            instructions.Add("패스 길이: 혼합");
            instructions.Add("템포: 표준");
            avoids.Add("무리한 초공격적 성향·양쪽 풀백 동시 오버래핑 금지");
            why = "특정 극단적 스탯 쏠림이 적어 밸런스형 중블록에서 상대 감독 약점에 맞춰 1~2개 지침만 튜닝하는 전략이 가장 안정적입니다.";
        }

        // 2. Crossing & Aerial Modifier
        if (IsTop(p.JumpingAerialRank))
        {
            instructions.Add("크로스: 높은 크로스 / 일찍 크로스 (제공권 리그 상위권 극대화)");
        }
        else if (IsWeak(p.JumpingAerialRank))
        {
            instructions.Add("크로스: 낮은 크로스 (Low Crosses)");
            avoids.Add($"뜬공·높은 크로스 금지 (점프/제공권 리그 {p.JumpingAerialRank}위 열세)");
        }

        if (avoids.Count == 0)
            avoids.Add("지침 5개 이상 과다 중복 체크 금지 (팀 형태·판단력 저하)");

        return new OptimalTacticBlueprint
        {
            RecommendedStyle = style,
            RecommendedFormation = formation,
            RecommendedMentality = mentality,
            DefensiveLineAndPress = lineAndPress,
            CoreTeamInstructions = instructions,
            AvoidTactics = avoids,
            LeagueStrengthSummary = strengths.Count > 0 ? string.Join(" · ", strengths) : "균형 잡힌 평균 스쿼드",
            LeagueWeaknessSummary = weaknesses.Count > 0 ? string.Join(" · ", weaknesses) : "뚜렷한 리그 하위권 약점 없음",
            WhyThisTacticFits = why
        };
    }

    /// <summary>
    /// Post-match root-cause diagnosis ("Why did we lose/draw & what to fix next?").
    /// </summary>
    public PostMatchLossDiagnosis DiagnoseMatchOutcome(
        MatchRecord match,
        IReadOnlyList<PlayerMatchStat> stats)
    {
        var myStats = stats.Where(s => s.IsMyTeam == 1 && s.MinutesPlayed >= 45).ToList();
        var oppStats = stats.Where(s => s.IsMyTeam == 0 && s.MinutesPlayed >= 45).ToList();
        double xgDiff = Math.Round(match.MyXG - match.OppXG, 2);

        var findings = new List<string>();
        var fixes = new List<string>();

        // Identify worst defender/player on our team, wasteful finishers, and opponent MVP
        var worstMy = myStats.OrderBy(s => s.Rating).FirstOrDefault();
        var wastefulFinisher = myStats.Where(s => s.XG >= 0.45 && s.Goals == 0).OrderByDescending(s => s.XG).FirstOrDefault();
        var poorTackler = myStats.Where(s => s.TackleSuccessRate > 0 && s.TackleSuccessRate < 65.0).OrderBy(s => s.TackleSuccessRate).FirstOrDefault();
        var poorAerial = myStats.Where(s => s.AerialSuccessRate > 0 && s.AerialSuccessRate < 45.0).OrderBy(s => s.AerialSuccessRate).FirstOrDefault();
        var oppMvp = oppStats.OrderByDescending(s => s.Rating).FirstOrDefault();

        // 1. Victory Case
        if (match.MyGoals > match.OppGoals)
        {
            if (xgDiff < -0.45)
            {
                findings.Add($"스코어는 {match.ScoreDisplay} 승리했지만 xG는 {match.MyXG:0.00} vs {match.OppXG:0.00}(열세)로 운이 크게 따랐습니다.");
                if (oppMvp is not null)
                    findings.Add($"상대 {oppMvp.PlayerName}({oppMvp.Position}, 평점 {oppMvp.Rating:0.0})에게 계속 찬스를 허용했습니다.");
                fixes.Add("재대결 시 동일한 전술을 그대로 쓰면 실점 위험이 큽니다. 수비 라인을 1칸 내리거나 상대 에이스에게 밀착 마크(OI)를 거세요.");
                return new PostMatchLossDiagnosis
                {
                    VerdictCode = "LUCKY_WIN",
                    VerdictTitle = "주의: 승리했으나 경기 내용은 열세 (xG 역전승)",
                    RootCauseSummary = "골키퍼 선방이나 결정력 운으로 이겼습니다. 재대결 전 수비 보완이 필요합니다.",
                    KeyFindings = findings,
                    NextMatchFixes = fixes
                };
            }

            findings.Add($"스코어({match.ScoreDisplay})와 xG({match.MyXG:0.00} vs {match.OppXG:0.00}) 모두 앞선 정당한 승리입니다.");
            if (myStats.Count > 0)
            {
                var myMvp = myStats.OrderByDescending(s => s.Rating).First();
                findings.Add($"핵심 수훈: {myMvp.PlayerName}({myMvp.Position}) 평점 {myMvp.Rating:0.0}, {myMvp.Goals}골 {myMvp.Assists}도움.");
            }
            fixes.Add($"현재 포메이션({match.MyFormation})과 성향({match.MyMentality})은 {match.OpponentManagerName} 감독 상대로 매우 유효합니다. 그대로 유지하세요.");
            return new PostMatchLossDiagnosis
            {
                VerdictCode = "SOLID_WIN",
                VerdictTitle = "전술적 완승 — 핵심 패턴 유지 권장",
                RootCauseSummary = "기대 득점과 실점 제어 모두 상대 감독을 압도했습니다.",
                KeyFindings = findings,
                NextMatchFixes = fixes
            };
        }

        // 2. Loss or Draw Root-Cause Classification
        if (xgDiff >= 0.55)
        {
            findings.Add($"우리 xG({match.MyXG:0.00})가 상대({match.OppXG:0.00})보다 +{xgDiff:0.00} 앞섰으나 골 결정력/운에서 졌습니다 (전형적인 'FM 당함').");
            if (wastefulFinisher is not null)
                findings.Add($"결정력 낭비: {wastefulFinisher.PlayerName}({wastefulFinisher.Position}) — xG {wastefulFinisher.XG:0.00} 기록하고 무득점.");
            fixes.Add("절대 전술 전체를 갈아엎지 마세요! 찬스 창출 구조는 이미 상대를 이겼습니다.");
            if (wastefulFinisher is not null)
                fixes.Add($"{wastefulFinisher.PlayerName}의 사기·경기감각을 점검하고, 다음 경기엔 침착성/결정력이 높은 공격수 로테이션 또는 '낮은 크로스'로 찬스 난이도를 낮추세요.");
            else
                fixes.Add("공격 훈련(찬스 전환) 비중을 높이고, 다음 재대결에도 같은 전술 틀을 유지하세요.");

            return new PostMatchLossDiagnosis
            {
                VerdictCode = "FM_ED",
                VerdictTitle = "진단: 결정력 부진 / 불운 (전술은 이긴 경기)",
                RootCauseSummary = "전술적 패배가 아닙니다. 찬스는 충분히 만들었으나 마무리가 안 됐을 뿐입니다.",
                KeyFindings = findings,
                NextMatchFixes = fixes
            };
        }

        if (match.MyPossession >= 57.0 && match.MyXG < 0.95)
        {
            findings.Add($"점유율은 {match.MyPossession:0.#}%로 높았지만 xG가 {match.MyXG:0.00}에 불과한 '헛점유(단조로운 공격)'였습니다.");
            if (worstMy is not null)
                findings.Add($"공격/중원 부진 지점: {worstMy.PlayerName}({worstMy.Position}) 평점 {worstMy.Rating:0.0}.");
            fixes.Add("템포를 1단계 올리고 패스 길이를 '혼합'으로 늘려 상대 밀집 수비가 자리 잡기 전에 찌르세요.");
            fixes.Add("공격 폭을 넓히고 윙어·풀백의 2:1 측면 오버로드 또는 '페널티 박스 안으로 공 투입'으로 중거리 난사를 차단하세요.");
            if (worstMy is not null)
                fixes.Add($"평점이 저조했던 {worstMy.Position}({worstMy.PlayerName})의 역할(Role) 변경 또는 선플 충돌 여부를 탭 3에서 점검하세요.");

            return new PostMatchLossDiagnosis
            {
                VerdictCode = "STERILE_POSSESSION",
                VerdictTitle = "진단: 헛점유 · 박스 진입 실패",
                RootCauseSummary = "공은 오래 쥐었지만 상대 수비 블록을 뚫는 결정적 전진 패스가 없었습니다.",
                KeyFindings = findings,
                NextMatchFixes = fixes
            };
        }

        if (match.OppXG >= 1.75 || xgDiff <= -0.60)
        {
            findings.Add($"상대에게 xG {match.OppXG:0.00}을 허용하며 수비 구조가 완전히 뚫렸습니다 (xG 격차 {xgDiff:0.00}).");
            if (worstMy is not null)
                findings.Add($"우리 팀 최대 구멍: {worstMy.PlayerName}({worstMy.Position}) 평점 {worstMy.Rating:0.0} (태클 {worstMy.TackleSuccessRate:0.#}%).");
            if (oppMvp is not null)
                findings.Add($"상대에게 지배당한 구역: {oppMvp.PlayerName}({oppMvp.Position}) 평점 {oppMvp.Rating:0.0}, {oppMvp.Goals}골 {oppMvp.Assists}도움.");

            fixes.Add("수비 라인을 1칸 내리고, 양쪽 풀백 오버래핑을 해제해 뒷공간 역습 실점을 먼저 막으세요.");
            if (oppMvp is not null)
                fixes.Add($"재대결 시 상대 {oppMvp.PlayerName}({oppMvp.Position})에게 상대 대응 지시(OI: 항상 압박 + 약발 유도)를 반드시 적용하세요.");
            if (worstMy is not null)
                fixes.Add($"뚫린 포지션({worstMy.Position})에 수비적 역할(FB-D / Anchor) 부여 또는 메타 점수가 더 높은 선수로 교체를 권장합니다.");

            return new PostMatchLossDiagnosis
            {
                VerdictCode = "TACTICAL_COLLAPSE",
                VerdictTitle = "진단: 전술 완패 · 수비 블록 붕괴",
                RootCauseSummary = "상대 공격 루트를 전혀 제어하지 못하고 대량 xG를 허용했습니다.",
                KeyFindings = findings,
                NextMatchFixes = fixes
            };
        }

        // General tight loss/draw -> duel & position weaknesses
        findings.Add($"팽팽한 접전(xG {match.MyXG:0.00} vs {match.OppXG:0.00})에서 세부 경합과 포지션 완성도 차이로 승점을 잃었습니다.");
        if (poorTackler is not null)
            findings.Add($"태클 경합 열세: {poorTackler.PlayerName}({poorTackler.Position}) 태클 성공률 {poorTackler.TackleSuccessRate:0.#}%.");
        if (poorAerial is not null)
            findings.Add($"공중볼 경합 열세: {poorAerial.PlayerName}({poorAerial.Position}) 공중볼 승률 {poorAerial.AerialSuccessRate:0.#}%.");
        if (worstMy is not null)
            findings.Add($"최저 평점 선수: {worstMy.PlayerName}({worstMy.Position}) 평점 {worstMy.Rating:0.0}.");

        if (poorAerial is not null)
            fixes.Add($"공중볼 승률이 낮았던 구역({poorAerial.Position})을 고려해 뜬공 크로스를 줄이고 '낮은 크로스'로 전환하세요.");
        if (poorTackler is not null)
            fixes.Add($"태클 성공률이 낮은 {poorTackler.PlayerName}({poorTackler.Position})의 '태클 강하게' 지침을 끄고 커버형 역할로 조정하세요.");
        fixes.Add("빅매치 실험실(탭 4)에서 현재 전술과 대안 포메이션을 돌려 승률과 xG 안정성이 더 높은 조합을 검증해 보세요.");

        return new PostMatchLossDiagnosis
        {
            VerdictCode = "DUEL_LOSS",
            VerdictTitle = "진단: 접전 패배 · 세부 경합/포지션 열세",
            RootCauseSummary = "큰 전술 붕괴는 없었으나 특정 포지션의 대인 경합에서 밀려 승부를 내줬습니다.",
            KeyFindings = findings,
            NextMatchFixes = fixes
        };
    }
}
