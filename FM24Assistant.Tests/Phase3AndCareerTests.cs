using System.IO;
using FM24Assistant.Data;
using FM24Assistant.Models;
using FM24Assistant.Services;
using Xunit;

namespace FM24Assistant.Tests;

public sealed class Phase3AndCareerTests
{
    [Fact]
    public void CareerProfileManager_ShouldIsolateSeparateCareerDatabases()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"fm24_careers_{Guid.NewGuid():N}");
        try
        {
            var mgr = new CareerProfileManager(tempRoot);
            var p1 = mgr.CreateProfile("FC Seoul 2026");
            var p2 = mgr.CreateProfile("Tottenham Save");

            var db1 = new DatabaseInitializer(mgr.GetDatabasePath(p1));
            var db2 = new DatabaseInitializer(mgr.GetDatabasePath(p2));
            db1.Initialize();
            db2.Initialize();

            var repo1 = new MatchRepository(db1);
            var repo2 = new MatchRepository(db2);

            repo1.UpsertManager("Pep Guardiola", "Man City");

            // Career 1 has Pep, Career 2 must remain completely clean!
            Assert.Single(repo1.GetManagers());
            Assert.Empty(repo2.GetManagers());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task BigMatchLab_ShouldRunSuccessiveHalving_12To6To2_AndComputeExactFormula()
    {
        var lab = new BigMatchLabService();
        var candidates = lab.CreateDefault12Candidates();
        var runner = BigMatchLabService.CreateDryRunTrialRunner(seed: 123);

        var ranked = await lab.RunSuccessiveHalvingAsync(
            candidates,
            PositionWeightGroup.StWinger,
            lambda: 6.5,
            runner);

        Assert.Equal(12, ranked.Count);
        // Total games: 6 dropped at 3G (18) + 4 dropped at 8G (32) + 2 finalists at 18G (36) = 86 games
        Assert.Equal(86, ranked.Sum(c => c.GamesPlayed));
        Assert.Equal(6, ranked.Count(c => c.EliminatedAtRound == 1 && c.GamesPlayed == 3));
        Assert.Equal(4, ranked.Count(c => c.EliminatedAtRound == 2 && c.GamesPlayed == 8));
        Assert.Equal(2, ranked.Count(c => c.EliminatedAtRound == 0 && c.GamesPlayed == 18));

        // Verify all 4 position weight groups sum to 1.0
        foreach (PositionWeightGroup grp in Enum.GetValues<PositionWeightGroup>())
        {
            var (w1, w2, w3, w4) = BigMatchLabService.GetPositionWeights(grp);
            Assert.Equal(1.0, w1 + w2 + w3 + w4, 5);
        }
    }
}
