"""
Module 4: Net-EV Best-Move Tactical Decision Engine (경기 상황 + 순기대값 기반 최선의 수 엔진)
Evaluates live game phase (score, minute, xG, shot quality, counter threat),
scores candidate instructions by Net Expected Value (expected_gain - risk_penalty),
resolves conflicting instructions, and outputs ONLY the TOP 1~2 highest-impact moves
plus a single crisp "Avoid" warning.
"""
from __future__ import annotations
from typing import Dict, List, Optional, Tuple
from app.models.match_state import (
    AvoidWarning,
    GamePhase,
    MatchContextSummary,
    MatchSnapshot,
    MatchupPairResult,
    TacticalRecommendation,
    ZoneVulnerability,
)


class TacticalRuleEngine:
    def __init__(self) -> None:
        self._active_rules_since: Dict[str, int] = {}
        self._cooldown_minutes: int = 3

    def analyze_context(self, snapshot: MatchSnapshot) -> MatchContextSummary:
        score_diff = snapshot.home_score - snapshot.away_score
        minute = snapshot.match_minute
        st = snapshot.stats
        opp = snapshot.opponent_team
        my = snapshot.my_team

        xg_diff = round(st.my_xg - st.opp_xg, 2)
        my_shot_quality = round(st.my_xg / max(1, st.my_shots), 3)

        # Counter-attack risk: high defensive line + opponent attacking/high xG
        raw_risk = (
            (my.defensive_line - 2) * 14.0
            + (opp.mentality - 2) * 8.0
            + (st.opp_xg * 18.0)
            + (10.0 if st.my_possession >= 58.0 else 0.0)
        )
        counter_threat = round(max(10.0, min(95.0, raw_risk)), 1)

        if score_diff >= 1 and minute >= 72:
            phase: GamePhase = "LOCK_DOWN"
            label = "막판 리드 잠그기"
            strategy = "추가 득점보다 실점 0이 승률 기대값이 훨씬 높습니다. 리스크 있는 전진을 멈추세요."
        elif score_diff >= 1:
            phase = "PROTECT_LEAD"
            label = "리드 관리 (안정 우위)"
            strategy = "무리한 라인 전진은 피하고, 리스크가 낮은 확실한 약점 1곳만 효율적으로 노리세요."
        elif score_diff <= -1:
            phase = "CHASE_GOAL"
            label = "동점/역전 추격전"
            strategy = "역습 리스크를 감수하더라도 기대 득점(xG)을 가장 크게 올리는 공격 수단을 집중하세요."
        else:
            phase = "BREAK_DEADLOCK"
            label = "균형 깨기 (승부처)"
            strategy = "팀 밸런스를 해치지 않는 선에서 상대 최대 균열 1~2곳에 화력을 집중하세요."

        return MatchContextSummary(
            game_phase=phase,
            phase_label_kr=label,
            phase_strategy=strategy,
            xg_diff=xg_diff,
            my_shot_quality=my_shot_quality,
            counter_threat_score=counter_threat,
        )

    def _build_avoid_warning(
        self,
        snapshot: MatchSnapshot,
        context: MatchContextSummary,
        matchups: List[MatchupPairResult],
    ) -> AvoidWarning:
        opp = snapshot.opponent_team
        st_matchups = [m for m in matchups if m.pair_id in ("striker_vs_lcb", "striker_vs_rcb")]
        avg_aerial = (
            sum(m.aerial_prob for m in st_matchups) / len(st_matchups)
            if st_matchups
            else 50.0
        )

        if context.game_phase == "LOCK_DOWN":
            return AvoidWarning(
                title="절대 금지: 풀백 오버래핑 / 매우 높은 수비 라인 유지",
                reason=f"후반 {snapshot.match_minute}분 리드 상황에서 뒷공간 1번만 열리면 승점 2점을 잃습니다.",
            )
        if opp.defensive_line <= 2:
            return AvoidWarning(
                title="절대 금지: '공간으로 패스하라' 활성화",
                reason="상대 수비 라인이 낮아 뒷공간 자체가 없습니다. 패스 미스와 턴오버만 급증합니다.",
            )
        if avg_aerial <= 42.0:
            return AvoidWarning(
                title="절대 금지: 높은 크로스 / 단순 얼리 크로스",
                reason=f"상대 센터백 제공권에 완패 중(승률 {avg_aerial:.0f}%)입니다. 공중볼은 곧 공격권 헌납입니다.",
            )
        if context.counter_threat_score >= 65.0:
            return AvoidWarning(
                title="주의: 지침 3개 이상 동시 변경 / 양쪽 오버래핑",
                reason=f"상대 역습 위험도({context.counter_threat_score:.0f})가 높습니다. 핵심 1~2개만 깔끔하게 바꾸세요.",
            )
        return AvoidWarning(
            title="주의: 전술 지침 과다 중복 체크 금지",
            reason="서로 충돌하는 지침을 여러 개 켜면 선수 판단력이 떨어지고 팀 형태가 무너집니다.",
        )

    def evaluate_rules(
        self,
        snapshot: MatchSnapshot,
        zones: List[ZoneVulnerability],
        matchups: List[MatchupPairResult],
    ) -> Tuple[MatchContextSummary, List[TacticalRecommendation], AvoidWarning]:
        context = self.analyze_context(snapshot)
        zone_map = {z.zone_id: z for z in zones}
        opp = snapshot.opponent_team
        st = snapshot.stats
        minute = snapshot.match_minute
        phase = context.game_phase

        left_flank = zone_map["left_flank"]
        right_flank = zone_map["right_flank"]
        center_z14 = zone_map["center_zone14"]
        behind_line = zone_map["behind_line"]

        # Risk weight scales heavily when protecting/locking down a lead, drops when chasing
        risk_weight = {
            "LOCK_DOWN": 1.85,
            "PROTECT_LEAD": 1.25,
            "BREAK_DEADLOCK": 0.90,
            "CHASE_GOAL": 0.45,
        }[phase]

        # Attack urgency multiplier
        attack_weight = {
            "LOCK_DOWN": 0.35,
            "PROTECT_LEAD": 0.75,
            "BREAK_DEADLOCK": 1.05,
            "CHASE_GOAL": 1.35,
        }[phase]

        candidates: List[TacticalRecommendation] = []

        def add_candidate(
            rule_id: str,
            category: str,
            conflict_group: str,
            title: str,
            badges: List[str],
            reasoning: str,
            trigger_metric: str,
            gain: float,
            raw_risk: float,
        ) -> None:
            adj_risk = round(raw_risk * risk_weight, 1)
            net_ev = round(gain - adj_risk, 1)
            if net_ev <= 4.0:
                return
            priority = "URGENT" if net_ev >= 24.0 else ("HIGH" if net_ev >= 14.0 else "MEDIUM")
            candidates.append(
                TacticalRecommendation(
                    rule_id=rule_id,
                    rank=1,
                    priority=priority,  # type: ignore[arg-type]
                    category=category,  # type: ignore[arg-type]
                    title=title,
                    action_badges=badges,
                    reasoning=reasoning,
                    trigger_metric=trigger_metric,
                    expected_gain=round(gain, 1),
                    risk_penalty=adj_risk,
                    net_ev=net_ev,
                    conflict_group=conflict_group,
                )
            )

        # =====================================================================
        # 1. GAME MANAGEMENT RULES (경기 흐름/스코어 기반 최우선 판단)
        # =====================================================================
        if phase == "LOCK_DOWN":
            gain = 38.0 + max(0.0, (minute - 72) * 0.8) + (context.counter_threat_score * 0.15)
            add_candidate(
                rule_id="GM-01",
                category="GAME_MANAGEMENT",
                conflict_group="game_mgmt",
                title=f"리드 잠그기: 라인 1칸 내리고 템포 낮추기 ({minute}분 {snapshot.home_score}:{snapshot.away_score})",
                badges=["성향: 균형/신중", "시간 끌기: 가끔", "수비 라인 1칸 낮추기"],
                reasoning=(
                    f"남은 시간 {max(1, 90 - minute)}분, 리드 중입니다. "
                    f"무리한 추가골보다 상대 역습 위험({context.counter_threat_score:.0f})을 차단하는 것이 승률 기대값이 압도적으로 높습니다."
                ),
                trigger_metric=f"{minute}분 리드 | 역습위험 {context.counter_threat_score:.0f}",
                gain=gain,
                raw_risk=3.0,
            )

        elif phase == "PROTECT_LEAD" and (context.counter_threat_score >= 58.0 or st.opp_xg >= st.my_xg):
            gain = 26.0 + (context.counter_threat_score - 50.0) * 0.35
            add_candidate(
                rule_id="GM-02",
                category="GAME_MANAGEMENT",
                conflict_group="game_mgmt",
                title="리드 방어: 오버래핑 해제 & 전환 시 재정비",
                badges=["역습 시 재정비 (Regroup)", "풀백 오버래핑 해제"],
                reasoning=(
                    f"앞서고 있지만 상대 xG({st.opp_xg:.2f})와 역습 위협({context.counter_threat_score:.0f})이 높습니다. "
                    f"수비 전환 안정성을 높여 동점골을 원천 차단하세요."
                ),
                trigger_metric=f"상대 xG {st.opp_xg:.2f} | 역습위험 {context.counter_threat_score:.0f}",
                gain=gain,
                raw_risk=4.0,
            )

        # Shot Quality Diagnosis: many shots but awful xG -> Work Ball Into Box!
        if st.my_shots >= 8 and context.my_shot_quality < 0.095 and phase != "LOCK_DOWN":
            gain = (28.0 + (0.10 - context.my_shot_quality) * 180.0) * attack_weight
            add_candidate(
                rule_id="GM-03",
                category="TEAM_INSTRUCTION",
                conflict_group="box_entry",
                title="중거리 난사 차단 → [페널티 박스 안으로 공을 투입하라]",
                badges=["페널티 박스 안으로 공 투입", "템포: 1단계 낮추기"],
                reasoning=(
                    f"슈팅 {st.my_shots}개 대비 xG가 {st.my_xg:.2f}(슈팅당 {context.my_shot_quality:.2f})로 매우 낮습니다. "
                    f"성급한 중거리 슛을 막고 확실한 박스 내 찬스만 만들도록 유도하세요."
                ),
                trigger_metric=f"슈팅당 xG {context.my_shot_quality:.2f} (난사 감지)",
                gain=gain,
                raw_risk=4.5,
            )

        if phase == "CHASE_GOAL" and minute >= 62 and context.xg_diff <= 0.15:
            gain = 32.0 + max(0.0, (minute - 62) * 0.6)
            add_candidate(
                rule_id="GM-04",
                category="GAME_MANAGEMENT",
                conflict_group="game_mgmt",
                title=f"추격 기어 올리기: 공격적 전환 & 템포 가속 ({minute}분)",
                badges=["성향: 공격적", "템포: 다소 빠르게", "전방 압박 강도 +1"],
                reasoning=(
                    f"후반 {minute}분 뒤지고 있으며 xG 격차({context.xg_diff:+.2f})에서도 압도하지 못하고 있습니다. "
                    f"리스크를 감수하고 공격 빈도를 강제로 끌어올릴 시점입니다."
                ),
                trigger_metric=f"{minute}분 {snapshot.home_score}:{snapshot.away_score} | xG차 {context.xg_diff:+.2f}",
                gain=gain,
                raw_risk=14.0,
            )

        # =====================================================================
        # 2. SPATIAL & MATCHUP EXPLOITATION RULES (순기대값 채점)
        # =====================================================================
        # R-03: Wing 1v1 Bleed Point (Tired or Booked Fullback)
        wing_matchups = [m for m in matchups if m.pair_id in ("right_wing_1v1", "left_wing_1v1")]
        best_wing = max(wing_matchups, key=lambda m: m.dribble_prob) if wing_matchups else None
        if best_wing and (best_wing.defender_condition <= 70.0 or best_wing.defender_booked) and best_wing.dribble_prob >= 66.0:
            side_kr = "우측" if best_wing.pair_id == "right_wing_1v1" else "좌측"
            gain = ((best_wing.dribble_prob - 52.0) * 1.15 + (75.0 - min(75.0, best_wing.defender_condition)) * 0.45) * attack_weight
            if best_wing.defender_booked:
                gain += 6.0 * attack_weight
            status_tag = f"체력 {best_wing.defender_condition:.0f}%" + (" + 🟨경고" if best_wing.defender_booked else "")
            add_candidate(
                rule_id="R-03",
                category="PLAYER_INSTRUCTION",
                conflict_group="flank_focus",
                title=f"{side_kr} 집중 공략: {best_wing.defender_name}({status_tag}) 1:1 격파",
                badges=[f"{side_kr} 측면 집중 공략", f"{best_wing.attacker_name}: 드리블 더 많이"],
                reasoning=(
                    f"상대 {best_wing.defender_slot} {best_wing.defender_name}({status_tag})의 실효 수비력이 급락해 "
                    f"{best_wing.attacker_name}의 1:1 돌파 기대 확률이 {best_wing.dribble_prob:.1f}%입니다."
                ),
                trigger_metric=f"돌파 확률 {best_wing.dribble_prob:.1f}% | 상대 {status_tag}",
                gain=gain,
                raw_risk=6.0,
            )

        # R-02: High Defensive Line -> Pass Into Space
        if opp.defensive_line >= 4 and behind_line.svs_score >= 68.0:
            gain = ((behind_line.svs_score - 50.0) * 1.05 + behind_line.velocity_gap * 1.8) * attack_weight
            add_candidate(
                rule_id="R-02",
                category="TEAM_INSTRUCTION",
                conflict_group="tempo_directness",
                title="높은 수비라인 뒷공간 저격 → [공간으로 패스하라]",
                badges=["공간으로 패스하라", "패스 길이: 혼합"],
                reasoning=(
                    f"상대 라인이 높고({opp.defensive_line}/5) 우리 공격진 속도 우위(ΔV {behind_line.velocity_gap:+.1f})가 확실합니다. "
                    f"라인 뒤 스루패스가 현재 기대 득점 상승폭이 가장 큽니다."
                ),
                trigger_metric=f"뒷공간 SVS {behind_line.svs_score:.1f} | ΔV {behind_line.velocity_gap:+.1f}",
                gain=gain,
                raw_risk=9.0,
            )

        # R-01: Central Congestion Bypass
        opp_cb_count = sum(1 for p in opp.players if p.slot in ("DC_L", "DC_C", "DC_R"))
        opp_dm_count = sum(1 for p in opp.players if p.slot in ("DM_L", "DM_C", "DM_R"))
        is_central_congested = opp.defensive_width <= 2 or opp_cb_count >= 3 or opp_dm_count >= 2 or center_z14.svs_score <= 45.0
        best_flank = right_flank if right_flank.svs_score >= left_flank.svs_score else left_flank
        flank_kr = "우측 측면" if best_flank.zone_id == "right_flank" else "좌측 측면"
        if is_central_congested and best_flank.svs_score >= 64.0:
            gain = ((best_flank.svs_score - 50.0) * 0.95 + (55.0 - min(55.0, center_z14.svs_score)) * 0.4) * attack_weight
            add_candidate(
                rule_id="R-01",
                category="TEAM_INSTRUCTION",
                conflict_group="flank_focus",
                title=f"중앙 밀집 우회 → 공격 폭 넓히고 [{flank_kr} 집중 공략]",
                badges=["공격 폭: 다소 넓게", f"{flank_kr} 집중 공략"],
                reasoning=(
                    f"상대가 중앙을 좁혀 막고 있어(중앙 SVS {center_z14.svs_score:.1f}) 중앙 돌파 효율이 떨어집니다. "
                    f"빈 공간이 큰 {flank_kr}(SVS {best_flank.svs_score:.1f})으로 우회하세요."
                ),
                trigger_metric=f"{flank_kr} SVS {best_flank.svs_score:.1f} vs 중앙 {center_z14.svs_score:.1f}",
                gain=gain,
                raw_risk=8.0,
            )

        # R-04 / R-05: Crossing Type Optimization
        st_matchups = [m for m in matchups if m.pair_id in ("striker_vs_lcb", "striker_vs_rcb")]
        if st_matchups:
            avg_aerial = sum(m.aerial_prob for m in st_matchups) / len(st_matchups)
            avg_agi = sum(m.agility_diff for m in st_matchups) / len(st_matchups)
            if avg_aerial <= 44.0 and avg_agi >= 1.8:
                gain = ((50.0 - avg_aerial) * 0.95 + avg_agi * 2.5) * attack_weight
                add_candidate(
                    rule_id="R-04",
                    category="TEAM_INSTRUCTION",
                    conflict_group="crossing",
                    title="장신 센터백 무력화 → [낮은 크로스] 전환",
                    badges=["크로스 유형: 낮은 크로스"],
                    reasoning=(
                        f"공중볼 승률은 {avg_aerial:.0f}%로 열세지만 지상 민첩성 우위(ΔA {avg_agi:+.1f})가 큽니다. "
                        f"땅볼 크로스로 상대 센터백의 점프거리 스탯을 무력화하세요."
                    ),
                    trigger_metric=f"공중볼 {avg_aerial:.0f}% | 민첩성 ΔA {avg_agi:+.1f}",
                    gain=gain,
                    raw_risk=3.0,
                )
            elif avg_aerial >= 66.0:
                gain = (avg_aerial - 50.0) * 1.15 * attack_weight
                add_candidate(
                    rule_id="R-05",
                    category="TEAM_INSTRUCTION",
                    conflict_group="crossing",
                    title="제공권 압도 → [높은 크로스] & [일찍 크로스]",
                    badges=["크로스 유형: 높은 크로스", "일찍 크로스를 올려라"],
                    reasoning=(
                        f"상대 수비진 대비 공중볼 승률이 {avg_aerial:.0f}%로 압도적입니다. "
                        f"박스 안 공중볼 경합 빈도를 높이는 것이 가장 확실한 득점 루트입니다."
                    ),
                    trigger_metric=f"공중볼 승률 {avg_aerial:.0f}%",
                    gain=gain,
                    raw_risk=4.5,
                )

        # R-06: Build-up Pressing Trap (Opposition Instruction)
        trap_targets = [m for m in matchups if m.press_trap_prob >= 68.0]
        if trap_targets:
            worst_def = max(trap_targets, key=lambda m: m.press_trap_prob)
            gain = (worst_def.press_trap_prob - 50.0) * 0.95 * (0.7 if phase == "LOCK_DOWN" else 1.0)
            add_candidate(
                rule_id="R-06",
                category="OPPOSITION_INSTRUCTION",
                conflict_group="opp_press",
                title=f"상대 대응 지시: {worst_def.defender_name} 집중 압박 트랩",
                badges=[f"{worst_def.defender_name}: 항상 압박", "약발로 유도"],
                reasoning=(
                    f"{worst_def.defender_name}({worst_def.defender_slot})의 침착성·퍼스트터치가 취약해 "
                    f"압박 시 빌드업 턴오버 유발 확률이 {worst_def.press_trap_prob:.0f}%입니다."
                ),
                trigger_metric=f"턴오버 유발 {worst_def.press_trap_prob:.0f}%",
                gain=gain,
                raw_risk=7.0,
            )

        # =====================================================================
        # 3. DEDUPLICATE CONFLICTING GROUPS & SELECT STRICT TOP 2 BEST MOVES
        # =====================================================================
        candidates.sort(key=lambda r: r.net_ev, reverse=True)
        selected: List[TacticalRecommendation] = []
        used_groups = set()
        for cand in candidates:
            if cand.conflict_group in used_groups:
                continue
            used_groups.add(cand.conflict_group)
            cand.rank = len(selected) + 1
            selected.append(cand)
            if len(selected) >= 2:
                break

        avoid_warning = self._build_avoid_warning(snapshot, context, matchups)
        return context, selected, avoid_warning
