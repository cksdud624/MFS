# Mori 킷 (Assets/MoriKit)

이 폴더는 MFS 게임을 만드는 작업 도구(킷)다: 이펙트 · 연출 · 도트 작업, 그리고 앞으로는 게임 화면 위에 띄우는 작업 오버레이(실시간 조절 · 패턴 실행).
프로젝트 맨 위의 `CLAUDE.md`는 프로그래머가 쓴 **메인 게임 코드의 규칙**이고, 이 파일은 **킷 작업의 규칙**이다.
킷을 작업할 때는 이 파일이 우선한다. 메인 코드를 읽고 고칠 때는 맨 위 `CLAUDE.md`의 구조와 규칙을 따른다.

## 가장 중요한 원칙: 의존은 한 방향 (2026/11/30 바뀜)

예전 원칙("킷과 메인의 철저한 독립, 킷은 메인을 참조하지 않는다")은 **폐기했다.** 서로 떨어져 있으면 킷에서 본 것과 게임이 달라져 직관적으로 작업할 수 없었다.

- **킷 → 메인: 허용.** 킷은 메인의 패턴 · 보스 상태 · 전투 규칙 · 설정 에셋 · 테이블을 직접 읽고, 실행하고, 바꾼다. 킷에서 바꾼 값이 곧 게임이 쓰는 값이다(따로 변환해 내보내는 단계를 되도록 없앤다).
- **메인 → 킷: 금지.** 메인 코드는 킷을 모른다. 킷 폴더를 통째로 빼도 메인은 그대로 컴파일되고 동작해야 한다(배포 빌드).
  - 킷이 메인을 다뤄야 하면 **메인 쪽에 킷과 상관없는 일반적인 연결 지점**(이벤트, 공개 함수, 설정 에셋)을 연다. 예: `EditorTestKeys`의 이벤트를 `ControllerBossAI`가 구독하는 방식, `BossCompressSweepSettings` 에셋.
  - 메인 코드에 `Mori.*` 네임스페이스나 킷 타입을 쓰지 않는다.
  - 예외: `MoriFx.Runtime`(연출 재생기 · 셰이더)은 게임 빌드에 들어가는 **게임 런타임 모듈**로 본다. 메인(`KitFxBridge`, `BattleFeel`)이 이미 쓰고 있다. 작업 도구(Core · Tool · Editor)와 섞지 않는다.
- **배포용 분리:** 작업 도구 코드는 배포 빌드에 들어가지 않게 한다(지금은 `UNITY_EDITOR` 제약). 개발용 빌드에 넣을 수 있게 정의 기호(예: `MFS_DEVTOOLS`)로 바꾸는 것은 오버레이 설계안에서 정한다.
- **어셈블리 주의:** 메인 스크립트는 asmdef 없이 `Assembly-CSharp`로 컴파일된다. 유니티에서는 **asmdef 어셈블리(`MoriKit.Tool` 등)가 `Assembly-CSharp`를 참조할 수 없다.**
  **결정(2026/11/30): A안.** 메인을 직접 다루는 킷 코드(오버레이)는 asmdef 없는 `Assets/MoriKit/Overlay` 폴더에 두어 `Assembly-CSharp`로 컴파일한다.
  메인을 asmdef로 나누는 B안은 프로그래머와 합의할 때까지 하지 않는다. 기존 킷 asmdef 는 함부로 옮기거나 지우지 않는다.
  오버레이가 킷 그림 도구(ArtLib · 작업실 · 내보내기)를 쓰도록 `MoriKit.Tool` 은 자동 참조(autoReferenced: true)로 바꿨다(2026/11/30). `UNITY_EDITOR` 제약은 그대로라 배포 빌드에는 안 들어가고, 그것을 쓰는 오버레이 코드는 `#if UNITY_EDITOR` 로 감싼다.
  같은 어셈블리에 들어가면 "메인 → 킷 금지"를 컴파일러가 막아 주지 못하므로, 킷 쪽 코드는 정의 기호와 네임스페이스로 구분하고 메인에서 쓰지 않는다.
- **메인 코드 수정:** 사용자가 요청한 작업이면 메인 스크립트도 고친다(맨 위 `CLAUDE.md` 규칙: `#region`, 한국어 주석, 날짜 주석, CRLF 등).
  프로그래머 코드를 고친 것은 사용자에게 알리고, 프로그래머 리뷰용 수정 내역 문서에 남긴다. 씬(`.unity`) · 프리팹 · `ProjectSettings/` · `Packages/` · 폴더 구조 변경은 사용자와 먼저 정한다.
