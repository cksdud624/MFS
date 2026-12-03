using UnityEngine;

namespace Common
{
    /// <summary>
    /// 코드 곳곳에서 쓰는 enum과 상수. 주제별로 partial 파일을 나눈다: 이 파일(기본: enum, 애니메이션, 에셋 경로, 레이어, 물리),
    /// GameDefine.Combat(이동과 전투 규칙), GameDefine.Boss(보스전), GameDefine.Battle(전투 연출), GameDefine.Story(타이틀, 대화, 이야기, 맵).
    /// static 필드의 초기값은 리터럴만 쓴다. partial 파일 사이의 static 초기화 순서는 정해져 있지 않아서 다른 필드를 참조하면 0으로 읽힐 수 있다
    /// </summary>
    public static partial class GameDefine
    {
        #region Enum
        //씬 이름과 같다. 게임은 BootStrap → Title → Main 순으로 넘어간다
        public enum SceneType
        {
            BootStrap = 0,
            Title = 1,
            Main = 2
        }

        public enum ObjectType
        {
            Object,
            Character
        }

        public enum ObjectState
        {
            Raw,
            Loading,
            Ready,
            Playing,
            Sleep,
            Destroyed,
            Error
        }

        public enum Direction
        {
            Right,
            Left,
        }

        //진영. 공격은 다른 진영의 피격 판정만 맞춘다
        public enum Team
        {
            Player,
            Enemy,
            //NPC. 누구도 때리지 않고 누구에게도 맞지 않는다
            Neutral,
        }

        public enum FSMState
        {
            Ground,
            Air,
            Action,
            Damage,
            Event,
            //쓰러졌다. 가장 높은 단계라 무엇을 하던 중이든 끊고 들어가고, 다시 나오지 않는다
            Dead,
        }

        //Action 상태에서 무엇을 하는지
        public enum ActionType
        {
            Dash,
            Attack,
            Counter,
            //카운터 대기에서 공격을 받아낸 뒤 나가는 반격. 휘두르는 방식은 Attack과 같고 끝날 때까지 맞지 않는다.
            //대시나 카운터로 끊을 수 없고, 상대도 이 공격은 카운터로 받아낼 수 없다
            CounterAttack,
        }

        //AI 행동 상태
        public enum AIState
        {
            Idle,
            Patrol,
            Chase,
            Attack,
        }

        //보스 AI의 큰 상태. 공격 하나하나는 상태가 아니라 패턴(BossPattern)과 커맨드(BossCommand)로 둔다.
        //보스만 쓰는 상태가 필요하면 ControllerBossAI를 상속해서 RegisterStates에 더하고, 값은 100부터 쓴다. 있는 값의 숫자는 바꾸지 않는다
        public enum BossState
        {
            //전투가 시작되기 전. Engage를 기다린다
            Intro = 0,
            //패턴 사이에 쉰다
            Idle = 1,
            //패턴 하나를 골라 끝까지 한다
            Pattern = 2,
            //반격을 맞고 굳어 있다
            Groggy = 3,
            //체력바 하나가 다 깎여서 다음 체력바로 넘어가는 중이다
            PhaseTransition = 4,
            //쓰러졌다. 다른 상태로 넘어가지 않는다
            Dead = 5,
        }

        //곧 올 타격의 종류. 결투자 머리 위의 표식과 예고음, 플레이어가 대응하는 법이 종류마다 다르다
        //(근접은 카운터로 받아내고, 낮은 공격은 뛰어넘고, 돌진은 대시로 빠지고, 카운터 자세는 때리지 않는다)
        public enum ThreatKind { None, Melee, Low, Charge, Counter, Projectile }

        //플레이어 동작 드럼. 동작마다 다른 북을 친다 (공격 스네어, 카운터 크래시, 대시 탐, 점프 킥)
        public enum DrumAction { Attack, Counter, Dash, Jump }

        //전투 화면 이펙트의 종류 (불꽃, 퍼지는 고리, 빛줄기, 가로 충격파, X 표시)
        public enum ScreenFxKind { Sparks, Ring, Rays, HLine, Cross }
        #endregion

