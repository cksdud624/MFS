# 메인 코드 수정 내역 — 킷 작업(2026/11/30)

프로그래머 리뷰용. 킷(Assets/MoriKit) 작업 때문에 메인 스크립트(Assets/Scripts)를 고친 것만 모았다.
원칙: **메인 → 킷 참조 없음.** 메인 쪽에는 킷과 상관없는 일반 연결 지점(정적 속성 · 이벤트 · 공개 함수 · 설정 에셋)만 열었다.
킷 폴더를 통째로 빼도 메인은 그대로 컴파일되고, 아래 연결 지점은 아무도 값을 넣지 않으면 예전과 똑같이 동작한다.
코드 안의 해당 줄에는 모두 `2026/11/30` 날짜 주석이 붙어 있다.

## 1. 작업 도구 화면 연결 (킷 작업실 미리보기 = 실제 전투 화면)

| 파일 | 바뀐 것 | 아무도 안 쓰면 |
|---|---|---|
| `InGame/Battle/ToolScreenTarget.cs` (새 파일) | `Panel` · `Gui` 렌더 텍스처와 `BeginGui()` 범위. 도구가 텍스처를 넣으면 전투 화면 정보 · IMGUI 를 화면 대신 그 텍스처에 그린다. `Gui` 를 넣으면 `MoriFxPlayer.GuiScope` 도 같이 잇는다 | 둘 다 null → 화면에 그대로 |
| `InGame/Battle/BattleStageView.cs` | `public static bool HiddenForTools` (도구가 화면을 덮는 동안 전투 화면 정보 숨김), Update 에서 `ToolScreenTarget.Panel` 이 있으면 패널 `targetTexture` 로 | false · null → 예전 그대로 |
| `InGame/Battle/BattleHud.cs` · `BattleCues.cs` · `BattleFeel.cs` | OnGUI 첫 줄에 `HiddenForTools` 검사 + `using var toolTarget = ToolScreenTarget.BeginGui();` | BeginGui 는 아무것도 안 함 |
| `InGame/Battle/BattleFeel.cs` | `public static float ToolTimeScale` (1 = 그대로 · 0 = 멈춤). 전투 빠르기 · 히트스톱 위에 곱한다 | 1 |
| `InGame/Component/KitFxBridge.cs` | `public int Owner => _owner;` (연출 재생기에서 이 오브젝트 번호 — 도구 미리보기가 같은 번호를 씀) | 읽기 전용 |
| `InGame/Object/ObjectBase.cs` | `public InputContext ActionInput => InputContext;` (도구가 플레이어 · AI 와 같은 입력 통로로 동작을 냄 — ‘실제로 해 보기’) | 읽기 전용 |

## 2. 테스트 키 · 보스 패턴 바로 실행

| 파일 | 바뀐 것 |
|---|---|
| `Common/Test/EditorTestKeys.cs` | ` + 숫자 = 보스 패턴 바로 실행(`OnForceBossPattern`), ` + L 번호표, ` + N 다음 페이즈, ` + C 압축 그림 창(`OnToggleCompressPanel` — 킷 오버레이가 구독). `Suspended` (도구가 글 입력 중일 때 테스트 키 멈춤) |
| `InGame/Component/Controller/ControllerBossAI.cs` | 패턴 번호를 페이즈와 상관없이 늘 같은 번호로, 패턴을 끊고 바로 실행하는 공개 함수(테스트 키 · 작업 도구 공용) |

## 3. 판정 보기 (작업 오버레이의 ‘판정 보기’)

| 파일 | 바뀐 것 |
|---|---|
| `InGame/Battle/HitShapeLog.cs` (새 파일) | Physics2D 로 직접 맞히는 판정(겹침 상자 · 원)을 짧게 기록. 에디터 · 개발용 빌드에서 켜져 있을 때만 |
| `BossAfterimage` · `BossFallingPillar` · `BossLaserBeam` · `BossMissile` · `BossSpike` · `BossSweepLaser` · `BossWallHazard` · `CounterPressStrike` · `BossRushCommand` · `BossBeatKit` | 판정 직전에 `HitShapeLog` 기록 한 줄(켜져 있을 때만) |