- 메인 테이블(`.tsv`)은 `.tsv` · `.bytes` · `TableManifest.json` · 생성 코드가 한 세트라 프로그래머의 영역이다. 킷은 "이 줄을 넣으면 된다"는 **제안 TSV**까지만 만든다.
- **킷은 게임 상태를 몰래 바꾸지 않는다.** 오버레이가 마우스를 풀거나 입력을 막는 것처럼 게임 상태를 건드리면, 열려 있는 동안만 하고 닫을 때 원래대로 되돌린다.
  (예: 예전 "게임 입력 막기"를 켜 두면 MFS 최신 빌드에서 타이틀 → 게임 로딩이 끝나지 않았다. 그래서 기본값을 끔으로 두었다.)

## 킷이 지키는 메인 쪽 규칙

- 킷 카메라에 `MainCamera` 태그를 붙이지 않는다. MFS는 `Camera.main`으로 게임 카메라를 찾고, Zone 스트리밍과 카메라 연출이 그것을 쓴다.
- `Assets/StreamingAssets`, `Assets/MoriFxGame`, `Assets/MoriFx`, `Assets/_backup` 같은 메인 폴더에 파일을 만들지 않는다.
- 킷 데이터는 `Assets/MoriKit/Data~`에만 둔다. 끝의 `~` 때문에 유니티가 에셋으로 가져오지 않고 빌드에도 안 들어간다.
  **`Data~`는 사용자의 도트 원본(PSD)과 작업 데이터다. 지우거나 통째로 덮어쓰지 않는다.**
- 텍스처 임포트 규칙(`Editor/MoriTextureImport.cs`)은 킷 폴더 안의 파일에만 적용한다.
- MFS는 새 Input System 전용이다. 킷 입력은 `MORI_INPUTSYS`(asmdef의 versionDefines)로 새 Input System을 쓴다.
- MFS의 Play는 항상 `BootStrap`에서 시작한다(`DefaultSceneSetter`). 킷은 메뉴 **Mori ▸ 킷 켜고 플레이**로 어느 장면 위에서든 뜬다.

## 메인 구조 요약 (읽기 전용 참고)

- Unity 6000.6.8f1, URP 2D, Addressables, UniTask, R3, FMOD.
- 씬 흐름: `BootStrap` → `Title` → `Main`. `Main.unity`에는 시스템 오브젝트만 있고, 맵은 Zone 프리팹(`Assets/AddressableAssets/Zone/(번호).prefab`)을 격자로 잇는다.
- 카메라: 원근(Perspective). `CameraDirector`가 플레이어를 따라가고 Zone 밖은 보여 주지 않는다.
- 애니메이션: `AnimationPlayer`가 `Assets/AddressableAssets/Animation/(번호)/`의 `.anim` 클립을 상태에 들어갈 때 바로 바꿔 튼다.
  종류는 7개(`Idle`, `Move`, `Jump`, `Fly`, `Attack`(번호), `Damage`, `Death`), 클립 이름은 소문자(`1001/idle`, `1001/attack1`). 좌우는 `SpriteRenderer.flipX`.
- 이펙트: `Assets/AddressableAssets/Effect/(번호)/` 프리팹. 좌우는 Y축 180도 회전(`EffectDirection`).
- 킷의 동작 흐름(연결 동작, 레디 → 레디 엔드, 착지, 뒤돌기 등)은 지금 메인 구조로는 재생할 곳이 없다. 애니메이션 사양은 프로그래머와 정하기 전까지 내보내기 형식을 정하지 않는다.

## 내보내기

- 예전 내보내기(그림 · 연출 카드 · 런타임 옮기기 — KitExport)는 2026/11/30 정리 6에서 지웠다. 메인 폴더에 킷 전용 형식으로 썼기 때문이다. PNG 만들기만 `KitPng` 로 남김.
- 지금 쓰는 내보내기는 메인 형식으로 바로 쓴다: `MainClipExport`(연출 클립), `BossArtExport`(압축 패턴 고화질 프레임 → `Assets/Resources/BossHiRes/...`).
- 킷 → 메인 의존이 허용되었으므로, 앞으로는 내보내기보다 **메인 데이터를 직접 편집하는 방식**을 먼저 고려한다.

## 방향 (2026/11/30)

