"""
Formation-Agnostic Real-Time Match Simulator (다중 포메이션 & 벤치·지침 시뮬레이터)
Supports arbitrary formation matchups (4-3-3, 3-5-2, 4-4-2, 4-2-3-1, 5-3-2) with full positional slots,
footedness, bench players, active team instructions, and live telemetry (xG, shots, pass accuracy).
"""
from __future__ import annotations
import copy
from typing import Dict, List
from app.models.match_state import (
    ActiveInstructions,
    MatchSnapshot,
    MatchStats,
    PlayerAttributes,
    PlayerState,
    TeamTacticalState,
)


def _make_attrs(**overrides: float) -> PlayerAttributes:
    defaults = dict(
        pace=13.0, acceleration=13.0, agility=13.0, balance=13.0,
        jumping_reach=12.0, strength=12.0, stamina=14.0,
        dribbling=12.0, first_touch=13.0, passing=13.0, crossing=12.0,
        tackling=12.0, marking=12.0, heading=12.0, flair=12.0,
        off_the_ball=13.0, positioning=12.0, anticipation=13.0,
        decisions=13.0, composure=13.0, concentration=12.0,
        aggression=13.0, bravery=13.0,
    )
    defaults.update(overrides)
    return PlayerAttributes(**defaults)


def _build_my_bench() -> List[PlayerState]:
    return [
        PlayerState(
            player_id=191, name="양민혁", shirt_number=27, slot="AMR",
            role_name="윙어 (공격)", preferred_foot="RIGHT", condition=100.0,
            base_attrs=_make_attrs(
                pace=17, acceleration=17, agility=17, dribbling=16, flair=16, off_the_ball=15
            ),
        ),
        PlayerState(
            player_id=192, name="김진수", shirt_number=22, slot="DL",
            role_name="풀백 (지원)", preferred_foot="LEFT", condition=100.0,
            base_attrs=_make_attrs(
                pace=15, acceleration=15, stamina=16, tackling=14, crossing=15, positioning=14
            ),
        ),
    ]


