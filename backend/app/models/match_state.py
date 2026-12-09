"""
FM_REA_HeadCoach Data Models & Schemas
Defines player attributes, live match state, tactical configurations, and analysis output structures.
"""
from __future__ import annotations
from typing import Dict, List, Literal, Optional
from pydantic import BaseModel, Field


class PlayerAttributes(BaseModel):
    """FM 1~20 scale core attributes required for spatial & matchup calculations."""
    # Physical
    pace: float = Field(..., ge=1, le=20, description="주력 (Pace)")
    acceleration: float = Field(..., ge=1, le=20, description="순간속도 (Acceleration)")
    agility: float = Field(..., ge=1, le=20, description="민첩성 (Agility - 발목 회전/역동작 저항)")
    balance: float = Field(..., ge=1, le=20, description="균형감각 (Balance)")
    jumping_reach: float = Field(..., ge=1, le=20, description="점프거리 (Jumping Reach)")
    strength: float = Field(..., ge=1, le=20, description="몸싸움 (Strength)")
    stamina: float = Field(..., ge=1, le=20, description="지구력 (Stamina)")

    # Technical
    dribbling: float = Field(..., ge=1, le=20, description="드리블 (Dribbling)")
    first_touch: float = Field(..., ge=1, le=20, description="퍼스트터치 (First Touch)")
    passing: float = Field(..., ge=1, le=20, description="패스 (Passing)")
    crossing: float = Field(..., ge=1, le=20, description="크로스 (Crossing)")
    tackling: float = Field(..., ge=1, le=20, description="태클 (Tackling)")
    marking: float = Field(..., ge=1, le=20, description="일대일마크 (Marking)")
    heading: float = Field(..., ge=1, le=20, description="헤더 (Heading)")
    flair: float = Field(..., ge=1, le=20, description="개인기 (Flair)")

    # Mental
    off_the_ball: float = Field(..., ge=1, le=20, description="오프더볼 (Off The Ball)")
    positioning: float = Field(..., ge=1, le=20, description="수비 위치선정 (Positioning)")
    anticipation: float = Field(..., ge=1, le=20, description="예측력 (Anticipation)")
    decisions: float = Field(..., ge=1, le=20, description="판단력 (Decisions)")
    composure: float = Field(..., ge=1, le=20, description="침착성 (Composure)")
    concentration: float = Field(..., ge=1, le=20, description="집중력 (Concentration)")
    aggression: float = Field(..., ge=1, le=20, description="적극성 (Aggression)")
    bravery: float = Field(..., ge=1, le=20, description="대담성 (Bravery)")


PositionSlot = Literal[
    "GK",
    "DL", "DC_L", "DC_C", "DC_R", "DR",
    "WBL", "DM_L", "DM_C", "DM_R", "WBR",
    "ML", "MC_L", "MC_C", "MC_R", "MR",
    "AML", "AMC", "AMR",
    "ST_L", "ST_C", "ST_R",
]


Footedness = Literal["RIGHT", "LEFT", "BOTH"]


class PlayerState(BaseModel):
    """Live player state read from memory or simulator."""
    player_id: int
    name: str
    shirt_number: int
    slot: PositionSlot
    role_name: str = Field(..., description="예: 인버티드 윙어(공), 완성형 윙백(수)")
    preferred_foot: Footedness = Field(default="RIGHT", description="주발 (RIGHT / LEFT / BOTH)")
    condition: float = Field(..., ge=0.0, le=100.0, description="현재 체력 (%)")
    is_booked: bool = Field(default=False, description="옐로카드 보유 여부")
    match_rating: float = Field(default=6.8, ge=1.0, le=10.0, description="실시간 평점")
    face_url: Optional[str] = Field(default=None, description="FM 페이스팩 경로 또는 URL")
    base_attrs: PlayerAttributes
    effective_attrs: Optional[PlayerAttributes] = None
    stamina_decay_factor: float = Field(default=1.0, description="체력 감쇠 계수 gamma(C)")