- 작업 방식: **메인 게임 화면 위의 작업 오버레이(` + O, `Assets/MoriKit/Overlay`)에서 실시간으로 조절하고 패턴을 돌려 본다.** 창: 안내 · 패턴 실행 · 판정 보기 · 압축 그림 · 수치 조절 · 그림 작업.
- 2026/11/30 : 한 번 정리하면서 연출 · 프리팹 편집 같은 기능까지 지웠다가 **모두 되돌렸다.** 사용자가 원한 것은 "기존 기능은 그대로 두고, 미리보기 결투장만 실제 인게임 화면으로 바꾸는 것"이다.
  **킷 기능을 지울 때는 무엇이 사라지는지(특히 연출 · 프리팹 · 그림 편집 기능)를 목록으로 보여 주고 사용자 확인을 받은 뒤에만 지운다.**
- 2026/11/30 정리 1묶음(사용자 승인): 곡 · 노트 에디터(ChartEditor · EditorField · RhythmLook), F2 튜닝 패널 화면(TunePanel — 값 저장소는 TuneStore.cs 로 남김),
  킷 결투장 화면 정보(PreviewHud), 프리팹 탭(FxPanel — FxTest 는 CardPanel.cs 로 옮김), 작업실에 숨겨 둔 단추(확대 · 처음 위치로 · 저격수 · 쿨타임 없음 · 곡 · 배경 · 맵 · 표시 · 그림 내리기/배율)를 지웠다.
  2묶음(사용자 승인, 2-1 · 2-2): 킷 자체 결투장을 통째로 지웠다 — Core/Fight · Core/Rhythm · Core/Common, StageDraw · StageSprites · StageWorld · FxField · StagePost(화면) · PrefabFx(킷 재생기),
  킷 소리(Audio · AudioGuard) · 설정(GameSettings) · 조작 키(ActInput · KeyBinds) · 튜닝 값(TuneStore) · 곡(ChartStore) · 보스 실행표(BossScriptFiles), AnimFlow 의 캐릭터 흐름,
  연출 탭의 화면 기본값(후처리 · URP 카메라 · 색 진단), 도트 편집기의 판정 보기 · 결투 멈춤. 남긴 것: PostSettings.cs(그림 크기 PPU), FxStores.cs(연출 카드 저장소 · 순간 이름표 · 예전 프리팹 연결 · PrefabFx.HeroSide).
- 2026/11/30 정리 3 · 4: 스타일(MoriStage.uss)에서 안 쓰는 규칙 · 덮인 줄을 뺐고 MoriUI.uss 는 불러오지 않는다(새 클래스 이름은 다른 USS 와 겹치지 않게 머리말을 붙인다 — 예: ws- · fd- · wb-).
  도트 편집기는 partial 로 나눴다: SpriteEditor.cs(필드 · 생성자 · 열고 닫기) + .FileWindow · .Menus · .Drawing · .Timeline · .Import · .Selection · .Export · .Keys.
  **필드(특히 static 초기값)는 SpriteEditor.cs 한 곳에만 둔다** — partial 파일 사이 static 초기화 순서는 정해져 있지 않다.
- 2026/11/30 정리 6: 연출 탭도 partial 로 나눔(CardPanel.cs + .Moments · .Build · .Tweak · .Timeline, 필드는 CardPanel.cs 에만). 작업실의 ‘킷 결투장이면’ 갈래 제거,
  F2 · F5 등 쓰지 않는 키 · 리듬 입력(Keys) · ReadyPlay · 예전 프리팹 연결(prefabs.json · FxStore) · KitExport 를 지웠다. 메인 코드 수정 내역은 Assets/MoriKit/MAIN-CHANGES.md.
  작업실 미리보기는 늘 실제 게임(RealGameView · RealFx). 킷은 더 이상 게임의 프레임 설정(수직 동기화 · 프레임 상한)을 바꾸지 않는다.
- 킷은 플레이를 시작하면 숨긴 채로 시작한다(F10 으로 연다).
- 작업실 미리보기 칸 = 실제 전투 화면(`Tool/RealGameView.cs`): 메인 카메라 · 게임 화면 정보(BattleStageView) · IMGUI 표시를 화면 크기 텍스처로 받아 칸에 줄여 넣는다.
  메인 쪽 통로는 `InGame.Battle.ToolScreenTarget`(킷을 모름), 텍스처를 통로에 넣는 일은 오버레이(`DevOverlay.WatchKit`)가 한다. "게임 UI" 줄에서 화면 정보 · 표시 그림을 켜고 끈다.
- 편집하는 동안(미리보기를 조작하지 않는 동안) 게임을 멈추고 게임 입력 · 테스트 키를 막는다. 작업 오버레이(` + O)는 작업실 위에서도 쓰고, 판정 그림은 미리보기 칸 자리로 줄여 옮긴다.
- 연출 카드 미리보기는 실제 게임 연출 재생기(`MoriFxPlayer.Main`)로 실제 캐릭터 위에서 재생한다(`Tool/RealFx.cs`, 실제 캐릭터 자리 · 그림 띠는 `Overlay/OverlayRealFxLink.cs`).
  빠른 조율(fx-tweaks)도 실제 재생기가 프리팹을 만들 때 입힌다(`MoriFxPlayer.Spawned`). 줌 · 화면 후처리 효과(빛 번짐 · 색수차 등)는 아직 실제 게임에 잇지 않았다.
