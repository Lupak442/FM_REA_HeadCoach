using System.Text.Json;
using Dapper;
using FM24Assistant.Data;
using FM24Assistant.Models;

namespace FM24Assistant.Services;

/// <summary>
/// Aggregates real career matches (IsSimulation = 0) against a specific OpponentManagerId
/// into a compact JSON payload suitable for LLM coaching briefings.
/// </summary>
public sealed class ManagerBriefingAggregator
{
    private readonly DatabaseInitializer _db;

    private static readonly JsonSerializerOptions CompactJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public ManagerBriefingAggregator(DatabaseInitializer db)
    {
        _db = db;
    }

    public ManagerBriefingPayload BuildPayload(long opponentManagerId)
    {
        using var conn = _db.CreateConnection();

        var manager = conn.QuerySingleOrDefault<Manager>(
            "SELECT ManagerId, Name, CurrentClub, PreferredFormations, TacticalStyle FROM Managers WHERE ManagerId = @Id;",
            new { Id = opponentManagerId })
            ?? throw new InvalidOperationException($"감독 ID {opponentManagerId}를 찾을 수 없습니다.");

        var summary = conn.QuerySingle<DashboardSummary>("""
            SELECT
                COUNT(*) AS TotalMatches,
                COALESCE(SUM(CASE WHEN MyGoals > OppGoals THEN 1 ELSE 0 END), 0) AS Wins,
                COALESCE(SUM(CASE WHEN MyGoals = OppGoals THEN 1 ELSE 0 END), 0) AS Draws,
                COALESCE(SUM(CASE WHEN MyGoals < OppGoals THEN 1 ELSE 0 END), 0) AS Losses,
                COALESCE(AVG(MyXG), 0.0) AS AvgMyXG,
                COALESCE(AVG(OppXG), 0.0) AS AvgOppXG,
                COALESCE(AVG(MyPossession), 0.0) AS AvgPossession
            FROM Matches
            WHERE IsSimulation = 0 AND OpponentManagerId = @Id;
            """, new { Id = opponentManagerId });

        var formations = conn.Query<FormationStatSummary>("""
            SELECT
                MyFormation AS Formation,
                COUNT(*) AS Matches,
                SUM(CASE WHEN MyGoals > OppGoals THEN 1 ELSE 0 END) AS Wins,
                ROUND(100.0 * SUM(CASE WHEN MyGoals > OppGoals THEN 1 ELSE 0 END) / COUNT(*), 1) AS WinRate,
                ROUND(AVG(MyXG), 2) AS AvgMyXG,
                ROUND(AVG(OppXG), 2) AS AvgOppXG
            FROM Matches
            WHERE IsSimulation = 0 AND OpponentManagerId = @Id
            GROUP BY MyFormation
            ORDER BY WinRate DESC, AvgMyXG DESC;
            """, new { Id = opponentManagerId }).ToList();

        // Filter out < 60 mins appearances when computing player averages (fallback to all if none >= 60)
        const string playerAggSql = """
            SELECT
                p.PlayerName,
                p.Position,
                COUNT(*) AS Appearances,
                ROUND(AVG(p.Rating), 2) AS AvgRating,
                SUM(p.Goals) AS TotalGoals,
                SUM(p.Assists) AS TotalAssists,
                ROUND(AVG(p.XG), 2) AS AvgXG
            FROM PlayerMatchStats p
            INNER JOIN Matches m ON m.MatchId = p.MatchId
            WHERE m.IsSimulation = 0
              AND m.OpponentManagerId = @Id
              AND p.IsMyTeam = @IsMyTeam
              AND p.MinutesPlayed >= 60
            GROUP BY p.PlayerName, p.Position
            ORDER BY {0}
            LIMIT 3;
            """;

        var myTop = conn.Query<PlayerPerformanceSummary>(
            string.Format(playerAggSql, "AvgRating DESC, TotalGoals DESC"),
            new { Id = opponentManagerId, IsMyTeam = 1 }).ToList();

        var oppThreats = conn.Query<PlayerPerformanceSummary>(
            string.Format(playerAggSql, "AvgRating DESC, TotalGoals DESC, AvgXG DESC"),
            new { Id = opponentManagerId, IsMyTeam = 0 }).ToList();

        var oppWeakSpots = conn.Query<PlayerPerformanceSummary>(
            string.Format(playerAggSql, "AvgRating ASC"),
            new { Id = opponentManagerId, IsMyTeam = 0 }).ToList();

        return new ManagerBriefingPayload
        {
            ManagerName = manager.Name,
            CurrentClub = manager.CurrentClub,
            TotalMatches = summary.TotalMatches,
            Wins = summary.Wins,
            Draws = summary.Draws,
            Losses = summary.Losses,
            WinRatePct = Math.Round(summary.WinRate, 1),
            AvgMyXG = Math.Round(summary.AvgMyXG, 2),
            AvgOppXG = Math.Round(summary.AvgOppXG, 2),
            AvgMyPossessionPct = Math.Round(summary.AvgPossession, 1),
            MyFormationStats = formations,
            MyTopPerformers = myTop,
            OppTopThreats = oppThreats,
            OppWeakSpots = oppWeakSpots
        };
    }

    public string SerializeCompactJson(ManagerBriefingPayload payload)
        => JsonSerializer.Serialize(payload, CompactJsonOptions);
}
