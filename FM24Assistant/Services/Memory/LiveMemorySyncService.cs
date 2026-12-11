using FM24Assistant.Models;

namespace FM24Assistant.Services.Memory;

public sealed class LiveMemoryStateEventArgs : EventArgs
{
    public bool IsAttached { get; init; }
    public string StatusBadge { get; init; } = string.Empty;
    public string DetailText { get; init; } = string.Empty;
    public int LiveMinute { get; init; }
    public int MyGoals { get; init; }
    public int OppGoals { get; init; }
    public double MyXG { get; init; }
    public double OppXG { get; init; }
}

public sealed class AutoCompletedMatchEventArgs : EventArgs
{
    public MatchRecord Match { get; init; } = new();
    public List<PlayerMatchStat> PlayerStats { get; init; } = [];
}

/// <summary>
/// Background 1.5s polling worker that automatically attaches to fm.exe,
/// streams live match state, and auto-persists completed matches without Ctrl+P.
/// </summary>
public sealed class LiveMemorySyncService : IDisposable
{
    private readonly FmMemoryEngine _memory;
    private readonly OffsetProfileService _offsetService;
    private FmOffsetProfile _profile;
    private CancellationTokenSource? _cts;

    private int _lastMinute;
    private int _lastHomeGoals;
    private int _lastAwayGoals;
    private double _lastHomeXg;
    private double _lastAwayXg;
    private bool _matchInProgress;

    public event EventHandler<LiveMemoryStateEventArgs>? StateUpdated;
    public event EventHandler<AutoCompletedMatchEventArgs>? MatchAutoCompleted;

    public bool IsRunning => _cts is not null && !_cts.IsCancellationRequested;
    public bool IsAttached => _memory.IsAttached;

    public LiveMemorySyncService(OffsetProfileService offsetService)
    {
        _offsetService = offsetService;
        _memory = new FmMemoryEngine();
        _profile = _offsetService.LoadOrCreateDefault();
    }

    public void ReloadProfile(FmOffsetProfile profile)
    {
        _profile = profile;
    }

    public void Start()
    {
        if (IsRunning) return;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    PollOnce();
                }
                catch
                {
                    // Never crash background loop on transient memory read failures
                }

                try
                {
                    await Task.Delay(1500, token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }, token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _memory.Detach();

        StateUpdated?.Invoke(this, new LiveMemoryStateEventArgs
        {
            IsAttached = false,
            StatusBadge = "○ 동기화 중지됨",
            DetailText = "실시간 메모리 자동 동기화가 꺼져 있습니다."
        });
    }

    private void PollOnce()
    {
        if (!_memory.IsAttached)
        {
            bool attached = _memory.TryAttach(_profile.ProcessName);
            if (!attached)
            {
                StateUpdated?.Invoke(this, new LiveMemoryStateEventArgs
                {
                    IsAttached = false,
                    StatusBadge = "○ FM24 대기 중",
                    DetailText = $"fm.exe 실행 시 자동 연결됩니다 (프로필: {_profile.BuildName})"
                });
                return;
            }
        }

        // Read live match pointer chains
        int minute = ReadChainInt("match_minute") ?? -1;
        int homeGoals = ReadChainInt("home_goals") ?? 0;
        int awayGoals = ReadChainInt("away_goals") ?? 0;
        double homeXg = Math.Round(ReadChainFloat("home_xg") ?? 0.0f, 2);
        double awayXg = Math.Round(ReadChainFloat("away_xg") ?? 0.0f, 2);

        bool validLiveClock = minute is >= 1 and <= 125;
        if (validLiveClock)
        {
            _matchInProgress = true;
            _lastMinute = minute;
            _lastHomeGoals = Math.Clamp(homeGoals, 0, 20);
            _lastAwayGoals = Math.Clamp(awayGoals, 0, 20);
            _lastHomeXg = Math.Clamp(homeXg, 0.0, 10.0);
            _lastAwayXg = Math.Clamp(awayXg, 0.0, 10.0);

            StateUpdated?.Invoke(this, new LiveMemoryStateEventArgs
            {
                IsAttached = true,
                StatusBadge = $"● 실시간 동기화 ({_memory.DetectedVersion})",
                DetailText = $"경기 진행 중 {minute}' | {_lastHomeGoals}:{_lastAwayGoals} (xG {_lastHomeXg:0.00}-{_lastAwayXg:0.00})",
                LiveMinute = _lastMinute,
                MyGoals = _lastHomeGoals,
                OppGoals = _lastAwayGoals,
                MyXG = _lastHomeXg,
                OppXG = _lastAwayXg
            });
        }
        else
        {
            // Detect transition from live match (>= 85') to post-match -> Auto-Save!
            if (_matchInProgress && _lastMinute >= 85)
            {
                _matchInProgress = false;
                MatchAutoCompleted?.Invoke(this, new AutoCompletedMatchEventArgs
                {
                    Match = new MatchRecord
                    {
                        MatchDate = DateTime.Now.ToString("yyyy-MM-dd"),
                        OpponentManagerName = "AutoSynced_Manager",
                        OpponentClub = "FM24 Live Opponent",
                        Venue = "Home",
                        MyFormation = "4-3-3",
                        MyMentality = "Positive",
                        MyGoals = _lastHomeGoals,
                        OppGoals = _lastAwayGoals,
                        MyXG = _lastHomeXg,
                        OppXG = _lastAwayXg,
                        MyPossession = 50.0,
                        Note = "실시간 메모리 자동 감지 저장"
                    }
                });
            }

            StateUpdated?.Invoke(this, new LiveMemoryStateEventArgs
            {
                IsAttached = true,
                StatusBadge = $"● FM24 연결됨 ({_memory.DetectedVersion})",
                DetailText = "게임 연결 완료 — 경기 시작 시 자동 추적 · 종료 시 DB 자동 저장 (오프셋 필요 시 .CT 불러오기)"
            });
        }
    }