        #region Animation
        public enum AnimationType
        {
            Idle,
            Move,
            Jump,
            Fly,
            Attack,
            Damage,
            //쓰러지는 모션. 반복하지 않는 클립이어야 한다. 끝나야 오브젝트가 사라진다
            Death,
            //mori-kit에서 옮긴 공중 · 착지 모션. 클립이 없는 오브젝트는 앞의 모션을 그대로 둔다
            //떨어지는 중 (Fly = 뛰어올라 있는 동안의 점프 본체)
            Fall,
            //공중 점프. 반복하지 않는 클립. 끝나면 Fly로 간다
            DoubleJump,
            //공중에서 내려와 땅에 닿은 순간. 반복하지 않는 클립. 끝나면 Idle이나 Move로 간다
            Land,
            //대시하는 동안 (클립이 없으면 지상은 Move, 공중은 하던 모션)
            Dash,
            //카운터 자세 (클립이 없으면 Idle)
            Counter,
            //카운터 크래시로 튕겨 나갈 때. 반복하지 않는 클립
            CounterCrash,
            //mori-kit 캐릭터 흐름: 행동 → 행동별 준비(ReadyAttack1~3, 1회) → 준비(Ready, 루프) → 준비 끝(ReadyEnd, 1회) → 대기(Idle) → 오래 서 있으면 긴 대기(IdleLong, 1회).
            //입력이 오면 언제든 바로 끊긴다. 클립이 없으면 건너뛴다
            Ready,
            ReadyAttack,
            ReadyEnd,
            IdleLong,
            //걷기 시작 · 멈춤 연결 (1회). 멈춤은 충분히 달린 뒤에만 나온다
            MoveStart,
            MoveStop,
        }
        #endregion

        #region Character Flow
        //mori-kit 캐릭터 흐름 (테이블로 차후 관리해야하는 부분)
        //준비 자세(Ready)를 되풀이하는 시간(초). 끝나면 준비 끝(ReadyEnd) → 대기
        public const float ReadyLoopDuration = 6f;
        //대기(Idle)가 이만큼(초) 이어지면 긴 대기(IdleLong)를 한 번 재생한다
        public const float LongWaitDuration = 8f;
        //이만큼(초) 이상 걸은 뒤 멈춰야 멈춤 모션(MoveStop)이 나온다
        public const float MoveStopMinRunTime = 0.9f;
        //공격 뒤 준비 모션(ReadyAttack1~)을 몇 타까지 그렸는지
        public const int ReadyAttackVariantCount = 3;
        #endregion

        #region Effect
        //Effects/(오브젝트 id)/(EffectType) 프리팹을 찾는다
        public enum EffectType
        {
            Dash,
            Attack,
        }

        //콜라이더 중점에서 대시 방향으로 얼마나 더 띄울지.
        //공격 이펙트는 AttackCommand 테이블의 EffectOffset이 자리를 정하지만 대시는 아직 테이블이 없다
        public const float DashEffectDistance = -1f;
        #endregion

        #region Asset Path
        public const string AssetPathEffect = "Assets/AddressableAssets/Effect/";
        public const string AssetPathAnimation = "Assets/AddressableAssets/Animation/";
        public const string AssetPathUI = "Assets/AddressableAssets/UI/";
        //Zone 프리팹. 이 아래에 Zone 번호로 둔다 (Zone/1001.prefab)
        public const string AssetPathZone = "Assets/AddressableAssets/Zone/";
        public const string AssetExtensionPrefab = ".prefab";
        public const string AssetExtensionAnimation = ".anim";
        //연출 재생기의 에셋. 프리팹과 그림 트랙(폴더 하나가 그림 하나, 안에 _fps.txt)은 폴더째 읽는다 (AssetManager.LoadAllAsync)
        public const string AssetPathFx = "Assets/AddressableAssets/Fx/";
        public const string AssetPathFxPrefabs = AssetPathFx + "Prefabs/";
        public const string AssetPathFxClips = AssetPathFx + "Clips/";
        public const string AssetPathFxSpriteShader = AssetPathFx + "FxSprite.shader";
        public const string AssetPathFxErodeShader = AssetPathFx + "FxErode.shader";
        //그림 트랙 폴더 안에서 초당 장 수를 적는 파일
        public const string AssetNameFxClipFps = "_fps.txt";
        //레이어 프리팹(SpriteLayerSet). 폴더째 읽는다. 킷의 '게임에 넣기'가 (그림 이름).prefab으로 만든다
        public const string AssetPathFxLayers = AssetPathFx + "Layers/";
        //이펙트 정렬 레이어만 비추는 조명. 없으면 이펙트 정렬 레이어는 레이어 프리팹 안의 조명만 받는다
        public const string AssetPathFxOwnLight = AssetPathFx + "OwnLight.prefab";
        //화면 연출 그림(ScreenCutArt)과 규칙(ScreenCutRule). 쓸 때 (이름).asset을 하나씩 읽는다
        public const string AssetPathFxScreenCuts = AssetPathFx + "ScreenCuts/";
        public const string AssetPathFxScreenCutRules = AssetPathFxScreenCuts + "Rules/";
        public const string AssetExtensionAsset = ".asset";
        //플레이 중에 손으로 맞추는 설정 에셋 (ScriptableObject)
        public const string AssetPathSetting = "Assets/AddressableAssets/Setting/";
        public const string AssetPathCombatTuning = AssetPathSetting + "CombatTuning.asset";
        public const string AssetPathCompressSweepSettings = AssetPathSetting + "CompressSweepSettings.asset";
        #endregion

