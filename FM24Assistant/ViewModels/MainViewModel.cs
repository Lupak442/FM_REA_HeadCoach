using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FM24Assistant.Data;
using FM24Assistant.Models;
using FM24Assistant.Services;
using FM24Assistant.Services.Memory;
using Microsoft.Win32;

namespace FM24Assistant.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly string _appDataDir;
    private readonly CareerProfileManager _profileManager;
    private MatchRepository _repo = null!;
    private ManagerBriefingAggregator _aggregator = null!;
    private readonly FmHtmlParser _parser;
    private readonly HtmlFolderWatcherService _watcher;
    private readonly GeminiBriefingService _geminiService;
    private readonly SquadDiagnosticService _squadService;
    private readonly BigMatchLabService _labService;
    private readonly FmWindowAutomationRunner _automationRunner;
    private readonly TacticalCoreAdvisorService _coreAdvisor;
    private readonly OffsetProfileService _offsetService;
    private readonly LiveMemorySyncService _liveSync;
    private CancellationTokenSource? _labCts;

    public ObservableCollection<string> CareerProfiles { get; } = [];
    public ObservableCollection<Manager> Managers { get; } = [];
    public ObservableCollection<MatchRecord> Matches { get; } = [];
    public ObservableCollection<PlayerMatchStat> SelectedMatchMyStats { get; } = [];
    public ObservableCollection<PlayerMatchStat> SelectedMatchOppStats { get; } = [];
    public ObservableCollection<PlayerMatchStat> PendingPlayerStats { get; } = [];

    // Phase 2 & 3 Collections
    public ObservableCollection<SquadPlayerRecord> SquadPlayers { get; } = [];
    public ObservableCollection<TraitConflictWarning> TraitConflicts { get; } = [];
    public ObservableCollection<SimulationCandidate> LabCandidates { get; } = [];

    public IReadOnlyList<string> Venues { get; } = ["Home", "Away", "Neutral"];
    public IReadOnlyList<string> Formations { get; } = ["4-3-3", "4-2-3-1", "3-5-2", "4-4-2", "5-3-2", "3-4-2-1"];
    public IReadOnlyList<string> Mentalities { get; } = ["Very Attacking", "Attacking", "Positive", "Balanced", "Cautious", "Defensive"];
    public IReadOnlyList<PositionWeightGroup> WeightGroups { get; } =
    [
        PositionWeightGroup.StWinger,
        PositionWeightGroup.AmcMc,
        PositionWeightGroup.DmFbWb,
        PositionWeightGroup.DcGk
    ];

    [ObservableProperty] private string _selectedCareerProfile = "Default_Career";
    [ObservableProperty] private string _newCareerName = string.Empty;
    [ObservableProperty] private string _watchFolderPath;
    [ObservableProperty] private bool _isWatching;
    [ObservableProperty] private string _statusMessage = "감시 폴더를 설정하고 FM24에서 Ctrl+P로 경기 HTML을 내보내세요.";

    [ObservableProperty] private Manager? _selectedManagerFilter;
    [ObservableProperty] private MatchRecord? _selectedMatch;

    // Dashboard KPIs
    [ObservableProperty] private int _totalMatches;
    [ObservableProperty] private string _winRateText = "0.0%";
    [ObservableProperty] private string _recordText = "0승 0무 0패";
    [ObservableProperty] private string _avgMyXgText = "0.00";
    [ObservableProperty] private string _avgOppXgText = "0.00";

    // Pending Import Form (Phase 1)
    [ObservableProperty] private string _pendingFileName = "감지된 HTML 없음";
    [ObservableProperty] private string _inputMatchDate = DateTime.Now.ToString("yyyy-MM-dd");
    [ObservableProperty] private string _inputOpponentManager = string.Empty;
    [ObservableProperty] private string _inputOpponentClub = string.Empty;
    [ObservableProperty] private string _inputVenue = "Home";
    [ObservableProperty] private string _inputMyFormation = "4-3-3";
    [ObservableProperty] private string _inputMyMentality = "Positive";
    [ObservableProperty] private int _inputMyGoals;
    [ObservableProperty] private int _inputOppGoals;
    [ObservableProperty] private double _inputMyXG;
    [ObservableProperty] private double _inputOppXG;
    [ObservableProperty] private double _inputMyPossession = 50.0;
    [ObservableProperty] private string _inputNote = string.Empty;
    [ObservableProperty] private int _pendingPlayerCount;

    // Phase 2: AI Assistant Briefing Properties
    [ObservableProperty] private string _geminiApiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY") ?? string.Empty;
    [ObservableProperty] private bool _isBriefingBusy;
    [ObservableProperty] private string _briefingTargetLabel = "좌측에서 상대 감독을 선택하세요";
    [ObservableProperty] private string _briefingSourceLabel = string.Empty;
    [ObservableProperty] private bool _showLowSampleWarning;
    [ObservableProperty] private string _lowSampleWarningText = string.Empty;
    [ObservableProperty] private string _briefingSummaryWhatWorked = "좌측 감독 목록에서 상대를 선택한 뒤 [AI 브리핑 생성]을 누르세요.";
    [ObservableProperty] private string _briefingOpponentStrengths = "-";
    [ObservableProperty] private string _briefingOpponentWeaknesses = "-";
    [ObservableProperty] private string _briefingNextMatchPlan = "-";
    [ObservableProperty] private string _compactJsonPreview = "{}";

    // Phase 2: Squad Meta & Trait Diagnostics Properties
    [ObservableProperty] private bool _ctxHighTempoGegenpress = true;
    [ObservableProperty] private bool _ctxShortPassWorkIntoBox = true;
    [ObservableProperty] private bool _ctxTackleHarderActive = true;
    [ObservableProperty] private bool _ctxHoldPositionOnDm = true;
    [ObservableProperty] private int _conflictCount;

    // Phase 3: Big-Match Lab Properties
    [ObservableProperty] private PositionWeightGroup _selectedWeightGroup = PositionWeightGroup.StWinger;
    [ObservableProperty] private double _labLambda = 6.5;
    [ObservableProperty] private bool _isLabRunning;
    [ObservableProperty] private string _labStatusText = "후보 12개 준비 완료 — Successive Halving (12×3 → 6×5 → 2×10 = 총 86경기)";
    [ObservableProperty] private string _labWinnerSummary = "시뮬레이션 실행 후 최종 우승 전술 조합이 표시됩니다.";

    // Core Advisor: League Comparison -> Optimal Tactic & Post-Match Loss Diagnosis
    [ObservableProperty] private int _leagueSize = 20;
    [ObservableProperty] private int _rankPace = 3;
    [ObservableProperty] private int _rankStamina = 5;
    [ObservableProperty] private int _rankPassing = 13;
    [ObservableProperty] private int _rankJumping = 4;
    [ObservableProperty] private int _rankDribbling = 6;
    [ObservableProperty] private int _rankDefPace = 14;
    [ObservableProperty] private OptimalTacticBlueprint _optimalTactic = new();
    [ObservableProperty] private PostMatchLossDiagnosis _selectedMatchDiagnosis = new()
    {
        VerdictTitle = "경기를 선택하면 패배/승리 원인과 다음 경기 보완점이 자동 진단됩니다.",
        RootCauseSummary = "좌측 누적 경기 기록에서 분석할 경기를 클릭해 주세요."
    };

    // Real-Time Memory Auto-Sync Properties
    [ObservableProperty] private bool _isMemorySyncRunning = true;
    [ObservableProperty] private bool _isFmAttached;
    [ObservableProperty] private string _memoryStatusBadge = "○ FM24 대기 중";
    [ObservableProperty] private string _memoryStatusDetail = "fm.exe 실행 시 자동 연결됩니다.";

    public MainViewModel()
    {
        _appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FM24Assistant");
        _profileManager = new CareerProfileManager(_appDataDir);

        _parser = new FmHtmlParser();
        _watcher = new HtmlFolderWatcherService();
        _geminiService = new GeminiBriefingService();
        _squadService = new SquadDiagnosticService();
        _labService = new BigMatchLabService();
        _automationRunner = new FmWindowAutomationRunner();
        _coreAdvisor = new TacticalCoreAdvisorService();
        _offsetService = new OffsetProfileService(_appDataDir);
        _liveSync = new LiveMemorySyncService(_offsetService);

        _liveSync.StateUpdated += (_, e) => RunOnUi(() =>
        {
            IsFmAttached = e.IsAttached;
            MemoryStatusBadge = e.StatusBadge;
            MemoryStatusDetail = e.DetailText;
        });

        _liveSync.MatchAutoCompleted += (_, e) => RunOnUi(() => HandleAutoCompletedMatch(e));

        RecalculateOptimalTactic();

        foreach (var prof in _profileManager.ListProfiles())
            CareerProfiles.Add(prof);

        _selectedCareerProfile = CareerProfiles[0];
        SwitchCareerDatabase(_selectedCareerProfile);

        foreach (var cand in _labService.CreateDefault12Candidates())
            LabCandidates.Add(cand);

        _watchFolderPath = Path.Combine(_appDataDir, "exports");
        Directory.CreateDirectory(_watchFolderPath);

        _watcher.HtmlFileDetected += OnHtmlFileDetected;
        _watcher.WatcherError += (_, err) =>
            RunOnUi(() => StatusMessage = $"감시 오류: {err}");

        RefreshAll();
        ToggleWatcher();
        _liveSync.Start();
        IsMemorySyncRunning = true;
    }

    private void HandleAutoCompletedMatch(AutoCompletedMatchEventArgs e)
    {
        try
        {
            var mgrName = string.IsNullOrWhiteSpace(e.Match.OpponentManagerName)
                ? "AutoSynced_Manager"
                : e.Match.OpponentManagerName;
            var mgrId = _repo.UpsertManager(mgrName, e.Match.OpponentClub);
            e.Match.OpponentManagerId = mgrId;

            var matchId = _repo.SaveMatchWithStats(e.Match, e.PlayerStats);
            RefreshAll();
            SelectedMatch = Matches.FirstOrDefault(m => m.MatchId == matchId);
            StatusMessage = $"[자동 동기화] 경기 #{matchId} ({mgrName} {e.Match.ScoreDisplay}) DB 자동 저장 & 사후 복기 완료!";
        }
        catch (Exception ex)
        {
            StatusMessage = $"자동 저장 오류: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ToggleMemorySync()
    {
        if (_liveSync.IsRunning)
        {
            _liveSync.Stop();
            IsMemorySyncRunning = false;
            StatusMessage = "실시간 메모리 자동 동기화가 중지되었습니다.";
        }
        else
        {
            _liveSync.Start();
            IsMemorySyncRunning = true;
            StatusMessage = "실시간 메모리 자동 동기화 가동 — fm.exe 자동 감지 중...";
        }
    }

    [RelayCommand]
    private void ImportCheatTable()
    {
        var dlg = new OpenFileDialog
        {
            Title = "FM24 Cheat Engine 테이블(.CT) 불러오기 (오프셋 자동 영점)",
            Filter = "Cheat Engine Table (*.ct)|*.ct|All Files (*.*)|*.*"
        };

        if (dlg.ShowDialog() == true)
        {
            try
            {
                var (profile, count) = _offsetService.ImportFromCheatTable(dlg.FileName);
                _liveSync.ReloadProfile(profile);
                StatusMessage = $".CT 오프셋 {count}개 자동 임포트 완료 ({profile.BuildName}) — 실시간 동기화에 즉시 반영됨!";
            }
            catch (Exception ex)
            {
                StatusMessage = $".CT 불러오기 실패: {ex.Message}";
            }
        }
    }

    [RelayCommand]
    private async Task TestLiveAutoSyncAsync()
    {
        StatusMessage = "가상 실시간 메모리 스트림 → 풀타임 자동 DB 저장 시뮬레이션 실행 중...";
        await _liveSync.SimulateLiveAutoSyncCycleAsync();
    }

    partial void OnSelectedCareerProfileChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        SwitchCareerDatabase(value);
        SelectedManagerFilter = null;
        SelectedMatch = null;
        SelectedMatchMyStats.Clear();
        SelectedMatchOppStats.Clear();
        RefreshAll();
        StatusMessage = $"커리어 프로필 전환됨: [{value}] (독립 SQLite DB 로드 완료)";
    }

    private void SwitchCareerDatabase(string profileName)
    {
        var dbPath = _profileManager.GetDatabasePath(profileName);
        var dbInit = new DatabaseInitializer(dbPath);
        dbInit.Initialize();
        _repo = new MatchRepository(dbInit);
        _aggregator = new ManagerBriefingAggregator(dbInit);
    }

    [RelayCommand]
    private void CreateCareerProfile()
    {
        if (string.IsNullOrWhiteSpace(NewCareerName))
        {
            StatusMessage = "새 커리어 이름을 입력해 주세요. (예: Tottenham_2026)";
            return;
        }

        var safeName = _profileManager.CreateProfile(NewCareerName);
        if (!CareerProfiles.Contains(safeName))
            CareerProfiles.Add(safeName);

        NewCareerName = string.Empty;
        SelectedCareerProfile = safeName;
    }

    partial void OnSelectedManagerFilterChanged(Manager? value)
    {
        RefreshMatchesAndSummary();
        if (value is not null)
        {
            BriefingTargetLabel = $"{value.Name} ({value.CurrentClub}) — 누적 {value.MatchCount}경기";
            try
            {
                var payload = _aggregator.BuildPayload(value.ManagerId);
                CompactJsonPreview = _aggregator.SerializeCompactJson(payload);
            }
            catch { CompactJsonPreview = "{}"; }
        }
        else
        {
            BriefingTargetLabel = "좌측에서 상대 감독을 선택하세요";
            CompactJsonPreview = "{}";
        }
    }

    partial void OnSelectedMatchChanged(MatchRecord? value)
    {
        SelectedMatchMyStats.Clear();
        SelectedMatchOppStats.Clear();
        if (value is null)
        {
            SelectedMatchDiagnosis = new PostMatchLossDiagnosis
            {
                VerdictTitle = "경기를 선택하면 패배/승리 원인과 다음 경기 보완점이 자동 진단됩니다.",
                RootCauseSummary = "누적 경기 기록에서 분석할 경기를 클릭해 주세요."
            };
            return;
        }

        var stats = _repo.GetPlayerStats(value.MatchId);
        foreach (var s in stats)
        {
            if (s.IsMyTeam == 1) SelectedMatchMyStats.Add(s);
            else SelectedMatchOppStats.Add(s);
        }

        SelectedMatchDiagnosis = _coreAdvisor.DiagnoseMatchOutcome(value, stats);
    }

    partial void OnLeagueSizeChanged(int value) => RecalculateOptimalTactic();
    partial void OnRankPaceChanged(int value) => RecalculateOptimalTactic();
    partial void OnRankStaminaChanged(int value) => RecalculateOptimalTactic();
    partial void OnRankPassingChanged(int value) => RecalculateOptimalTactic();
    partial void OnRankJumpingChanged(int value) => RecalculateOptimalTactic();
    partial void OnRankDribblingChanged(int value) => RecalculateOptimalTactic();
    partial void OnRankDefPaceChanged(int value) => RecalculateOptimalTactic();

    [RelayCommand]
    private void RecalculateOptimalTactic()
    {
        var profile = new LeagueComparisonProfile
        {
            LeagueSize = Math.Max(6, LeagueSize),
            PaceRank = Math.Clamp(RankPace, 1, Math.Max(6, LeagueSize)),
            StaminaWorkRateRank = Math.Clamp(RankStamina, 1, Math.Max(6, LeagueSize)),
            PassingVisionRank = Math.Clamp(RankPassing, 1, Math.Max(6, LeagueSize)),
            JumpingAerialRank = Math.Clamp(RankJumping, 1, Math.Max(6, LeagueSize)),
            DribblingTechRank = Math.Clamp(RankDribbling, 1, Math.Max(6, LeagueSize)),
            DefensePaceRank = Math.Clamp(RankDefPace, 1, Math.Max(6, LeagueSize))
        };
        OptimalTactic = _coreAdvisor.RecommendOptimalTactic(profile);
    }

    [RelayCommand]
    private void ImportComparisonHtml()
    {
        var dlg = new OpenFileDialog
        {
            Title = "FM24 [팀 보고서 -> 비교] Ctrl+P HTML 선택",
            Filter = "HTML Files (*.html;*.htm)|*.html;*.htm|All Files (*.*)|*.*",
            InitialDirectory = Directory.Exists(WatchFolderPath) ? WatchFolderPath : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };

        if (dlg.ShowDialog() == true)
        {
            var p = _coreAdvisor.ParseComparisonHtmlFile(dlg.FileName);
            LeagueSize = p.LeagueSize;
            RankPace = p.PaceRank;
            RankStamina = p.StaminaWorkRateRank;
            RankPassing = p.PassingVisionRank;
            RankJumping = p.JumpingAerialRank;
            RankDribbling = p.DribblingTechRank;
            RankDefPace = p.DefensePaceRank;
            RecalculateOptimalTactic();
            StatusMessage = $"팀 보고서 리그 비교 파싱 완료 → 추천 전술: {OptimalTactic.RecommendedStyle}";
        }
    }

    [RelayCommand]
    private void ApplyComparisonPreset(string presetKey)
    {
        switch (presetKey)
        {
            case "gegenpress":
                LeagueSize = 20; RankPace = 2; RankStamina = 1; RankPassing = 5; RankJumping = 6; RankDribbling = 3; RankDefPace = 4;
                break;
            case "counter":
                LeagueSize = 20; RankPace = 2; RankStamina = 7; RankPassing = 15; RankJumping = 3; RankDribbling = 6; RankDefPace = 16;
                break;
            case "possession":
                LeagueSize = 20; RankPace = 12; RankStamina = 14; RankPassing = 1; RankJumping = 15; RankDribbling = 2; RankDefPace = 11;
                break;
        }
        RecalculateOptimalTactic();
        StatusMessage = $"리그 비교 프리셋 적용 → 추천 전술: {OptimalTactic.RecommendedStyle}";
    }

    partial void OnCtxHighTempoGegenpressChanged(bool value) => RecomputeTraitConflicts();
    partial void OnCtxShortPassWorkIntoBoxChanged(bool value) => RecomputeTraitConflicts();
    partial void OnCtxTackleHarderActiveChanged(bool value) => RecomputeTraitConflicts();
    partial void OnCtxHoldPositionOnDmChanged(bool value) => RecomputeTraitConflicts();

    [RelayCommand]
    private void ToggleWatcher()
    {
        if (_watcher.IsWatching)
        {
            _watcher.Stop();
            IsWatching = false;
            StatusMessage = "폴더 자동 감시가 중지되었습니다.";
            return;
        }

        try
        {
            _watcher.Start(WatchFolderPath);
            IsWatching = true;
            StatusMessage = $"실시간 감시 중: {WatchFolderPath}";
        }
        catch (Exception ex)
        {
            IsWatching = false;
            StatusMessage = $"감시 시작 실패: {ex.Message}";
        }
    }

    [RelayCommand]
    private void BrowseWatchFolder()
    {
        var dlg = new OpenFolderDialog
        {
            Title = "FM24 Ctrl+P HTML 내보내기 감시 폴더 선택",
            InitialDirectory = Directory.Exists(WatchFolderPath) ? WatchFolderPath : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };

        if (dlg.ShowDialog() == true)
        {
            WatchFolderPath = dlg.FolderName;
            if (IsWatching)
            {
                _watcher.Start(WatchFolderPath);
                StatusMessage = $"감시 폴더 변경됨: {WatchFolderPath}";
            }
        }
    }

    [RelayCommand]
    private void ImportHtmlFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = "FM24 Ctrl+P 경기 결과 HTML 선택",
            Filter = "HTML Files (*.html;*.htm)|*.html;*.htm|All Files (*.*)|*.*",
            InitialDirectory = Directory.Exists(WatchFolderPath) ? WatchFolderPath : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };

        if (dlg.ShowDialog() == true)
            LoadParsedHtml(dlg.FileName);
    }

    [RelayCommand]
    private void GenerateSampleHtml()
    {
        try
        {
            var path = SampleHtmlGenerator.WriteSampleMatchHtml(WatchFolderPath);
            StatusMessage = $"샘플 경기 HTML 생성 완료: {Path.GetFileName(path)}";
            if (!IsWatching)
                LoadParsedHtml(path);
        }
        catch (Exception ex)
        {
            StatusMessage = $"샘플 생성 실패: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ClearManagerFilter() => SelectedManagerFilter = null;

    [RelayCommand]
    private void SavePendingMatch()
    {
        if (string.IsNullOrWhiteSpace(InputOpponentManager))
        {
            StatusMessage = "상대 감독 이름을 입력해 주세요. (감독 기준으로 맞대결 기록이 누적됩니다)";
            return;
        }

        try
        {
            var managerId = _repo.UpsertManager(InputOpponentManager, InputOpponentClub);
            var record = new MatchRecord
            {
                MatchDate = string.IsNullOrWhiteSpace(InputMatchDate) ? DateTime.Now.ToString("yyyy-MM-dd") : InputMatchDate.Trim(),
                OpponentManagerId = managerId,
                OpponentClub = InputOpponentClub.Trim(),
                Venue = InputVenue,
                MyFormation = InputMyFormation,
                MyMentality = InputMyMentality,
                MyGoals = InputMyGoals,
                OppGoals = InputOppGoals,
                MyXG = Math.Round(InputMyXG, 2),
                OppXG = Math.Round(InputOppXG, 2),
                MyPossession = Math.Round(InputMyPossession, 1),
                IsSimulation = 0,
                Note = InputNote.Trim()
            };

            var matchId = _repo.SaveMatchWithStats(record, PendingPlayerStats);
            StatusMessage = $"경기 #{matchId} 저장 완료 — {InputOpponentManager} ({InputOpponentClub}) {record.ScoreDisplay}, 선수 스탯 {PendingPlayerStats.Count}건 누적";

            PendingPlayerStats.Clear();
            PendingPlayerCount = 0;
            PendingFileName = "저장 완료 (다음 HTML 대기 중)";
            InputNote = string.Empty;

            RefreshAll();
            SelectedMatch = Matches.FirstOrDefault(m => m.MatchId == matchId);
        }
        catch (Exception ex)
        {
            StatusMessage = $"DB 저장 오류: {ex.Message}";
        }
    }

    [RelayCommand]
    private void DeleteSelectedMatch()
    {
        if (SelectedMatch is null) return;
        var id = SelectedMatch.MatchId;
        _repo.DeleteMatch(id);
        StatusMessage = $"경기 #{id} 기록이 삭제되었습니다.";
        RefreshAll();
    }

    // =========================================================================
    // Phase 2 Commands: AI Briefing & Squad Diagnostics
    // =========================================================================
    [RelayCommand]
    private async Task GenerateBriefingAsync()
    {
        var target = SelectedManagerFilter ?? Managers.FirstOrDefault();
        if (target is null)
        {
            StatusMessage = "브리핑을 생성할 상대 감독 기록이 없습니다. 먼저 경기를 저장해 주세요.";
            return;
        }

        if (SelectedManagerFilter is null)
            SelectedManagerFilter = target;

        IsBriefingBusy = true;
        StatusMessage = $"{target.Name} 감독 재대결 브리핑 집계 및 생성 중...";
        try
        {
            var payload = _aggregator.BuildPayload(target.ManagerId);
            var json = _aggregator.SerializeCompactJson(payload);
            CompactJsonPreview = json;

            var briefing = await _geminiService.GenerateBriefingAsync(payload, json, GeminiApiKey);
            ShowLowSampleWarning = briefing.IsLowSample;
            LowSampleWarningText = briefing.LowSampleWarning;
            BriefingSourceLabel = briefing.SourceLabel;
            BriefingSummaryWhatWorked = briefing.SummaryWhatWorked;
            BriefingOpponentStrengths = briefing.OpponentStrengths;
            BriefingOpponentWeaknesses = briefing.OpponentWeaknesses;
            BriefingNextMatchPlan = briefing.NextMatchGamePlan;

            StatusMessage = $"{target.Name} 감독 브리핑 생성 완료 ({briefing.SourceLabel})";
        }
        catch (Exception ex)
        {
            StatusMessage = $"브리핑 생성 오류: {ex.Message}";
        }
        finally
        {
            IsBriefingBusy = false;
        }
    }

    [RelayCommand]
    private void ImportSquadHtml()
    {
        var dlg = new OpenFileDialog
        {
            Title = "FM24 스쿼드 Ctrl+P HTML 선택",
            Filter = "HTML Files (*.html;*.htm)|*.html;*.htm|All Files (*.*)|*.*",
            InitialDirectory = Directory.Exists(WatchFolderPath) ? WatchFolderPath : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };

        if (dlg.ShowDialog() == true)
            LoadSquadDiagnostics(dlg.FileName);
    }

    [RelayCommand]
    private void GenerateSampleSquadHtml()
    {
        try
        {
            var path = SampleHtmlGenerator.WriteSampleSquadHtml(WatchFolderPath);
            LoadSquadDiagnostics(path);
        }
        catch (Exception ex)
        {
            StatusMessage = $"샘플 스쿼드 생성 실패: {ex.Message}";
        }
    }

    private void LoadSquadDiagnostics(string filePath)
    {
        var players = _squadService.ParseSquadHtmlFile(filePath);
        SquadPlayers.Clear();
        foreach (var p in players)
            SquadPlayers.Add(p);

        RecomputeTraitConflicts();
        StatusMessage = $"스쿼드 진단 완료: 선수 {SquadPlayers.Count}명 메타 스코어링, 선플 충돌 경고 {ConflictCount}건 감지";
    }

    private void RecomputeTraitConflicts()
    {
        var ctx = new TeamTacticalContext
        {
            HighTempoGegenpress = CtxHighTempoGegenpress,
            ShortPassWorkIntoBox = CtxShortPassWorkIntoBox,
            TackleHarderActive = CtxTackleHarderActive,
            HoldPositionOnDm = CtxHoldPositionOnDm
        };

        var warnings = _squadService.DetectTraitConflicts(SquadPlayers, ctx);
        TraitConflicts.Clear();
        foreach (var w in warnings)
            TraitConflicts.Add(w);

        ConflictCount = TraitConflicts.Count;
    }

    private void OnHtmlFileDetected(object? sender, string filePath)
    {
        // Ignore squad sample files in match watcher
        if (Path.GetFileName(filePath).StartsWith("FM24_Squad_", StringComparison.OrdinalIgnoreCase))
            return;

        RunOnUi(() => LoadParsedHtml(filePath));
    }

    private void LoadParsedHtml(string filePath)
    {
        try
        {
            var parsed = _parser.ParseFile(filePath);
            PendingFileName = Path.GetFileName(filePath);
            InputMatchDate = parsed.MatchDate;
            InputOpponentClub = parsed.OpponentClub;
            if (!string.IsNullOrWhiteSpace(parsed.OpponentManagerHint))
                InputOpponentManager = parsed.OpponentManagerHint;
            if (Venues.Contains(parsed.Venue))
                InputVenue = parsed.Venue;

            InputMyGoals = parsed.MyGoals;
            InputOppGoals = parsed.OppGoals;
            InputMyXG = parsed.MyXG;
            InputOppXG = parsed.OppXG;
            InputMyPossession = parsed.MyPossession;

            PendingPlayerStats.Clear();
            foreach (var stat in parsed.PlayerStats)
                PendingPlayerStats.Add(stat);
            PendingPlayerCount = PendingPlayerStats.Count;

            StatusMessage = parsed.Warnings.Count > 0
                ? $"파싱 완료(주의): {string.Join(" / ", parsed.Warnings)}"
                : $"자동 감지 및 파싱 완료: {PendingFileName} (선수 {PendingPlayerCount}명) — 감독 확인 후 저장하세요.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"HTML 파싱 실패: {ex.Message}";
        }
    }

    private void RefreshAll()
    {
        var prevManagerId = SelectedManagerFilter?.ManagerId;

        Managers.Clear();
        foreach (var mgr in _repo.GetManagers())
            Managers.Add(mgr);

        if (prevManagerId.HasValue)
            SelectedManagerFilter = Managers.FirstOrDefault(m => m.ManagerId == prevManagerId.Value);

        RefreshMatchesAndSummary();
    }

    private void RefreshMatchesAndSummary()
    {
        var filterId = SelectedManagerFilter?.ManagerId;

        Matches.Clear();
        foreach (var mt in _repo.GetMatches(filterId))
            Matches.Add(mt);

        var summary = _repo.GetSummary(filterId);
        TotalMatches = summary.TotalMatches;
        WinRateText = $"{summary.WinRate:0.0}%";
        RecordText = summary.RecordText;
        AvgMyXgText = $"{summary.AvgMyXG:0.00}";
        AvgOppXgText = $"{summary.AvgOppXG:0.00}";

        if (SelectedMatch is null && Matches.Count > 0)
            SelectedMatch = Matches[0];
    }

    private static void RunOnUi(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
            action();
        else
            dispatcher.Invoke(action);
    }

    // =========================================================================
    // Phase 3 Commands: Big-Match Tactical Lab (Successive Halving + UI Runner)
    // =========================================================================
    [RelayCommand]
    private void PinFmWindow()
    {
        _automationRunner.TryPinFmWindowTo1920x1080(out var msg);
        LabStatusText = msg;
        StatusMessage = msg;
    }

    [RelayCommand]
    private async Task RunDryRunLabAsync()
    {
        await ExecuteLabAsync(useLiveFmAutomation: false);
    }

    [RelayCommand]
    private async Task RunLiveAutomationLabAsync()
    {
        if (!_automationRunner.IsFm24Running())
        {
            LabStatusText = "FM24(fm.exe)가 실행 중이지 않습니다. 게임을 창 모드로 실행한 뒤 다시 시도하거나 [드라이런 테스트]를 사용하세요.";
            StatusMessage = LabStatusText;
            return;
        }
        await ExecuteLabAsync(useLiveFmAutomation: true);
    }

    [RelayCommand]
    private void StopLab()
    {
        _labCts?.Cancel();
        LabStatusText = "시뮬레이션 중단 요청됨...";
    }

    private async Task ExecuteLabAsync(bool useLiveFmAutomation)
    {
        if (IsLabRunning) return;
        IsLabRunning = true;
        _labCts = new CancellationTokenSource();

        try
        {
            var candidates = _labService.CreateDefault12Candidates();
            Func<SimulationCandidate, int, CancellationToken, Task<SimulationTrialSample>> runner =
                useLiveFmAutomation
                    ? (cand, _, ct) => _automationRunner.RunLiveUiTrialAsync(cand, _watcher, _parser, ct)
                    : BigMatchLabService.CreateDryRunTrialRunner(seed: Environment.TickCount);

            var ranked = await Task.Run(() => _labService.RunSuccessiveHalvingAsync(
                candidates,
                SelectedWeightGroup,
                LabLambda,
                runner,
                msg => RunOnUi(() => LabStatusText = msg),
                _labCts.Token));

            LabCandidates.Clear();
            foreach (var c in ranked)
                LabCandidates.Add(c);

            var winner = ranked[0];
            LabWinnerSummary = $"★ 최종 추천 전술: {winner.Name} ({winner.TacticFileName}) — 종합 {winner.FinalScore:0.00}점 | 평균 승점 {winner.AvgPoints:0.00} | 평균 xG {winner.XgPairText} | 안정성 σ={winner.StdXGD:0.00}";

            // Persist winner summary as IsSimulation = 1 (never pollutes real career stats)
            var batchId = $"LAB_{DateTime.Now:yyyyMMdd_HHmmss}";
            var mgrId = _repo.UpsertManager(
                string.IsNullOrWhiteSpace(InputOpponentManager) ? "BigMatch_Lab_Opponent" : InputOpponentManager,
                string.IsNullOrWhiteSpace(InputOpponentClub) ? "BigMatch Target" : InputOpponentClub);
            _repo.SaveMatchWithStats(
                new MatchRecord
                {
                    MatchDate = DateTime.Now.ToString("yyyy-MM-dd"),
                    OpponentManagerId = mgrId,
                    OpponentClub = string.IsNullOrWhiteSpace(InputOpponentClub) ? "BigMatch Target" : InputOpponentClub,
                    Venue = InputVenue,
                    MyFormation = winner.Name,
                    MyMentality = "Simulation",
                    MyGoals = (int)Math.Round(winner.AvgMyXG),
                    OppGoals = (int)Math.Round(winner.AvgOppXG),
                    MyXG = winner.AvgMyXG,
                    OppXG = winner.AvgOppXG,
                    MyPossession = 50.0,
                    IsSimulation = 1,
                    SimulationBatchId = batchId,
                    Note = $"Successive Halving 우승 ({winner.GamesPlayed}G, Score {winner.FinalScore:0.00})"
                },
                []);

            StatusMessage = $"빅매치 실험 완료 (Batch {batchId}) — 우승: {winner.Name} ({winner.FinalScore:0.00}점)";
        }
        catch (OperationCanceledException)
        {
            LabStatusText = "사용자에 의해 시뮬레이션이 안전하게 중단되었습니다.";
        }
        catch (Exception ex)
        {
            LabStatusText = $"실험 오류: {ex.Message}";
        }
        finally
        {
            IsLabRunning = false;
            _labCts?.Dispose();
            _labCts = null;
        }
    }

    public void Dispose()
    {
        _labCts?.Cancel();
        _liveSync.Dispose();
        _watcher.Dispose();
    }
}
