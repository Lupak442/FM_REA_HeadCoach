namespace FM24Assistant.Models;

// ============================================================================
// Phase 2: Opponent Manager Aggregated Briefing & Gemini 4-Section Output
// ============================================================================

public sealed class FormationStatSummary
{
    public string Formation { get; set; } = string.Empty;
    public int Matches { get; set; }
    public int Wins { get; set; }
    public double WinRate { get; set; }
    public double AvgMyXG { get; set; }
    public double AvgOppXG { get; set; }
}

public sealed class PlayerPerformanceSummary
{
    public string PlayerName { get; set; } = string.Empty;
    public string Position { get; set; } = string.Empty;
    public int Appearances { get; set; }
    public double AvgRating { get; set; }
    public int TotalGoals { get; set; }
    public int TotalAssists { get; set; }
    public double AvgXG { get; set; }
}

public sealed class ManagerBriefingPayload
{
    public string ManagerName { get; set; } = string.Empty;
    public string CurrentClub { get; set; } = string.Empty;
    public int TotalMatches { get; set; }
    public int Wins { get; set; }
    public int Draws { get; set; }
    public int Losses { get; set; }
    public double WinRatePct { get; set; }
    public double AvgMyXG { get; set; }
    public double AvgOppXG { get; set; }
    public double AvgMyPossessionPct { get; set; }
    public List<FormationStatSummary> MyFormationStats { get; set; } = [];
    public List<PlayerPerformanceSummary> MyTopPerformers { get; set; } = [];
    public List<PlayerPerformanceSummary> OppTopThreats { get; set; } = [];
    public List<PlayerPerformanceSummary> OppWeakSpots { get; set; } = [];
}

public sealed class CoachBriefingResponse
{
    public bool IsLowSample { get; set; }
    public string LowSampleWarning { get; set; } = string.Empty;
    public string SourceLabel { get; set; } = "Local Rule Fallback";
    public string SummaryWhatWorked { get; set; } = string.Empty;
    public string OpponentStrengths { get; set; } = string.Empty;
    public string OpponentWeaknesses { get; set; } = string.Empty;
    public string NextMatchGamePlan { get; set; } = string.Empty;
}

// ============================================================================
// Phase 2: Squad HTML -> FM-Arena Meta Scoring & Player Trait Conflict Engine
// ============================================================================

public sealed class SquadPlayerRecord
{
    public string Name { get; set; } = string.Empty;
    public string Position { get; set; } = string.Empty;
    public string AssignedRole { get; set; } = string.Empty;
    public double Condition { get; set; } = 100.0;       // 0~100%
    public double MatchSharpness { get; set; } = 100.0;  // 0~100%
    public double MoraleScore { get; set; } = 80.0;      // 0~100 normalized
    public double Pace { get; set; } = 12.0;
    public double Acceleration { get; set; } = 12.0;
    public double Stamina { get; set; } = 12.0;
    public double JumpingReach { get; set; } = 12.0;
    public double Dribbling { get; set; } = 12.0;
    public double Composure { get; set; } = 12.0;
    public double Teamwork { get; set; } = 13.0;
    // GK specific
    public double Reflexes { get; set; } = 12.0;
    public double Agility { get; set; } = 12.0;
    public double OneOnOnes { get; set; } = 12.0;
    public double AerialReach { get; set; } = 12.0;
    // Traits (comma/semicolon separated or parsed list)
    public List<string> Traits { get; set; } = [];

    // Computed Diagnostics
    public double MetaScore { get; set; }
    public string TierGrade { get; set; } = "B";
    public string ReadinessTag { get; set; } = "정상";
    public string TraitsDisplay => Traits.Count == 0 ? "-" : string.Join(", ", Traits);
}

public sealed class TeamTacticalContext
{
    public bool HighTempoGegenpress { get; set; } = true;
    public bool ShortPassWorkIntoBox { get; set; } = false;
    public bool TackleHarderActive { get; set; } = false;
    public bool HoldPositionOnDm { get; set; } = true;
}

public sealed class TraitConflictWarning
{
    public string Severity { get; set; } = "HIGH"; // CRITICAL | HIGH | MEDIUM
    public string PlayerName { get; set; } = string.Empty;
    public string Position { get; set; } = string.Empty;
    public string TraitName { get; set; } = string.Empty;
    public string ConflictTarget { get; set; } = string.Empty;
    public string Explanation { get; set; } = string.Empty;
    public string Recommendation { get; set; } = string.Empty;
}