def build_my_team_by_formation(formation: str = "4-3-3") -> TeamTacticalState:
    """Builds our team dynamically in 4-3-3, 3-5-2, 4-4-2, or 4-2-3-1 without hardcoding one shape."""
    common_gk = PlayerState(
        player_id=100, name="조현우", shirt_number=1, slot="GK",
        role_name="스위퍼 키퍼", preferred_foot="RIGHT", condition=92.0,
        base_attrs=_make_attrs(agility=15, anticipation=15, positioning=15),
    )
    lcb = PlayerState(
        player_id=111, name="김민재", shirt_number=4, slot="DC_L",
        role_name="공격형 수비수", preferred_foot="RIGHT", condition=82.0,
        base_attrs=_make_attrs(pace=16, acceleration=15, jumping_reach=16, strength=17, tackling=16, marking=16),
    )
    rcb = PlayerState(
        player_id=112, name="조유민", shirt_number=5, slot="DC_R",
        role_name="중앙 수비수", preferred_foot="RIGHT", condition=80.0,
        base_attrs=_make_attrs(pace=14, acceleration=14, jumping_reach=15, strength=15, tackling=14, marking=14),
    )
    dl = PlayerState(
        player_id=113, name="설영우", shirt_number=3, slot="DL",
        role_name="풀백 (지원)", preferred_foot="RIGHT", condition=66.0, is_booked=True, match_rating=6.3,
        base_attrs=_make_attrs(pace=14, acceleration=14, stamina=15, tackling=13, crossing=13),
    )
    dr = PlayerState(
        player_id=114, name="황문기", shirt_number=2, slot="DR",
        role_name="윙백 (지원)", preferred_foot="RIGHT", condition=79.0,
        base_attrs=_make_attrs(pace=14, acceleration=15, stamina=15, crossing=14, tackling=13),
    )
    lee_ki = PlayerState(
        player_id=101, name="이강인", shirt_number=19, slot="AMR",
        role_name="인버티드 윙어 (공격)", preferred_foot="LEFT", condition=86.0, match_rating=7.4,
        base_attrs=_make_attrs(
            pace=15, acceleration=16, agility=18, balance=17,
            dribbling=18, flair=18, first_touch=17, passing=17, crossing=16,
            off_the_ball=16, anticipation=16, decisions=15, jumping_reach=8, heading=8
        ),
    )
    son = PlayerState(
        player_id=102, name="손흥민", shirt_number=7, slot="AML",
        role_name="인사이드 포워드 (공격)", preferred_foot="RIGHT", condition=84.0, match_rating=7.5,
        base_attrs=_make_attrs(
            pace=17, acceleration=17, agility=16, balance=15,
            dribbling=16, flair=16, first_touch=16, off_the_ball=18,
            anticipation=17, composure=17, jumping_reach=12, heading=12
        ),
    )
    oh = PlayerState(
        player_id=103, name="오현규", shirt_number=9, slot="ST_C",
        role_name="전진형 포워드 (공격)", preferred_foot="RIGHT", condition=85.0, match_rating=7.1,
        base_attrs=_make_attrs(
            pace=15, acceleration=16, agility=15, balance=16,
            jumping_reach=14, strength=16, heading=14, bravery=16,
            dribbling=14, off_the_ball=16, anticipation=15
        ),
    )
    lee_js = PlayerState(
        player_id=104, name="이재성", shirt_number=10, slot="AMC",
        role_name="공격형 미드필더 (지원)", preferred_foot="LEFT", condition=82.0, match_rating=7.2,
        base_attrs=_make_attrs(
            pace=13, acceleration=14, agility=15, balance=15,
            passing=15, first_touch=16, off_the_ball=17, anticipation=17, decisions=16, stamina=18
        ),
    )
    hwang_ib = PlayerState(
        player_id=105, name="황인범", shirt_number=6, slot="MC_L",
        role_name="딥라잉 플레이메이커", preferred_foot="RIGHT", condition=81.0,
        base_attrs=_make_attrs(passing=16, first_touch=15, decisions=15, stamina=16, composure=15),
    )
    park_yu = PlayerState(
        player_id=106, name="박용우", shirt_number=8, slot="DM_C",
        role_name="앵커맨 (방어)", preferred_foot="RIGHT", condition=80.0,
        base_attrs=_make_attrs(tackling=14, positioning=15, strength=15, passing=13),
    )

    if formation == "3-5-2":
        ccb = PlayerState(
            player_id=115, name="권경원", shirt_number=20, slot="DC_C",
            role_name="중앙 수비수", preferred_foot="LEFT", condition=81.0,
            base_attrs=_make_attrs(jumping_reach=16, heading=15, strength=16, tackling=14, positioning=14),
        )
        wbl = copy.deepcopy(dl); wbl.slot = "WBL"; wbl.role_name = "완성형 윙백"
        wbr = copy.deepcopy(dr); wbr.slot = "WBR"; wbr.role_name = "완성형 윙백"
        mcr = copy.deepcopy(lee_js); mcr.slot = "MC_R"; mcr.role_name = "메짤라 (공격)"
        stl = copy.deepcopy(son); stl.slot = "ST_L"; stl.role_name = "전진형 포워드"
        str_ = copy.deepcopy(oh); str_.slot = "ST_R"; str_.role_name = "타겟 포워드"
        players = [common_gk, lcb, ccb, rcb, wbl, wbr, park_yu, hwang_ib, mcr, stl, str_]
    elif formation == "4-4-2":
        ml = copy.deepcopy(son); ml.slot = "ML"; ml.role_name = "인버티드 윙어"
        mr = copy.deepcopy(lee_ki); mr.slot = "MR"; mr.role_name = "인버티드 윙어"
        mcr = copy.deepcopy(lee_js); mcr.slot = "MC_R"; mcr.role_name = "박스 투 박스"
        stl = copy.deepcopy(oh); stl.slot = "ST_L"; stl.role_name = "전진형 포워드"
        str_ = PlayerState(
            player_id=107, name="주민규", shirt_number=18, slot="ST_R",
            role_name="딥라잉 포워드", preferred_foot="RIGHT", condition=79.0,
            base_attrs=_make_attrs(strength=16, jumping_reach=15, heading=15, composure=15, off_the_ball=15),
        )
        players = [common_gk, dl, lcb, rcb, dr, ml, hwang_ib, mcr, mr, stl, str_]
    elif formation == "4-2-3-1":
        dmr = copy.deepcopy(hwang_ib); dmr.slot = "DM_R"
        players = [common_gk, dl, lcb, rcb, dr, park_yu, dmr, son, lee_js, lee_ki, oh]
    else:  # Default 4-3-3
        mcr = copy.deepcopy(lee_js); mcr.slot = "MC_R"; mcr.role_name = "메짤라 (공격)"
        players = [common_gk, dl, lcb, rcb, dr, park_yu, hwang_ib, mcr, son, lee_ki, oh]

    return TeamTacticalState(
        team_name="FC 서울 (우리 팀)",
        formation=formation,
        mentality=4,
        defensive_line=4,
        pressing_intensity=4,
        defensive_width=3,
        active_instructions=ActiveInstructions(play_out_of_defence=True, passing_directness="SHORTER"),
        players=players,
        bench=_build_my_bench(),
    )