        #region Tag / Layer
        public const string TagMap = "Map";
        public const string LayerHitBox = "HitBox";
        //캐릭터끼리는 서로 밀지 않도록 이 레이어에 둔다. 충돌 매트릭스에서 자기 자신과의 충돌을 꺼둔 상태
        public const string LayerIndependent = "Independent";

        /// <summary>레이어 이름으로 번호를 찾는다. 프로젝트 설정에 없으면 에러를 남기고 false를 돌려준다</summary>
        public static bool TryGetLayer(string layerName, out int layer)
        {
            layer = LayerMask.NameToLayer(layerName);
            if (layer >= 0) return true;

            Debug.LogError($"Layer {layerName} is not defined.");
            return false;
        }
        #endregion

        #region Sorting
        //Order in Layer 구간. 일반 오브젝트 → 캐릭터 → 플레이어 순으로 앞에 그린다
        public const int SortingOrderObject = 0;       //0 ~ 999
        public const int SortingOrderCharacter = 1000; //1000 ~ 1999
        public const int SortingOrderPlayer = 2000;
        //공격 판정을 보여주는 임시 도형. 캐릭터에 가려지면 범위를 읽을 수 없어서 캐릭터보다 앞에 그린다.
        //타격은 예고보다 하나 앞에 그려서 같은 자리의 예고 위에 보인다
        public const int SortingOrderAttackShape = 3000;
        //한 구간에 들어갈 수 있는 개수. 넘어가면 다음 구간을 침범하므로 처음으로 돌린다
        public const int SortingOrderRange = 1000;
        //이펙트 정렬 레이어. 앞의 셋(Effect Back)은 Foreground 뒤, 뒤의 셋(Effect)은 맨 앞에 그린다.
        //씬의 전역 조명이 비추지 않게 빼 두고 Fx/OwnLight와 레이어 프리팹 안의 조명만 받게 해서, 어두운 맵에서도 이펙트를 따로 밝힌다(SortingLayerEffectShared는 빼고).
        //순서는 SpriteLayerSet.Depth(Body 다음)와 ScreenCutRule.Depth와 같다. 프로젝트 설정(Tags and Layers)에 없는 이름은 본체와 같은 곳에 그린다
        public static readonly string[] SortingLayerEffects = { "Effect Back", "Effect Back_1", "Effect Back_2", "Effect", "Effect_1", "Effect_2" };
        //이펙트 정렬 레이어 중 공격 이펙트 프리팹(Effect/, Fx/Prefabs/)이 원래 쓰던 레이어. 공격 이펙트의 밝기가 바뀌지 않게 씬의 전역 조명을 그대로 받고,
        //Fx/OwnLight는 비추지 않는다. 같이 비추면 조명을 두 번 받아 밝아진다
        public const string SortingLayerEffectShared = "Effect";
        //레이어 프리팹이 본체마다 띄우는 정렬 숫자 칸. 같은 이펙트 정렬 레이어에서 두 캐릭터의 레이어가 같은 숫자로 겹쳐 깜빡이지 않게 한다
        public const int SpriteLayerBandStep = 10;
        public const int SpriteLayerBandCount = 100;
        //화면 연출이 이펙트 정렬 레이어 안에서 그리는 순서. 레이어 프리팹은 본체의 순서(플레이어 2000, 판정 도형 3000 아래) + 숫자 칸까지 쓰므로 그보다 위에 둔다.
        //1000으로 두면 플레이어와 보스의 레이어가 화면 연출 위로 올라온다
        public const int ScreenCutSortingOrder = SortingOrderAttackShape + SpriteLayerBandStep * SpriteLayerBandCount;
        #endregion

        #region Physics
        //바닥으로 인정하는 접촉면의 기울기
        public const float GroundNormalThreshold = 0.5f;
        //한쪽 발판(OneWayPlatform, mori-kit 발판): 발이 윗면보다 이만큼(칸) 아래면 통과한다 (아래에서 뛰어오르기 · 옆으로 지나가기)
        public const float OneWayPassTolerance = 0.1f;
        //아래 + 점프로 내려가기: 발판을 통과하는 시간(초) · 내려가며 주는 아래 속도(칸/초) · 아래 입력으로 보는 세기
        public const float DropThroughTime = 0.3f;
        public const float DropThroughSpeed = 4f;
        public const float DropThroughInputThreshold = 0.5f;
        //낭떠러지 감지용
        public const float LedgeProbeMargin = 0.02f;
        public const float LedgeProbeDepth = 0.1f;
        //벽 감지용
        public const float WallProbeDistance = 0.05f;
        #endregion
    }
}
