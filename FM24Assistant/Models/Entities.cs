namespace FM24Assistant.Models;

public sealed class Manager
{
    public long ManagerId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string CurrentClub { get; set; } = string.Empty;
    public string PreferredFormations { get; set; } = "[]";
    public string TacticalStyle { get; set; } = string.Empty;
    public int MatchCount { get; set; }
}

public sealed class MatchRecord
{
    public long MatchId { get; set; }
    public string MatchDate { get; set; } = DateTime.Now.ToString("yyyy-MM-dd");
    public long OpponentManagerId { get; set; }
    public string OpponentManagerName { get; set; } = string.Empty;
    public string OpponentClub { get; set; } = string.Empty;
    public string Venue { get; set; } = "Home"; // Home | Away | Neutral
    public string MyFormation { get; set; } = "4-3-3";
    public string MyMentality { get; set; } = "Positive";
    public int MyGoals { get; set; }
    public int OppGoals { get; set; }
    public double MyXG { get; set; }
    public double OppXG { get; set; }
    public double MyPossession { get; set; }
    public int IsSimulation { get; set; }
    public string? SimulationBatchId { get; set; }
    public string Note { get; set; } = string.Empty;

    public string ScoreDisplay => $"{MyGoals} - {OppGoals}";
    public string ResultCode => MyGoals > OppGoals ? "W" : (MyGoals < OppGoals ? "L" : "D");
    public string XgDisplay => $"{MyXG:0.00} - {OppXG:0.00}";
    public string PossessionDisplay => $"{MyPossession:0.#}%";
}

public sealed class PlayerMatchStat
{
    public long StatId { get; set; }
    public long MatchId { get; set; }
    public int IsMyTeam { get; set; } // 1: My Team, 0: Opponent
    public string PlayerName { get; set; } = string.Empty;
    public string Position { get; set; } = string.Empty;
    public int MinutesPlayed { get; set; }
    public double Rating { get; set; }
    public int Goals { get; set; }
    public int Assists { get; set; }
    public double XG { get; set; }
    public int KeyPasses { get; set; }
    public double TackleSuccessRate { get; set; }
    public double AerialSuccessRate { get; set; }

    public string TeamLabel => IsMyTeam == 1 ? "우리 팀" : "상대 팀";
    public string TackleDisplay => $"{TackleSuccessRate:0.#}%";
    public string AerialDisplay => $"{AerialSuccessRate:0.#}%";
}

public sealed class DashboardSummary
{
    public int TotalMatches { get; set; }
    public int Wins { get; set; }
    public int Draws { get; set; }
    public int Losses { get; set; }
    public double AvgMyXG { get; set; }
    public double AvgOppXG { get; set; }
    public double AvgPossession { get; set; }

    public double WinRate => TotalMatches == 0 ? 0.0 : (double)Wins / TotalMatches * 100.0;
    public string RecordText => $"{Wins}승 {Draws}무 {Losses}패";
}

public sealed class ParsedMatchResult
{
    public string SourceFilePath { get; set; } = string.Empty;
    public string MatchDate { get; set; } = DateTime.Now.ToString("yyyy-MM-dd");
    public string OpponentClub { get; set; } = string.Empty;
    public string OpponentManagerHint { get; set; } = string.Empty;
    public string Venue { get; set; } = "Home";
    public int MyGoals { get; set; }
    public int OppGoals { get; set; }
    public double MyXG { get; set; }
    public double OppXG { get; set; }
    public double MyPossession { get; set; } = 50.0;
    public List<PlayerMatchStat> PlayerStats { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
}