def _opp_442_high_press() -> TeamTacticalState:
    return TeamTacticalState(
        team_name="레알 마드리드 B",
        formation="4-4-2 High Press",
        mentality=4, defensive_line=5, pressing_intensity=4, defensive_width=2,
        players=[
            PlayerState(
                player_id=201, name="M. 구티에레스", shirt_number=3, slot="DL",
                role_name="완성형 윙백", preferred_foot="LEFT", condition=64.0, is_booked=True,
                base_attrs=_make_attrs(pace=14, acceleration=14, agility=13, tackling=11, marking=10, positioning=10, concentration=10),
            ),
            PlayerState(
                player_id=202, name="D. 카르바할", shirt_number=2, slot="DR",
                role_name="풀백 (지원)", preferred_foot="RIGHT", condition=78.0,
                base_attrs=_make_attrs(pace=14, acceleration=14, agility=14, tackling=15, marking=14, positioning=15),
            ),
            PlayerState(
                player_id=203, name="N. 코바치", shirt_number=4, slot="DC_L",
                role_name="중앙 수비수", preferred_foot="LEFT", condition=73.0,
                base_attrs=_make_attrs(
                    pace=11, acceleration=10, agility=9, jumping_reach=17, heading=17, strength=17,
                    tackling=14, marking=14, composure=9, first_touch=9, decisions=10, passing=10
                ),
            ),
            PlayerState(
                player_id=204, name="R. 아센시오", shirt_number=5, slot="DC_R",
                role_name="중앙 수비수", preferred_foot="RIGHT", condition=76.0,
                base_attrs=_make_attrs(pace=12, acceleration=11, agility=10, jumping_reach=16, heading=16, strength=16, tackling=14),
            ),
            PlayerState(
                player_id=205, name="M. 마르틴", shirt_number=6, slot="MC_L",
                role_name="볼 위닝 미드필더", preferred_foot="RIGHT", condition=74.0,
                base_attrs=_make_attrs(tackling=15, marking=14, positioning=14),
            ),
            PlayerState(
                player_id=206, name="C. 도토르", shirt_number=8, slot="MC_R",
                role_name="중앙 미드필더", preferred_foot="RIGHT", condition=75.0,
                base_attrs=_make_attrs(passing=14, stamina=15, tackling=12),
            ),
            PlayerState(
                player_id=207, name="N. 파스", shirt_number=10, slot="MR",
                role_name="인버티드 윙어", preferred_foot="LEFT", condition=79.0,
                base_attrs=_make_attrs(pace=14, dribbling=15, flair=15),
            ),
            PlayerState(
                player_id=208, name="G. 가르시아", shirt_number=11, slot="ML",
                role_name="윙어", preferred_foot="RIGHT", condition=77.0,
                base_attrs=_make_attrs(pace=15, crossing=14),
            ),
            PlayerState(
                player_id=209, name="알바로", shirt_number=9, slot="ST_L",
                role_name="타겟 포워드", preferred_foot="LEFT", condition=78.0,
                base_attrs=_make_attrs(jumping_reach=16, heading=15, strength=16),
            ),
            PlayerState(
                player_id=210, name="엔드리키", shirt_number=16, slot="ST_R",
                role_name="전진형 포워드", preferred_foot="LEFT", condition=81.0,
                base_attrs=_make_attrs(pace=16, acceleration=17, dribbling=15),
            ),
        ],
    )


