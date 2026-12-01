using UnityEngine;

namespace Common
{
    //전투 연출의 값: 박자, 타격감, 전투 화면 색, 화면 효과
    public static partial class GameDefine
    {
        #region Beat
        //전투의 박자 (mori-kit 결투의 박 시계). 박을 세는 것은 BattleContext.Beat이고, 여기에는 바뀌지 않는 값만 둔다
        //테이블로 차후 관리해야하는 부분
        //전투의 템포. 2026/11/26 회의에서 테스트 기준으로 정한 값이다
        public const float BattleBpm = 170f;
        //한 박의 길이(초)
        public const float BeatSeconds = 60f / BattleBpm;
        //정박으로 보는 오차(초). 박에서 이만큼 안쪽에 시작한 공격이 정박 공격이다
        public const float OnBeatWindow = 0.07f;
        //정박 공격의 위력 배율
        public const float OnBeatPowerMultiplier = 1.5f;
        #endregion

        #region Hit Feel
        //mori-kit 타격감 (테이블로 차후 관리해야하는 부분). 히트스톱(초)은 그 동안 시간이 HitStopTimeScale 배로 느려지고,
        //흔들림은 1080p 기준 px(시간이 지나며 줄어든다), 섬광은 화면을 덮는 색의 진하기다
        public const float HitStopTimeScale = 0.12f;
        //전투 전체 빠르기. 1이면 mori-kit 그대로, 낮을수록 모든 것(움직임 · 박 · 패턴)이 같이 느려진다
        public const float BattleTimeScale = 1f;
        public const float ShakeDecay = 9f;
        //흔들림 px의 기준이 되는 화면 높이
        public const float ShakeReferenceHeight = 1080f;
        //이보다 작은 흔들림(px)은 보이지 않아서 흔들지 않는다
        public const float ShakeMinPixels = 0.3f;
        public const float FlashFadeSpeed = 2.5f;
        //맞힘 (박에 맞춘 공격은 조금 더 멈춘다)
        public const float HitStopHit = 0.03f;
        public const float HitStopOnBeatHit = 0.05f;
        //카운터 성공
        public const float HitStopCounterSuccess = 0.14f;
        public const float ShakeCounterSuccess = 16f;
        public static readonly Color FlashCounterSuccess = new(1f, 0.6f, 0.95f, 0.45f);
        //카운터 크래시
        public const float HitStopCrash = 0.16f;
        public const float ShakeCrash = 18f;
        public static readonly Color FlashCrash = new(1f, 1f, 1f, 0.6f);
        //월 바운스
        public const float HitStopWallBounce = 0.07f;
        public const float ShakeWallBounce = 14f;
        //플레이어가 맞음
        public const float ShakePlayerHurt = 10f;
        //연출 카드 1U = 메인 몇 단위인지 (mori-kit FightUnit.S = 0.64 / 3 의 역수) · 카드 그림 기준 PPU
        public const float FxUnitScale = 3f / 0.64f;
        //플레이어 휘두르기 · 대시의 그림을 mori-kit 연출 카드(hero.slash1~3 · hero.dash)로 그린다.
        //켜면 메인 이펙트 프리팹은 공격 판정만 들고 다니고 그림은 숨긴다. 끄면 예전처럼 메인 이펙트를 그린다
        public const bool UseKitSwingFx = true;
        public const float FxSpritePpu = 100f;
        //연출 재생기가 그리는 그림의 그리기 순서
        public const int FxSortingOrder = 100;
        //연출 카드 그림 트랙의 초당 장 수를 알 수 없을 때 쓰는 값 (Fx/Clips/{이름}/_fps.txt가 없을 때)
        public const float FxClipDefaultFps = 12f;
        //전투 효과음 전체 크기 (BattleSfx)
        //테이블로 차후 관리해야하는 부분
        public const float BattleSfxMasterVolume = 0.8f;
        #endregion

        #region Battle Stage Color
        //전투 화면 연출의 색 약속 (mori-kit StageLook). 화면 이펙트(고리, 불꽃)와 글자, 표식이 같은 뜻에 같은 색을 쓴다
        public static readonly Color StageColorAttack = new(0.25f, 0.88f, 1f);
        public static readonly Color StageColorCounter = new(1f, 0.32f, 0.86f);
        public static readonly Color StageColorDash = new(1f, 0.80f, 0.22f);
        public static readonly Color StageColorJump = new(0.58f, 1f, 0.32f);
        public static readonly Color StageColorHurt = new(1f, 0.25f, 0.3f);
        public static readonly Color StageColorStance = new(0.56f, 0.52f, 1f);
        public static readonly Color StageColorGold = new(1f, 0.82f, 0.3f);
        public static readonly Color StageColorSoft = new(0.82f, 0.85f, 0.92f);
        public static readonly Color StageColorMagenta = new(1f, 0.32f, 0.86f);
        #endregion

        #region Screen
        //화면을 덮는 페이드 프리팹. AssetPathUI 아래에 있다. 에디터 메뉴 UI > Build Screen Fade View가 만든다
        public const string UIScreenFadeView = "ScreenFadeView";
        //캔버스 순서. 페이드는 게임 화면을 덮되, 검은 화면 위에서도 대사는 읽혀야 하므로 말풍선이 그보다 위에 온다
        public const int SortingOrderScreenFade = 90;
        public const int SortingOrderDialogue = 100;
        //목표와 대화 아이콘 프리팹. AssetPathUI 아래에 있다. 에디터 메뉴 UI > Build Marker View가 만든다
        public const string UIMarkerView = "MarkerView";
        //화면 왼쪽 위의 퀘스트 안내 프리팹. AssetPathUI 아래에 있다. 에디터 메뉴 UI > Build Quest View가 만든다
        public const string UIQuestView = "QuestView";
        //화면 위쪽 가운데의 보스 체력바 프리팹. AssetPathUI 아래에 있다. 에디터 메뉴 UI > Build Boss View가 만든다
        public const string UIBossView = "BossView";
        //아이콘과 퀘스트 안내, 보스 체력바는 게임 화면의 일부라서 페이드가 덮을 때 같이 가려지게 페이드보다 아래에 둔다
        public const int SortingOrderHud = 80;
        //시나리오 FadeIn/FadeOut이 늘 쓰는 시간(초). 표에서는 정하지 않는다
        public const float ScreenFadeDuration = 0.5f;
        //시나리오 Zoom에서 시간을 적지 않았을 때, 그리고 대화 확대와 연출 구간 끝의 카메라 복귀에 쓰는 시간(초)
        public const float CameraZoomDuration = 0.5f;
        //카메라가 따라갈 때 플레이어 발밑에서 화면 가운데까지의 높이. 발밑이 화면 아래쪽에 오게 해서 위쪽 발판과 하늘이 보이게 한다
        public const float CameraFollowHeight = 8.2f;
        //카메라가 플레이어를 따라잡는 데 걸리는 시간(초). 0이면 딱 붙어서 움직이고, 클수록 늦게 따라온다
        public const float CameraFollowSmoothTime = 0.15f;
        #endregion
    }
}
