using FM24Assistant.Models;

namespace FM24Assistant.Services;

/// <summary>
/// Phase 3 Big-Match Tactical Lab Evaluator & Successive Halving Scheduler (Spec 4.4).
/// </summary>
public sealed class BigMatchLabService
{
    public static (double W1, double W2, double W3, double W4) GetPositionWeights(PositionWeightGroup group) =>
        group switch
        {
            PositionWeightGroup.StWinger => (0.15, 0.40, 0.10, 0.35),
            PositionWeightGroup.AmcMc    => (0.20, 0.30, 0.25, 0.25),
            PositionWeightGroup.DmFbWb   => (0.20, 0.15, 0.45, 0.20),
            PositionWeightGroup.DcGk     => (0.20, 0.05, 0.55, 0.20),
            _ => (0.20, 0.30, 0.25, 0.25)
        };

    public static void EvaluateCandidate(
        SimulationCandidate candidate,
        PositionWeightGroup weightGroup,
        double lambda = 6.5)
    {
        if (candidate.Trials.Count == 0)
        {
            candidate.FinalScore = 0.0;
            return;
        }

        double avgPts = candidate.Trials.Average(t => t.Points);
        double avgMyXg = candidate.Trials.Average(t => t.MyXG);
        double avgOppXg = candidate.Trials.Average(t => t.OppXG);

        // Exclude appearances under 60 minutes for rating average
        var qualifiedRatings = candidate.Trials
            .Where(t => t.TargetPlayerMinutes >= 60 && t.TargetPlayerRating > 0)
            .Select(t => t.TargetPlayerRating)
            .ToList();
        double avgRating = qualifiedRatings.Count > 0 ? qualifiedRatings.Average() : 6.8;

        // Standard deviation of xGD (stability penalty)
        var xgds = candidate.Trials.Select(t => t.Xgd).ToList();
        double meanXgd = xgds.Average();
        double variance = xgds.Sum(v => Math.Pow(v - meanXgd, 2)) / xgds.Count;
        double stdXgd = Math.Sqrt(variance);

        // Normalized 0~100 sub-scores (Spec 4.4)
        double sPts = Math.Clamp((avgPts / 3.0) * 100.0, 0.0, 100.0);
        double sXg = Math.Clamp(avgMyXg * 35.0, 0.0, 100.0);
        double sXga = Math.Clamp(100.0 - (avgOppXg * 40.0), 0.0, 100.0);
        double sRat = Math.Clamp(50.0 + (avgRating - 6.8) * 40.0, 0.0, 100.0);

        var (w1, w2, w3, w4) = GetPositionWeights(weightGroup);
        double finalScore = (w1 * sPts) + (w2 * sXg) + (w3 * sXga) + (w4 * sRat) - (lambda * stdXgd);

        candidate.AvgPoints = Math.Round(avgPts, 2);
        candidate.AvgMyXG = Math.Round(avgMyXg, 2);
        candidate.AvgOppXG = Math.Round(avgOppXg, 2);
        candidate.AvgRating = Math.Round(avgRating, 2);
        candidate.StdXGD = Math.Round(stdXgd, 2);
        candidate.SPts = Math.Round(sPts, 1);
        candidate.SXG = Math.Round(sXg, 1);
        candidate.SXGA = Math.Round(sXga, 1);
        candidate.SRat = Math.Round(sRat, 1);
        candidate.FinalScore = Math.Round(finalScore, 2);
    }