def _opp_532_low_block() -> TeamTacticalState:
    return TeamTacticalState(
        team_name="아틀레티코 마드리드",
        formation="5-3-2 Low Block",
        mentality=2, defensive_line=2, pressing_intensity=2, defensive_width=1,
        players=[
            PlayerState(
                player_id=301, name="S. 리노", shirt_number=12, slot="WBL",
                role_name="윙백 (지원)", preferred_foot="RIGHT", condition=61.0,
                base_attrs=_make_attrs(pace=15, acceleration=15, agility=14, tackling=10, marking=9, positioning=9),
            ),
            PlayerState(
                player_id=302, name="N. 몰리나", shirt_number=16, slot="WBR",
                role_name="윙백 (지원)", preferred_foot="RIGHT", condition=63.0, is_booked=True,
                base_attrs=_make_attrs(pace=15, acceleration=15, agility=13, tackling=11, marking=10, positioning=10),
            ),
            PlayerState(
                player_id=303, name="J. 히메네스", shirt_number=2, slot="DC_C",
                role_name="중앙 수비수", preferred_foot="RIGHT", condition=81.0,
                base_attrs=_make_attrs(jumping_reach=16, heading=17, strength=17, tackling=16, marking=16, positioning=16),
            ),
            PlayerState(
                player_id=304, name="R. 르노르망", shirt_number=24, slot="DC_L",
                role_name="중앙 수비수", preferred_foot="RIGHT", condition=80.0,
                base_attrs=_make_attrs(jumping_reach=16, heading=16, strength=16, tackling=15, marking=16, positioning=16),
            ),
            PlayerState(
                player_id=305, name="A. 비첼", shirt_number=20, slot="DC_R",
                role_name="리베로", preferred_foot="RIGHT", condition=69.0,
                base_attrs=_make_attrs(pace=9, acceleration=9, agility=10, jumping_reach=15, tackling=14, positioning=16),
            ),
            PlayerState(
                player_id=306, name="코케", shirt_number=6, slot="DM_C",
                role_name="딥라잉 플레이메이커", preferred_foot="RIGHT", condition=76.0,
                base_attrs=_make_attrs(passing=16, positioning=15, decisions=16),
            ),
            PlayerState(
                player_id=307, name="R. 데폴", shirt_number=5, slot="MC_R",
                role_name="박스 투 박스", preferred_foot="RIGHT", condition=74.0,
                base_attrs=_make_attrs(stamina=16, passing=15, tackling=13),
            ),
            PlayerState(
                player_id=308, name="C. 갤러거", shirt_number=4, slot="MC_L",
                role_name="볼 위닝 미드필더", preferred_foot="RIGHT", condition=77.0,
                base_attrs=_make_attrs(stamina=17, tackling=14, aggression=16),
            ),
        ],
    )


def _opp_4231_press() -> TeamTacticalState:
    return TeamTacticalState(
        team_name="브라이튼 유스",
        formation="4-2-3-1 High Press",
        mentality=4, defensive_line=4, pressing_intensity=5, defensive_width=3,
        players=[
            PlayerState(
                player_id=401, name="V. 바르코", shirt_number=19, slot="DL",
                role_name="인버티드 윙백", preferred_foot="LEFT", condition=76.0,
                base_attrs=_make_attrs(pace=14, acceleration=15, jumping_reach=7, heading=7, strength=8, tackling=11),
            ),
            PlayerState(
                player_id=402, name="T. 램프티", shirt_number=2, slot="DR",
                role_name="윙백 (공격)", preferred_foot="RIGHT", condition=74.0,
                base_attrs=_make_attrs(pace=17, acceleration=18, jumping_reach=6, heading=6, strength=7, tackling=11),
            ),
            PlayerState(
                player_id=403, name="I. 마르티네스", shirt_number=4, slot="DC_L",
                role_name="공격형 수비수", preferred_foot="LEFT", condition=77.0,
                base_attrs=_make_attrs(jumping_reach=10, heading=11, strength=11, composure=8, first_touch=9, decisions=9, passing=9),
            ),
            PlayerState(
                player_id=404, name="J. 폴 헤케", shirt_number=5, slot="DC_R",
                role_name="중앙 수비수", preferred_foot="RIGHT", condition=79.0,
                base_attrs=_make_attrs(jumping_reach=11, heading=11, strength=12, composure=9, first_touch=10),
            ),
            PlayerState(
                player_id=405, name="C. 발레바", shirt_number=20, slot="DM_L",
                role_name="볼 위닝 미드필더", preferred_foot="LEFT", condition=79.0,
                base_attrs=_make_attrs(tackling=14, stamina=16, pace=15),
            ),
            PlayerState(
                player_id=406, name="M. 위퍼", shirt_number=27, slot="DM_R",
                role_name="수비형 미드필더", preferred_foot="RIGHT", condition=78.0,
                base_attrs=_make_attrs(tackling=14, positioning=14, jumping_reach=15),
            ),
        ],
    )


