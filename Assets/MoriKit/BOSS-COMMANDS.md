# 킷 ↔ 메인(MFS) 보스 표

킷 결투자는 메인 보스 표(`Boss` · `BossPattern` · `BossCommand` · `AttackCommand` · `AttackHitBox`)를 **읽어서 그대로 움직일 수 있다**. 박자 위에서 패턴을 실험하고, 그 결과를 같은 형식의 표로 돌려주는 것이 목적이다.
킷은 메인 표와 메인 코드를 **읽기만** 한다. 메인 폴더에는 쓰지 않는다.

## 실행 방식 (튜닝 F2 › 결투자 › 패턴 진행 › 메인(MFS) 보스 표, 다음 판부터)

| 값 | 결투자를 움직이는 것 |
|---|---|
| 0 | 킷 패턴(기존) |
| 1 | 킷 패턴을 메인 명령으로 바꾼 것 (`BossExport`) — 변환이 맞는지 확인 |
| 2 | 킷 백업 폴더/`보스표`의 TSV — ‘보스 표 만들기’로 뽑아 손으로 고쳐 실험 |
| 3 | 메인 `Assets/.Table`의 표 그대로 (읽기만) |

## 코드 위치

- `Core/Fight/BossTables.cs` — 메인 표 읽기(칸 이름 · 단위 = 메인과 같음)
- `Core/Fight/DuelScript.cs` — 표대로 결투자를 움직이는 곳(패턴 고르기 · 명령 실행)
- `Core/Fight/BossExport.cs` — 킷 패턴 → 메인 표 줄(환산 규칙은 파일 맨 위 설명)
- `Tool/BossScriptFiles.cs` — 실행 방식에 따라 표를 고름

## 메인과 같게 한 것

- 패턴 고르기: 페이즈 · 가중치 · 쿨타임 · 좌우 거리 통과 → 우선순위가 가장 높은 것끼리 가중치로 뽑기 → 후보가 둘 이상이면 바로 앞 패턴 빼기
- 끝까지 한 패턴 → `RecoveryDuration` 쉬기, 끊긴 패턴 → `Boss.IdleDuration` 쉬기
- `Attack` — 콤보 단계마다 `AttackTime` 뒤 다음 단계, 앞 공격 뒤 콤보 풀림(0.3초)을 기다림, 전진 = `AdvanceDistance`(시간이 있으면 그동안 나아가며 판정)
- `Approach` · `Retreat` — 좌우 거리 · 최대 시간 · 막힘에서 멈춤
- 단위: 메인 1칸 = 킷 `FightUnit.S`, 데미지 메인 = 킷 × 0.5, 판정 높이 기준 = 몸 중심 1.15칸(Object 1004 ColliderOffset.y)

## 메인에 없는 새 명령 (킷 참고 구현 → 메인으로 옮길 후보)

메인 `BossCommand`를 상속해 `Parse` · `Run`을 만들고 `BossCommandFactory`에 이름을 등록하는 방식에 그대로 맞춘다. 값 칸은 메인과 같이 2개.

| 명령 | Param1 | Param2 | 동작 | 왜 필요한가 |
|---|---|---|---|---|
| `Sync` | 박 격자(4 = 마디 첫 박) | — | 다음 격자 박까지 기다린다. 그 박이 이 패턴의 0박 | 패턴이 음악 마디에 맞춰 시작 |
| `UntilBeat` | 박 | — | 패턴 0박부터 그 박이 될 때까지 기다린다 | `Approach`가 일찍 끝나도 박에 맞춰 침. `Wait`(초)로는 어긋남 |
| `Leap` | 최고 높이(칸) | 체공(초) | 플레이어가 있던 자리로 뛰어 착지 | 내려찍기 |
| `Shoot` | 속도(칸/초) | 수명(초) | 플레이어 쪽으로 탄 하나 | 에너지탄 · 유도탄 |
| `Telegraph Projectile` | — | — | 원거리 예고 종류 | 탄 예고 |

