using FM24Assistant.Models;
using FM24Assistant.Services;
using Xunit;

namespace FM24Assistant.Tests;

public sealed class CoreAdvisorTests
{
    [Fact]
    public void OptimalTactic_ShouldRecommendCounterAndBanHighLine_WhenFastForwardButSlowDefenseAndPoorPassing()
    {
        var advisor = new TacticalCoreAdvisorService();
        var profile = new LeagueComparisonProfile
        {
            LeagueSize = 20,
            PaceRank = 2,
            StaminaWorkRateRank = 7,
            PassingVisionRank = 16,
            JumpingAerialRank = 3,
            DribblingTechRank = 6,
            DefensePaceRank = 17
        };

        var bp = advisor.RecommendOptimalTactic(profile);
        Assert.Contains("역습", bp.RecommendedStyle);
        Assert.Contains(bp.AvoidTactics, a => a.Contains("높은 수비 라인 금지"));
        Assert.Contains(bp.CoreTeamInstructions, i => i.Contains("높은 크로스"));
    }

    [Fact]
    public void OptimalTactic_ShouldRecommendGegenpress_WhenTopPaceAndStaminaWithSolidDefPace()
    {
        var advisor = new TacticalCoreAdvisorService();
        var bp = advisor.RecommendOptimalTactic(new LeagueComparisonProfile
        {
            LeagueSize = 20,
            PaceRank = 2,
            StaminaWorkRateRank = 1,
            PassingVisionRank = 5,
            JumpingAerialRank = 16,
            DribblingTechRank = 3,
            DefensePaceRank = 4
        });

        Assert.Contains("게겐프레스", bp.RecommendedStyle);
        Assert.Contains(bp.CoreTeamInstructions, i => i.Contains("낮은 크로스"));
    }

    [Fact]
    public void LossDiagnosis_ShouldDetectFmEdLoss_AndIdentifyWastefulFinisher()
    {
        var advisor = new TacticalCoreAdvisorService();
        var match = new MatchRecord
        {
            OpponentManagerName = "Pep Guardiola",
            MyGoals = 0,
            OppGoals = 1,
            MyXG = 2.25,
            OppXG = 0.48,
            MyPossession = 54.0
        };
        var stats = new List<PlayerMatchStat>
        {
            new() { IsMyTeam = 1, PlayerName = "오현규", Position = "ST", MinutesPlayed = 90, Rating = 6.2, Goals = 0, XG = 1.15 }
        };

        var diag = advisor.DiagnoseMatchOutcome(match, stats);
        Assert.Equal("FM_ED", diag.VerdictCode);
        Assert.Contains(diag.KeyFindings, f => f.Contains("오현규"));
        Assert.Contains(diag.NextMatchFixes, f => f.Contains("갈아엎지 마세요"));
    }

    [Fact]
    public void LossDiagnosis_ShouldDetectTacticalCollapse_AndPinpointDefHoleAndOppMvp()
    {
        var advisor = new TacticalCoreAdvisorService();
        var match = new MatchRecord
        {
            OpponentManagerName = "Jurgen Klopp",
            MyGoals = 1,
            OppGoals = 3,
            MyXG = 0.85,
            OppXG = 2.40,
            MyPossession = 45.0
        };
        var stats = new List<PlayerMatchStat>
        {
            new() { IsMyTeam = 1, PlayerName = "설영우", Position = "DL", MinutesPlayed = 90, Rating = 5.8, TackleSuccessRate = 42.0 },
            new() { IsMyTeam = 0, PlayerName = "Mohamed Salah", Position = "AMR", MinutesPlayed = 90, Rating = 8.9, Goals = 2, Assists = 1 }
        };

        var diag = advisor.DiagnoseMatchOutcome(match, stats);
        Assert.Equal("TACTICAL_COLLAPSE", diag.VerdictCode);
        Assert.Contains(diag.KeyFindings, f => f.Contains("설영우"));
        Assert.Contains(diag.NextMatchFixes, f => f.Contains("Mohamed Salah"));
    }
}