class ActiveInstructions(BaseModel):
    """Currently toggled team instructions for Delta (ON/OFF) recommendations."""
    pass_into_space: bool = False
    work_ball_into_box: bool = False
    play_out_of_defence: bool = True
    overlap_left: bool = False
    overlap_right: bool = False
    focus_left: bool = False
    focus_right: bool = False
    focus_middle: bool = False
    cross_type: Literal["MIXED", "LOW", "FLOATED"] = "MIXED"
    passing_directness: Literal["SHORTER", "STANDARD", "DIRECT"] = "SHORTER"
    tempo: Literal["LOWER", "STANDARD", "HIGHER"] = "STANDARD"
    regroup_on_transition: bool = False
    counter_press: bool = True


class MatchStats(BaseModel):
    """Live match telemetry used to judge momentum, shot quality, and game state."""
    my_xg: float = Field(default=0.85, ge=0.0, description="우리 팀 기대 득점 (xG)")
    opp_xg: float = Field(default=0.72, ge=0.0, description="상대 팀 기대 득점 (xG)")
    my_shots: int = Field(default=9, ge=0, description="우리 팀 총 슈팅")
    my_shots_on_target: int = Field(default=4, ge=0, description="우리 팀 유효 슈팅")
    opp_shots: int = Field(default=7, ge=0, description="상대 팀 총 슈팅")
    opp_shots_on_target: int = Field(default=3, ge=0, description="상대 팀 유효 슈팅")
    my_possession: float = Field(default=52.0, ge=0.0, le=100.0, description="우리 팀 점유율 (%)")
    my_pass_accuracy: float = Field(default=84.0, ge=0.0, le=100.0, description="우리 팀 패스 성공률 (%)")


class TeamTacticalState(BaseModel):
    """Team formation and tactical slider settings (1~5 scale)."""
    team_name: str
    formation: str = Field(..., description="예: 4-3-3, 3-5-2, 4-4-2, 4-2-3-1, 5-3-2")
    mentality: int = Field(..., ge=1, le=5, description="1:매우수비적 ~ 5:매우공격적")
    defensive_line: int = Field(..., ge=1, le=5, description="1:매우낮음 ~ 5:매우높음")
    pressing_intensity: int = Field(..., ge=1, le=5, description="1:거의안함 ~ 5:매우강함")
    defensive_width: int = Field(..., ge=1, le=5, description="1:매우좁게(중앙밀집) ~ 5:매우넓게")
    active_instructions: ActiveInstructions = Field(default_factory=ActiveInstructions)
    players: List[PlayerState]
    bench: List[PlayerState] = Field(default_factory=list, description="벤치 교체 가능 선수 목록")


class MatchSnapshot(BaseModel):
    """Complete live match snapshot at a given tick."""
    match_minute: int = Field(..., ge=0, le=120)
    home_score: int = 0
    away_score: int = 0
    data_source: Literal["PYMEM_LIVE", "SIMULATOR"] = "SIMULATOR"
    scenario_id: str = "high_line_tired_fb"
    stats: MatchStats = Field(default_factory=MatchStats)
    my_team: TeamTacticalState
    opponent_team: TeamTacticalState


class ZoneVulnerability(BaseModel):
    """Spatial Vulnerability Score (SVS) for a pitch zone."""
    zone_id: Literal[
        "left_flank",
        "left_halfspace",
        "center_zone14",
        "right_halfspace",
        "right_flank",
        "behind_line",
    ]
    zone_name_kr: str
    svs_score: float = Field(..., ge=0.0, le=100.0, description="공간 취약도 점수 (0~100)")
    velocity_gap: float = Field(..., description="속도 우위 격차 (Delta V)")
    movement_gap: float = Field(..., description="오프더볼 vs 위치선정 격차 (Delta M)")
    agility_gap: float = Field(..., description="민첩성/발목 회전 격차 (Delta A)")
    tactical_multiplier: float = Field(..., description="전술 배율 (M_tactic)")
    status_label: Literal["CRITICAL_TARGET", "ADVANTAGE", "NEUTRAL", "AVOID"]
    summary: str


