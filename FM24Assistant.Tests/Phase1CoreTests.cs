using System.IO;
using FM24Assistant.Data;
using FM24Assistant.Models;
using FM24Assistant.Services;
using Xunit;

namespace FM24Assistant.Tests;

public sealed class Phase1CoreTests
{
    [Fact]
    public void Parser_ShouldParseKoreanAndEnglishTables_AndExtractSummary()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"fm24_test_{Guid.NewGuid():N}");
        try
        {
            var htmlPath = SampleHtmlGenerator.WriteSampleMatchHtml(tempDir);
            var parser = new FmHtmlParser();
            var parsed = parser.ParseFile(htmlPath);

            Assert.Equal("Manchester City", parsed.OpponentClub);
            Assert.Equal("Pep Guardiola", parsed.OpponentManagerHint);
            Assert.Equal(2, parsed.MyGoals);
            Assert.Equal(1, parsed.OppGoals);
            Assert.Equal(1.94, parsed.MyXG, 2);
            Assert.Equal(1.18, parsed.OppXG, 2);
            Assert.Equal(47.5, parsed.MyPossession, 1);

            Assert.Equal(10, parsed.PlayerStats.Count);
            Assert.Equal(5, parsed.PlayerStats.Count(p => p.IsMyTeam == 1));
            Assert.Equal(5, parsed.PlayerStats.Count(p => p.IsMyTeam == 0));

            var son = parsed.PlayerStats.Single(p => p.PlayerName == "손흥민");
            Assert.Equal("AML", son.Position);
            Assert.Equal(8.1, son.Rating, 1);
            Assert.Equal(75.0, son.TackleSuccessRate, 1);

            var haaland = parsed.PlayerStats.Single(p => p.PlayerName == "Erling Haaland");
            Assert.Equal(0, haaland.IsMyTeam);
            Assert.Equal(71.0, haaland.AerialSuccessRate, 1);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void Repository_ShouldTrackByManagerAcrossClubChanges_AndAggregateSummary()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"fm24_db_{Guid.NewGuid():N}.db");
        try
        {
            var init = new DatabaseInitializer(dbPath);
            init.Initialize();
            var repo = new MatchRepository(init);

            var mgrId1 = repo.UpsertManager("Pep Guardiola", "Manchester City");
            var mgrId2 = repo.UpsertManager("Pep Guardiola", "Bayern Munich");
            Assert.Equal(mgrId1, mgrId2); // Same manager tracked across club change

            var matchId = repo.SaveMatchWithStats(
                new MatchRecord
                {
                    MatchDate = "2026-12-10",
                    OpponentManagerId = mgrId1,
                    OpponentClub = "Bayern Munich",
                    Venue = "Home",
                    MyFormation = "4-3-3",
                    MyMentality = "Positive",
                    MyGoals = 3,
                    OppGoals = 1,
                    MyXG = 2.40,
                    OppXG = 0.95,
                    MyPossession = 54.0,
                    Note = "후반 낮은 크로스 전환 성공"
                },
                [
                    new PlayerMatchStat { IsMyTeam = 1, PlayerName = "이강인", Position = "AMR", MinutesPlayed = 90, Rating = 8.4, Goals = 1, Assists = 2, XG = 0.55, KeyPasses = 6 },
                    new PlayerMatchStat { IsMyTeam = 0, PlayerName = "Harry Kane", Position = "ST", MinutesPlayed = 90, Rating = 6.7, Goals = 1, XG = 0.62 }
                ]);

            var managers = repo.GetManagers();
            Assert.Single(managers);
            Assert.Equal("Bayern Munich", managers[0].CurrentClub);
            Assert.Equal(1, managers[0].MatchCount);

            var matches = repo.GetMatches(mgrId1);
            Assert.Single(matches);
            Assert.Equal("W", matches[0].ResultCode);

            var stats = repo.GetPlayerStats(matchId);
            Assert.Equal(2, stats.Count);

            var summary = repo.GetSummary(mgrId1);
            Assert.Equal(1, summary.TotalMatches);
            Assert.Equal(100.0, summary.WinRate, 1);
            Assert.Equal(2.40, summary.AvgMyXG, 2);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath))
                File.Delete(dbPath);
        }
    }
}
