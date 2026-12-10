namespace FM24Assistant.Models;

public enum PositionWeightGroup
{
    StWinger, // ST / AML / AMR : (0.15, 0.40, 0.10, 0.35)
    AmcMc,    // AMC / MC       : (0.20, 0.30, 0.25, 0.25)
    DmFbWb,   // DM / DL/DR/WB  : (0.20, 0.15, 0.45, 0.20)
    DcGk      // DC / GK        : (0.20, 0.05, 0.55, 0.20)
}

public sealed class SimulationTrialSample
{
    public int MyGoals { get; set; }
    public int OppGoals { get; set; }
    public double MyXG { get; set; }
    public double OppXG { get; set; }
    public double TargetPlayerRating { get; set; }
    public int TargetPlayerMinutes { get; set; } = 90;

    public int Points => MyGoals > OppGoals ? 3 : (MyGoals == OppGoals ? 1 : 0);
    public double Xgd => MyXG - OppXG;
}

public sealed class SimulationCandidate
{
    public int CandidateId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string TacticFileName { get; set; } = string.Empty;
    public string LineupNote { get; set; } = string.Empty;
    public int EliminatedAtRound { get; set; } // 0 = Active / Finalist, 1 = Out R1, 2 = Out R2
    public List<SimulationTrialSample> Trials { get; } = [];

    // Computed Metrics
    public int GamesPlayed => Trials.Count;
    public double AvgPoints { get; set; }
    public double AvgMyXG { get; set; }
    public double AvgOppXG { get; set; }
    public double AvgRating { get; set; }
    public double StdXGD { get; set; }

    public double SPts { get; set; }
    public double SXG { get; set; }
    public double SXGA { get; set; }
    public double SRat { get; set; }
    public double FinalScore { get; set; }

    public string StatusBadge => EliminatedAtRound switch
    {
        0 when GamesPlayed >= 18 => "★ 최종 우승 후보",
        0 => "생존 중",
        1 => "R1 탈락 (3G)",
        2 => "R2 탈락 (8G)",
        _ => "탈락"
    };

    public string XgPairText => $"{AvgMyXG:0.00} - {AvgOppXG:0.00}";
}

public sealed class AutomationCoordinateProfile
{
    public int WindowWidth { get; set; } = 1920;
    public int WindowHeight { get; set; } = 1080;
    public (int X, int Y) LoadSaveButton { get; set; } = (960, 540);
    public (int X, int Y) TacticsMenu { get; set; } = (85, 290);
    public (int X, int Y) LoadTacticButton { get; set; } = (420, 145);
    public (int X, int Y) InstantResultButton { get; set; } = (1760, 995);
    public (int X, int Y) ContinueAfterMatch { get; set; } = (1800, 45);
    public int ActionDelayMs { get; set; } = 1200;
}
