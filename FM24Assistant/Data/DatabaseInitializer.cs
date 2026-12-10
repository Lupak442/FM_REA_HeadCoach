using Dapper;
using Microsoft.Data.Sqlite;
using System.IO;

namespace FM24Assistant.Data;

public sealed class DatabaseInitializer
{
    private readonly string _connectionString;

    public DatabaseInitializer(string dbPath)
    {
        var dir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            ForeignKeys = true
        }.ToString();
    }

    public SqliteConnection CreateConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        conn.Execute("PRAGMA foreign_keys = ON;");
        return conn;
    }

    public void Initialize()
    {
        using var conn = CreateConnection();
        conn.Execute("""
            CREATE TABLE IF NOT EXISTS Managers (
                ManagerId INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT UNIQUE NOT NULL,
                CurrentClub TEXT NOT NULL DEFAULT '',
                PreferredFormations TEXT NOT NULL DEFAULT '[]',
                TacticalStyle TEXT NOT NULL DEFAULT ''
            );

            CREATE TABLE IF NOT EXISTS Matches (
                MatchId INTEGER PRIMARY KEY AUTOINCREMENT,
                MatchDate TEXT NOT NULL,
                OpponentManagerId INTEGER NOT NULL,
                OpponentClub TEXT NOT NULL DEFAULT '',
                Venue TEXT NOT NULL DEFAULT 'Home',
                MyFormation TEXT NOT NULL DEFAULT '',
                MyMentality TEXT NOT NULL DEFAULT '',
                MyGoals INTEGER NOT NULL DEFAULT 0,
                OppGoals INTEGER NOT NULL DEFAULT 0,
                MyXG REAL NOT NULL DEFAULT 0.0,
                OppXG REAL NOT NULL DEFAULT 0.0,
                MyPossession REAL NOT NULL DEFAULT 50.0,
                IsSimulation INTEGER NOT NULL DEFAULT 0,
                SimulationBatchId TEXT NULL,
                Note TEXT NOT NULL DEFAULT '',
                FOREIGN KEY (OpponentManagerId) REFERENCES Managers(ManagerId)
            );

            CREATE TABLE IF NOT EXISTS PlayerMatchStats (
                StatId INTEGER PRIMARY KEY AUTOINCREMENT,
                MatchId INTEGER NOT NULL,
                IsMyTeam INTEGER NOT NULL,
                PlayerName TEXT NOT NULL,
                Position TEXT NOT NULL DEFAULT '',
                MinutesPlayed INTEGER NOT NULL DEFAULT 0,
                Rating REAL NOT NULL DEFAULT 0.0,
                Goals INTEGER NOT NULL DEFAULT 0,
                Assists INTEGER NOT NULL DEFAULT 0,
                XG REAL NOT NULL DEFAULT 0.0,
                KeyPasses INTEGER NOT NULL DEFAULT 0,
                TackleSuccessRate REAL NOT NULL DEFAULT 0.0,
                AerialSuccessRate REAL NOT NULL DEFAULT 0.0,
                FOREIGN KEY (MatchId) REFERENCES Matches(MatchId) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS IX_Matches_OpponentManager ON Matches(OpponentManagerId, IsSimulation);
            CREATE INDEX IF NOT EXISTS IX_PlayerStats_MatchId ON PlayerMatchStats(MatchId, IsMyTeam);
            """);
    }
}
