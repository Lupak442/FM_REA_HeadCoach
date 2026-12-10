# FM24 Hybrid Assistant Manager & Tactical Lab

Football Manager 2024(FM24)의 게임 메모리를 건드리지 않고, 인게임 **`Ctrl+P` HTML 내보내기** + **로컬 SQLite(커리어별 독립 DB)** + **Gemini API** + **Successive Halving 빅매치 시뮬레이터**를 결합한 C# WPF 데스크톱 수석코치 앱입니다.

---

## 주요 기능 (Phase 1 ~ 3 전체 구현)

### 1. 매치 로그 & `Ctrl+P` HTML 자동 수집 (Phase 1)
- **멀티 커리어 프로필 DB (`CareerProfileManager`)**: 새 커리어를 시작하거나 다른 감독/팀으로 플레이할 때 커리어마다 독립된 SQLite 파일(`careers/<커리어명>.db`)로 관리해 선수·경기 기록이 섞이지 않습니다.
- **`FileSystemWatcher` 자동 감지 + `HtmlAgilityPack` 파서**: FM24 한글/영문 `Ctrl+P` HTML에서 스코어, xG, 점유율, 양 팀 선수 스탯을 자동 추출하고 **상대 감독(`ManagerId`) 기준**으로 누적합니다.

### 2. 일상 수석코치: AI 브리핑 & 메타/선플 진단 (Phase 2)
- **감독별 압축 JSON 집계 & Gemini 4섹션 브리핑**: 특정 감독과의 실전 경기(`IsSimulation = 0`, 60분+ 출전 필터)만 집계해 압축 JSON으로 Gemini API(`response_mime_type: "application/json"`)에 전달하고, 4개 섹션(지난 맞대결 요약 / 상대 강점 / 상대 약점 / 다음 경기 공략법)을 출력합니다. (표본 2경기 이하 경고 포함, API 키 미입력 시 로컬 통계 분석 폴백)
- **FM-Arena 검증 메타 스코어링**: `Condition > Sharpness > Morale` 필터 + `Pace/Acc/Stamina` 1티어 + 포지션 핵심 스탯(`Jumping Reach`, `Dribbling`, GK 4대 스탯)으로 0~100점 및 `S/A/B/C` 등급 산출.
- **공식 매뉴얼 선플(Player Traits) 충돌 감지**: 8대 선플-롤/지침 충돌 감지 + `Teamwork < 12` 시 `CRITICAL` 격상 경고.

### 3. 빅매치 실험실 (Phase 3)
- **조기 탈락 (Successive Halving) 스케줄러**: 12개 후보 × 3G → 상위 6개 × 5G → 최종 2개 × 10G (총 86경기)로 통계적 최적 전술 도출.
- **포지션별 평가 공식**: `FinalScore = w1·S_Pts + w2·S_xG + w3·S_xGA + w4·S_Rat − λ·σ(xGD)` (ST/윙어, AMC/MC, DM/풀백, DC/GK 4종 가중치 지원).
- **1920x1080 FM24 UI 자동화 러너**: 창 고정 후 세이브 로드 → `.fmf` 적용 → 즉석 결과 → `Ctrl+P` 저장 자동화 (+ FM24 미실행 시 즉시 검증 가능한 드라이런 시뮬레이션 모드).

---

## 실행 및 테스트

```powershell
# 데스크톱 앱 실행 (.NET 10 Windows Desktop)
dotnet run --project FM24Assistant/FM24Assistant.csproj

# 전체 단위 테스트 실행 (Phase 1~3)
dotnet test FM24Assistant.slnx
```

> 기존 Python/HTML 프로토타입 코드는 `legacy/` 폴더에 보관되어 있습니다.