SCENARIOS: Dict[str, MatchSnapshot] = {
    # 시나리오 1: 우리 4-3-3 vs 상대 4-4-2 (중원 3v2 수적 우위 + 상대 풀백 방전)
    "high_line_tired_fb": MatchSnapshot(
        match_minute=68, home_score=1, away_score=1,
        data_source="SIMULATOR", scenario_id="high_line_tired_fb",
        stats=MatchStats(my_xg=1.24, opp_xg=0.88, my_shots=11, my_shots_on_target=5, opp_shots=7, opp_shots_on_target=3, my_possession=53.0, my_pass_accuracy=84.0),
        my_team=build_my_team_by_formation("4-3-3"),
        opponent_team=_opp_442_high_press(),
    ),
    # 시나리오 2: 우리 4-3-3 vs 상대 5-3-2 (측면 2v1 수적 우위 + 슈팅 난사 + 공간패스 켜진 실수)
    "low_block_central_congestion": MatchSnapshot(
        match_minute=74, home_score=0, away_score=0,
        data_source="SIMULATOR", scenario_id="low_block_central_congestion",
        stats=MatchStats(my_xg=0.78, opp_xg=0.31, my_shots=14, my_shots_on_target=3, opp_shots=3, opp_shots_on_target=1, my_possession=66.0, my_pass_accuracy=86.0),
        my_team=build_my_team_by_formation("4-3-3"),
        opponent_team=_opp_532_low_block(),
    ),
    # 시나리오 3: 우리 3-5-2 vs 상대 4-2-3-1 막판 리드 + 상대 초강력 압박(패스 성공률 72% 붕괴)
    "aerial_mismatch_press_trap": MatchSnapshot(
        match_minute=79, home_score=2, away_score=1,
        data_source="SIMULATOR", scenario_id="aerial_mismatch_press_trap",
        stats=MatchStats(my_xg=1.65, opp_xg=1.22, my_shots=12, my_shots_on_target=6, opp_shots=9, opp_shots_on_target=4, my_possession=46.0, my_pass_accuracy=72.0),
        my_team=build_my_team_by_formation("3-5-2"),
        opponent_team=_opp_4231_press(),
    ),
}
# Scenario 2 simulates user accidentally leaving "pass_into_space" ON against a low block
SCENARIOS["low_block_central_congestion"].my_team.active_instructions.pass_into_space = True


class LiveMatchSimulator:
    def __init__(self) -> None:
        self._current_scenario_id: str = "high_line_tired_fb"
        self._state: MatchSnapshot = copy.deepcopy(SCENARIOS[self._current_scenario_id])

    def get_snapshot(self) -> MatchSnapshot:
        return copy.deepcopy(self._state)

    def load_scenario(self, scenario_id: str) -> MatchSnapshot:
        if scenario_id in SCENARIOS:
            self._current_scenario_id = scenario_id
            self._state = copy.deepcopy(SCENARIOS[scenario_id])
        return self.get_snapshot()

    def set_my_formation(self, formation: str) -> MatchSnapshot:
        new_team = build_my_team_by_formation(formation)
        new_team.active_instructions = self._state.my_team.active_instructions
        self._state.my_team = new_team
        return self.get_snapshot()

    def apply_override(
        self,
        match_minute: int | None = None,
        home_score: int | None = None,
        away_score: int | None = None,
        my_formation: str | None = None,
        my_xg: float | None = None,
        opp_xg: float | None = None,
        my_shots: int | None = None,
        my_pass_accuracy: float | None = None,
        opp_defensive_line: int | None = None,
        opp_defensive_width: int | None = None,
        opp_dl_condition: float | None = None,
        opp_dl_booked: bool | None = None,
    ) -> MatchSnapshot:
        if my_formation is not None:
            self.set_my_formation(my_formation)
        if match_minute is not None:
            self._state.match_minute = max(1, min(120, match_minute))
        if home_score is not None:
            self._state.home_score = max(0, home_score)
        if away_score is not None:
            self._state.away_score = max(0, away_score)
        if my_xg is not None:
            self._state.stats.my_xg = max(0.0, my_xg)
        if opp_xg is not None:
            self._state.stats.opp_xg = max(0.0, opp_xg)
        if my_shots is not None:
            self._state.stats.my_shots = max(0, my_shots)
        if my_pass_accuracy is not None:
            self._state.stats.my_pass_accuracy = max(40.0, min(100.0, my_pass_accuracy))
        if opp_defensive_line is not None:
            self._state.opponent_team.defensive_line = max(1, min(5, opp_defensive_line))
        if opp_defensive_width is not None:
            self._state.opponent_team.defensive_width = max(1, min(5, opp_defensive_width))

        for p in self._state.opponent_team.players:
            if p.slot in ("DL", "WBL"):
                if opp_dl_condition is not None:
                    p.condition = max(10.0, min(100.0, opp_dl_condition))
                if opp_dl_booked is not None:
                    p.is_booked = opp_dl_booked
        return self.get_snapshot()
