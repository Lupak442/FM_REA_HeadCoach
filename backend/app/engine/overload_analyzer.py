"""
Module 2B: Formation-Agnostic Numerical Overload Analyzer (수적 우위 / 프리맨 분석 모듈)
Computes structural numerical advantages (2v1 flanks, 3v2 midfield, box overload)
purely from actual positional slots regardless of whether teams play 4-3-3, 3-5-2, 4-4-2, 4-2-3-1, etc.
"""
from __future__ import annotations
from typing import List, Sequence
from app.models.match_state import NumericalOverload, PlayerState, TeamTacticalState

LEFT_SLOTS = {"DL", "WBL", "ML", "AML"}
RIGHT_SLOTS = {"DR", "WBR", "MR", "AMR"}
MID_SLOTS = {"DM_L", "DM_C", "DM_R", "MC_L", "MC_C", "MC_R", "AMC"}
STRIKER_SLOTS = {"ST_L", "ST_C", "ST_R"}
CB_SLOTS = {"DC_L", "DC_C", "DC_R"}


def _count_slots(players: Sequence[PlayerState], slot_set: set[str]) -> int:
    return sum(1 for p in players if p.slot in slot_set)


def analyze_numerical_overloads(
    my_team: TeamTacticalState,
    opp_team: TeamTacticalState,
) -> List[NumericalOverload]:
    my_p = my_team.players
    opp_p = opp_team.players

    # 1. Left Wing (Our Left vs Opponent Right)
    my_left = _count_slots(my_p, LEFT_SLOTS)
    opp_right = _count_slots(opp_p, RIGHT_SLOTS)
    diff_left = my_left - opp_right
    if diff_left >= 1:
        hint_left = f"좌측 {my_left} vs {opp_right} (+{diff_left}) 측면 2:1 오버로드 가능"
    elif diff_left <= -1:
        hint_left = f"좌측 {my_left} vs {opp_right} ({diff_left}) 수적 열세 — 커버 필요"
    else:
        hint_left = f"좌측 {my_left} vs {opp_right} 동수 대치"

    # 2. Right Wing (Our Right vs Opponent Left)
    my_right = _count_slots(my_p, RIGHT_SLOTS)
    opp_left = _count_slots(opp_p, LEFT_SLOTS)
    diff_right = my_right - opp_left
    if diff_right >= 1:
        hint_right = f"우측 {my_right} vs {opp_left} (+{diff_right}) 측면 2:1 오버로드 가능"
    elif diff_right <= -1:
        hint_right = f"우측 {my_right} vs {opp_left} ({diff_right}) 수적 열세 — 커버 필요"
    else:
        hint_right = f"우측 {my_right} vs {opp_left} 동수 대치"

    # 3. Midfield Core (DM + MC + AMC)
    my_mid = _count_slots(my_p, MID_SLOTS)
    opp_mid = _count_slots(opp_p, MID_SLOTS)
    diff_mid = my_mid - opp_mid
    if diff_mid >= 1:
        hint_mid = f"중원 {my_mid} vs {opp_mid} (+{diff_mid}) 프리맨 발생! 중앙 삼각 패스 우위"
    elif diff_mid <= -1:
        hint_mid = f"중원 {my_mid} vs {opp_mid} ({diff_mid}) 수적 열세 — 측면 우회 권장"
    else:
        hint_mid = f"중원 {my_mid} vs {opp_mid} 동수 경합"

    # 4. Front Box (Our Strikers + AMC vs Opponent CBs)
    my_box = _count_slots(my_p, STRIKER_SLOTS) + (1 if any(p.slot == "AMC" for p in my_p) else 0)
    opp_cbs = _count_slots(opp_p, CB_SLOTS)
    diff_box = my_box - opp_cbs
    if diff_box >= 1:
        hint_box = f"박스 침투 {my_box} vs 센터백 {opp_cbs} (+{diff_box}) 수비 커버 한계 돌파"
    elif diff_box == 0:
        hint_box = f"박스 침투 {my_box} vs 센터백 {opp_cbs} (1:1 고정 대치)"
    else:
        hint_box = f"박스 침투 {my_box} vs 센터백 {opp_cbs} (상대 3백/여유 수비)"

    return [
        NumericalOverload(
            sector_id="midfield_core",
            sector_name_kr="중원 코어 (DM/MC/AMC)",
            my_count=my_mid,
            opp_count=opp_mid,
            diff=diff_mid,
            free_man_hint=hint_mid,
        ),
        NumericalOverload(
            sector_id="right_wing",
            sector_name_kr="우측 측면 (DR/WBR/AMR)",
            my_count=my_right,
            opp_count=opp_left,
            diff=diff_right,
            free_man_hint=hint_right,
        ),
        NumericalOverload(
            sector_id="left_wing",
            sector_name_kr="좌측 측면 (DL/WBL/AML)",
            my_count=my_left,
            opp_count=opp_right,
            diff=diff_left,
            free_man_hint=hint_left,
        ),
        NumericalOverload(
            sector_id="front_box",
            sector_name_kr="전방 박스 (ST/AMC vs CB)",
            my_count=my_box,
            opp_count=opp_cbs,
            diff=diff_box,
            free_man_hint=hint_box,
        ),
    ]
