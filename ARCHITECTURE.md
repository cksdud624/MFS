# 구조 한눈에 보기

Unity 6 2D 액션 게임. 지금 빌드는 Main에 들어가자마자 보스 한 명과 싸우는 보스전이다.
자세한 규칙과 표 칸 설명은 `CLAUDE.md`에 있고, 이 문서는 큰 그림만 적는다.

## 1. 흐름

```
BootStrap ──▶ Title ──▶ Main
(전역 준비)   (메뉴)     GameController
                          ├─ 맵(Zone) 깔기, 카메라
                          ├─ 전투 화면/타격감/소리 만들기
                          ├─ 플레이어 세우기
                          └─ BossBattleController: 보스 세우기 → 설계(표) 넣기 → 싸움 시작
```

- 씬은 `SceneLoader`로 넘기고, 새 씬의 `InitScene`이 끝날 때까지 로딩 화면이 덮는다.
- 모든 객체는 `Awake`/`Start`가 아니라 만드는 쪽이 부르는 `Init(...)`으로 준비한다. 누가 누구를 만드는지가 코드에 그대로 보인다.

## 2. 상태는 Context가 들고, 컴포넌트는 서로 모른다

```
                InGameContext (씬 하나)
                 └─ BattleContext (전투 전체: 박자, 타격감/소리/화면 요청, 위험물 등록부)
                                    ▲
ObjectBase (오브젝트 하나)           │ ObjectContext.Battle
 ├─ ObjectContext  ◀── 상태와 이벤트 ──┤
 ├─ InputContext   ◀── 입력          │
 ├─ Controller (Player / AI / BossAI) ── 입력만 낸다
 └─ 컴포넌트: State(FSM), Physics, Animation, Effect, HitBox, HurtBox, FxBridge ...
```

- 컴포넌트끼리 직접 부르지 않는다. 바꿀 때는 Context의 `SetXxx`를 부르고, Context가 `OnXxxChanged`를 쏜다.
- 플레이어와 보스는 같은 입력 통로(`InputContext`)를 쓴다. 보스 AI도 이동, 공격 버튼, 카운터만 누르고, 판정, 피해, 경직은 플레이어와 같은 길로 처리된다.
- 전투 연출(히트스톱, 흔들림, 효과음, 팝업)은 `BattleContext`에 요청만 하고, 그리는 쪽(`Battle/Feel`, `Battle/View`)이 이벤트를 듣는다.

## 3. 보스는 코드가 아니라 데이터로 조립한다

| 층 | 공통 코드 | 보스마다 다른 것 (표) |
|---|---|---|
| 큰 상태 | `ControllerBossAI` + `Boss/States` (등장 → 쉬기 ⇄ 패턴, 굳음, 페이즈 전환, 쓰러짐) | `Boss.tsv` |
| 패턴 고르기 | `Boss/Patterns`(조건, 우선순위, 가중치), `Boss/Planning`(페이즈 테마와 마디, 반응) | `BossPattern.tsv` |
| 동작 | `Boss/Commands` (커맨드 하나당 클래스 하나) | `BossCommand.tsv` |

보스 하나를 더할 때는 표에 줄만 더한다. 새 동작이 필요할 때만 커맨드 클래스를 하나 만든다.

## 4. 데이터

- 원본은 `Assets/.Table/*.tsv`. 메뉴 **Table > Update Table**이 `.bytes`와 읽는 코드(`Generated/Table`)를 만든다.
- 오브젝트, 캐릭터, 공격, 판정, 상태 효과, 보스, 이야기, 맵, 연출 카드가 모두 표다. 게임 데이터에 JSON 파일은 없다.
- 플레이 중에 손으로 맞춰 보는 수치만 ScriptableObject다(`CombatTuning`, 압축 패턴 그림 설정).

## 5. 폴더

```
Assets/Scripts
├─ Common/            전역, 씬 로더, 에셋 로더, GameDefine(주제별 partial), 상태 머신 같은 틀
├─ Title/             타이틀 메뉴
├─ InGame/
│  ├─ Object/         ObjectBase, 스포너
│  ├─ Context/        InGameContext, BattleContext, ObjectContext, InputContext
│  ├─ Component/      오브젝트에 붙는 기능 (State/ = FSM, Controller/ = 플레이어·AI·보스)
│  ├─ Battle/         BossBattleController, 카운터 규칙
│  │   ├─ Beat/       박자 시계
│  │   ├─ Hazard/     보스가 만드는 위험물과 지형
│  │   ├─ Feel/       타격감, 소리, 예고 표식
│  │   └─ View/       전투 화면 정보
│  ├─ Fx/             연출 카드와 재생기
│  ├─ World/          맵과 Zone (격자 배치, 주변만 불러오기)
│  ├─ Story/          이야기 표 실행기 (지금 Main은 쓰지 않는다)
│  └─ UI/             uGUI 뷰 (프리팹은 Editor/UIPrefabBuilder가 코드로 만든다)
├─ Generated/Table/   표에서 만든 코드 (손대지 않는다)
├─ Editor/            표 갱신, UI 프리팹 빌더, 시나리오 툴, 킷 메뉴
└─ Kit/               에디터 전용 작업 도구 (도트 편집기, 연출 탭, 작업 오버레이)
```

- `Kit`은 게임 코드를 불러 쓰지만 게임 코드는 `Kit`을 모른다. 폴더를 통째로 빼도 게임은 그대로 돌고, 빌드에도 들어가지 않는다.
- 게임 에셋은 모두 `Assets/AddressableAssets`에 두고 Addressables로 읽는다. 연출 재생기와 전투 수치처럼 처음부터 있어야 하는 것은 `GameController`가 전투를 만들기 전에 기다려서 읽는다.

## 6. 아직 남은 정리

- 전투 화면 중 IMGUI로 그리는 것(`BattleHud`, `BattleCues`, `BattleFeel`의 섬광)을 uGUI로 옮긴다. 전투 화면 판(`BattleStageView`)은 uGUI 프리팹으로 옮겼다.
- 이야기(Story)를 다시 켤 때 보스전 흐름과 잇는다.
