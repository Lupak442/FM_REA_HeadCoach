"""
Module 4: Integrated Net-EV Best-Move Engine (통합 순기대값 최선의 수 엔진)
Combines:
  1. Game Phase & Telemetry Diagnosis (score, minute, xG, shot quality, pass accuracy, counter risk)
  2. Current Active Instructions Delta (ON / OFF recommendations; avoids duplicating active instructions)
  3. Formation-Agnostic Numerical Overloads (3v2 midfield free-man, 2v1 wing overloads)
  4. Footedness-Aware Player Instructions (PI) & Opposition Instructions (OI)
  5. Bench Substitution Net-EV Comparison on the exact same scale as tactical instructions
Outputs strict TOP 2 highest Net-EV moves + 1 crisp DO NOT warning.
"""
from __future__ import annotations
from typing import Dict, List, Optional, Tuple
from app.models.match_state import (
    AvoidWarning,
    GamePhase,
    MatchContextSummary,
    MatchSnapshot,
    MatchupPairResult,
    NumericalOverload,
    PlayerState,
    TacticalRecommendation,
    ZoneVulnerability,
)

SLOT_COMPATIBILITY: Dict[str, set[str]] = {
    "AMR": {"AMR", "MR", "AML", "ST_C", "ST_R"},
    "AML": {"AML", "ML", "AMR", "ST_C", "ST_L"},
    "ST_C": {"ST_C", "ST_L", "ST_R", "AMC"},
    "ST_L": {"ST_L", "ST_C", "ST_R", "AML"},
    "ST_R": {"ST_R", "ST_C", "ST_L", "AMR"},
    "AMC": {"AMC", "MC_C", "MC_L", "MC_R", "AMR", "AML"},
    "MC_C": {"MC_C", "MC_L", "MC_R", "DM_C", "AMC"},
    "MC_L": {"MC_L", "MC_C", "MC_R", "DM_C"},
    "MC_R": {"MC_R", "MC_C", "MC_L", "DM_C"},
    "DM_C": {"DM_C", "DM_L", "DM_R", "MC_C"},
    "DL": {"DL", "WBL", "DC_L"},
    "WBL": {"WBL", "DL", "ML"},
    "DR": {"DR", "WBR", "DC_R"},
    "WBR": {"WBR", "DR", "MR"},
}


