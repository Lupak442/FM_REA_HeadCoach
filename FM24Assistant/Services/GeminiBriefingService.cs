using System.Net.Http;
using System.Text;
using System.Text.Json;
using FM24Assistant.Models;

namespace FM24Assistant.Services;

public sealed class GeminiBriefingService
{
    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromSeconds(30) };

    private const string SystemInstruction = """
        당신은 Football Manager 2024(FM24) 전술 분석 수석코치입니다.
        반드시 아래 규칙을 엄격히 지키세요:
        1. 오직 사용자가 제공한 압축 JSON 수치에만 근거하여 분석하고, JSON에 없는 선수·기록·사실을 절대 지어내지 마세요(환각 금지).
        2. 표본(totalMatches)이 2경기 이하이면 분석의 한계를 명확히 인지하고 과도한 일반화를 피하세요.
        3. 반드시 아래 4개 키를 가진 JSON 객체로만 응답하세요 (한국어, 간결하고 실전적인 불릿/문장):
           - summaryWhatWorked: 지난 맞대결 핵심 요약 (내가 잘한 점, 효과적이었던 포메이션·선수·xG 수치 근거)
           - opponentStrengths: 상대 감독의 강점 (경계 대상 선수/포지션 및 실점 xG 근거)
           - opponentWeaknesses: 상대의 약점 (집중 공략 지점 — 최저 평점 포지션/선수 근거)
           - nextMatchGamePlan: 다음 경기 추천 공략법 (추천 포메이션/성향, 팀 지침, 상대 선수 대응 지시 OI)
        """;

    public async Task<CoachBriefingResponse> GenerateBriefingAsync(
        ManagerBriefingPayload payload,
        string compactJson,
        string? apiKey,
        string modelName = "gemini-2.5-flash")
    {
        bool lowSample = payload.TotalMatches <= 2;
        string lowSampleMsg = lowSample
            ? $"⚠️ 표본 부족 주의: 현재 {payload.ManagerName} 감독과의 누적 실전 경기가 {payload.TotalMatches}경기뿐입니다. 통계적 신뢰도가 낮으므로 참고용으로 활용하세요."
            : string.Empty;

        if (payload.TotalMatches == 0)
        {
            return new CoachBriefingResponse
            {
                IsLowSample = true,
                LowSampleWarning = $"⚠️ {payload.ManagerName} 감독과의 실전 경기 기록이 아직 없습니다.",
                SourceLabel = "데이터 없음",
                SummaryWhatWorked = "누적된 실전 경기가 없어 과거 성공 패턴을 산출할 수 없습니다.",
                OpponentStrengths = "데이터 부족",
                OpponentWeaknesses = "데이터 부족",
                NextMatchGamePlan = "첫 맞대결 후 Ctrl+P로 경기 HTML을 저장하면 다음 재대결부터 맞춤형 공략 브리핑이 생성됩니다."
            };
        }

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return BuildLocalDeterministicBriefing(payload, lowSample, lowSampleMsg);
        }

        try
        {
            var endpoint = $"https://generativelanguage.googleapis.com/v1beta/models/{modelName}:generateContent?key={Uri.EscapeDataString(apiKey.Trim())}";

            var requestBody = new
            {
                system_instruction = new
                {
                    parts = new[] { new { text = SystemInstruction } }
                },
                contents = new[]
                {
                    new
                    {
                        role = "user",
                        parts = new[]
                        {
                            new
                            {
                                text = $"다음은 {payload.ManagerName} 감독과의 실전 맞대결 집계 JSON입니다. 이 수치만 근거로 4개 섹션 브리핑을 작성하세요.\n\n{compactJson}"
                            }
                        }
                    }
                },
                generationConfig = new
                {
                    temperature = 0.2,
                    response_mime_type = "application/json"
                }
            };

            var jsonReq = JsonSerializer.Serialize(requestBody);
            using var content = new StringContent(jsonReq, Encoding.UTF8, "application/json");
            using var resp = await SharedHttp.PostAsync(endpoint, content);
            var rawResp = await resp.Content.ReadAsStringAsync();

            if (!resp.IsSuccessStatusCode)
            {
                var fallback = BuildLocalDeterministicBriefing(payload, lowSample, lowSampleMsg);
                fallback.SourceLabel = $"Gemini 오류({(int)resp.StatusCode}) → 로컬 분석 폴백";
                return fallback;
            }

            using var doc = JsonDocument.Parse(rawResp);
            var text = doc.RootElement
                .GetProperty("candidates")[0]
                .GetProperty("content")
                .GetProperty("parts")[0]
                .GetProperty("text")
                .GetString();

            if (string.IsNullOrWhiteSpace(text))
            {
                return BuildLocalDeterministicBriefing(payload, lowSample, lowSampleMsg);
            }

            using var parsed = JsonDocument.Parse(text);
            var root = parsed.RootElement;

            return new CoachBriefingResponse
            {
                IsLowSample = lowSample,
                LowSampleWarning = lowSampleMsg,
                SourceLabel = $"Gemini API ({modelName})",
                SummaryWhatWorked = GetJsonString(root, "summaryWhatWorked"),
                OpponentStrengths = GetJsonString(root, "opponentStrengths"),
                OpponentWeaknesses = GetJsonString(root, "opponentWeaknesses"),
                NextMatchGamePlan = GetJsonString(root, "nextMatchGamePlan")
            };
        }
        catch (Exception ex)
        {
            var fallback = BuildLocalDeterministicBriefing(payload, lowSample, lowSampleMsg);
            fallback.SourceLabel = $"네트워크/파싱 예외({ex.GetType().Name}) → 로컬 분석 폴백";
            return fallback;
        }
    }

    private static string GetJsonString(JsonElement root, string propName)
    {
        return root.TryGetProperty(propName, out var el) && el.ValueKind == JsonValueKind.String
            ? el.GetString() ?? string.Empty
            : string.Empty;
    }

    public static CoachBriefingResponse BuildLocalDeterministicBriefing(
        ManagerBriefingPayload p,
        bool lowSample,
        string lowSampleMsg)
    {
        var bestForm = p.MyFormationStats.FirstOrDefault();
        var topMy = p.MyTopPerformers.FirstOrDefault();
        var topThreat = p.OppTopThreats.FirstOrDefault();
        var worstOpp = p.OppWeakSpots.FirstOrDefault();

        var workedSb = new StringBuilder();
        workedSb.AppendLine($"• {p.ManagerName}({p.CurrentClub}) 상대 통산 {p.TotalMatches}전 {p.Wins}승 {p.Draws}무 {p.Losses}패 (승률 {p.WinRatePct:0.0}%), 평균 xG {p.AvgMyXG:0.00} vs {p.AvgOppXG:0.00} (점유율 {p.AvgMyPossessionPct:0.#}%).");
        if (bestForm is not null)
            workedSb.AppendLine($"• 가장 효율적이었던 포메이션: {bestForm.Formation} ({bestForm.Matches}경기 승률 {bestForm.WinRate:0.0}%, 평균 xG {bestForm.AvgMyXG:0.00}).");
        if (topMy is not null)
            workedSb.Append($"• 우리 팀 핵심 활약 선수: {topMy.PlayerName} ({topMy.Position}) — 평균 평점 {topMy.AvgRating:0.00}, {topMy.TotalGoals}골 {topMy.TotalAssists}도움.");

        var strengthSb = new StringBuilder();
        strengthSb.AppendLine($"• 상대 평균 기대 득점(Opp xG): {p.AvgOppXG:0.00}로 {(p.AvgOppXG >= 1.3 ? "공격 화력이 매우 위협적입니다." : "수비적으로 제어 가능한 수준입니다.")}");
        if (p.OppTopThreats.Count > 0)
        {
            foreach (var t in p.OppTopThreats.Take(2))
                strengthSb.AppendLine($"• 경계 대상: {t.PlayerName} ({t.Position}) — 평균 평점 {t.AvgRating:0.00}, {t.TotalGoals}골 {t.TotalAssists}도움 (평균 xG {t.AvgXG:0.00}).");
        }

        var weakSb = new StringBuilder();
        if (p.OppWeakSpots.Count > 0)
        {
            foreach (var w in p.OppWeakSpots.Take(2))
                weakSb.AppendLine($"• 집중 공략 약점: {w.PlayerName} ({w.Position}) — 60분+ 출전 평균 평점 {w.AvgRating:0.00}으로 상대 수비/중원에서 가장 흔들린 포지션.");
        }
        else
        {
            weakSb.Append("• 60분 이상 출전한 상대 선수 표본이 부족해 약점 포지션을 특정할 수 없습니다.");
        }

        var planSb = new StringBuilder();
        planSb.AppendLine($"• 추천 포메이션/성향: {(bestForm is not null ? bestForm.Formation : "4-3-3")} 기반 {(p.AvgOppXG >= 1.3 ? "균형(Balanced) 또는 신중" : "긍정적(Positive)")} 성향 권장.");
        if (worstOpp is not null)
            planSb.AppendLine($"• 팀 지침: 상대 최저 평점 포지션({worstOpp.Position} {worstOpp.PlayerName}) 쪽으로 공격 방향 집중 및 1:1 돌파 유도.");
        if (topThreat is not null)
            planSb.Append($"• 상대 선수 대응(OI): {topThreat.PlayerName}({topThreat.Position})에게 '밀착 마크' 및 '약발 유도' 적용.");

        return new CoachBriefingResponse
        {
            IsLowSample = lowSample,
            LowSampleWarning = lowSampleMsg,
            SourceLabel = "로컬 통계 분석 (Gemini API 키 입력 시 LLM 정밀 브리핑 활성화)",
            SummaryWhatWorked = workedSb.ToString().Trim(),
            OpponentStrengths = strengthSb.ToString().Trim(),
            OpponentWeaknesses = weakSb.ToString().Trim(),
            NextMatchGamePlan = planSb.ToString().Trim()
        };
    }
}
