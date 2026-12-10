using System.IO;
using FM24Assistant.Data;
using FM24Assistant.Models;
using FM24Assistant.Services;
using Xunit;

namespace FM24Assistant.Tests;

public sealed class Phase2DiagnosticsTests
{
    [Fact]
    public async Task BriefingAggregator_ShouldFilterUnder60Mins_AndWarnWhenLowSample()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"fm24_p2_{Guid.NewGuid():N}.db");
        try
        {
            var init = new DatabaseInitializer(dbPath);
            init.Initialize();
            var repo = new MatchRepository(init);
            var mgrId = repo.UpsertManager("Pep Guardiola", "Manchester City");

            repo.SaveMatchWithStats(
                new MatchRecord
                {
                    MatchDate = "2026-12-10",
                    OpponentManagerId = mgrId,
                    OpponentClub = "Manchester City",
                    Venue = "Home",
                    MyFormation = "4-3-3",
                    MyMentality = "Positive",
                    MyGoals = 2,
                    OppGoals = 1,
                    MyXG = 1.94,
                    OppXG = 1.18,
                    MyPossession = 47.5
                },
                [
                    new PlayerMatchStat { IsMyTeam = 1, PlayerName = "손흥민", Position = "AML", MinutesPlayed = 90, Rating = 8.1, Goals = 1, Assists = 1, XG = 0.68 },
                    new PlayerMatchStat { IsMyTeam = 0, PlayerName = "Erling Haaland", Position = "ST", MinutesPlayed = 90, Rating = 7.3, Goals = 1, XG = 0.74 },
                    new PlayerMatchStat { IsMyTeam = 0, PlayerName = "Josko Gvardiol", Position = "DL", MinutesPlayed = 78, Rating = 6.1, XG = 0.05 },
                    new PlayerMatchStat { IsMyTeam = 0, PlayerName = "Short Sub", Position = "MC", MinutesPlayed = 15, Rating = 5.5 } // < 60 mins must be filtered out!
                ]);

            var agg = new ManagerBriefingAggregator(init);
            var payload = agg.BuildPayload(mgrId);
            var json = agg.SerializeCompactJson(payload);

            Assert.Equal(1, payload.TotalMatches);
            Assert.Equal("손흥민", payload.MyTopPerformers[0].PlayerName);
            Assert.Equal("Erling Haaland", payload.OppTopThreats[0].PlayerName);
            Assert.Equal("Josko Gvardiol", payload.OppWeakSpots[0].PlayerName); // Short Sub (<60 mins) excluded!
            Assert.Contains("Pep Guardiola", json);

            var gemini = new GeminiBriefingService();
            var briefing = await gemini.GenerateBriefingAsync(payload, json, apiKey: null);
            Assert.True(briefing.IsLowSample);
            Assert.Contains("표본 부족", briefing.LowSampleWarning);
            Assert.NotEmpty(briefing.SummaryWhatWorked);
            Assert.NotEmpty(briefing.NextMatchGamePlan);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath)) File.Delete(dbPath);
        }
    }

    [Fact]
    public void SquadDiagnostic_ShouldComputeMetaScores_AndDetectAllTraitConflicts()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"fm24_sq_{Guid.NewGuid():N}");
        try
        {
            var squadPath = SampleHtmlGenerator.WriteSampleSquadHtml(tempDir);
            var svc = new SquadDiagnosticService();
            var players = svc.ParseSquadHtmlFile(squadPath);

            Assert.Equal(7, players.Count);

            // Son (high pace/acc/dri/cond) should outscore fatigued Seol Young-woo (cond 74%)
            var son = players.Single(p => p.Name == "손흥민");
            var seol = players.Single(p => p.Name == "설영우");
            Assert.True(son.MetaScore > seol.MetaScore);
            Assert.Equal("체력 경고", seol.ReadinessTag);

            var ctx = new TeamTacticalContext
            {
                HighTempoGegenpress = true,
                ShortPassWorkIntoBox = true,
                TackleHarderActive = true,
                HoldPositionOnDm = true
            };

            var conflicts = svc.DetectTraitConflicts(players, ctx);
            // Sample squad intentionally triggers all 8 rules!
            Assert.True(conflicts.Count >= 7);
            Assert.Contains(conflicts, c => c.PlayerName == "오현규" && c.TraitName == "Comes Deep To Get Ball" && c.Severity == "CRITICAL");
            Assert.Contains(conflicts, c => c.PlayerName == "이강인" && c.TraitName == "Hugs Line");
            Assert.Contains(conflicts, c => c.PlayerName == "이강인" && c.TraitName == "Crosses Early");
            Assert.Contains(conflicts, c => c.PlayerName == "박용우" && c.TraitName == "Gets Forward Whenever Possible");
            Assert.Contains(conflicts, c => c.PlayerName == "박용우" && c.TraitName == "Dwells On Ball");
            Assert.Contains(conflicts, c => c.PlayerName == "설영우" && c.TraitName == "Stays Back At All Times");
            Assert.Contains(conflicts, c => c.PlayerName == "설영우" && c.TraitName == "Dives Into Tackles");
            Assert.Contains(conflicts, c => c.PlayerName == "김민재" && c.TraitName == "Tries To Play Way Out Of Trouble");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }
}
