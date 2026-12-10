using Dapper;
using FM24Assistant.Models;

namespace FM24Assistant.Data;

public sealed class MatchRepository
{
    private readonly DatabaseInitializer _db;

    public MatchRepository(DatabaseInitializer db)
    {
        _db = db;
    }

    public long UpsertManager(string name, string currentClub, string tacticalStyle = "")
    {
        var trimmedName = name.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
            throw new ArgumentException("상대 감독 이름은 필수입니다.", nameof(name));

        using var conn = _db.CreateConnection();
        var existingId = conn.QuerySingleOrDefault<long?>(
            "SELECT ManagerId FROM Managers WHERE Name = @Name;",
            new { Name = trimmedName });

        if (existingId.HasValue)
        {
            if (!string.IsNullOrWhiteSpace(currentClub))
            {
                conn.Execute(
                    "UPDATE Managers SET CurrentClub = @CurrentClub WHERE ManagerId = @ManagerId;",
                    new { CurrentClub = currentClub.Trim(), ManagerId = existingId.Value });
            }
            return existingId.Value;
        }

        return conn.ExecuteScalar<long>("""
            INSERT INTO Managers (Name, CurrentClub, PreferredFormations, TacticalStyle)
            VALUES (@Name, @CurrentClub, '[]', @TacticalStyle);
            SELECT last_insert_rowid();
            """,
            new
            {
                Name = trimmedName,
                CurrentClub = currentClub.Trim(),
                TacticalStyle = tacticalStyle.Trim()
            });
    }

    public long SaveMatchWithStats(MatchRecord match, IEnumerable<PlayerMatchStat> playerStats)
    {
        using var conn = _db.CreateConnection();
        using var tx = conn.BeginTransaction();

        var matchId = conn.ExecuteScalar<long>("""
            INSERT INTO Matches (
                MatchDate, OpponentManagerId, OpponentClub, Venue,
                MyFormation, MyMentality, MyGoals, OppGoals,
                MyXG, OppXG, MyPossession, IsSimulation, SimulationBatchId, Note
            )
            VALUES (
                @MatchDate, @OpponentManagerId, @OpponentClub, @Venue,
                @MyFormation, @MyMentality, @MyGoals, @OppGoals,
                @MyXG, @OppXG, @MyPossession, @IsSimulation, @SimulationBatchId, @Note
            );
            SELECT last_insert_rowid();
            """, match, tx);

        const string insertStatSql = """
            INSERT INTO PlayerMatchStats (
                MatchId, IsMyTeam, PlayerName, Position, MinutesPlayed,
                Rating, Goals, Assists, XG, KeyPasses,
                TackleSuccessRate, AerialSuccessRate
            )
            VALUES (
                @MatchId, @IsMyTeam, @PlayerName, @Position, @MinutesPlayed,
                @Rating, @Goals, @Assists, @XG, @KeyPasses,
                @TackleSuccessRate, @AerialSuccessRate
            );
            """;

        foreach (var stat in playerStats)
        {
            stat.MatchId = matchId;
            conn.Execute(insertStatSql, stat, tx);
        }

        tx.Commit();
        return matchId;
    }

    public List<Manager> GetManagers()
    {
        using var conn = _db.CreateConnection();
        return conn.Query<Manager>("""
            SELECT
                m.ManagerId, m.Name, m.CurrentClub, m.PreferredFormations, m.TacticalStyle,
                COUNT(mt.MatchId) AS MatchCount
            FROM Managers m
            LEFT JOIN Matches mt ON mt.OpponentManagerId = m.ManagerId AND mt.IsSimulation = 0
            GROUP BY m.ManagerId
            ORDER BY MatchCount DESC, m.Name ASC;
            """).ToList();
    }

    public List<MatchRecord> GetMatches(long? managerId = null, bool includeSimulations = false)
    {
        using var conn = _db.CreateConnection();
        var sql = """
            SELECT
                mt.MatchId, mt.MatchDate, mt.OpponentManagerId,
                m.Name AS OpponentManagerName,
                mt.OpponentClub, mt.Venue, mt.MyFormation, mt.MyMentality,
                mt.MyGoals, mt.OppGoals, mt.MyXG, mt.OppXG, mt.MyPossession,
                mt.IsSimulation, mt.SimulationBatchId, mt.Note
            FROM Matches mt
            INNER JOIN Managers m ON m.ManagerId = mt.OpponentManagerId
            WHERE (@IncludeSim = 1 OR mt.IsSimulation = 0)
              AND (@ManagerId IS NULL OR mt.OpponentManagerId = @ManagerId)
            ORDER BY mt.MatchDate DESC, mt.MatchId DESC;
            """;

        return conn.Query<MatchRecord>(sql, new
        {
            ManagerId = managerId,
            IncludeSim = includeSimulations ? 1 : 0
        }).ToList();
    }

    public List<PlayerMatchStat> GetPlayerStats(long matchId)
    {
        using var conn = _db.CreateConnection();
        return conn.Query<PlayerMatchStat>("""
            SELECT
                StatId, MatchId, IsMyTeam, PlayerName, Position, MinutesPlayed,
                Rating, Goals, Assists, XG, KeyPasses, TackleSuccessRate, AerialSuccessRate
            FROM PlayerMatchStats
            WHERE MatchId = @MatchId
            ORDER BY IsMyTeam DESC, Rating DESC, MinutesPlayed DESC;
            """, new { MatchId = matchId }).ToList();
    }

    public DashboardSummary GetSummary(long? managerId = null)
    {
        using var conn = _db.CreateConnection();
        var summary = conn.QuerySingleOrDefault<DashboardSummary>("""
            SELECT
                COUNT(*) AS TotalMatches,
                COALESCE(SUM(CASE WHEN MyGoals > OppGoals THEN 1 ELSE 0 END), 0) AS Wins,
                COALESCE(SUM(CASE WHEN MyGoals = OppGoals THEN 1 ELSE 0 END), 0) AS Draws,
                COALESCE(SUM(CASE WHEN MyGoals < OppGoals THEN 1 ELSE 0 END), 0) AS Losses,
                COALESCE(AVG(MyXG), 0.0) AS AvgMyXG,
                COALESCE(AVG(OppXG), 0.0) AS AvgOppXG,
                COALESCE(AVG(MyPossession), 0.0) AS AvgPossession
            FROM Matches
            WHERE IsSimulation = 0
              AND (@ManagerId IS NULL OR OpponentManagerId = @ManagerId);
            """, new { ManagerId = managerId });

        return summary ?? new DashboardSummary();
    }

    public void DeleteMatch(long matchId)
    {
        using var conn = _db.CreateConnection();
        conn.Execute("DELETE FROM Matches WHERE MatchId = @MatchId;", new { MatchId = matchId });
    }
}