`Sync` · `UntilBeat`은 메인에 음악 박자 시계(BPM · 시작 오프셋)가 있어야 한다. 킷은 노트 차트의 Beat · Offset을 쓴다.

## 메인으로 옮길 때 주의

- 킷의 예고 화면(색 · 줄어드는 원 · 위험 구역)은 ‘타격 몇 박 전’ 규칙이다. 메인 `Telegraph`는 명령을 만난 순간부터 색을 섞는다.
- 반응 행동(추격 · 빈틈 찌르기 · 밀쳐내기 · 습관 읽기 카운터)은 킷 결투자 고유 기능이다. 메인 표에는 없다.

---

# 메인 이식 현황 (보스 기획 1장 · feature/boss-kit)

킷의 박 기반 보스(`Core/Fight/DuelBoss.cs` · `DuelMap.cs`)를 메인 보스 구조(표 + 커맨드)로 옮기는 일. 작은 단계로 나눈다.

## M1 — 박 시계 + 근접 4종 (넣음 · 메인에서 미확인)

- `Boss/BossBeatClock.cs` — 보스마다 박을 센다(170 BPM, 지금은 음악과 안 묶음. 음악을 붙이면 `Now`만 음악 재생 위치로).
- 새 커맨드 `Sync`(Param1 = 격자 박), `UntilBeat`(Param1 = 패턴 0박부터 박). `BossCommandFactory`에 등록.
- 표: BossPattern 109 ~ 112, BossCommand 109010 ~ 112080, AttackCommand 100411 ~ 100414(공격 7 · 77 · 8 · 88), AttackHitBox 10040701 ~ 10040802.
  - 109 2단 베기 · 110 돌진하며 베기 · 111 차징 카운터 · 112 페이크
- 표를 바꿨으므로 **Table › Update Table** 을 한 번 돌려야 게임에 들어간다.
- 기존 101 ~ 108 은 그대로(초 기준). 박에 맞추려면 맨 앞에 `Sync`, `Wait` 대신 `UntilBeat`.

## M2 — 몸이 움직이는 공격 (넣음 · 메인에서 미확인)

- 새 커맨드: `Leap`(최고 높이 칸, 체공 박) · `Hover`(높이 칸, 시간 박) · `Dive`(내리꽂는 박) · `Missile`(발 수, 간격 박). 값은 `GameDefine` Boss 구역의 `BossLeap*` · `BossHover*` · `BossMissile*`.
- 몸: `ObjectContext.BeginScriptedMotion` / `SetScriptedVelocity` / `EndScriptedMotion` → `PhysicsController`가 걸음 대신 그 속도로(중력 0이면 세로도). 보스 입력만으로는 높이 · 착지 박을 맞출 수 없어서 넣음.
- 유도탄: `InGame/Battle/BossMissile.cs` — 유도 1.44초 → 직진, 지형에 박혀 0.8초, 수명 2.4초, 카운터 자세에 닿으면 무효화.
- 표: BossPattern 113 도약 내려찍기 · 114 유도탄 소량 · 115 유도탄 대량 · 116 공중 내려찍기, BossCommand 113010 ~ 116060, AttackCommand 100415(공격 9 = 착지 내려찍기), AttackHitBox 10041001 · 10041002.
- 남은 것: 얇은 지형 뚫고 착지, 폭격 기둥(M3 `Spike`) 붙이기.

### (원래 계획)

| 패턴 | 필요한 커맨드 | 킷 참고 |
|---|---|---|
| 도약 내려찍기 | `Leap`(높이, 체공 박) — 체공 중 플레이어 추적(최대 12칸), 착지 = 플레이어 발밑, 얇은 지형 통과 | `Duel.LeapArc` + `Pattern.Home`, `LandY` · `LandX` |
| 폭격 → 공중 내려찍기 | `Hover`(떠서 따라다니기), `Dive`(강하 박) | `DuelBoss.AirMove`, `FireBossStep` Dive |
| 유도탄 대량 · 소량 | `Missile` — 따라오다 방향 고정, 일정 시간(2.4초) 뒤 소멸, 카운터 배리어에 닿으면 무효화 | `FireBossStep` Missile, `TickHazards` 미사일 |
| (모든 체공 패턴) | 공중 가로 속도 상한(이동 속도 × 2) | `StepToward` |