- 순간 전체 미리보기(`Overlay/OverlayMoment.cs`): 게임은 멈춘 채 연출 탭 카드 시간에 맞춰 메인 클립 · 메인 이펙트 프리팹 · 판정(AttackCommand/AttackHitBox 표) · 전진을 실제 플레이어 위에 그린다(되감기 · 개별 보기). 지금은 검기 1~3타 · 적중 · 대쉬.
  실제 게임이 트는 카드 목록은 `RealFx.GameKeys`(대쉬 · 점프 · 착지 · 카운터 자세 카드는 게임에서 안 나온다). ‘실제로 해 보기’(`OverlayRealRun`)는 실제 입력으로 동작시키는 방식(되감기 없음).
- 정리 1단계(2026/11/30): 실제 전투 화면일 때 킷 결투장에만 듣는 단추는 숨김(배율 · 처음 위치로 · 저격수 · 쿨타임 없음 · 곡/음악/노트 에디터 · 배경 · 맵 · 표시 줄 · 그림 크기의 내리기/배율/방향 · 편집기 판정 보기 · 연출 화면 기본값), F2 · F5 막음.
  연결: 자리 바꾸기 → 실제 플레이어 ↔ 결투자, 결투자 공격 → ‘결투자 멈춤’(ControllerBase.Suspend), 캐릭터가 이 동작 고정 → 실제 플레이어에 그 그림(`Overlay/OverlayKitActions.cs`). 코드는 지우지 않았다.
- 압축 패턴 결투자 이동 그림(2026/11/30): 다른 도트 그림과 같은 시스템. 도트 편집기 그림 목록의 boss-compress-front / back 을 연다(처음 열면 지금 게임 그림 ¼ 크기가 첫 컷). 열고 있으면 미리보기 위에 ‘압축 패턴’ 줄(→ · ← 지나가기, 지나가는 시간, 커브 프리셋, 초당 프레임). 작업실이 보이는 동안 메인은 킷 그림으로 지나간다(`BossCompressSweepSettings.ToolFrames`, 오버레이 `KitSweepLink`). 편집기 ‘게임에 넣기’ = 동작 그림은 메인 클립, 압축 그림은 고화질 그림 폴더(컷 길이를 초당 프레임으로 펼침).
- 숨겨 둔 킷 결투장 · 곡 · 노트 에디터 · 결투자 공격 · 저격수 등은 아직 지우지 않았다. 지울 때는 목록을 보여 주고 승인받는다.

## 사용자와 일하는 방식

- 대답, 설명, 보고는 **한국어**로 한다.
- **질문("어디서 조절해?", "맞아?" 등)에는 답만 한다. 요청 없이 작업을 시작하거나 수정하지 않는다.**
- 사용자가 의견을 물으면("너의 생각은?") 제안하고, "ㅇㅇ / 진행 / ok" 같은 승인을 받은 뒤에 작업한다.
- 커밋과 푸시는 요청받았을 때만 한다(사용자가 Sourcetree로 직접 한다). main에 직접 넣지 않는다.
  커밋에는 작업한 파일만 담는다. 유니티가 저절로 바꾼 파일(폰트 SDF, `ProjectSettings` 등)은 담지 않는다.

## UI 규칙 (킷 화면을 고칠 때 항상)

- **대비:** 글자와 배경의 색상·명암 대비를 충분히 둔다(흰 배경에 흰 글씨 같은 문제 금지). 입력 칸은 배경 #1C2333, 테두리 #7C8AA8, 흰 글씨, 포커스 시 노란 테두리를 쓴다.
- **크기와 간격:** 글씨 잘림, 요소 겹침, 눌리지 않는 버튼이 생기지 않게 한다. 버튼은 최소 28px.
- **이미 꽉 찬 줄에 버튼을 더하지 않는다.** 예전에 꽉 찬 편집기 줄에 버튼을 더했다가 레이아웃이 넘쳐 캔버스와 타임라인이 사라진 적이 있다. 자리가 없으면 옆 패널 등 여유 있는 곳에 둔다.
- **입력 칸에서 단축키가 먼저 반응하지 않게 한다.** 글을 입력하는 동안 킷 단축키가 입력을 가로채면 안 된다(`SpriteEditor.IsTypingEl` 같은 가드를 모든 단축키 처리에 둔다).

## 검증

- 코드를 고쳤으면 컴파일 오류가 0개인지 확인한다. 유니티 콘솔 또는 프로젝트 맨 위 `CLAUDE.md`의 "1. 컴파일 확인" 방식(`dotnet build`)을 쓴다.
  킷은 별도 어셈블리라서 킷 csproj(`MoriKit.Tool.csproj` 등)도 빌드 대상이다.
- 메인 쪽 경고(xNode, FMOD 등)는 메인의 것이라 고치지 않는다. 킷 쪽 경고만 정리한다.
- 확인하지 못한 것(예: 플레이 모드에서 키 입력)은 숨기지 않고 사용자에게 무엇을 눌러 무엇을 보면 되는지 알려 준다.