    public List<SimulationCandidate> CreateDefault12Candidates()
    {
        return
        [
            new() { CandidateId = 1,  Name = "4-3-3 DM 정석 (낮은 크로스)", TacticFileName = "433_dm_lowcross.fmf", LineupNote = "이강인 IW-A + 오현규 AF" },
            new() { CandidateId = 2,  Name = "4-3-3 DM (공간 패스 + 빠른 템포)", TacticFileName = "433_dm_space.fmf", LineupNote = "손흥민 IF-A + 양민혁 W-A" },
            new() { CandidateId = 3,  Name = "4-2-3-1 게겐프레스 (표준)", TacticFileName = "4231_gegen.fmf", LineupNote = "이재성 AM-S + 더블 볼란치" },
            new() { CandidateId = 4,  Name = "4-2-3-1 (우측 집중 + 오버랩)", TacticFileName = "4231_right_ov.fmf", LineupNote = "이강인 AP-A + 황문기 WB-A" },
            new() { CandidateId = 5,  Name = "3-5-2 중원 3v2 지배형", TacticFileName = "352_mid_overload.fmf", LineupNote = "손흥민·오현규 투톱 + 3백" },
            new() { CandidateId = 6,  Name = "3-4-2-1 더블 10번 하프스페이스", TacticFileName = "3421_box_mid.fmf", LineupNote = "이강인·이재성 더블 AM" },
            new() { CandidateId = 7,  Name = "4-4-2 다이아몬드 중앙 압박", TacticFileName = "442_diamond.fmf", LineupNote = "좁은 다이아몬드 + 투톱" },
            new() { CandidateId = 8,  Name = "4-4-2 플랫 카운터 (직접 패스)", TacticFileName = "442_counter.fmf", LineupNote = "중블록 역습 특화" },
            new() { CandidateId = 9,  Name = "5-3-2 빅매치 저블록 역습", TacticFileName = "532_lowblock.fmf", LineupNote = "3CB + 빠른 투톱 카운터" },
            new() { CandidateId = 10, Name = "4-3-3 폴스나인 (점유 지배)", TacticFileName = "433_f9_control.fmf", LineupNote = "이강인 F9 + 인사이드 포워드" },
            new() { CandidateId = 11, Name = "4-2-4 초공격적 압박", TacticFileName = "424_allout.fmf", LineupNote = "4공격수 하이프레스 (고변동)" },
            new() { CandidateId = 12, Name = "4-1-4-1 안정 밸런스형", TacticFileName = "4141_balanced.fmf", LineupNote = "앵커맨 수비 보호 극대화" },
        ];
    }

    /// <summary>
    /// Executes the 3-round Successive Halving schedule (12x3 -> 6x5 -> 2x10 = 86 total games instead of 216!).
    /// Accepts a trial runner delegate so it works seamlessly with both the live FM24 UI Automation Runner
    /// and the built-in Monte Carlo dry-run simulator.
    /// </summary>
    public async Task<List<SimulationCandidate>> RunSuccessiveHalvingAsync(
        List<SimulationCandidate> candidates,
        PositionWeightGroup weightGroup,
        double lambda,
        Func<SimulationCandidate, int, CancellationToken, Task<SimulationTrialSample>> trialRunner,
        Action<string>? onProgress = null,
        CancellationToken ct = default)
    {
        // Round 1: All 12 candidates x 3 games -> eliminate bottom 50% (keep top 6)
        onProgress?.Invoke("[Round 1/3] 후보 12개 각 3경기 시뮬레이션 시작 (총 36경기)...");
        foreach (var cand in candidates)
        {
            for (int g = 1; g <= 3; g++)
            {
                ct.ThrowIfCancellationRequested();
                cand.Trials.Add(await trialRunner(cand, g, ct));
            }
            EvaluateCandidate(cand, weightGroup, lambda);
        }

        var r1Ranked = candidates.OrderByDescending(c => c.FinalScore).ToList();
        int keepR1 = Math.Max(2, r1Ranked.Count / 2); // 6
        foreach (var dropped in r1Ranked.Skip(keepR1))
            dropped.EliminatedAtRound = 1;

        var r2Pool = r1Ranked.Take(keepR1).ToList();
        onProgress?.Invoke($"[Round 1 완료] 상위 {r2Pool.Count}개 생존 (1위: {r2Pool[0].Name} {r2Pool[0].FinalScore:0.0}점). Round 2 시작...");

        // Round 2: Top 6 candidates x 5 additional games (total 8) -> keep top 2
        foreach (var cand in r2Pool)
        {
            for (int g = 4; g <= 8; g++)
            {
                ct.ThrowIfCancellationRequested();
                cand.Trials.Add(await trialRunner(cand, g, ct));
            }
            EvaluateCandidate(cand, weightGroup, lambda);
        }

        var r2Ranked = r2Pool.OrderByDescending(c => c.FinalScore).ToList();
        int keepR2 = Math.Min(2, r2Ranked.Count);
        foreach (var dropped in r2Ranked.Skip(keepR2))
            dropped.EliminatedAtRound = 2;

        var r3Pool = r2Ranked.Take(keepR2).ToList();
        onProgress?.Invoke($"[Round 2 완료] 최종 2강 확정 ({r3Pool[0].Name} vs {r3Pool[^1].Name}). 최종 10경기 검증 시작...");

        // Round 3: Final 2 candidates x 10 additional games (total 18)
        foreach (var cand in r3Pool)
        {
            for (int g = 9; g <= 18; g++)
            {
                ct.ThrowIfCancellationRequested();
                cand.Trials.Add(await trialRunner(cand, g, ct));
            }
            EvaluateCandidate(cand, weightGroup, lambda);
        }

        var finalRanked = candidates
            .OrderBy(c => c.EliminatedAtRound == 0 ? 0 : (c.EliminatedAtRound == 2 ? 1 : 2))
            .ThenByDescending(c => c.FinalScore)
            .ToList();

        onProgress?.Invoke($"[실험 완료] 최종 1위: {finalRanked[0].Name} (점수 {finalRanked[0].FinalScore:0.00}, 평균 xG {finalRanked[0].XgPairText}, 변동성 σ={finalRanked[0].StdXGD:0.00})");
        return finalRanked;
    }