class TacticalRuleEngine:
    def analyze_context(self, snapshot: MatchSnapshot) -> MatchContextSummary:
        score_diff = snapshot.home_score - snapshot.away_score
        minute = snapshot.match_minute
        st = snapshot.stats
        opp = snapshot.opponent_team
        my = snapshot.my_team

        xg_diff = round(st.my_xg - st.opp_xg, 2)
        my_shot_quality = round(st.my_xg / max(1, st.my_shots), 3)

        raw_risk = (
            (my.defensive_line - 2) * 14.0
            + (opp.mentality - 2) * 8.0
            + (st.opp_xg * 18.0)
            + (10.0 if st.my_possession >= 58.0 else 0.0)
            + (8.0 if (my.active_instructions.overlap_left or my.active_instructions.overlap_right) else 0.0)
        )
        counter_threat = round(max(10.0, min(95.0, raw_risk)), 1)

        if score_diff >= 1 and minute >= 72:
            phase: GamePhase = "LOCK_DOWN"
            label = "막판 리드 잠그기"
            strategy = "실점 0이 최우선입니다. 불필요한 공격 지침을 끄고 안정적으로 경기를 닫으세요."
        elif score_diff >= 1:
            phase = "PROTECT_LEAD"
            label = "리드 관리 (안정 우위)"
            strategy = "무리한 전진은 피하고, 리스크가 낮은 수적 우위·교체·대응 지시로 굳히세요."
        elif score_diff <= -1:
            phase = "CHASE_GOAL"
            label = "동점/역전 추격전"
            strategy = "역습 리스크를 감수하고 기대 득점(xG)을 가장 크게 올리는 수단을 집중하세요."
        else:
            phase = "BREAK_DEADLOCK"
            label = "균형 깨기 (승부처)"
            strategy = "능력치 우위 + 수적 우위(프리맨) 중 순기대값이 가장 높은 1~2개만 실행하세요."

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
        overloads: List[NumericalOverload],
    ) -> AvoidWarning:
        opp = snapshot.opponent_team
        active = snapshot.my_team.active_instructions
        st_matchups = [m for m in matchups if m.pair_id in ("striker_vs_lcb", "striker_vs_rcb")]
        avg_aerial = (
            sum(m.aerial_prob for m in st_matchups) / len(st_matchups)
            if st_matchups
            else 50.0
        )
        mid_ov = next((o for o in overloads if o.sector_id == "midfield_core"), None)

        if context.game_phase == "LOCK_DOWN":
            return AvoidWarning(
                title="절대 금지: 풀백 오버래핑 / 매우 높은 수비 라인 유지",
                reason=f"후반 {snapshot.match_minute}분 리드 상황에서 뒷공간 1번만 열리면 승점 2점을 잃습니다.",
            )
        if opp.defensive_line <= 2 and active.pass_into_space:
            return AvoidWarning(
                title="즉시 해제: 현재 켜진 '공간으로 패스하라'는 턴오버 원인",
                reason="상대 수비 라인이 낮아 뒷공간 자체가 없습니다. 지금 켜두면 패스 미스만 급증합니다.",
            )
        if opp.defensive_line <= 2:
            return AvoidWarning(
                title="절대 금지: '공간으로 패스하라' 활성화",
                reason="상대 수비 라인이 낮아 뒷공간이 없습니다. 수적 우위 구역으로 뚫어야 합니다.",
            )
        if mid_ov and mid_ov.diff <= -1:
            return AvoidWarning(
                title=f"절대 금지: 중앙 짧은 패스 고집 (중원 {mid_ov.my_count} vs {mid_ov.opp_count} 수적 열세)",
                reason="중원 숫자가 밀려 압박에 갇힙니다. 측면이나 직접 패스로 중원을 건너뛰세요.",
            )
        if avg_aerial <= 42.0:
            return AvoidWarning(
                title="절대 금지: 높은 크로스 / 단순 얼리 크로스",
                reason=f"상대 센터백 제공권에 완패 중(승률 {avg_aerial:.0f}%)입니다. 공중볼은 곧 공격권 헌납입니다.",
            )
        return AvoidWarning(
            title="주의: 전술 지침 3개 이상 동시 변경 금지",
            reason="상충하는 지침을 겹쳐 켜면 선수 판단력이 떨어지고 팀 형태가 무너집니다.",
        )

    def _evaluate_best_substitution(
        self,
        snapshot: MatchSnapshot,
        phase: GamePhase,
    ) -> Optional[Tuple[PlayerState, PlayerState, float, str]]:
        """
        Finds the single highest-impact bench substitution by comparing effective physical/technical
        delta between a fatigued/struggling starter and a fresh compatible bench player.
        """
        my = snapshot.my_team
        if not my.bench or snapshot.match_minute < 50:
            return None

        best_sub: Optional[Tuple[PlayerState, PlayerState, float, str]] = None
        for starter in my.players:
            if starter.slot == "GK":
                continue
            # Only consider replacing fatigued (<72%) or underperforming (<6.5 rating) starters
            if starter.condition > 72.0 and starter.match_rating >= 6.5:
                continue
            compat = SLOT_COMPATIBILITY.get(starter.slot, {starter.slot})
            s_eff = starter.effective_attrs or starter.base_attrs
            s_power = (
                0.35 * (s_eff.pace + s_eff.acceleration) / 2.0
                + 0.35 * (s_eff.dribbling + s_eff.passing + s_eff.tackling) / 3.0
                + 0.30 * (s_eff.agility + s_eff.decisions) / 2.0
            )
            for sub in my.bench:
                if sub.slot not in compat:
                    continue
                b_eff = sub.effective_attrs or sub.base_attrs
                b_power = (
                    0.35 * (b_eff.pace + b_eff.acceleration) / 2.0
                    + 0.35 * (b_eff.dribbling + b_eff.passing + b_eff.tackling) / 3.0
                    + 0.30 * (b_eff.agility + b_eff.decisions) / 2.0
                )
                power_gain = b_power - s_power
                stamina_gain = sub.condition - starter.condition
                if power_gain <= 0.6 and stamina_gain < 22.0:
                    continue

                score = power_gain * 9.0 + stamina_gain * 0.45
                if starter.is_booked:
                    score += 8.0
                if phase == "CHASE_GOAL" and sub.slot in ("AMR", "AML", "ST_C", "ST_L", "ST_R", "AMC"):
                    score *= 1.15
                elif phase == "LOCK_DOWN" and sub.slot in ("DL", "DR", "WBL", "WBR", "DM_C", "DC_L", "DC_R"):
                    score *= 1.15

                reason = (
                    f"{starter.name}(체력 {starter.condition:.0f}%{', 🟨경고' if starter.is_booked else ''})의 실효 능력치가 떨어졌습니다. "
                    f"벤치의 신선한 {sub.name}(체력 {sub.condition:.0f}%, 실효 파워 {power_gain:+.1f}) 투입이 전술 변경보다 기대값이 높습니다."
                )
                if best_sub is None or score > best_sub[2]:
                    best_sub = (starter, sub, round(score, 1), reason)
        return best_sub

    def evaluate_rules(
        self,
        snapshot: MatchSnapshot,
        zones: List[ZoneVulnerability],
        matchups: List[MatchupPairResult],
        overloads: List[NumericalOverload],
    ) -> Tuple[MatchContextSummary, List[TacticalRecommendation], AvoidWarning]:
        context = self.analyze_context(snapshot)
        zone_map = {z.zone_id: z for z in zones}
        ov_map = {o.sector_id: o for o in overloads}
        opp = snapshot.opponent_team
        my = snapshot.my_team
        active = my.active_instructions
        st = snapshot.stats
        minute = snapshot.match_minute
        phase = context.game_phase

        risk_weight = {
            "LOCK_DOWN": 1.85,
            "PROTECT_LEAD": 1.25,
            "BREAK_DEADLOCK": 0.90,
            "CHASE_GOAL": 0.45,
        }[phase]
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
        # 1. ACTIVE INSTRUCTION DELTA (OFF) & LIVE SYMPTOM FIXES (실제 이상 징후)
        # =====================================================================
        # Symptom A: Pass accuracy collapsing under high opponent press while Play Out of Defence is ON
        if st.my_pass_accuracy < 77.0 and opp.pressing_intensity >= 4 and active.play_out_of_defence:
            gain = 34.0 + (78.0 - st.my_pass_accuracy) * 1.4
            add_candidate(
                rule_id="SYM-01",
                category="TEAM_INSTRUCTION",
                conflict_group="buildup",
                title=f"빌드업 압박 붕괴 감지 (패스 성공률 {st.my_pass_accuracy:.0f}%) → 짧은 빌드업 해제",
                badges=["[OFF] 수비 진영에서 짧게 빌드업 끄기", "[TI] 패스 길이: 표준/다소 길게"],
                reasoning=(
                    f"상대 전방 압박({opp.pressing_intensity}/5)에 막혀 패스 성공률이 {st.my_pass_accuracy:.0f}%까지 추락했습니다. "
                    f"현재 켜진 짧은 빌드업을 끄고 1차 압박을 넘겨야 실점 위기를 막습니다."
                ),
                trigger_metric=f"패스 성공률 {st.my_pass_accuracy:.0f}% | 상대 압박 {opp.pressing_intensity}/5",
                gain=gain,
                raw_risk=4.0,
            )

        # Delta OFF: Pass into space is ON against a low block
        if opp.defensive_line <= 2 and active.pass_into_space:
            add_candidate(
                rule_id="DLT-01",
                category="TEAM_INSTRUCTION",
                conflict_group="tempo_directness",
                title="낮은 블록 상대로 켜진 [공간으로 패스하라] 즉시 해제",
                badges=["[OFF] 공간으로 패스하라 끄기", "[TI] 패스 길이: 짧게 유지"],
                reasoning="상대 수비 라인이 낮아 뒷공간이 없는데 공간 패스가 켜져 있어 공격권만 헌납하고 있습니다.",
                trigger_metric=f"상대 라인 {opp.defensive_line}/5 + 공간패스 ON",
                gain=30.0,
                raw_risk=2.0,
            )

        # Symptom B: Shot Quality Diagnosis (Work Ball Into Box) — skip if already ON
        if st.my_shots >= 8 and context.my_shot_quality < 0.095 and not active.work_ball_into_box and phase != "LOCK_DOWN":
            gain = (28.0 + (0.10 - context.my_shot_quality) * 180.0) * attack_weight
            add_candidate(
                rule_id="GM-03",
                category="TEAM_INSTRUCTION",
                conflict_group="box_entry",
                title="중거리 난사 차단 → [페널티 박스 안으로 공 투입]",
                badges=["[ON] 페널티 박스 안으로 공 투입", "[PI] 미드필더: 슈팅 자제"],
                reasoning=(
                    f"슈팅 {st.my_shots}개 대비 xG가 {st.my_xg:.2f}(슈팅당 {context.my_shot_quality:.2f})로 낮습니다. "
                    f"난사를 막고 박스 안 결정적 찬스만 만들도록 조정하세요."
                ),
                trigger_metric=f"슈팅당 xG {context.my_shot_quality:.2f}",
                gain=gain,
                raw_risk=4.5,
            )

        # =====================================================================
        # 2. GAME MANAGEMENT (리드 잠그기 / 추격전)
        # =====================================================================
        if phase == "LOCK_DOWN":
            badges = ["[TI] 성향: 균형/신중", "[TI] 시간 끌기: 가끔"]
            if active.overlap_left or active.overlap_right:
                badges.append("[OFF] 풀백 오버래핑 해제")
            else:
                badges.append("[TI] 수비 라인 1칸 낮추기")
            gain = 38.0 + max(0.0, (minute - 72) * 0.8) + (context.counter_threat_score * 0.15)
            add_candidate(
                rule_id="GM-01",
                category="GAME_MANAGEMENT",
                conflict_group="game_mgmt",
                title=f"리드 잠그기: 라인 낮추고 안정 운영 ({minute}' {snapshot.home_score}:{snapshot.away_score})",
                badges=badges,
                reasoning=(
                    f"남은 시간 {max(1, 90 - minute)}분. 추가 득점보다 상대 역습 위험({context.counter_threat_score:.0f})을 "
                    f"차단하는 것이 승률 기대값이 압도적으로 높습니다."
                ),
                trigger_metric=f"{minute}분 리드 | 역습위험 {context.counter_threat_score:.0f}",
                gain=gain,
                raw_risk=3.0,
            )
        elif phase == "CHASE_GOAL" and minute >= 62 and context.xg_diff <= 0.15:
            add_candidate(
                rule_id="GM-04",
                category="GAME_MANAGEMENT",
                conflict_group="game_mgmt",
                title=f"추격 기어 올리기: 공격적 전환 & 템포 가속 ({minute}')",
                badges=["[TI] 성향: 공격적", "[TI] 템포: 다소 빠르게"],
                reasoning=f"후반 {minute}분 뒤지고 있으며 xG 격차({context.xg_diff:+.2f})도 밀립니다. 공격 빈도를 강제로 끌어올리세요.",
                trigger_metric=f"{minute}분 {snapshot.home_score}:{snapshot.away_score}",
                gain=32.0 + max(0.0, (minute - 62) * 0.6),
                raw_risk=14.0,
            )

        # =====================================================================
        # 3. FORMATION-AGNOSTIC NUMERICAL OVERLOAD (수적 우위 / 프리맨 공략!)
        # =====================================================================
        mid_ov = ov_map.get("midfield_core")
        if mid_ov and mid_ov.diff >= 1 and not active.focus_middle:
            free_mid = next(
                (p for p in my.players if p.slot in ("AMC", "MC_C", "MC_R", "MC_L", "DM_C")),
                None,
            )
            pi_badge = (
                f"[PI] {free_mid.name}({free_mid.slot}): 더 앞으로 전진 · 위험 감수 패스"
                if free_mid
                else "[PI] 프리맨 미드필더: 더 앞으로 전진"
            )
            gain = (25.0 + mid_ov.diff * 11.0) * attack_weight
            add_candidate(
                rule_id="OV-MID",
                category="PLAYER_INSTRUCTION",
                conflict_group="overload_focus",
                title=f"중원 수적 우위 ({mid_ov.my_count} vs {mid_ov.opp_count}) → 프리맨 중앙 지배",
                badges=["[ON] 중앙 집중 공략", pi_badge],
                reasoning=(
                    f"포메이션 구조상 중원에서 {mid_ov.my_count} 대 {mid_ov.opp_count}(+{mid_ov.diff}) 프리맨이 발생합니다. "
                    f"능력치 싸움 없이도 중원 삼각 패스로 상대를 쉽게 무너뜨릴 수 있습니다."
                ),
                trigger_metric=f"중원 {mid_ov.my_count}v{mid_ov.opp_count} (+{mid_ov.diff})",
                gain=gain,
                raw_risk=4.5,
            )

        # Wing 2v1 Numerical Overload (e.g. 4-3-3 / 4-2-3-1 vs 3-5-2 / 5-3-2)
        for wing_id, side_kr, focus_on, overlap_on in (
            ("right_wing", "우측", active.focus_right, active.overlap_right),
            ("left_wing", "좌측", active.focus_left, active.overlap_left),
        ):
            w_ov = ov_map.get(wing_id)
            if w_ov and w_ov.diff >= 1:
                winger_slot = "AMR" if wing_id == "right_wing" else "AML"
                winger = next((p for p in my.players if p.slot == winger_slot), None)
                badges = []
                if not focus_on:
                    badges.append(f"[ON] {side_kr} 측면 집중 공략")
                if not overlap_on and phase != "LOCK_DOWN":
                    badges.append(f"[ON] {side_kr} 오버래핑")
                if winger:
                    # Footedness-aware PI!
                    if (wing_id == "right_wing" and winger.preferred_foot == "LEFT") or (
                        wing_id == "left_wing" and winger.preferred_foot == "RIGHT"
                    ):
                        badges.append(f"[PI] {winger.name}(반대발): 안으로 좁히기 → 풀백 오버랩 공간 개방")
                    else:
                        badges.append(f"[PI] {winger.name}(정발): 터치라인 넓게 벌리기")
                if badges:
                    gain = (24.0 + w_ov.diff * 12.0) * attack_weight
                    add_candidate(
                        rule_id=f"OV-{wing_id.upper()}",
                        category="TEAM_INSTRUCTION",
                        conflict_group="flank_focus",
                        title=f"{side_kr} 수적 우위 ({w_ov.my_count} vs {w_ov.opp_count}) → 2:1 측면 고립 공략",
                        badges=badges[:3],
                        reasoning=(
                            f"상대 {side_kr} 수비가 1명뿐이어서 구조적으로 {w_ov.my_count} 대 {w_ov.opp_count} 오버로드가 열립니다. "
                            f"윙어와 풀백의 2:1 콤비네이션으로 능력치와 무관하게 측면을 뚫으세요."
                        ),
                        trigger_metric=f"{side_kr} {w_ov.my_count}v{w_ov.opp_count} (+{w_ov.diff})",
                        gain=gain,
                        raw_risk=7.0,
                    )

        # =====================================================================
        # 4. FOOTEDNESS-AWARE 1v1 BLEED POINT (PI) & OPPOSITION INSTRUCTIONS (OI)
        # =====================================================================
        wing_matchups = [m for m in matchups if m.pair_id in ("right_wing_1v1", "left_wing_1v1")]
        best_wing = max(wing_matchups, key=lambda m: m.dribble_prob) if wing_matchups else None
        if best_wing and (best_wing.defender_condition <= 70.0 or best_wing.defender_booked) and best_wing.dribble_prob >= 66.0:
            side_kr = "우측" if best_wing.pair_id == "right_wing_1v1" else "좌측"
            att_player = next((p for p in my.players if p.name == best_wing.attacker_name), None)
            focus_already = active.focus_right if side_kr == "우측" else active.focus_left

            badges = []
            if not focus_already:
                badges.append(f"[ON] {side_kr} 측면 집중 공략")
            if att_player:
                is_inverted = (side_kr == "우측" and att_player.preferred_foot == "LEFT") or (
                    side_kr == "좌측" and att_player.preferred_foot == "RIGHT"
                )
                pi_move = "안으로 파고들며 드리블 더 많이" if is_inverted else "터치라인 돌파 · 드리블 더 많이"
                badges.append(f"[PI] {att_player.name}({att_player.preferred_foot}): {pi_move}")
            else:
                badges.append(f"[PI] {best_wing.attacker_name}: 드리블 더 많이")

            gain = (
                (best_wing.dribble_prob - 52.0) * 1.15
                + (75.0 - min(75.0, best_wing.defender_condition)) * 0.45
                + (6.0 if best_wing.defender_booked else 0.0)
            ) * attack_weight
            status_tag = f"체력 {best_wing.defender_condition:.0f}%" + (" + 🟨경고" if best_wing.defender_booked else "")
            add_candidate(
                rule_id="R-03",
                category="PLAYER_INSTRUCTION",
                conflict_group="flank_focus",
                title=f"{side_kr} 유혈 지점: {best_wing.defender_name}({status_tag}) 집중 돌파",
                badges=badges,
                reasoning=(
                    f"상대 {best_wing.defender_slot} {best_wing.defender_name}({status_tag})의 실효 수비력이 급락해 "
                    f"{best_wing.attacker_name}의 1:1 돌파 기대 확률이 {best_wing.dribble_prob:.1f}%입니다."
                ),
                trigger_metric=f"돌파 {best_wing.dribble_prob:.1f}% | {status_tag}",
                gain=gain,
                raw_risk=5.5,
            )

        # High Defensive Line -> Pass Into Space (only if NOT already ON)
        behind_line = zone_map["behind_line"]
        if opp.defensive_line >= 4 and behind_line.svs_score >= 68.0 and not active.pass_into_space:
            gain = ((behind_line.svs_score - 50.0) * 1.05 + behind_line.velocity_gap * 1.8) * attack_weight
            add_candidate(
                rule_id="R-02",
                category="TEAM_INSTRUCTION",
                conflict_group="tempo_directness",
                title="높은 수비라인 뒷공간 저격 → [공간으로 패스하라]",
                badges=["[ON] 공간으로 패스하라", "[PI] 공격수: 수비 라인 침투"],
                reasoning=(
                    f"상대 라인이 높고({opp.defensive_line}/5) 우리 공격진 속도 우위(ΔV {behind_line.velocity_gap:+.1f})가 커 "
                    f"뒷공간 스루패스의 기대 득점 상승폭이 매우 높습니다."
                ),
                trigger_metric=f"뒷공간 SVS {behind_line.svs_score:.1f}",
                gain=gain,
                raw_risk=8.5,
            )

        # Opposition Instruction (OI): Footedness-aware Press Trap & Danger Neutralizer
        trap_targets = [m for m in matchups if m.press_trap_prob >= 68.0]
        if trap_targets:
            worst_def = max(trap_targets, key=lambda m: m.press_trap_prob)
            opp_p = next((p for p in opp.players if p.name == worst_def.defender_name), None)
            foot_dir = "오른발(약발) 유도" if (opp_p and opp_p.preferred_foot == "LEFT") else "왼발(약발) 유도"
            gain = (worst_def.press_trap_prob - 50.0) * 0.98 * (0.75 if phase == "LOCK_DOWN" else 1.0)
            add_candidate(
                rule_id="R-06",
                category="OPPOSITION_INSTRUCTION",
                conflict_group="opp_press",
                title=f"[상대 지침 OI] {worst_def.defender_name} 집중 압박 & {foot_dir}",
                badges=[
                    f"[OI] {worst_def.defender_name}: 항상 압박",
                    f"[OI] {foot_dir} · 태클 강하게",
                ],
                reasoning=(
                    f"{worst_def.defender_name}({worst_def.defender_slot})의 침착성·퍼스트터치가 취약해 "
                    f"압박 시 빌드업 턴오버 유발 확률이 {worst_def.press_trap_prob:.0f}%입니다."
                ),
                trigger_metric=f"턴오버 유발 {worst_def.press_trap_prob:.0f}%",
                gain=gain,
                raw_risk=6.5,
            )

        # Crossing Delta (skip if already set to optimal type)
        st_matchups = [m for m in matchups if m.pair_id in ("striker_vs_lcb", "striker_vs_rcb")]
        if st_matchups:
            avg_aerial = sum(m.aerial_prob for m in st_matchups) / len(st_matchups)
            avg_agi = sum(m.agility_diff for m in st_matchups) / len(st_matchups)
            if avg_aerial <= 44.0 and avg_agi >= 1.8 and active.cross_type != "LOW":
                gain = ((50.0 - avg_aerial) * 0.95 + avg_agi * 2.5) * attack_weight
                add_candidate(
                    rule_id="R-04",
                    category="TEAM_INSTRUCTION",
                    conflict_group="crossing",
                    title="장신 센터백 무력화 → [낮은 크로스] 전환",
                    badges=["[TI] 크로스 유형: 낮은 크로스"],
                    reasoning=f"공중볼 승률 {avg_aerial:.0f}%로 열세이나 지상 민첩성 우위(ΔA {avg_agi:+.1f})가 확실합니다.",
                    trigger_metric=f"공중볼 {avg_aerial:.0f}% | ΔA {avg_agi:+.1f}",
                    gain=gain,
                    raw_risk=3.0,
                )
            elif avg_aerial >= 66.0 and active.cross_type != "FLOATED":
                gain = (avg_aerial - 50.0) * 1.15 * attack_weight
                add_candidate(
                    rule_id="R-05",
                    category="TEAM_INSTRUCTION",
                    conflict_group="crossing",
                    title="제공권 압도 → [높은 크로스] & [일찍 크로스]",
                    badges=["[TI] 높은 크로스", "[ON] 일찍 크로스를 올려라"],
                    reasoning=f"공중볼 경합 승률이 {avg_aerial:.0f}%로 압도적입니다.",
                    trigger_metric=f"공중볼 승률 {avg_aerial:.0f}%",
                    gain=gain,
                    raw_risk=4.5,
                )

        # =====================================================================
        # 5. BENCH SUBSTITUTION INTEGRATED INTO THE SAME NET-EV SCALE!
        # =====================================================================
        best_sub = self._evaluate_best_substitution(snapshot, phase)
        if best_sub:
            starter, sub, sub_gain, sub_reason = best_sub
            add_candidate(
                rule_id="SUB-01",
                category="SUBSTITUTION",
                conflict_group="substitution",
                title=f"[교체 추천] {starter.name}(체력 {starter.condition:.0f}%) OUT → {sub.name} IN",
                badges=[f"[교체] {starter.slot} {starter.name} ↔ {sub.name}(체력 {sub.condition:.0f}%)"],
                reasoning=sub_reason,
                trigger_metric=f"체력 +{sub.condition - starter.condition:.0f}%p | 실효 파워 상승",
                gain=sub_gain,
                raw_risk=2.0,
            )

        # =====================================================================
        # 6. DEDUPLICATE CONFLICTING GROUPS & SELECT STRICT TOP 2 BEST MOVES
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

        avoid_warning = self._build_avoid_warning(snapshot, context, matchups, overloads)
        return context, selected, avoid_warning