## M3 — 찌르는 데미지 기둥 (할 일)

- `Spike`(바닥 · 천장 · 반대쪽, 예고 박) — 0.06초에 뻗고 0.18초 유지 후 들어감. 카운터 · 배리어 관통.
- **피할 시간 보장**: 기둥 폭 밖으로 걸어 나갈 시간보다 예고가 짧으면 다음 반박으로 미룸.
- 폭격 기둥은 플레이어 움직임을 앞질러 찌름. 킷 참고: `DuelMap.AddSpike` · `TickSpike` · `SpikeBox`.

## M4 — 지형이 움직이는 패턴 (할 일 · 가장 큼)

메인 Zone 은 고정 콜라이더라 움직이는 지형 콜라이더가 필요하다.

| 패턴 | 동작 | 킷 참고 |
|---|---|---|
| 대지 올리기 · 연속 | 발밑 바닥이 솟음(위에 선 몸 같이 올림) → 다 솟으면 ‘통’ 튀어오름, 솟는 동안 공중의 몸을 아래로 끌어당김 → 천장에서 찍어 누름 | `DuelMap` Lift · `Carry` · `PullDown` · `StickDown` |
| 팅겨내기 · 연속(맵 전체) | 바닥이 ‘통’ 띄움 또는 천장이 ‘쿵’ 내리누름 → 반대쪽에서 찌름 | `Launch` · `Press` · `lastLaunchTop` |
| 좁히기 3종 | 바닥 전체 올림 · 천장 내림, 16박 유지, 다른 패턴과 겹쳐 씀 | `Squeeze` · `FloorH` · 천장 `ceilOn` |
| 움직이는 데미지 기둥 | 결투자가 자기 쪽 끝 위로 체공 → 위 · 아래 무작위 기둥이 솟아 가로로 쓸고 감(바닥 1.4칸 = 점프, 천장은 바닥 + 2.8칸 = 서 있기) | `Sweep` · `WallBox` · `Perch` |
| 맵 뽑아 던지기 · 연속 | 반박 뽑아 들고 던짐 — 배리어 안 통함, 닿기 직전(0.2초) 카운터면 파괴(성공 아님) | `Throw` · `TryBreak` |
| 공통 | 지형이 바뀐 뒤 몸이 묻히거나 결투장 밖으로 나가지 않게 | `KeepInside` |

## 공통 규칙 (킷에서 정함)

- 콤보 이어 쓰기: 패턴이 끝까지 가면 80% 확률로 다음 박에 다음 패턴(짝 우선 4배), 최대 3연속 뒤 쉼. 끊기면 잇지 않음. 킷 참고: `BossChain`.
- 수치(박 · 범위 · 데미지)는 킷 `Pattern.BOSS1` 의 값이 시작값.

## M3 — 찌르는 데미지 기둥 (넣음 · 메인에서 미확인)

- 커맨드 `Spike`(Floor · Ceiling, 폭을 바꾸려면 `Ceiling:7`, 예고 박) — `InGame/Battle/BossSpike.cs`. 0.06초 뻗고 0.18초 유지, 0.12초 들어감. 카운터 관통(자세가 풀리고 맞음), 대시 무적은 피함.
- 피할 시간 보장(기둥 폭 밖으로 걸어 나갈 시간보다 예고가 짧으면 다음 반박으로), 플레이어 움직임 앞질러 찌름.
- 표: 116 폭격(떠서 2 ~ 6.5박 반박마다 천장 기둥 → 7박 내려찍기), 117 바닥 찌르기.

## M4 — 지형이 움직이는 패턴 (넣음 · 메인에서 미확인)