    /// <summary>
    /// Built-in realistic Monte Carlo dry-run generator for instant testing when FM24 is closed.
    /// </summary>
    public static Func<SimulationCandidate, int, CancellationToken, Task<SimulationTrialSample>> CreateDryRunTrialRunner(int seed = 42)
    {
        var rng = new Random(seed);
        // Assign deterministic tactical quality profiles so strong stable tactics win consistently
        var profileCache = new Dictionary<int, (double BaseMyXg, double BaseOppXg, double Variance, double BaseRat)>();

        return (cand, _, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            if (!profileCache.TryGetValue(cand.CandidateId, out var prof))
            {
                prof = cand.CandidateId switch
                {
                    1  => (2.15, 0.82, 0.28, 7.45), // Stable high-xG low-xGA winner
                    2  => (2.25, 1.15, 0.52, 7.35), // High xG but slightly more volatile
                    3  => (1.85, 0.95, 0.35, 7.20),
                    4  => (1.98, 1.05, 0.40, 7.30),
                    5  => (1.75, 0.72, 0.25, 7.28), // Very solid defensive 3-5-2
                    6  => (1.92, 1.10, 0.45, 7.18),
                    11 => (2.40, 1.85, 0.95, 7.10), // 4-2-4 glass cannon -> penalized heavily by std_xGD!
                    _  => (1.20 + (cand.CandidateId % 4) * 0.18, 1.15 + (cand.CandidateId % 3) * 0.15, 0.48, 6.85)
                };
                profileCache[cand.CandidateId] = prof;
            }

            double Noise() => (rng.NextDouble() * 2.0 - 1.0) * prof.Variance;
            double myXg = Math.Max(0.15, Math.Round(prof.BaseMyXg + Noise(), 2));
            double oppXg = Math.Max(0.10, Math.Round(prof.BaseOppXg + Noise(), 2));
            int myGoals = Math.Max(0, (int)Math.Round(myXg + (rng.NextDouble() - 0.5) * 1.1));
            int oppGoals = Math.Max(0, (int)Math.Round(oppXg + (rng.NextDouble() - 0.5) * 1.1));
            double rating = Math.Clamp(Math.Round(prof.BaseRat + (myGoals - oppGoals) * 0.18 + (rng.NextDouble() - 0.5) * 0.4, 1), 5.8, 9.2);

            return Task.FromResult(new SimulationTrialSample
            {
                MyGoals = myGoals,
                OppGoals = oppGoals,
                MyXG = myXg,
                OppXG = oppXg,
                TargetPlayerRating = rating,
                TargetPlayerMinutes = 90
            });
        };
    }
}