class MatchupPairResult(BaseModel):
    """1v1 matchup bleed-point analysis result."""
    pair_id: str
    zone_label: str
    attacker_name: str
    attacker_slot: str
    attacker_condition: float
    defender_name: str
    defender_slot: str
    defender_condition: float
    defender_booked: bool
    dribble_prob: float = Field(..., description="1:1 온더볼 돌파 기대 확률 (%)")
    aerial_prob: float = Field(..., description="공중볼/파포스트 경합 승률 (%)")
    press_trap_prob: float = Field(..., description="압박 시 턴오버 유발 확률 (%)")
    velocity_diff: float
    agility_diff: float
    is_bleed_point: bool
    bleed_reasons: List[str]


GamePhase = Literal["CHASE_GOAL", "BREAK_DEADLOCK", "PROTECT_LEAD", "LOCK_DOWN"]


class MatchContextSummary(BaseModel):
    """Interpreted game phase and momentum diagnosis."""
    game_phase: GamePhase
    phase_label_kr: str = Field(..., description="예: 막판 잠그기 / 추격전 / 균형 깨기")
    phase_strategy: str = Field(..., description="현재 국면의 최상위 원칙")
    xg_diff: float = Field(..., description="우리 xG - 상대 xG")
    my_shot_quality: float = Field(..., description="우리 슈팅당 xG (0.10 미만이면 난사 경고)")
    counter_threat_score: float = Field(..., ge=0.0, le=100.0, description="상대 역습 실점 위험도 (0~100)")


class NumericalOverload(BaseModel):
    """Formation-agnostic numerical superiority (Overload / Free Man) in a tactical sector."""
    sector_id: Literal["left_wing", "midfield_core", "right_wing", "front_box"]
    sector_name_kr: str
    my_count: int
    opp_count: int
    diff: int = Field(..., description="my_count - opp_count (+1 이상이면 수적 우위/프리맨)")
    free_man_hint: str = Field(..., description="예: 수비형 미드필더(DM) 프리맨 / 우측 2:1 오버로드")


class TacticalRecommendation(BaseModel):
    """Rule Engine output: ranked TOP 1~2 highest Net-EV FM instructions (TI / PI / OI / SUB)."""
    rule_id: str
    rank: int = Field(default=1, ge=1, le=5)
    priority: Literal["URGENT", "HIGH", "MEDIUM"]
    category: Literal[
        "TEAM_INSTRUCTION",
        "PLAYER_INSTRUCTION",
        "OPPOSITION_INSTRUCTION",
        "SUBSTITUTION",
        "GAME_MANAGEMENT",
    ]
    title: str
    action_badges: List[str] = Field(..., description="인게임에서 클릭할 핵심 지시 (ON/OFF/PI/OI/교체)")
    reasoning: str
    trigger_metric: str
    expected_gain: float = Field(default=0.0, description="기대 승률/득점 이득 점수")
    risk_penalty: float = Field(default=0.0, description="역습/밸런스 붕괴 리스크 감점")
    net_ev: float = Field(default=0.0, description="순기대값 (expected_gain - risk_penalty)")
    conflict_group: str = Field(default="general", description="상충 지침 그룹 (중복 추천 방지)")


class AvoidWarning(BaseModel):
    """Single crisp warning of what NOT to do right now."""
    title: str
    reason: str


class FullAnalysisResponse(BaseModel):
    """Complete payload broadcast to the frontend dashboard."""
    snapshot: MatchSnapshot
    context: MatchContextSummary
    overloads: List[NumericalOverload] = Field(default_factory=list)
    zones: List[ZoneVulnerability]
    primary_target_zone: ZoneVulnerability
    matchups: List[MatchupPairResult]
    bleed_alerts: List[MatchupPairResult]
    recommendations: List[TacticalRecommendation]
    avoid_warning: Optional[AvoidWarning] = None