- 움직이는 지형: `InGame/Battle/BossTerrainBlock.cs` — Kinematic 덩어리(Map 태그)라 위에 서고 밀어 올린다. 솟는 동안 공중의 몸을 끌어당기고, 다 솟으면 튕겨 올림.
- 날아가는 벽: `InGame/Battle/BossWallHazard.cs` — 쓸기 기둥 · 던진 맵(닿기 0.2초 전 카운터면 부서짐).
- 커맨드: `Perch`(결투장 끝 위 체공) · `Lift`(폭, 높이) · `Launch`(Player · Full, 예고 박) · `Squeeze`(Floor · Ceiling · Both, 유지 박) · `Sweep`(Floor · Ceiling · Random, 예고 박) · `Throw`(예고 박).
- 표: 118 움직이는 데미지 기둥 · 119 대지 올리기 · 120 팅겨내기 · 121 연속 팅겨내기 · 122 ~ 124 좁히기 · 125 · 126 맵 던지기.
- 남은 것: 연속 대지 올리기(파도), 좁히기 중 다른 지형 위치 맞추기, 천장은 결투장(Zone) 사각형의 위 끝을 씀.

## 공통 (넣음)

- 결투자 반응: 쉬는 동안 6칸 거리 맞추기(걸음 0.45배), 플레이어 빈틈(빗나간 공격 · 헛된 카운터) 0.45초 안이면 50% 대시 찌르기 — `BossIdleState`.
- 콤보 이어 쓰기 80% · 최대 3연속 — `BossPatternState`. 단계 속도 — `ControllerBossAI.ApplyPhaseSpeed`.

## 프로그래머님께 (구조 바꾼 곳)

- 보스가 입력 대신 정해진 궤도로 움직이는 길(`ObjectContext.BeginScriptedMotion` 등)을 더함 — 도약 · 체공 높이와 착지 박을 맞추려고.
- 카운터: 묶임 0.3초 뒤에도 자세 유지(`CounterHoldRemain`), 묶임 밖에서 받아내면 행동 상태로 들어가 반격.
- `ObjectBase.Context` 공개(결투자가 플레이어 빈틈을 봄), `ObjectContext.Position` · `IncomingAttackerPosition`(근접 카운터).
- 연출 · 소리 · HUD · 궁극기는 `KitFxBridge`(오브젝트마다)에서 시작. 궁극기 키 C는 입력 설정에 칸이 없어 키보드를 바로 읽음.
- CLAUDE.md의 “박은 옮기지 않는다”는 팀장 결정으로 바뀜.

## 결투자의 머리 (넣음 · 메인에서 미확인)

- `Boss/BossBrain.cs` — 킷 결투자 AI(Duel.cs의 IdleNatural · NoteHit · NoteRhythm · NoteWhiff · WantEvade · TryVault · OnRecovered · PickPattern의 쉬는 마디)를 옮김. 보스 입력(걷기 · 점프 · 대시 · 공격 · 카운터)만 내고, 구석 넘어가기만 정해진 궤도.
- 패턴은 마디 첫 박 0.25박 안에서만 시작, 마디마다 쉬는 확률(30% · 18% · 9%), 패턴 뒤 숨 쉴 마디(50% · 30% · 0%).
- 연타(1.6초 안 5타) · 습관(같은 간격 4타) → 반 박 단위 카운터 자세(패턴 중이어도 끊고).
- 아직 안 옮김: 결투자 카운터 공격 타이밍 · 크래시 등급(굿 · 퍼펙트), 발판 따라 점프, 시선(돌아서 걷기), 패턴별 선호 거리 접근.

## 피아노 건반 (넣음)

- `Piano`(건반 수, 유지 박) — 127 피아노 건반 물결. 발밑 건반이 가장 높이(4칸) 솟고 옆으로 0.07초씩 늦게 0.72배씩 낮게 물결, 1박 뒤 같은 물결로 건반 하나 건너 하나씩 천장 기둥(발밑부터).

## 전체 빠르기

- `GameDefine.BattleTimeScale` = 0.85 (Time.timeScale 기본값. 박도 같이 느려짐). 1이면 킷 그대로.