## 4. 전투 수치 에셋 (수치 조절 창)

| 파일 | 바뀐 것 |
|---|---|
| `Common/CombatTuning.cs` (새 파일) | `Assets/Resources/Tuning/CombatTuning.asset` 하나를 게임 전체가 읽는 전투 수치 + 도구가 읽는 표시용 정보(한국어 이름 · 묶음 · 범위 — 게임 동작에는 안 씀) |
| `Common/GameDefine.cs` | 일부 상수를 `CombatTuning.Current.xxx` 속성으로 옮김(기본값은 주석에 그대로): PlayerHurtInvincibleTime 0.3 · CounterSuccessStun 2 · NearCounterDistance 4 · NearCounterStunBonus 2 · KitKnockSpeed 30 · KitKnockDistanceMultiplier 2.8 · KitKnockMinDistance 6 · KitKnockMaxDistance 16 · KitNearWallBounceDistance 10 · SpecCounterAcceptBeats 1.2 · SpecLightningPower 15 · BossSweepLaserPower 20 |

## 5. 보스 · 압축 패턴(P2-02)

| 파일 | 바뀐 것 |
|---|---|
| `InGame/Battle/BossCompressSweepSettings.cs` (새 파일) | 압축 패턴 고화질 그림의 위치 · 크기 · 지나가는 시간 · 커브 설정 에셋(`Resources/BossHiRes/CompressSweepSettings`). `ToolFrames` 연결 지점(에디터 · 개발용 빌드): 도구가 내보내기 전 그림을 바로 넣어 봄 — 없으면 Resources 폴더 그림 |
| `InGame/Component/Controller/Boss/Commands/BossSpecCommands.cs` | 압축 패턴에 고화질 그림 지나가기(원근 카메라 대응, 압축 공간 가운데 기준 월드 고정 경로), 패턴 동안 결투자 피격 없음, 끝나면 압축 바닥 위에 내려놓기, `ToolFrames` 우선 |
| `InGame/Battle/BossTerrainBlock.cs` · `Boss/Commands/BossSqueezeCommand.cs` | 그림이 길게 지나가 사이클이 밀려도 좁힌 맵이 먼저 풀리지 않게 유지 연장 |
| `InGame/Component/Controller/Boss/BossBarPlanner.cs` · `GameDefine.cs` | 페이즈에 들어가면 정해진 첫 패턴(`BossPhaseOpeningPatterns`)을 차례대로. 큰 스킬(오버드라이브)은 스스로 고르지 않고 테스트 키 목록에서도 뺌 |
| `Editor/BossHiResTextureImport.cs` (새 파일) | `Resources/BossHiRes/` 아래 그림을 스프라이트 · 큰 크기 그대로(최대 4096) 가져오기 |
| `InGame/Battle/BossCompressSweepPanel.cs` | 내용 없음(오버레이로 옮김) — **이 파일과 .meta 는 지워도 된다** |

## 6. 메인 데이터 (킷 ‘게임에 넣기’ 결과)

코드가 아니라 데이터. 킷 도트 편집기의 ‘게임에 넣기’가 메인 형식으로 직접 쓴다.
- `Assets/Art/Sprite/MoriKit/<그림 이름>/…png` (+ .meta) — 동작 스프라이트
- `Assets/AddressableAssets/Animation/<번호>/<동작>.anim` — 예: 2026/11/30 `1004/Counter.anim` 의 반복 재생(LoopTime)이 꺼짐(킷 그림이 1회 재생 ‘once’ 라서)
- `Assets/Resources/BossHiRes/…` — 압축 패턴 고화질 그림
- `Assets/Art/Font/NanumGothic/NanumGothic-Regular SDF.asset` — 새 글자를 그릴 때 유니티가 스스로 다시 만든 폰트 글자 묶음(코드 수정 아님)
