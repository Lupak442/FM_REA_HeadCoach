namespace FM24Assistant.Models;

/// <summary>
/// League Comparison ranks (1 = Best in league, LeagueSize = Worst in league),
/// parsed from FM24 [Team Report -> Comparison] Ctrl+P HTML or manually tuned.
/// </summary>
public sealed class LeagueComparisonProfile
{
    public int LeagueSize { get; set; } = 20;
    public int PaceRank { get; set; } = 3;           // 주력/가속도 리그 순위
    public int StaminaWorkRateRank { get; set; } = 5;// 지구력/활동량 리그 순위
    public int PassingVisionRank { get; set; } = 12; // 패스/시야/퍼스트터치 리그 순위
    public int JumpingAerialRank { get; set; } = 4;  // 점프거리/헤딩 리그 순위
    public int DribblingTechRank { get; set; } = 6;  // 드리블/개인기 리그 순위
    public int DefensePaceRank { get; set; } = 13;   // 수비진 주력 리그 순위
    public int DefenseMarkingRank { get; set; } = 8; // 수비 태클/마크/위치선정 리그 순위
    public int FinishingRank { get; set; } = 7;      // 결정력/침착성 리그 순위
}

public sealed class OptimalTacticBlueprint
{
    public string RecommendedStyle { get; set; } = string.Empty;
    public string RecommendedFormation { get; set; } = string.Empty;
    public string RecommendedMentality { get; set; } = string.Empty;
    public string DefensiveLineAndPress { get; set; } = string.Empty;
    public List<string> CoreTeamInstructions { get; set; } = [];
    public List<string> AvoidTactics { get; set; } = [];
    public string LeagueStrengthSummary { get; set; } = string.Empty;
    public string LeagueWeaknessSummary { get; set; } = string.Empty;
    public string WhyThisTacticFits { get; set; } = string.Empty;

    public string InstructionsText => string.Join("  ·  ", CoreTeamInstructions);
    public string AvoidText => string.Join("  ·  ", AvoidTactics);
}

public sealed class PostMatchLossDiagnosis
{
    public string VerdictCode { get; set; } = string.Empty;   // FM_ED | STERILE_POSSESSION | TACTICAL_COLLAPSE | DUEL_LOSS | SOLID_WIN
    public string VerdictTitle { get; set; } = string.Empty;
    public string RootCauseSummary { get; set; } = string.Empty;
    public List<string> KeyFindings { get; set; } = [];
    public List<string> NextMatchFixes { get; set; } = [];

    public string FindingsText => string.Join("\n", KeyFindings.Select(f => $"• {f}"));
    public string FixesText => string.Join("\n", NextMatchFixes.Select((f, i) => $"{i + 1}. {f}"));
}