    /// <summary>
    /// Simulates a live memory sync -> full-time auto-save pipeline when FM24 is closed.
    /// </summary>
    public async Task SimulateLiveAutoSyncCycleAsync()
    {
        StateUpdated?.Invoke(this, new LiveMemoryStateEventArgs
        {
            IsAttached = true,
            StatusBadge = "● 가상 실시간 동기화 중",
            DetailText = "메모리 스트림 시뮬레이션: 67' 1:2 (xG 2.18 - 0.85) 추적 중...",
            LiveMinute = 67,
            MyGoals = 1,
            OppGoals = 2,
            MyXG = 2.18,
            OppXG = 0.85
        });

        await Task.Delay(900);

        StateUpdated?.Invoke(this, new LiveMemoryStateEventArgs
        {
            IsAttached = true,
            StatusBadge = "● 풀타임 감지 → 자동 저장!",
            DetailText = "90' 종료 감지! Ctrl+P 없이 SQLite DB 자동 저장 & 사후 복기 실행 완료",
            LiveMinute = 90,
            MyGoals = 1,
            OppGoals = 2,
            MyXG = 2.34,
            OppXG = 0.91
        });

        MatchAutoCompleted?.Invoke(this, new AutoCompletedMatchEventArgs
        {
            Match = new MatchRecord
            {
                MatchDate = DateTime.Now.ToString("yyyy-MM-dd"),
                OpponentManagerName = "Mikel Arteta",
                OpponentClub = "Arsenal",
                Venue = "Away",
                MyFormation = "4-3-3",
                MyMentality = "Positive",
                MyGoals = 1,
                OppGoals = 2,
                MyXG = 2.34,
                OppXG = 0.91,
                MyPossession = 55.0,
                Note = "[메모리 자동 동기화] 풀타임 자동 저장 (xG 압도했으나 결정력 부진)"
            },
            PlayerStats =
            [
                new() { IsMyTeam = 1, PlayerName = "손흥민", Position = "AML", MinutesPlayed = 90, Rating = 7.8, Goals = 1, Assists = 0, XG = 0.72, TackleSuccessRate = 75 },
                new() { IsMyTeam = 1, PlayerName = "오현규", Position = "ST", MinutesPlayed = 90, Rating = 6.2, Goals = 0, Assists = 0, XG = 1.18, TackleSuccessRate = 50 },
                new() { IsMyTeam = 1, PlayerName = "이강인", Position = "AMR", MinutesPlayed = 90, Rating = 7.6, Goals = 0, Assists = 1, XG = 0.25, KeyPasses = 5, TackleSuccessRate = 80 },
                new() { IsMyTeam = 0, PlayerName = "Bukayo Saka", Position = "AMR", MinutesPlayed = 90, Rating = 7.9, Goals = 1, Assists = 1, XG = 0.45 },
                new() { IsMyTeam = 0, PlayerName = "Oleksandr Zinchenko", Position = "DL", MinutesPlayed = 84, Rating = 6.0, Goals = 0, Assists = 0, XG = 0.04 }
            ]
        });
    }

    private int? ReadChainInt(string key)
    {
        if (!_profile.PointerChains.TryGetValue(key, out var def)) return null;
        var addr = _memory.ResolvePointerChain(def.ParseBaseOffset(), def.ParseOffsets());
        return addr == IntPtr.Zero ? null : _memory.ReadInt32(addr);
    }

    private float? ReadChainFloat(string key)
    {
        if (!_profile.PointerChains.TryGetValue(key, out var def)) return null;
        var addr = _memory.ResolvePointerChain(def.ParseBaseOffset(), def.ParseOffsets());
        return addr == IntPtr.Zero ? null : _memory.ReadFloat(addr);
    }

    public void Dispose()
    {
        Stop();
        _memory.Dispose();
    }
}
