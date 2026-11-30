using System.Collections.Generic;
using UnityEngine;

namespace Common
{
    public static class GameDefine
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

        #region Move
        //테이블로 차후 관리해야하는 부분
        //이동, 점프, 대시의 수치는 mori-kit의 전투 명세(FightTune)를 옮긴 것이다.
        //그쪽의 원래 길이 단위(캐릭터 폭 0.7)가 이 프로젝트와 같아서 값을 그대로 쓴다

        //걸음 속도(Object 표의 MoveSpeed)까지 붙는 시간 / 입력을 뗐을 때 멈추는 시간 / 반대로 돌아설 때 걸음 속도만큼 바꾸는 시간.
        //명세는 가속도(50, 35, 90 U/s²)인데, 걸음 속도 4.475 기준의 시간으로 바꿔서 둔다.
        //걸음 속도가 오브젝트마다, 또 연출과 테스트 키로 달라져도 같은 박자로 붙고 멈추게 하려는 것이다
        public const float MoveAccelerationTime = 0.15f;      //mori-kit: 가속 50칸/초² ÷ 걸음 7.5 (걸음 속도를 7.5로 올렸으므로 시간도 맞춤)
        public const float MoveDecelerationTime = 0.2143f;    //mori-kit: 감속 35칸/초²
        public const float MoveTurnTime = 0.0833f;    //mori-kit: 방향 전환 90칸/초²
        //반대 방향을 이 시간(초)보다 길게 눌러야 방향 전환으로 본다. 그보다 짧으면 보는 방향만 바뀌고 가던 속도는 그대로다
        public const float MoveTurnHoldTime = 0.1f;
        //이보다 느리게 움직이고 있으면 반대 입력을 방향 전환이 아니라 출발로 본다
        public const float MoveTurnSpeedThreshold = 0.5f;
        //공중에서(피격 중에는 땅에서도) 입력을 뗐을 때는 감속을 이만큼만 받는다
        public const float AirDecelerationMultiplier = 0.5f;
        //대시나 공중 점프로 걸음 속도를 넘어선 만큼은 감속에 이 배율을 곱해서 서서히 푼다
        public const float OverSpeedDecelerationMultiplier = 0.6f;

        //중력 가속도(U/s²)와 최대 낙하 속도(U/s). 프로젝트 물리 설정의 중력과 상관없이 이 값이 되도록 Rigidbody의 gravityScale을 맞춘다
        public const float Gravity = 103.1f;      //mori-kit 튜닝값(공통 중력)
        public const float MaxFallSpeed = 18f;
        //올라가는 동안은 중력을 그대로 받고, 정점 근처(세로 속도가 이 값 안쪽)에서는 조금 가볍게, 떨어질 때는 훨씬 가볍게 받는다.
        //빠르게 뛰어올라서 천천히 내려오는 점프가 된다
        public const float ApexSpeedBand = 3f;
        public const float ApexGravityMultiplier = 0.9f;
        public const float FallGravityMultiplier = 0.34f;

        //지상 점프의 초속(U/s)
        public const float JumpPower = 24.5f;
        //결투자 점프력 배율 (기둥 · 계단을 넉넉히 넘게). 높이는 배율의 제곱만큼 높아진다
        //테이블로 차후 관리해야하는 부분
        public const float BossJumpPowerMultiplier = 1.3f;
        //지상에서 얻는 점프 횟수 / 지상에서 떨어졌을 때 남는 점프 횟수
        public const int GroundJumpCount = 2;
        public const int FallJumpCount = 1;
        //플레이어만 공중 점프를 이만큼 더 한다 (더블 점프 한 번 더 = 트리플 점프). 결투자는 그대로
        //테이블로 차후 관리해야하는 부분
        public const int PlayerExtraAirJumps = 1;
        //공중 점프 모션: 솟아오르는 시간(초)에 맞춰 빠르게 재생해 정점에서 끝나게 한다 (그 뒤 공중 몸통 모션). 너무 빨라지지 않게 상한을 둔다
        //테이블로 차후 관리해야하는 부분
        public const float AirJumpAnimationFitTime = 0.22f;
        public const float AirJumpAnimationMaxSpeed = 2f;
        //공중 점프. 누른 쪽으로 가로 속도를 더하고 위로 뛴다. 이 시간(초) 동안은 중력을 덜 받고 가로 속도 초과분도 깎지 않는다
        public const float AirJumpHorizontalSpeed = 10f;
        public const float AirJumpVerticalSpeed = 12f;
        public const float AirJumpDuration = 0.18f;
        public const float AirJumpGravityMultiplier = 0.5f;
        //세로 속도가 이보다 낮으면 떨어지는 중으로 본다
        public const float FallAnimationSpeed = 0f;

        //공중 몸통(Fly) 클립은 시간으로 재생하지 않고, 세로 속도로 프레임을 고른다 (mori-kit hero-air).
        //클립을 '오름 → 정점 → 낙하' 순서로 그리고 프레임마다 FlyFrameStep(초) 간격으로 둔다. 가운데 프레임이 정점이다
        public const float FlyFrameStep = 0.1f;
        //|세로 속도|가 이보다 작으면 정점 프레임으로 묶는다 (깜빡임 방지, mori-kit 튜닝값 3)
        public const float FlyApexBand = 3f;
        //공중 몸통 마지막 프레임(최대 낙하 속도 근처)에 이만큼(초) 머물면 긴 낙하 루프(Fall)로 넘어간다
        public const float FallLoopDelay = 0.1f;

        //착지 감속 (mori-kit 튜닝값). 떨어진 높이(U)가 단계 높이 이상이면, 땅에 닿은 순간 걸음 속도가 감속 비율만큼 줄었다가 회복 시간에 걸쳐 돌아온다.
        //높이 순서대로 1 · 2 · 3단계. 플레이어만 받는다
        public static readonly float[] LandSlowHeights = { 3.281f, 4.688f, 5.625f };
        //2026/11/28 피드백: 착지 가로 감속을 더 크게 (킷 0.12 · 0.4 · 0.8 → 0.22 · 0.5 · 0.85). 회복 시간은 그대로
        public static readonly float[] LandSlowRatios = { 0.22f, 0.5f, 0.85f };
        public static readonly float[] LandSlowDurations = { 0.3f, 0.33f, 0.5f };
        #endregion

        #region Dash
        //테이블로 차후 관리해야하는 부분
        //대시 한 번에 가는 거리(U)와 걸리는 시간(초). 속도는 이 둘에서 나온다. 대시하는 동안에는 맞지 않는다
        public const float DashDistance = 4.1f;
        public const float DashDuration = 0.07f;
        public const int DashMaxStack = 2;
        //테스트용: 켜면 플레이어 대시가 충전을 쓰지 않는다 (무한 대시). 대시 뒤 재사용 대기(DashReuseDelay)는 그대로 걸린다
        //테이블로 차후 관리해야하는 부분
        public const bool PlayerDashInfinite = false;
        //스택 하나가 차는 시간(초). mori-kit의 값(10)은 이 게임의 전투에는 길어서 절반으로 둔다
        public const float DashChargeInterval = 10f;      //mori-kit 값(1회 충전 10초)
        //대시하는 동안 받는 중력의 배율
        public const float DashGravityMultiplier = 0.3f;
        //대시가 끝났을 때 남기는 속도. 가로는 걸음 속도의 이 배율까지, 위로는 점프 초속의 이 배율까지, 아래로는 DashEndFallSpeed까지만 남긴다
        public const float DashCarryMultiplier = 1.35f;
        public const float DashEndUpMultiplier = 0.5f;
        public const float DashEndFallSpeed = 2f;
        //공중 대시가 끝난 뒤 잠깐 떠 있는 시간(초)과 그동안 받는 중력의 배율
        public const float DashHangDuration = 0.2f;
        public const float DashHangGravityMultiplier = 0.3f;
        //대시가 끝난 뒤 다시 대시할 수 있을 때까지 기다리는 시간(초). mori-kit 튜닝값
        public const float DashReuseDelay = 0.3f;
        //테이블로 차후 관리해야하는 부분
        //화면 정보: 대쉬 · 카운터 · 궁극기가 쓸 수 있게 차오른 순간 그 줄이 번쩍였다 사라지는 빠르기 (초당, 2.5면 0.4초)
        public const float HudReadyFlashFade = 2.5f;
        #endregion

        #region Attack
        //공격 커맨드는 누른 공격 버튼 번호를 순서대로 이어붙인 문자열이다.
        //버튼이 1번뿐이면 "1" → "11" → "111"로 쌓이고, 이 문자열로 AttackCommand 테이블에서 공격을 찾는다.
        //버튼이 늘어나면 2, 3을 넘겨서 "12", "121"처럼 쌓인다
        public const int AttackButtonDefault = 1;

        //공격의 종류. 한 번의 커맨드에 마법과 기계가 같이 나가며, 테이블은 타입마다 한 줄씩 들고 있다.
        //번호는 AttackCommand 테이블의 Type 컬럼에 그대로 적는다
        public enum AttackType
        {
            None = 0,
            Magic = 1,
            Machine = 2,
        }

        //한 단계가 끝난 뒤 다음 입력을 기다려주는 시간. 이 시간을 넘기면 커맨드가 처음으로 돌아간다
        public const float AttackCommandResetTime = 0.6f;      //mori-kit 튜닝값(콤보 입력 시간)
        #endregion

        #region Counter
        //테이블로 차후 관리해야하는 부분
        //카운터는 한 번 쓸 때마다 스택을 하나 쓰고, 모자란 만큼 일정 시간마다 하나씩 다시 찬다
        public const int CounterMaxStack = 2;      //mori-kit(카운터 최대 충전 2회)
        public const float CounterChargeInterval = 3f;      //mori-kit(1회 충전 3초)
        //카운터 키를 누른 뒤 공격을 받아낼 수 있는 시간. 이 안에 맞으면 피격 대신 카운터가 된다
        public const float CounterWaitDuration = 1f;      //mori-kit(카운터 자세 1초)
        //카운터를 누르고 제자리에 묶이는 시간(초). 이 뒤로는 움직일 수 있고, 카운터 자세(받아내기)는 CounterWaitDuration까지 이어진다 (mori-kit Counter Position Lock)
        public const float CounterPositionLock = 0.3f;
        //카운터를 누르면 받아내기와 따로, CounterPressStrikeDelay초 뒤 둘레를 한 번 친다 (mori-kit 카운터 공격: 공격하지 않는 상대에게 쓴 카운터 = 데미지만)
        //위력은 종류(마법 · 기계)마다 · 판정 반폭 · 반높이(칸, 몸 가운데 기준 양옆). 위력은 킷 비율(기본 데미지 × 4, 두 종류)에 맞춰 1타(5)의 4배
        public const float CounterPressStrikeDelay = 0.1f;
        public const int CounterPressStrikePower = 20;
        public const float CounterPressStrikeHalfWidth = 4.7f;
        public const float CounterPressStrikeHalfHeight = 3.3f;
        //카운터를 쓴 뒤 다시 쓸 수 있을 때까지(초). 연달아 누를 수 없다 (mori-kit Counter Cooldown)
        public const float CounterCooldown = 1f;
        //mori-kit 결투 규칙: 플레이어는 보통 공격에 맞아도 굳지 않고 잠깐 무적만 된다(이 시간, 초). 굳는 것은 결투자의 반격 · 크래시뿐
        //2026/11/29 : 0.45 → 0.3. 1박(170BPM 약 0.353초)보다 짧게 둔다. 길면 박마다 오는 공격(낙뢰 등)의 다음 타가 무적에 걸려 맞아도 데미지가 안 들어간다
        public static float PlayerHurtInvincibleTime => CombatTuning.Current.PlayerHurtInvincibleTime; //2026/11/30 : 전투 수치 에셋(Resources/Tuning/CombatTuning)으로 옮김 (기본 0.3f)
        //카운터 성공 보상 (mori-kit). 플레이어의 반격에 맞은 쪽은 최소 이만큼(초) 굳고, 받아낼 때 상대가 이 거리(칸) 안이면(근접 카운터) 더 굳는다
        public static float CounterSuccessStun => CombatTuning.Current.CounterSuccessStun; //2026/11/30 : 전투 수치 에셋(Resources/Tuning/CombatTuning)으로 옮김 (기본 2f)
        //2026/11/29 : 2 → 4, 받아낸 순간 플레이어 몸과 상대 몸 가장자리 사이 거리로 잰다 (예전에는 공격 판정 상자 가운데까지 재서 큰 베기는 붙어 있어도 근접이 안 됐다)
        public static float NearCounterDistance => CombatTuning.Current.NearCounterDistance; //2026/11/30 : 전투 수치 에셋(Resources/Tuning/CombatTuning)으로 옮김 (기본 4f)
        public static float NearCounterStunBonus => CombatTuning.Current.NearCounterStunBonus; //2026/11/30 : 전투 수치 에셋(Resources/Tuning/CombatTuning)으로 옮김 (기본 2f)
        //카운터 크래시 때 결투자(플레이어가 아닌 쪽)가 굳는 시간(초)
        public const float CrashStun = 2f;
        //카운터에 성공하면 나가는 반격. AttackCommand 테이블에서 이 커맨드로 찾는다.
        //공격 버튼 번호는 숫자뿐이라 콤보로 쌓이는 커맨드와 겹치지 않는다
        public const string CounterAttackCommand = "C";
        #endregion

        #region Knockback
        //mori-kit 결투(Duel)의 넉백과 월 바운스를 옮긴 것이다.
        //반격(카운터로 받아낸 뒤의 공격)에 맞으면 굳으면서 공격한 반대쪽으로 날아간다. 날아가다 벽에 부딪히면 튕겨 나오며(월 바운스) 더 오래 굳고 데미지를 더 받는다
        //테이블로 차후 관리해야하는 부분
        //넉백 가로 속도(초당 칸)와 처음에 띄우는 세로 속도
        public const float CounterKnockbackSpeed = 16f;
        public const float CounterKnockbackLift = 4f;
        //넉백이 이어지는 시간(초). 이 동안은 이동 입력과 감속 대신 넉백 속도로 날아간다
        public const float KnockbackDuration = 0.28f;
        //벽에 부딪혀 튕겨 나오는 속도 = 부딪힌 속도 × 이 값, 위로 튀는 속도
        public const float WallBounceRestitution = 0.45f;
        public const float WallBounceLift = 6f;
        //월 바운스로 더 굳는 시간(초)과 더 받는 데미지
        public const float WallBounceStagger = 2f;        //mori-kit 월 바운스 추가 경직
        public const int WallBounceDamage = 5;
        //카운터 크래시(mori-kit 결투): 카운터 대기끼리 반격이 부딪치면 양쪽이 이 속도로 튕겨 나간다
        public const float CrashKnockbackSpeed = 12f;
        public const float CrashKnockbackLift = 3f;
        //mori-kit 넉백 · 월 바운스 (킷 CombatRules · TickReaction 그대로). 켜면 아래 값으로 날고 튕긴다. 끄면 위의 예전 방식
        //  · 넉백: 때린 쪽 중심 → 맞은 쪽 중심 방향 + 위로 KitKnockLift(세로 성분 ±KitKnockLiftCap), 일정 속도 KitKnockSpeed로 곧게,
        //          거리 = 두 몸 중심 거리 × KitKnockDistanceMultiplier (KitKnockMinDistance ~ KitKnockMaxDistance). 중력 없음. 다 가면 멈춤
        //  · 처음 부딪힌 곳에서 한 번 튕김: 벽 · 기둥 옆면 = 좌우 반사, 바닥 · 천장 · 기둥 윗면 = 위아래 반사. 속도 = 반사 방향 × KitBounceSpeed
        //  · 튕긴 뒤: 평소 중력으로 날다가 바닥에서는 KitBounceFriction으로 서서히 멈춘다 (KitBounceStopSpeed 아래거나 KitBounceMaxTime이 지나면 끝)
        //테이블로 차후 관리해야하는 부분
        public static readonly bool UseKitKnockback = true;
        public static float KitKnockSpeed => CombatTuning.Current.KitKnockSpeed; //2026/11/30 : 전투 수치 에셋(Resources/Tuning/CombatTuning)으로 옮김 (기본 30f)
        //메인 결투장(88칸)이 킷(60칸)보다 약 1.47배 크고 결투자도 1.35배라서, 킷 비율을 지킨 채 배율 · 최소 · 최대를 함께 약 1.4배로 키웠다 (킷: 2 · 2.2 · 6)
        public static float KitKnockDistanceMultiplier => CombatTuning.Current.KitKnockDistanceMultiplier; //2026/11/30 : 전투 수치 에셋(Resources/Tuning/CombatTuning)으로 옮김 (기본 2.8f)
        //2026/11/29 : 최소 · 최대 3.1 · 8.4 → 6 · 16. 너무 짧아 벽 · 바닥 · 낮은 지형 · 천장(결투장 높이 약 20칸)에 닿기 전에 멈추던 것.
        //최소는 초근접 카운터도 제대로 날아가게, 최대는 먼 카운터가 홈런처럼 끝없이 나가지 않게 둔다
        public static float KitKnockMinDistance => CombatTuning.Current.KitKnockMinDistance; //2026/11/30 : 전투 수치 에셋(Resources/Tuning/CombatTuning)으로 옮김 (기본 6f)
        public static float KitKnockMaxDistance => CombatTuning.Current.KitKnockMaxDistance; //2026/11/30 : 전투 수치 에셋(Resources/Tuning/CombatTuning)으로 옮김 (기본 16f)
        //2026/11/29 : 위로 뜨는 값 0 · 세로 제한 없음(1). 넉백은 때린 쪽 중심 → 맞은 쪽 중심 직선 그대로 날아가고, 그 직선에서 처음 닿는 실제 지형에서 튕긴다
        public const float KitKnockLift = 0f;
        public const float KitKnockLiftCap = 1f;
        public const float KitBounceSpeed = 15.5f;
        public const float KitBounceFriction = 40f;
        public const float KitBounceStopSpeed = 0.2f;
        public const float KitBounceMaxTime = 1.2f;
        //넉백 방향을 정할 때 때린 쪽 위치를 믿는 시간(초). 이보다 오래된 위치면 가로로만 날린다
        public const float KitKnockSourceFreshTime = 0.25f;
        //근접 월 바운스 (mori-kit): 넉백을 시작한 자리에서 이 거리 안에서 부딪히면 경직을 더 준다. 넉백 거리를 1.4배 키운 만큼 킷(6)도 1.4배
        //테이블로 차후 관리해야하는 부분
        //2026/11/29 : 8.4 → 10 (넉백 최대 거리를 16으로 늘린 만큼. 최대의 약 2/3까지 근접)
        public static float KitNearWallBounceDistance => CombatTuning.Current.KitNearWallBounceDistance; //2026/11/30 : 전투 수치 에셋(Resources/Tuning/CombatTuning)으로 옮김 (기본 10f)
        public const float NearWallBounceStagger = 2f;

        #region Counter Rules (mori-kit)
        //테이블로 차후 관리해야하는 부분
        //카운터의 결과(성공 · 반격당함 · 크래시 · 튕김 · 결투자 카운터 공격)는 정해지는 순간 바로 적용한다 (CounterRules). 반격 휘두르기는 연출이다
        //데미지 기준값: 킷은 기본 데미지 10에 배율을 곱한다. 결투자 체력(300)이 킷(10000)보다 훨씬 적어서 결투자가 받는 쪽은 기준을 낮췄다 (데미지 스케일 정하면 맞출 것)
        public const float CounterDamageBaseToBoss = 3f;
        public const float CounterDamageBaseToPlayer = 10f;
        //플레이어 카운터 성공: 결투자에게 기준 × 10, 경직 2초(근접이면 +2초 — CounterSuccessStun · NearCounterStunBonus), 넉백(벽에 부딪히면 월 바운스)
        public const float CounterSuccessDamageMultiplier = 10f;
        //결투자 카운터 성공(반격당함): 플레이어에게 기준 × 4, 경직 2초(근접 +2초), 넉백
        public const float BossCounterSuccessDamageMultiplier = 4f;
        //크래시(플레이어 승리): 결투자 데미지 기준 × 3(굿) · × 6(퍼펙트), 결투자 경직 CrashStun(+0.4 퍼펙트), 플레이어는 짧게 밀린다(CrashStun × 0.35, 퍼펙트 × 0.3)
        public const float CrashGoodDamageMultiplier = 3f;
        public const float CrashPerfectDamageMultiplier = 6f;
        public const float CrashPerfectStunBonus = 0.4f;
        public const float CrashPlayerStunMultiplier = 0.35f;
        public const float CrashPerfectPlayerStunMultiplier = 0.3f;
        //크래시 판정 창(박): 결투자 카운터 공격 순간 ± 굿 · 퍼펙트. 크래시 뒤 결투자는 이만큼(초) 카운터를 못 쓴다
        public const float CrashGoodBeats = 0.4f;
        public const float CrashPerfectBeats = 0.125f;
        public const float CrashBossCounterCooldown = 6f;
        //튕김(판정 창보다 빨리 · 늦게 카운터): 둘 다 이만큼(초) 굳고 밀린다
        public const float BounceOffStun = 0.35f;
        public const float BounceOffKnockbackSpeed = 9f;
        //결투자 카운터 공격: 자세를 잡고 이만큼(박) 뒤 스스로 친다. 2단계부터 가끔(확률) 반 박 밀린다(엇박)
        public const float BossCounterAttackBeats = 2f;
        public const float BossCounterOffbeatChance = 0.3f;
        public const float BossCounterOffbeatShift = 0.5f;
        public const int BossCounterOffbeatMinPhase = 1;
        //결투자 카운터 공격 범위 (몸 가운데 기준 반폭 · 반높이, 칸)
        public const float BossCounterAttackHalfWidth = 7.4f;
        public const float BossCounterAttackHalfHeight = 6.3f;
        //결투자 카운터 공격을 가만히 맞으면: 플레이어에게 기준 × 1.2, 경직 0.4초
        public const float BossCounterHitDamageMultiplier = 1.2f;
        public const float BossCounterHitStun = 0.4f;
        //크래시 타이밍 링: 공격 몇 박 전부터 좁혀 오는지, 시작 크기(배)
        public const float CrashRingLeadBeats = 1f;
        public const float CrashRingSize = 3f;
        public static readonly Color CrashRingColor = new(0.85f, 0.55f, 1f, 1f);
        public static readonly Color CrashRingGoodColor = new(1f, 0.82f, 0.3f, 1f);
        #endregion
        #endregion

        #region Damage
        //피격을 알렸을 때 맞은 쪽이 어떻게 받았는지. 때린 쪽은 Hit일 때만 맞힌 것으로 센다
        public enum DamageResult
        {
            //맞았다
            Hit,
            //카운터 대기에 받아내졌다
            Countered,
            //무적이라 받지 않았다 (반격 중, Event 중)
            Ignored,
            //카운터 크래시. 카운터 대기 중에 상대의 반격이 들어와서 서로 부딪쳤다. 양쪽 다 맞지 않고 서로 반대쪽으로 튕겨 나간다
            Crashed,
        }
        #endregion

        #region Status
        //상태 효과(버프, 디버프, 타고난 특성)가 하는 일은 두 가지다. 수치를 보정하거나(Stat), 처리 흐름을 바꾼다(Trait).
        //이름은 StatusModifier 표의 Kind, Target, Operation 칸에 그대로 적는다
        public enum StatusModifierKind
        {
            Stat,
            Trait,
        }

        //상태 효과가 보정하는 수치. 계산은 (기본값 + 더하기의 합) × 곱하기의 곱이다
        public enum StatType
        {
            MachineAttack,
            MachineDefense,
            MagicAttack,
            MagicDefense,
            //받는 경직 시간의 배율. 기본값이 1이라 곱하기 0.5면 절반만 굳는다
            StaggerTaken,
        }

        public enum StatOperation
        {
            Add,
            Multiply,
        }

        //상태 효과가 켜는 특성. 수치로는 표현할 수 없는 규칙을 바꾼다
        public enum StatusTrait
        {
            //맞아도 피격 상태에 들어가지 않는다. Hp는 깎이지만 하던 행동이 끊기지 않는다
            StaggerImmune,
        }
        #endregion

        #region AI
        //테이블로 차후 관리해야하는 부분
        public const float DetectRange = 5f;   //추격을 시작하는 거리
        public const float LoseRange = 8f;     //추격을 포기하는 거리
        public const float AttackRange = 0.5f; //멈춰서 공격하는 거리

        public const float IdleDuration = 1.5f;
        public const float PatrolDuration = 3f;
        //콤보를 다 쓰고 다음 공격을 시작하기까지 쉬는 시간
        public const float AIAttackInterval = 1f;
        //AI가 공격까지 하는지. 끄면 공격 거리에서 멈춰 서기만 한다.
        //const로 두면 꺼진 쪽 코드가 도달 불가 경고를 내므로 readonly로 둔다
        public static readonly bool AIAttackEnabled = false;
        //이 거리 안에서는 대상이 좌우 어느 쪽인지 따지지 않는다
        public const float TargetDirectionDeadZone = 0.05f;
        #endregion

        #region Boss
        //테이블로 차후 관리해야하는 부분
        //보스전의 규칙은 mori-kit의 결투(Duel)를 옮긴 것이다. 보스마다 다른 것(페이즈, 패턴, 커맨드)은 Boss, BossPattern, BossCommand 표에 있고,
        //여기는 보스전을 어디서 누구와 벌이는지와, 보스의 공격을 알리는 예고와 판정 도형의 값이다

        //Main 씬에 들어오면 바로 벌이는 보스전. 플레이어가 서 있는 Zone이 보스 스테이지가 되고, 그 Zone에 이 보스를 세운다.
        //이야기(Quest 표)를 거치지 않으므로 보스와 서는 자리를 여기서 정한다
        public const long BossBattleBossObjectId = 1004;
        //체력바에 띄우는 보스의 이름. 이야기의 보스전은 Actor 표의 Name을 쓴다
        public const string BossBattleBossName = "결투자";
        //결투자를 크게 보여줄 배율 (임시). 몸 · 맞는 판정 · 공격 판정 · 공격 예고 모양이 함께 커진다
        //테이블로 차후 관리해야하는 부분
        public const float BossBattleBossScale = 1.35f;
        //다시 하기 키와 안내를 띄워 두는 시간(초) (보스를 쓰러뜨리거나 플레이어가 쓰러진 뒤)
        //테이블로 차후 관리해야하는 부분
        public const UnityEngine.InputSystem.Key RestartKey = UnityEngine.InputSystem.Key.R;
        public const float RestartBannerDuration = 9999f;
        //보스가 서는 자리 (보스 스테이지 Zone의 로컬 좌표). Zone 가운데다
        public static readonly Vector2 BossBattleBossPosition = new(57.6f, 5.95f);

        //페이즈 전환 동안 체력바 아래에 띄우는 이름. 패턴이 아니어서 BossPattern 표에 이름이 없다
        public const string BossPhaseTransitionName = "페이즈 전환";

        //보스가 공격하기 전에 어떤 공격이 오는지 색으로 알리는 예고. 피하는 법이 종류마다 다르다
        public enum AttackTelegraph
        {
            None,
            //근접 베기. 거리를 벌리거나 카운터로 받아낸다
            Melee,
            //바닥 쓸기. 점프로 넘거나 카운터로 받아낸다
            Low,
            //돌진. 대시로 빠지거나 뛰어넘거나 카운터로 받아낸다
            Charge,
            //카운터 자세. 이때 때리면 반격당한다
            Counter,
        }
        //예고 색. 그림이 없어서 보스의 스프라이트에 이 색을 TelegraphTintStrength만큼 섞는다
        public static readonly Color TelegraphColorMelee = new(1f, 0.3f, 0.2f);
        public static readonly Color TelegraphColorLow = new(1f, 0.9f, 0.2f);
        public static readonly Color TelegraphColorCharge = new(1f, 0.3f, 0.95f);
        public static readonly Color TelegraphColorCounter = new(0.25f, 0.9f, 1f);
        public const float TelegraphTintStrength = 0.75f;

        /// <summary>예고의 색. 예고가 없으면 흰색이다</summary>
        public static Color GetTelegraphColor(AttackTelegraph telegraph) => telegraph switch
        {
            AttackTelegraph.Melee => TelegraphColorMelee,
            AttackTelegraph.Low => TelegraphColorLow,
            AttackTelegraph.Charge => TelegraphColorCharge,
            AttackTelegraph.Counter => TelegraphColorCounter,
            _ => Color.white,
        };

        //공격 판정을 화면에 보여주는 임시 도형. 공격 이펙트의 그림이 없는 동안 판정이 있는 자리에 그 크기로 띄운다.
        //이름은 AttackHitBox 표의 Shape 칸에 그대로 적는다. 빈칸이면 띄우지 않는다 (이펙트 그림이 있는 공격)
        public enum AttackShape
        {
            None,
            Square,
            //오른쪽을 보는 기준으로 뾰족한 끝이 앞을 향한다
            Triangle,
            Circle,
        }
        //판정이 켜져 있는 동안의 색. 판정이 꺼지면 AttackShapeFadeDuration(초)에 걸쳐 사라진다.
        //판정이 아주 짧게 켜지는 공격도 어디를 쳤는지 눈에 남게 한다
        public static readonly Color AttackShapeColor = new(1f, 1f, 1f, 0.9f);
        public const float AttackShapeFadeDuration = 0.25f;
        //곧 나갈 공격의 범위를 미리 보여줄 때의 투명도. 색은 예고 색을 쓴다
        public const float AttackShapePreviewAlpha = 0.3f;
        //mori-kit 보스 1장의 몸이 움직이는 공격 (테이블로 차후 관리해야하는 부분)
        //도약 · 내리꽂기가 따라갈 수 있는 최대 가로 거리(칸, 시작 자리 기준)와 체공 중 가로 속도 상한(칸/초)
        public const float BossLeapMaxDistance = 12f;
        //결투자 걸음 속도 (mori-kit): (기본 + 단계마다 더하는 속도 × 단계) × 단계 배율. 기본은 Object 표의 MoveSpeed(3.4)다.
        //다가갈 때(Approach)는 여기에 접근 배율을 더 곱한다
        public const float BossSpeedPerPhase = 1.6f;
        public static readonly float[] BossPhaseSpeedMultipliers = { 1f, 1.15f, 1.3f };
        public const float BossApproachSpeedMultiplier = 1.15f;
        //결투자 반응 행동 (mori-kit). 쉬는 동안 이 거리(칸)를 맞추려 천천히(걸음 × 배율) 오가고, 차이가 데드존 안이면 선다
        public const float BossIdlePreferredDistance = 6f;
        public const float BossIdleDeadZone = 1f;
        public const float BossIdleWalkMultiplier = 0.45f;
        //빈틈 찌르기: 플레이어 공격이 빗나갔거나 카운터 자세가 헛되이 끝나면, 이 거리 안에서 이 확률로 대시해 붙어 찌른다.
        //빈틈은 생긴 뒤 이 시간(초) 안에만 노린다
        //빈틈 찌르기 (공격이 빗나감 · 카운터 헛됨 · 방심을 노려 끼워 넣는 기습) 사용 여부. 예고를 보고 받아칠 틈이 없어 꺼 둔다. 다시 쓰려면 true
        //테이블로 차후 관리해야하는 부분
        public static readonly bool BossPunishOpeningsEnabled = false;
        //거의 즉시 나오는 반응 사용 여부: 연타에 대한 카운터 자세 · 밀쳐내기, 같은 간격으로 치면 리듬을 읽고 카운터 자세, 결투자 카운터 성공 뒤 추격.
        //예고를 보고 대응할 틈이 없어 꺼 둔다. 다시 쓰려면 true
        //테이블로 차후 관리해야하는 부분
        public static readonly bool BossInstantReactionsEnabled = false;
        public const float BossPunishChance = 0.5f;
        public const float BossPunishRange = 9f;
        public const float BossPunishWindow = 0.45f;
        //콤보 이어 쓰기: 패턴을 끝까지 하면 이 확률로 쉬지 않고 다음 박에 다음 패턴. 최대 연속 수를 넘으면 쉰다
        public const float BossComboChance = 0.8f;
        public const int BossComboMax = 3;
        //결투자의 머리 (mori-kit 결투자 AI 튜닝값). 패턴은 마디(BossBeatsPerBar박) 첫 박에서 BossPatternStartWindow박 안에만 시작한다
        public const int BossBeatsPerBar = 4;
        public const float BossPatternStartWindow = 0.25f;
        //처음 쉬는 마디 수, 마디마다 쉬는 확률(단계별), 패턴을 끝까지 한 뒤 한 마디 숨 쉴 확률(단계별)
        public const int BossFirstRestBars = 1;
        public static readonly float[] BossRestChance = { 0.3f, 0.18f, 0.09f };
        public static readonly float[] BossRestAfterChance = { 0.5f, 0.3f, 0f };
        //자연 이동: 이보다 멀면 멀다고 본다(칸), 의도를 유지하는 박, 물러날 때 속도 비율, 가운데로 끌림, 멀면 대시로 붙을 확률(박마다) · 그 거리 배율
        public const float BossFarDistance = 9f;
        public const float BossCommitBeats = 2f;
        public const float BossRetreatSpeedRatio = 0.8f;
        public const float BossCenterPull = 0.3f;
        public const float BossFarDashChance = 0.5f;
        public const float BossFarDashMultiplier = 2.2f;
        //반응 늦음(초), 회피 확률 · 쿨타임(초), 플레이어 대시를 피하는 거리(칸), 백대시에 필요한 뒤 공간(칸)
        public const float BossReactTime = 0.15f;
        public const float BossEvadeChance = 0.5f;
        public const float BossEvadeCooldown = 0.9f;
        public const float BossEvadeDashRange = 7f;
        public const float BossBackDashRoom = 2.6f;
        //방심 노리기: 플레이어가 이만큼(초) 가만히 있으면 방심, 쿨타임(초), 이보다 멀면 대시로 붙고 찌름(칸)
        public const float BossOpenIdleTime = 1.4f;
        public const float BossPunishCooldown = 4f;
        public const float BossPunishReach = 2f;
        //헛친 틈: 쿨타임(초), 몇 박 뒤 찌르는지
        public const float BossWhiffCooldown = 1.5f;
        public const float BossWhiffLeadBeats = 0.5f;
        //굳음이 풀렸을 때: 이 거리(칸) 안이면 이 확률로 물러나고, 아니면 카운터 자세
        public const float BossRecoverDistance = 4f;
        public const float BossRecoverEvadeChance = 0.6f;
        //카운터 심리전: 연타(이 시간 안에 이만큼 치면) → 이 박 뒤 반 박 단위로 카운터 자세. 습관(이만큼 같은 간격 · 오차) → 예상보다 이만큼 먼저, 쿨타임
        public const float BossSpamWindow = 1.6f;
        public const int BossSpamHits = 5;
        public const float BossReactLeadBeats = 1f;
        public const int BossHabitCount = 4;
        public const float BossHabitTolerance = 0.06f;
        public const float BossHabitLead = 0.1f;
        public const float BossHabitCooldown = 4f;
        //구석 탈출: 등 뒤 공간이 이보다 좁고 플레이어가 이 거리 안이면 박마다 이 확률로 머리 위로 넘어간다. 내려설 자리(플레이어 너머 칸), 높이, 쿨타임
        public const float BossCornerDistance = 8f;
        public const float BossCornerTrigger = 8f;
        public const float BossCornerChance = 0.5f;
        public const float BossCornerLand = 5f;
        public const float BossCornerJumpHeight = 4.5f;
        public const float BossCornerCooldown = 4f;
        //콤보로 이을 때 사이에 쉬는 시간(초). 0이면 쉬기와 패턴이 한 스텝에 오가므로 아주 짧게 둔다
        public const float BossComboIdleDuration = 0.02f;

        #region Boss Pattern Rules (mori-kit)
        //테이블로 차후 관리해야하는 부분
        //보스 1장 패턴 묶음 (BossPattern 표 번호). 콤보로 이어 쓸 때 이 묶음 안에서만 고른다 (mori-kit Set = "보스 1장")
        //맵 패턴(133 ~ 136)도 구분하지 않고 같이 섞어 쓴다 (2026/11/27 피드백)
        //112 페이크(베기 예고 → 반박 전에 카운터로 바뀜)는 거의 즉시 바뀌어 대응할 틈이 없어 뺐다
        //결투자 직접 패턴은 재설계한 거대 패턴(201 검무 · 202 돌격 · 203 함정 · 204 몰아붙이기)만 쓴다. 예전 직접 패턴(101 ~ 113, 128 ~ 132)은 표에 남겨 두고 쓰지 않는다
        //2026/11/28 : 맵 패턴 18개를 서로 맞물리는 조합 5개로 통합했다 (141 지각 변동 · 142 협곡 · 143 탄막 · 145 폭풍 + 127 피아노). 예전 맵 패턴(114 ~ 126, 133 ~ 136)은 표에 남겨 두고 쓰지 않는다
        //2026/11/28 : 155 제자리 연속 회전 베기 후 카운터 어택(명세서 P1-05)은 삭제했다 (표에는 남겨 두고 쓰지 않는다)
        public static readonly HashSet<long> BossChapterOnePatterns = new() { 151, 152, 153, 154, 156, 162, 164 };
        //패턴마다 이어 쓰기 좋은 짝 (mori-kit Combo). 짝은 BossComboLinkWeight배 더 잘 뽑힌다. 짝이어도 거리 · 쿨타임 · 단계는 지킨다
        public static readonly Dictionary<long, long[]> BossComboLinks = new()
        {
            { 109, new long[] { 110, 113, 112 } },          //2단 베기 → 돌진하며 베기 · 도약 내려찍기 · 페이크
            { 110, new long[] { 109, 111, 112 } },          //돌진하며 베기 → 2단 베기 · 차징 카운터 · 페이크
            { 111, new long[] { 109, 110 } },               //차징 카운터
            { 112, new long[] { 109, 110 } },               //페이크
            { 113, new long[] { 109, 112, 114 } },          //도약 내려찍기 → 2단 베기 · 페이크 · 유도탄 소량
            { 114, new long[] { 113, 110, 109 } },          //유도탄 소량
            { 115, new long[] { 116, 113 } },               //유도탄 대량 → 폭격 · 도약
            { 116, new long[] { 109, 110 } },               //폭격
            { 118, new long[] { 114, 113 } },               //움직이는 데미지 기둥
            { 119, new long[] { 114, 116 } },               //대지 올리기
            { 120, new long[] { 113, 116 } },               //대지 올려 팅겨내기
            { 121, new long[] { 113, 114 } },               //연속 팅겨내기
            { 122, new long[] { 118, 115, 109, 125 } },     //대지 좁히기 → 데미지 기둥 · 유도탄 대량 · 2단 베기 · 던지기
            { 123, new long[] { 118, 114, 113, 125 } },     //천장 좁히기 → 데미지 기둥 · 유도탄 소량 · 도약 · 던지기
            { 124, new long[] { 118, 115, 110 } },          //동시에 좁히기 → 데미지 기둥 · 유도탄 대량 · 돌진하며 베기
            { 125, new long[] { 109, 110, 126 } },          //던지기
            { 126, new long[] { 113, 109 } },               //연속 던지기
            { 127, new long[] { 115, 113 } },               //피아노 건반 물결 → 유도탄 대량 · 도약
        };
        public const float BossComboLinkWeight = 4f;
        //패턴마다 다가가는 빠르기 배율 (mori-kit ApproachMul). 없으면 BossApproachSpeedMultiplier
        public static readonly Dictionary<long, float> BossPatternApproachMultipliers = new() { { 109, 1.5f } };

        //반응 패턴 (mori-kit): 결투자가 상황을 보고 끼워 넣는다
        //추격(결투자 카운터 성공 뒤) · 빈틈 찌르기(플레이어 공격 · 카운터가 빗나감) · 밀쳐내기(연타인데 카운터가 없음)
        public const long BossPunishPatternId = 130;
        public const long BossJabPatternId = 131;
        public const long BossShovePatternId = 132;
        //결투자가 끼워 넣을 때만 하는 패턴 (반응 패턴). 표의 가중치는 아무 값이나 두되 스스로는 고르지 않는다
        //표에 남겨 둔 예전 패턴(직접 101 ~ 113 · 128 · 129, 맵 114 ~ 126 · 133 ~ 136)도 여기에 넣어 스스로 고르지 않게 한다 (작전이 못 고를 때 평소 뽑기로 섞여 나오지 않게)
        public static readonly HashSet<long> BossForcedOnlyPatterns = new()
        {
            130, 131, 132,
            101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113, 128, 129,
            114, 115, 116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 133, 134, 135, 136,
            //2026/11/28 리듬 프레이즈로 바꾸며 쉬게 한 거대 패턴 · 맵 패턴
            201, 202, 203, 204, 205, 142, 143, 127,
            //2026/11/28 명세서 패턴으로 바꾸며 쉬게 한 리듬 프레이즈 · 맵 패턴, 그리고 후속 공격(마디가 직접 고른다)
            211, 212, 213, 214, 215, 216, 217, 218, 141, 145, 155,
            //2026/11/30 큰 스킬(오버드라이브 · 적용 미정). 스스로 고르지 않고 테스트 키 목록에서도 뺀다
            301,
        };
        //맵을 좁혀 둔 동안(대지 · 천장 좁히기) 다음 패턴은 반드시 이 기둥 패턴 중에서 고른다 (좁힌 공간을 기둥으로 몰아붙인다).
        //117 바닥 찌르기 · 118 움직이는 데미지 기둥 · 116 폭격 · 134 낙뢰 기둥
        //테이블로 차후 관리해야하는 부분
        //2026/11/28 맵 패턴 통합: 좁힌 맵에서는 143 탄막(유도탄 + 바닥 찌르기)으로 몰아붙인다
        public static readonly long[] BossSqueezeFollowPatterns = { 143 };
        //천장이 내려와 있으면(천장 좁히기 · 동시에 좁히기) 아래쪽에서 피하기 힘든 패턴으로 몰아붙인다: 점프해야 피하는데 천장이 낮아 높이 못 뛴다.
        //136 충격파 장벽 · 135 가로 레이저 · 129 내려찍기(충격파) · 117 바닥 찌르기 (104 바닥 쓸기는 다가가자마자 쳐서 뺐다)
        //테이블로 차후 관리해야하는 부분
        public static readonly long[] BossCeilingSqueezeFollowPatterns = { 143 };
        //피하기 패턴 (위험물 · 탄 · 지형 · 맵 패턴). 피하기 패턴 다음에는 반드시 결투자가 직접 붙어 치는 패턴이 온다 — 피하기만 이어지지 않고 합을 주고받게
        //테이블로 차후 관리해야하는 부분
        public static readonly HashSet<long> BossHazardPatterns = new() { 127, 141, 142, 143, 145, 114, 115, 116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 126, 128, 133, 134, 135, 136 };
        //맵 패턴(유도 미사일 · 낙뢰 기둥 · 가로 레이저 · 충격파 장벽)을 배경으로 돌린다: 결투자는 무적으로 떠 있지 않고 땅에서 계속 붙어 싸운다 (mori-kit ‘다른 패턴과 섞임’)
        //테이블로 차후 관리해야하는 부분
        public static readonly bool BossMapPatternsInBackground = true;

        //결투자 작전 (BossTacticPlanner): 패턴을 하나씩 뽑지 않고 2 ~ 4개를 엮은 흐름으로 싸운다. 흐름 안에서는 쉬지 않고 잇고, 흐름이 끝나야 숨을 고른다.
        //  Steps: 패턴 번호를 ,로 차례대로 · |는 그중 하나 · S는 좁힌 맵에 맞는 압박 패턴 (천장이면 아래쪽 압박, 바닥이면 기둥)
        //  When: 어떤 상황에서 고르는지. Any = 늘, Far = 멀리 있음, Close = 붙어 있음, Air = 공중, Counter = 카운터를 헛씀, Corner = 구석, Squeeze = 맵이 좁혀짐
        //        상황이 맞는 작전은 무게 × BossTacticMatchBonus, Any가 아닌 작전은 상황이 맞을 때만 고른다
        //  피하기 패턴 둘이 붙으면 뒤의 것은 건너뛴다 (피하기 → 붙어 치기로 번갈아)
        //테이블로 차후 관리해야하는 부분
        public static readonly bool BossTacticsEnabled = true;
        //결투자 마디 (BossBarPlanner, 2026/11/28 패턴 구조 정리): 켜면 확률 작전 대신 페이즈 테마 + 정해진 마디로 싸운다 (예측할 수 있게, 테마가 묶이게).
        //  한 마디 = 거대 패턴 → 맵 패턴 → 거대 패턴 → 짧은 쉼. 큰 스킬은 게이지가 찼을 때 마디 처음에만
        //  1페이즈 지상 결투 : 검무 · 돌격 · 함정 + 탄막 (기둥 · 게이지 없음)
        //  2페이즈 흔들리는 대지 : 검무 · 돌격 · 몰아붙이기 + 지각 변동 · 협곡 (떨어지는 기둥 · 큰 스킬 게이지 시작)
        //  3페이즈 폭풍 : 몰아붙이기 · 하늘 낙하 · 검무 + 폭풍 · 피아노
        //테이블로 차후 관리해야하는 부분
        public static readonly bool BossBarEnabled = true;
        //2026/11/28 리듬 프레이즈 설계: 마디의 거대 패턴 자리를 리듬 프레이즈(211 ~ 218)가 맡는다. 1페이즈는 맵 패턴(브레이크) 없이 프레이즈만
        //  211 사박 · 212 연타 · 213 엇박 · 214 쓸기 끊기 (1페이즈부터) / 215 꿰뚫기 · 216 당김음 · 217 두 마디 (2페이즈부터) / 218 폭주 (3페이즈)
        //2026/11/28 보스 전투 패턴 명세서로 바꿈 (리듬 프레이즈는 쉰다. 박 예약 · 판정 엔진은 명세서 패턴이 다시 쓴다):
        //  1페이즈 151 3단계 차징 범위 베기 · 152 4회 연속 베기 · 153 3회 슬라이드 돌진 후 베기 · 154 공중 도약 · 부유 낙뢰 후 내려찍기 · 156 카운터 차징
        //  2페이즈 151 · 152 · 153 (마지막 베기에 잔상 참격) · 164 회전 레이저 + 공중 도약 · 162 천장 · 바닥 압축과 데미지 기둥 · 156
        //  3페이즈는 명세 미정이라 2페이즈 구성을 그대로 쓴다. 155 회전 베기 후 카운터 어택(후속 공격)은 삭제했다
        public static readonly long[][] BossPhaseGrandPatterns =
        {
            new long[] { 151, 152, 153, 154, 156 },
            new long[] { 151, 152, 153, 164, 162, 156 },
            new long[] { 151, 152, 153, 164, 162, 156 },
        };
        //2026/11/30 : 페이즈에 들어간 뒤 맨 처음 무조건 이 순서대로 쓰는 패턴 (그 뒤 마디를 처음부터 센다)
        //  1페이즈 151 차징 베기 / 2페이즈 164 회전(시계) 레이저 → 162 압축 / 3페이즈 없음
        //테이블로 차후 관리해야하는 부분
        public static readonly long[][] BossPhaseOpeningPatterns =
        {
            new long[] { 151 },
            new long[] { 164, 162 },
            new long[] { },
        };
        public static readonly long[][] BossPhaseMapPatterns =
        {
            new long[] { },
            new long[] { },
            new long[] { },
        };
        //후속 공격 (명세서 P1-05): 이 패턴들이 끝난 뒤 이 확률로 회전 베기 후 카운터 어택이 이어진다
        //2026/11/28 : P1-05 삭제로 후속 공격을 끈다 (이어 붙일 패턴이 없다: BossFollowUpSources를 비웠다)
        public const long BossFollowUpPatternId = 155;
        public const float BossFollowUpChance = 0.3f;
        public static readonly HashSet<long> BossFollowUpSources = new() { };
        //압축(Squeeze)이 진행 중이거나 남아 있는 동안 고르지 않는 패턴 (명세서 P2-02: 압축 + 회전 레이저가 겹치면 피할 수 없다)
        public static readonly HashSet<long> BossSqueezeBlockedPatterns = new() { 164 };
        //프레이즈는 끝에 한 마디를 스스로 쉬므로 마디 끝 쉼은 짧게
        public const float BossBarRestSeconds = 0.2f;       //마디 끝 쉼(초)
        public const float BossBarAfterMapRest = 0.6f;      //맵 패턴 뒤 거대 패턴 전 숨 고르기(초)
        public const int FallingPillarFromPhase = 0;        //떨어지는 기둥이 시작되는 페이즈 (0부터). 명세서 2-1: 모든 페이즈
        public const int OverdriveFromPhase = 99;           //큰 스킬 게이지가 시작되는 페이즈 (0부터). 명세서에 없어서 끈다(99)
        public static readonly (string Name, string Steps, float Weight, string When)[] BossTactics =
        {
            //상황 작전 (거대 패턴: 201 검무 · 202 돌격 · 203 함정 · 204 몰아붙이기)
            ("검무", "201", 1.2f, "Close"),
            ("돌격", "202", 1f, "Far"),
            ("대공 돌격", "202", 0.6f, "Air"),
            ("함정", "203", 1f, "Counter"),
            ("하늘 낙하", "205", 0.8f, "Air"),
            ("구석 몰아붙이기", "145,204", 1f, "Corner"),
            ("좁힌 맵 압박", "S,201,S,202", 1f, "Squeeze"),
            //늘 고르는 작전
            ("기본 검무", "201", 1.2f, "Any"),
            ("기본 돌격", "202", 0.8f, "Any"),
            ("몰아붙이기", "204", 0.6f, "Any"),
            ("기본 하늘 낙하", "205", 0.5f, "Any"),
            //맵 패턴 (2026/11/28 통합: 141 지각 변동 · 142 협곡 · 143 탄막 · 145 폭풍 · 127 피아노)
            ("폭풍 깔고 검무", "145,201", 0.9f, "Any"),
            ("지각 변동 뒤 하늘 낙하", "141,205", 0.8f, "Any"),
            ("탄막 뒤 돌격", "143,202", 0.8f, "Any"),
            ("협곡 압박", "142,204|201", 0.6f, "Any"),
            ("피아노", "127,201", 0.5f, "Any"),
        };
        //상황이 맞는 작전의 무게 배율 · 멀다/붙었다/구석의 거리(칸) · 카운터를 헛쓴 횟수(최근 BossTacticCounterWindow초)
        public const float BossTacticMatchBonus = 4f;
        public const float BossTacticFarDistance = 9f;
        public const float BossTacticCloseDistance = 4.5f;
        public const float BossTacticCornerDistance = 6f;
        public const int BossTacticCounterWhiffs = 2;
        public const float BossTacticCounterWindow = 8f;
        //작전과 작전 사이 숨 고르기 = 끝난 패턴의 쉬는 시간 × 이 배율 (호전적으로 짧게)
        public const float BossTacticRestMultiplier = 0.6f;

        //결투자 기술의 단계 (공통 박자 틀: 붙기 → 예고 → 타격 → 후딜). 애니메이션 대신 결투자 몸 표시(BattleStageView)가 이 단계를 보여 준다
        public enum BossMovePhase { None, Windup, Strike, Recovery }
        //후딜(틈) 중에 맞으면 데미지 배율
        //테이블로 차후 관리해야하는 부분
        public const float BossOpenDamageMultiplier = 1.3f;
        //결투자가 발판 위에 있고 플레이어가 이만큼 아래에 있으면 발판을 뚫고 내려온다. 다시 내려오기까지 기다리는 시간(초)
        //테이블로 차후 관리해야하는 부분
        public const float BossDropThroughHeight = 1.2f;
        public const float BossDropThroughCooldown = 1f;
        //결투자가 걸어서 · 대시로 내려가도 되는 단차 높이. 이보다 얕은 낭떠러지(계단 끝 등)는 멈추지 않고 내려간다 (계단에 갇히지 않게)
        //테이블로 차후 관리해야하는 부분
        public const float BossSafeDropHeight = 4f;
        //걷는데 이 시간(초) 동안 제자리면 막힌 것으로 보고 뛰어오른다 (몸 가운데보다 낮은 턱 · 계단에 걸렸을 때)
        //테이블로 차후 관리해야하는 부분
        public const float BossStuckJumpTime = 0.25f;
        //플레이어가 카운터로 결투자를 날려 보내는 속도. 기둥 · 벽에 부딪혀 월 바운스가 잘 나오게 일반 넉백보다 세다
        //테이블로 차후 관리해야하는 부분
        public const float CounterKnockbackSpeedToBoss = 24f;

        //맵 패턴 (mori-kit 전역 공격: 유도 미사일 · 낙뢰 기둥 · 가로 레이저 · 충격파 장벽, 표 133 ~ 136).
        //다른 패턴과 구분하지 않고 같은 후보에 섞여 가중치 · 쿨타임으로 뽑힌다. 한 번에 하나만 돈다
        //맵 패턴 공통: 시작 뒤 첫 위험물까지(박), 위력
        public const float BossMapIntroBeats = 1f;
        public const int BossMapPower = 12;
        //유도 미사일: 개수 · 간격(박). 결투자는 무적이 아니고 그동안 걸으며 거리를 잰다
        public const int BossMapMissileCount = 6;
        public const float BossMapMissileInterval = 0.5f;
        public const float BossMapMissileSpreadStep = 0.12f;
        //낙뢰 기둥: 개수 · 간격 · 예고(박), 폭 · 위치 흔들림(칸). 예고 순간의 플레이어 발밑에 바닥부터 천장까지 떨어진다. 결투자는 무적으로 떠 있다
        public const int BossMapColumnCount = 8;
        public const float BossMapColumnInterval = 0.5f;
        public const float BossMapColumnTelegraph = 1f;
        public const float BossMapColumnWidth = 1.2f;
        public const float BossMapColumnJitter = 0.8f;
        //가로 레이저: 개수 · 간격 · 예고(박), 두께(칸), 높은 레이저 아랫면(바닥 위 칸. 서 있으면 지나가고 뛰면 맞는다), 켜져 있는 시간(초). 낮은 것 = 점프, 높은 것 = 바닥에. 결투자는 무적으로 떠 있다
        public const int BossMapLaserCount = 4;
        //낮은 줄(점프) · 높은 줄(바닥에)이 번갈아 온다. 1박 간격이면 낮은 줄을 뛰어넘은 몸이 내려오기 전에 높은 줄이 와서 피할 수 없다 → 2박 간격, 예고 1.5박
        public const float BossMapLaserInterval = 2f;
        public const float BossMapLaserTelegraph = 1.5f;
        public const float BossMapLaserThickness = 1.2f;
        public const float BossMapLaserHighBottom = 2.6f;
        public const float BossMapLaserActive = 0.18f;
        public static readonly Color BossMapLaserColor = new(1f, 0.35f, 0.5f, 0.95f);
        public static readonly Color BossMapLaserWarningColor = new(1f, 0.3f, 0.4f, 0.25f);
        //충격파 장벽: 개수 · 간격 · 예고(박), 두께 · 높이(칸), 속도(칸/초). 양 끝에서 번갈아 밀려온다 — 점프로 넘기. 결투자는 무적이 아니다
        public const int BossMapWallCount = 3;
        public const float BossMapWallInterval = 2f;
        public const float BossMapWallTelegraph = 1f;
        public const float BossMapWallThickness = 0.8f;
        public const float BossMapWallHeight = 1.6f;
        public const float BossMapWallSpeed = 12f;
        //폭풍 (2026/11/28 맵 패턴 통합: 유도 미사일 · 낙뢰 · 레이저 · 장벽 4개를 하나로): 장벽(점프) → 낮은 레이저(점프) → 낙뢰(옆으로) → 낮은 레이저(점프)를 박 간격마다 돌린다.
        //높은 레이저(바닥에 있기)는 넣지 않는다: 밀려오는 장벽(점프)과 겹치면 피할 수 없다
        //테이블로 차후 관리해야하는 부분
        public const int BossMapStormCount = 8;
        public const float BossMapStormInterval = 2f;
        public const float BossMapStormTelegraph = 1.5f;
        //무적 맵 패턴(낙뢰 · 레이저) 동안 결투자가 떠 있는 높이(칸) · 플레이어에서 떨어진 가로 거리(칸)
        public const float BossMapHoverHeight = 6.5f;
        public const float BossMapHoverOffset = 5f;
        //에너지탄 (mori-kit 기본 패턴): 곧게 날아가는 탄의 속도(칸/초)
        public const float BossShotSpeed = 10f;
        //페이크의 진짜 신호(번쩍) 색
        public static readonly Color BossFakeRevealFlash = new(1f, 0.95f, 0.8f, 0.35f);

        //전투 예고 · 피드백 (mori-kit 결투 화면 연출. BattleCues)
        //글자: 떠 있는 시간(초) · 떠오르는 높이(칸) · 크기(1080p 기준 px)
        public const float CueCalloutDuration = 1.1f;
        //결투 화면 연출 · 정보 판(BattleStageView)의 그리기 순서와 콤보가 끊기는 시간(초) (mori-kit 결투 미리보기)
        //테이블로 차후 관리해야하는 부분
        public const int BattleStageSortingOrder = 1000;
        public const float BattleComboTimeout = 2.5f;

        //박 맞추기 (BeatSync): 플레이어 공격 · 카운터 공격이 맞는 순간을 박 격자에 살짝 붙인다. 인위적으로 느껴지지 않게 아주 작게 잡는다
        //테이블로 차후 관리해야하는 부분
        public const bool BeatSyncEnabledByDefault = true;
        //격자 간격(박). 0.5 = 반박마다 (정박 · 엇박 모두 붙는다). 1 = 정박에만
        public const float BeatSyncGridBeats = 0.5f;
        //맞을 시각이 격자보다 이만큼(초) 이내로 이르면 격자까지 미룬다
        public const float BeatSyncEarlyWindow = 0.05f;
        //격자를 이만큼(초) 이내로 지나서 맞으면 박에 맞은 것으로 본다 (그대로 둔다)
        public const float BeatSyncLateWindow = 0.025f;
        //미룬 만큼 휘두르기 애니메이션을 늦추는 한도 (0.12 = 최대 12% 느리게)
        public const float BeatSyncMaxSlow = 0.12f;
        //정확도(데미지 · 히트스톱 · 소리 진하기)가 0이 되는 정박과의 거리(초). 사이는 부드럽게 줄어든다
        public const float BeatSyncBonusWindow = 0.1f;
        //맞는 소리 크기 · 높이: 정확도 0일 때 → 1일 때
        public const float BeatSyncHitVolumeMin = 0.25f;
        public const float BeatSyncHitVolumeMax = 0.42f;
        public const float BeatSyncHitPitchMin = 0.8f;
        public const float BeatSyncHitPitchMax = 0.9f;
        //켜고 끄기 · 수치 표시 키 (테스트용)
        public const UnityEngine.InputSystem.Key BeatSyncToggleKey = UnityEngine.InputSystem.Key.F8;
        public const UnityEngine.InputSystem.Key BeatSyncReadoutKey = UnityEngine.InputSystem.Key.F9;
        public const float CueCalloutRise = 1.6f;
        public const float CueCalloutSize = 30f;
        //다음 타격 표식: 머리 위 높이(칸), 몇 박 전부터 보이는지, 예고음은 몇 박 전 · 크기
        public const float CueThreatHeight = 3.6f;
        public const float CueThreatShowBeats = 3f;
        //카운터 타이밍 고리: 결투자가 직접 치는 공격이 남은 시간이 이 박 안이면 플레이어 둘레 고리가 금빛으로 바뀐다 (지금 카운터를 누르면 받아낸다. 카운터 자세는 1초)
        //테이블로 차후 관리해야하는 부분
        public const float CueCounterPressBeats = 1f;
        public const float CueTickLeadBeats = 1f;
        public const float CueTickVolume = 0.5f;
        //타격 종류 색 (어두운 테두리와 함께 어떤 배경에서도 읽히는 밝은 색)
        public static readonly Color CueMeleeColor = new(1f, 0.85f, 0.3f, 1f);
        public static readonly Color CueLowColor = new(0.45f, 0.85f, 1f, 1f);
        public static readonly Color CueChargeColor = new(1f, 0.55f, 0.3f, 1f);
        public static readonly Color CueStanceColor = new(0.85f, 0.55f, 1f, 1f);
        public static readonly Color CueProjectileColor = new(0.5f, 1f, 0.7f, 1f);
        //글자 색: 좋은 일(카운터 · 크래시) · 나쁜 일(반격당함 · 맞음) · 알림(패턴 이름 · 무효화) · 피하는 법
        public static readonly Color CueGoodColor = new(1f, 0.9f, 0.4f, 1f);
        public static readonly Color CueBadColor = new(1f, 0.45f, 0.45f, 1f);
        public static readonly Color CueInfoColor = new(0.88f, 0.92f, 1f, 1f);
        public static readonly Color CueTipColor = new(1f, 1f, 1f, 1f);
        #endregion
        public const float BossAirMaxSpeedX = 30f;
        //체공: 플레이어와 떨어지는 거리, 따라오는 빠르기, 떠오르는 빠르기, 결투장 가장자리 여유(칸)
        public const float BossHoverOffset = 5f;
        public const float BossHoverFollow = 1.5f;
        public const float BossHoverRise = 3f;
        //체공은 천장(내려온 천장 덩어리 포함) 아래 이만큼(칸) 떨어져서 뜬다
        public const float BossHoverCeilingMargin = 0.3f;
        public const float BossHoverArenaMargin = 2f;
        //유도탄: 속도(칸/초), 선회력(rad/초), 유도 시간(초), 수명(초), 지형에 박혀 있는 시간(초), 판정 반지름(칸), 나가는 높이(칸), 퍼지는 각(rad), 위력, 경직
        public const float BossMissileSpeed = 8f;
        public const float BossMissileTurn = 4.5f;
        public const float BossMissileHoming = 1.44f;
        public const float BossMissileLife = 2.4f;
        public const float BossMissileStick = 0.8f;
        public const float BossMissileRadius = 0.39f;
        public const float BossMissileOriginY = 1.6f;
        public const float BossMissileSpread = 0.5f;
        public const int BossMissilePower = 5;
        public const float BossMissileStagger = 0.3f;
        public static readonly Color BossMissileColor = new(1f, 0.45f, 0.85f, 1f);
        //찌르는 데미지 기둥: 폭(칸), 뻗는 · 유지 · 들어가는 시간(초), 바닥 기둥 길이(칸), 천장이 없을 때 바닥에서 천장까지(칸), 위력, 경직
        public const float BossSpikeWidth = 1.8f;
        //대지 올리기 · 팅겨내기 바운드: 솟기 시작해서 유지가 끝날 때까지 윗면에 닿은 플레이어를 위로 튕긴다(트램펄린). 같은 몸은 이 시간(초) 동안 다시 튕기지 않는다
        //테이블로 차후 관리해야하는 부분
        public const float BossTerrainBounceCooldown = 0.3f;
        //바닥 관련 맵 패턴 예고 (기둥 찌르기 · 대지 올리기 · 좁히기 · 팅겨내기): 솟기 전에 바닥(천장)에 깜빡이는 띠를 이만큼(박) 먼저 띄운다.
        //바닥에서 찌르는 기둥은 예고가 이 박보다 짧으면 늘린다. 깜빡임은 반박마다, 마지막 한 박은 4분의 1박마다
        //테이블로 차후 관리해야하는 부분
        public const float BossFloorWarningBeats = 2f;
        public const float BossSpikeFloorMinLeadBeats = 1.5f;
        public const float BossFloorWarningStripHeight = 0.16f;
        public static readonly Color BossFloorWarningColor = new(1f, 0.25f, 0.35f, 0.95f);
        public static readonly Color BossFloorWarningGhostColor = new(1f, 0.25f, 0.35f, 0.14f);
        public const float SpikeOutTime = 0.06f;
        public const float SpikeActiveTime = 0.18f;
        public const float SpikeInTime = 0.12f;
        public const float BossSpikeFloorLength = 7f;
        public const float BossSpikeCeilingFallback = 12f;
        public const int BossSpikePower = 5;
        public const float BossSpikeStagger = 0.3f;
        //피할 시간 보장: 기둥 폭의 절반 + 이 여유(칸)를 이 속도(칸/초, 플레이어 걸음)로 걸어 나갈 시간보다 예고가 짧으면 다음 반박으로 미룬다
        public const float BossSpikeDodgeMargin = 0.65f;
        public const float BossSpikeDodgeSpeed = 7.5f;
        public static readonly Color BossSpikeColor = new(1f, 0.35f, 0.55f, 0.95f);
        public static readonly Color BossSpikeWarningColor = new(1f, 0.3f, 0.4f, 0.28f);
        //떨어지는 기둥 (결투장 맵 기믹, BossFallingPillar): 보스전 동안 하늘에서 큰 기둥이 하나씩 떨어져 박힌다.
        //깔리면 데미지, 박힌 뒤 FallingPillarLifeTime(초) 동안 벽으로 남아 카운터 월 바운스에 쓰이고, 그 뒤 터지며 범위 데미지를 준다
        //2026/11/28 : 맵에 세워 둔 카운터 기둥 4개를 빼고 이것으로 바꿨다
        //테이블로 차후 관리해야하는 부분
        public const float FallingPillarStartDelay = 4f;         //보스전 시작 후 첫 기둥까지(초)
        public const float FallingPillarIntervalMin = 4f;       //다음 기둥까지(초) 최소 · 최대 (그 사이에서 무작위)
        public const float FallingPillarIntervalMax = 6f;
        public const int FallingPillarMaxAlive = 4;             //한 번에 남아 있는 기둥 수
        public const float FallingPillarWidth = 3f;
        public const float FallingPillarHeight = 4.5f;          //2026/11/28 수정 명세: 더 많이 · 더 크게 (2 × 3.2 → 3 × 4.5, 간격 7 ~ 11초 → 4 ~ 6초, 최대 2 → 4개)
        public const float FallingPillarWarnBeats = 3f;         //떨어질 자리 바닥 예고(박). 예고가 끝난 뒤 첫 정박에 박힌다
        public const float FallingPillarFallTime = 0.3f;        //천장에서 바닥까지 떨어지는 시간(초)
        public const float FallingPillarLifeTime = 15f;         //박힌 뒤 터질 때까지(초)
        public const float FallingPillarFuseWarnBeats = 4f;     //터지기 전 깜빡임 · 폭발 범위 표시(박)
        public const float FallingPillarBlastRadius = 4.5f;     //폭발 범위(칸, 기둥 가운데부터)
        public const float FallingPillarEdgeMargin = 4f;        //결투장 끝에서 안쪽 여유(칸)
        public const float FallingPillarMinGap = 5f;            //다른 기둥과 떨어진 거리(칸)
        public const float FallingPillarAimChance = 0.5f;       //플레이어 근처를 노릴 확률
        public const float FallingPillarAimSpread = 2.5f;       //플레이어 근처를 노릴 때 좌우 흩어짐(칸)
        //데미지 (위력에서 맞는 쪽 방어력 5를 뺀다): 플레이어는 깔림 15 · 폭발 20, 결투자는 깔림 100 · 폭발 200
        public const int FallingPillarCrushPower = 20;
        public const float FallingPillarCrushStagger = 0.6f;
        //명세서 2-1: 깔린 플레이어는 기둥 범위보다 조금 더 밀려나고(월 바운스 넉백 거리 규칙) 짧게 굳는다
        public const float FallingPillarCrushStun = 0.5f;
        public const float FallingPillarCrushKnock = 12f;
        public const int FallingPillarBlastPower = 25;
        public const float FallingPillarBlastStagger = 0.6f;
        public static readonly bool FallingPillarHurtsBoss = false;  //결투자도 깔리고 폭발에 휘말리는지 (2026/11/28 : 결투자는 맞지 않게)
        public const int FallingPillarCrushBossPower = 105;
        public const int FallingPillarBlastBossPower = 205;
        public static readonly Color FallingPillarColor = new(0.64f, 0.6f, 0.74f, 1f);
        public static readonly Color FallingPillarFuseColor = new(1f, 0.42f, 0.22f, 1f);
        public static readonly Color FallingPillarBlastZoneColor = new(1f, 0.35f, 0.22f, 0.22f);
        //큰 스킬 게이지 (타임아웃 퀘스트, BossOverdriveQuest): 보스전 동안 결투자의 큰 스킬 게이지가 차오른다.
        //결투장 아무 곳에 뜨는 결정(BossOverdriveShard)을 공격으로 부수면 게이지가 깎인다. 그냥 두면 사라지며 게이지를 조금 더 채운다.
        //게이지가 다 차면 결투자가 결투장 가운데 위로 떠올라 큰 스킬을 모은다(301 패턴). 모으는 동안 뜨는 핵을 모두 부수면 스킬이 끊기고 결투자가 크게 굳는다.
        //못 막으면 결투장 전체가 터진다: 바닥에 표시된 안전지대 안에 있으면 맞지 않는다 (아프지만 살아남는 정도)
        //2026/11/28 : 처음 넣음
        //테이블로 차후 관리해야하는 부분
        public const long OverdrivePatternId = 301;
        public const float OverdriveStartDelay = 10f;                   //보스전 시작 후 게이지 · 첫 결정까지(초)
        public static readonly float[] OverdriveFillSeconds = { 55f, 50f, 40f };   //페이즈마다 게이지가 0에서 다 차는 시간(초). 1페이즈는 게이지가 없다 (OverdriveFromPhase)
        public const float OverdriveShardInterval = 12f;                //결정이 뜨는 간격(초)
        public static readonly int[] OverdriveShardsPerWave = { 1, 1, 2 };         //페이즈마다 한 번에 뜨는 결정 수
        public const int OverdriveShardMaxAlive = 3;
        public const float OverdriveShardLifeTime = 12f;                //결정이 떠 있는 시간(초). 마지막 2초는 깜빡인다
        public const int OverdriveShardHits = 3;                        //결정을 부수는 데 드는 공격 수 (공격 한 번에 한 대)
        public const float OverdriveShardDrain = 0.3f;                  //결정 하나를 부수면 깎이는 게이지
        public const float OverdriveShardExpirePenalty = 0.08f;         //결정이 사라지면 더 차는 게이지
        public const float OverdriveShardSize = 1.1f;                   //결정 그림 크기(칸)
        public const float OverdriveShardHitSize = 1.8f;                //결정을 때릴 수 있는 범위(칸, 정사각형)
        public const float OverdriveShardMinHeight = 1.2f;              //바닥에서 결정까지 높이(칸) 최소 · 최대
        public const float OverdriveShardMaxHeight = 7.5f;
        public const float OverdriveShardEdgeMargin = 3f;               //결투장 끝에서 안쪽 여유(칸)
        public const float OverdriveShardFarChance = 0.75f;             //플레이어에게서 멀리(OverdriveShardFarDistance 이상) 띄울 확률 (기동력을 쓰게)
        public const float OverdriveShardFarDistance = 10f;
        public const float OverdriveWaitForIdle = 4f;                   //게이지가 찬 뒤 하던 패턴이 끝나길 기다리는 시간(초). 넘으면 끊고 시전한다
        public const float OverdriveCastHoverHeight = 6f;               //큰 스킬을 모을 때 떠오르는 높이(칸, 바닥부터)
        public const float OverdriveCastRiseBeats = 2f;                 //떠오르는 박
        public static readonly int[] OverdriveCoresPerPhase = { 1, 2, 2 };         //페이즈마다 모으는 동안 뜨는 핵 수
        public const int OverdriveCoreHits = 2;                         //핵을 부수는 데 드는 공격 수
        public const float OverdriveSafeWidth = 6f;                     //안전지대 폭(칸)
        public const float OverdriveSafeFarDistance = 12f;              //안전지대는 되도록 플레이어에게서 이만큼 떨어진 곳 (움직이게)
        public const float OverdriveCoreSafeGap = 10f;                  //핵은 되도록 안전지대에서 이만큼 떨어진 곳 (막을지 피할지 고르게)
        public const int OverdriveBlastPower = 45;                      //못 막았을 때 위력 (플레이어 방어력 5를 빼면 40, 체력 100)
        public const float OverdriveBlastStagger = 1f;
        public const float OverdriveBreakStagger = 3.5f;                //막았을 때 결투자가 굳는 시간(초)
        public const float OverdriveAbortGauge = 0.6f;                  //시전이 다른 이유(페이즈 전환 등)로 끊기면 남기는 게이지
        public static readonly Color OverdriveShardColor = new(0.4f, 1f, 0.82f, 1f);
        public static readonly Color OverdriveCoreColor = new(1f, 0.95f, 0.6f, 1f);
        public static readonly Color OverdriveSafeColor = new(0.55f, 1f, 0.7f, 0.16f);
        public static readonly Color OverdriveSafeEdgeColor = new(0.7f, 1f, 0.8f, 0.85f);
        //거대 패턴 동작 (Rush 왕복 돌진 · Hop 뒤로 뛰기 · Quake 바닥 충격파)
        //테이블로 차후 관리해야하는 부분
        //2026/11/28 피드백: 돌진마다 플레이어를 다시 겨누지 않고 결투장 끝에서 끝까지 왕복한다 (속도 24 → 30, 한 번 최대 2.5 → 4초)
        public const float BossRushSpeed = 30f;                         //돌진 속도(칸/초)
        public const float BossRushEdgeMargin = 2.5f;                   //결투장 끝에서 멈추는 여유(칸)
        public const float BossRushMaxSeconds = 4f;
        public const float BossRushSmashReach = 1.4f;
        //리듬 프레이즈 (Phrase 커맨드, 2026/11/28 결투자 리듬 프레이즈 설계)
        //테이블로 차후 관리해야하는 부분
        public const float BossPhraseParryWindowBeats = 0.22f;          //받아넘기기 판정 창 (음표 시각 ± 박). 반박 음표끼리 겹치지 않게 0.25 아래
        public const float BossPhrasePerfectBeats = 0.08f;              //정박 판정 (± 박)
        public const float BossPhraseReach = 3.2f;                      //베기 · 강타가 닿는 거리(칸, 바라보는 쪽)
        public const float BossPhraseApproachSpeed = 22f;               //칠 거리까지 다가가는 최고 속도(칸/초)
        public const float BossPhraseDashDistance = 8f;                 //꿰뚫는 돌진 거리(칸, 반박 안에)
        public const int BossPhraseParryDamage = 15;                    //받아넘길 때마다 결투자가 깎이는 체력 (정박이면 더)
        public const int BossPhrasePerfectParryDamage = 30;
        public const int BossPhraseCompleteDamage = 200;                //프레이즈 완성(전부 받고 강타까지) 추가 데미지
        public const float BossPhraseCompleteStunBonus = 1.5f;          //프레이즈 완성 때 더 굳는 시간(초, 카운터 성공 경직에 더함)
        public const int BossPhraseHitDamage = 12;                      //베기 · 돌진에 맞으면 (플레이어 체력 100)
        public const int BossPhraseHeavyDamage = 20;                    //강타에 맞으면
        public const float BossPhraseHitStun = 0.4f;
        //보스 전투 패턴 명세서 (2026/11/28). 위력은 플레이어 방어력을 빼기 전 값. 거리 · 높이는 칸
        //테이블로 차후 관리해야하는 부분
        public const float SpecChargeReach = 14f;           //P1-01 3단계 차징 범위 베기: 앞 · 등 뒤 · 높이 (가장 넓다. 2026/11/28 수정 명세: 대시 · 더블 점프로 벗어나거나 카운터해야 할 만큼)
        public const float SpecChargeBack = 3f;
        public static readonly float[] SpecChargeStageScale = { 0.45f, 0.7f, 1f };   //차징 1 · 2 · 3단계의 바닥 범위 예고 크기 (점점 커진다)
        public const float SpecChargeHeight = 9f;           //2026/11/28 또 추가: Y축을 확실하게 크게 (5.5 → 9, 3단 점프 높이 약 8.7칸까지 덮는다 — 대시로 벗어나거나 카운터)
        public const int SpecChargePower = 30;
        public const float SpecQuadReach = 10f;             //P1-02 4회 연속 베기 (압도적이지만 차징 베기보다 좁다)
        public const float SpecQuadBack = 2f;
        public const float SpecQuadHeight = 5f;
        public const int SpecQuadPower = 22;
        public const float SpecQuadChaseSpeed = 16f;        //베기 사이 쫓아가는 최고 속도(칸/초, 공중까지 날아서). 2026/11/28 또 추가: 더 빠르고 정확하게 (7 → 16)
        public const float SpecQuadStandOff = 4f;           //쫓아갈 때 플레이어 옆으로 떨어지는 거리(칸)
        public const float SpecQuadChaseMaxSpeed = 80f;     //첫 1박 안에 SpecQuadStandOff까지 들어가려고 빨라지는 최고 속도(칸/초. 허공에서 베지 않게)
        //카운터는 치기 직전 이 박 안에 누른 것만 받아낸다 (차징 중 미리 누른 카운터는 공격에 대한 카운터가 아니다. 명세서 P1-01 또 추가)
        public static float SpecCounterAcceptBeats => CombatTuning.Current.SpecCounterAcceptBeats; //2026/11/30 : 전투 수치 에셋(Resources/Tuning/CombatTuning)으로 옮김 (기본 1.2f)
        public const float SpecSlideDistance = 16f;         //P1-03 슬라이드 한 번 거리 · 걸리는 박 · 판정 높이(점프로 넘는다) · 위력 (2026/11/28 수정 명세: 7 → 16칸)
        public const float SpecSlideBeats = 1f;
        public const float SpecSlideMaxSpeed = 60f;          //돌진 최고 속도(칸/초, 바닥 · 천장에서 꺾여 남은 거리를 갈 때)
        public static readonly Vector2 SpecSlideHitSize = new(2.6f, 1.8f);   //돌진 판정 (몸 가운데, 가는 방향으로 돌린 사각형. 가로로 가면 점프로 넘는다)
        public const float SpecSlideHeight = 1.3f;
        public const int SpecSlidePower = 18;
        public const float SpecSlideSlashReach = 10f;       //P1-03 마지막 베기 (압도적이지만 차징 베기보다 좁다)
        public const int SpecSlideSlashPower = 25;
        public const float SpecSkyHeight = 6f;              //P1-04 플레이어 머리 위로 떠오르는 높이 · 따라다니는 최고 속도
        public const float SpecSkyFollowSpeed = 12f;
        public const int SpecLightningCount = 16;           //P1-04 낙뢰: 1박마다 16번, 떨어질 자리 예고(박)
        public const float SpecLightningLeadBeats = 2f;
        //P1-04 낙뢰 공격력 (2026/11/29: 데미지 기둥 공격력 5는 플레이어 기계 방어력 5에 막혀 0이 됐다. 방어력을 빼고 10이 들어간다)
        public static int SpecLightningPower => CombatTuning.Current.SpecLightningPower; //2026/11/30 : 전투 수치 에셋(Resources/Tuning/CombatTuning)으로 옮김 (기본 15)
        public const float SpecDiveWidth = 14f;             //P1-04 내려찍기 판정 폭 · 높이 · 위력 (2026/11/28 수정 명세: 압도적 범위)
        public const float SpecDiveHeight = 4f;
        public const int SpecDivePower = 28;
        public const float SpecLaserSweepBeats = 6f;        //P2-03 회전 레이저: 한 바퀴(박), 시계 → 반시계 사이 멈춤(박)
        public const float SpecLaserGapBeats = 1f;
        public const float BossSweepLaserThickness = 0.9f;
        public const float BossSweepLaserLength = 120f;     //맵 끝까지 닿는 길이
        public static int BossSweepLaserPower => CombatTuning.Current.BossSweepLaserPower; //2026/11/30 : 전투 수치 에셋(Resources/Tuning/CombatTuning)으로 옮김 (기본 20)
        public const float SpecSpinRadius = 7f;             //P1-05 분쇄기 회전 베기 반폭 · 높이 · 깎는 간격(박) · 한 번에 깎는 체력, 카운터 어택 반폭
        public const float SpecSpinHeight = 5f;
        public const float SpecGrinderTickBeats = 0.25f;
        public const int SpecGrinderTickDamage = 3;
        public const int SpecSpinPower = 10;
        public const float SpecCounterRadius = 10f;
        public const float SpecCounterChargeRadius = 16f;   //P1-06 카운터 차징: 거대한 광범위 카운터 베기 반폭 · 높이
        public const float SpecCounterChargeHeight = 6f;
        //P2-02 압축 사이클 (2026/11/28 수정 명세): 사이클 수 · 사이클마다 기둥 수(2박 간격) · 첫 이동(박) · 옮겨 가기(박) · 발사 예고(박) · 떠 있는 높이(압축된 바닥 위)
        //옮겨 갈 때 원근: 뒤로 지나갈 때 크기 · 앞으로 지나갈 때 크기 · 그림 순서 차이
        public const int SpecCompressCycles = 3;
        public const int SpecCompressShots = 5;
        public const float SpecCompressFirstMoveBeats = 2f;
        public const float SpecCompressTravelBeats = 4f;
        public const float SpecCompressLeadBeats = 1.5f;
        public const float SpecCompressHover = 2.5f;
        public const float SpecCompressBackScale = 0.5f;
        public const float SpecCompressFrontScale = 2f;
        public const int SpecCompressSortOffset = 400;
        //P2-02 가로지르기 고화질 그림 (2026/11/30): 근경 · 원경 그림 폴더(Resources 안). 위치 · 크기 · 밝기 · 방향 · 순서 · 초당 프레임은
        //플레이 중에도 고칠 수 있게 설정 에셋 Resources/BossHiRes/CompressSweepSettings(BossCompressSweepSettings)로 옮겼다
        public const string SpecCompressBackImagePath = "BossHiRes/CompressBack";
        public const string SpecCompressFrontImagePath = "BossHiRes/CompressFront";
        public const int AfterimageFromPhase = 1;           //P2-01 잔상 참격: 시작 페이즈(0부터 = 2페이즈), 쏘기까지 최소(박, 그 뒤 첫 강박에 쏜다)
        public const float AfterimageMinLeadBeats = 2f;
        //참격: 마지막 베기 방향(8방향)으로 결투장 끝까지. 2026/11/28 추가추가: 범위를 키움(두께 0.8 → 1.6, 길이 2.4 → 6), 지나갈 길에 잔상을 AfterimageTrailSpacing 간격으로 줄지어 표시
        public const float AfterimageSlashSpeed = 26f;
        public const float AfterimageSlashThickness = 1.6f;
        public const float AfterimageSlashLength = 6f;
        public const float AfterimageTrailSpacing = 3.5f;
        public const int AfterimageSlashPower = 20;
        public static readonly Color AfterimageColor = new(0.45f, 0.85f, 1f, 0.5f);                   //몸 앞 이만큼 안에 박힌 떨어지는 기둥은 들이받아 부수고 바로 터뜨린다(칸)
        public const int BossRushPower = 20;                            //위력 (플레이어 방어력 5를 빼면 15)
        public const float BossRushStagger = 0.5f;
        public static readonly Vector2 BossRushHitSize = new(2.4f, 3.2f);
        public const float BossHopHeight = 2.5f;                        //뒤로 뛰기 최고 높이(칸)
        public const float BossQuakeHeight = 1.1f;                      //충격파 높이(칸, 점프로 넘는다)
        public const float BossQuakeThickness = 0.7f;
        public const float BossQuakeSpeed = 16f;                        //충격파 속도(칸/초)
        public const int BossQuakePower = 20;
        //거대 패턴 잇기: 끝난 거대 패턴의 끝 상태(자리 · 자세)에서 자연스럽게 이어지는 다음 거대 패턴 (BossTacticPlanner).
        //이 확률로 작전을 새로 고르지 않고 이어 가고, 이을 때는 짧게만 숨을 고른다
        public static readonly Dictionary<long, long[]> BossGrandLinks = new()
        {
            { 201, new long[] { 203, 205 } },       //검무(근접 지상에서 끝) → 함정 · 하늘 낙하
            { 202, new long[] { 201, 204 } },       //돌격(붙어서 끝) → 검무 · 몰아붙이기
            { 203, new long[] { 202, 205 } },       //함정(내려찍고 끝) → 돌격 · 하늘 낙하
            { 204, new long[] { 202, 205 } },       //몰아붙이기 → 돌격 · 하늘 낙하
            { 205, new long[] { 201, 202 } },       //하늘 낙하(내려찍고 끝) → 검무 · 돌격
        };
        public const float BossGrandLinkChance = 0.65f;
        public const float BossGrandLinkRest = 0.4f;
        //맵 패턴 체공(Perch): 결투장 끝에서 안쪽 여유(칸), 따라가는 빠르기
        public const float BossPerchEdgeMargin = 2.5f;
        public const float BossPerchFollow = 3.75f;
        //대지 올리기: 솟는 데 걸리는 박, 유지 박, 다 솟은 순간 튕겨 올리는 속도 · 솟는 동안 끌어당기는 속도(칸/초), 끌어당기는 범위(칸)
        //2026/11/27 피드백: 더 높이 솟고, 더 세게 끌어당기고, 더 높이 튕겨 오르게 (솟기 0.25 → 0.5박, 튕김 11 → 26, 끌어당김 16 → 30, 범위 8 → 12)
        public const float BossLiftLeadBeats = 0.5f;
        public const float BossLiftHoldBeats = 2f;
        public const float BossLiftBounce = 26f;
        public const float BossLiftPullSpeed = 30f;
        public const float BossTerrainPullRange = 12f;
        //대지 올리기가 천장(좁혀진 천장 포함) 아래에 남기는 틈(칸). 맵이 좁혀져 있으면 그만큼 낮게 솟는다
        public const float BossLiftMinRoom = 3f;
        //대지 올려 팅겨내기: 폭 · 높이(칸), 튕겨 올리는 속도(칸/초), 유지 박
        public const float BossLaunchWidth = 6f;
        public const float BossLaunchHeight = 1.4f;
        public const float BossLaunchSpeed = 19f;
        public const float BossLaunchHoldBeats = 0.5f;
        //좁히기: 올라오는 박, 바닥 · 천장 · 둘 다(바닥 · 천장) 높이(칸), 꼭 남기는 틈(칸)
        public const float BossSqueezeLeadBeats = 0.5f;
        public const float BossSqueezeFloorHeight = 3f;
        public const float BossSqueezeCeilingDrop = 5.5f;
        public const float BossSqueezeBothFloor = 2f;
        public const float BossSqueezeBothCeiling = 4f;
        public const float BossSqueezeMinGap = 5f;
        //천장이 내려왔을 때 남길 높이 (바닥 또는 솟은 바닥 위에서 천장까지). 결투장이 높아도(20칸) 늘 이만큼만 남겨 확실히 눌러 준다.
        //기둥(3.2) 위로 몸(2.3)이 지나갈 틈은 남긴다
        //테이블로 차후 관리해야하는 부분
        public const float BossSqueezeCeilingRoom = 5.8f;
        //움직이는 데미지 기둥: 폭(칸), 바닥 기둥 높이(점프로 넘음), 천장 기둥과 바닥 사이(서 있으면 지나감), 속도(칸/초), 위력
        public const float BossSweepWidth = 1f;
        public const float BossSweepFloorHeight = 1.4f;
        public const float BossSweepCeilingGap = 2.8f;
        public const float BossSweepSpeed = 14f;
        public const int BossSweepPower = 6;
        //맵 뽑아 던지기: 폭 · 높이(칸), 속도(칸/초), 위력, 닿기 직전 카운터로 부술 수 있는 시간(초)
        public const float BossThrowWidth = 2f;
        public const float BossThrowHeight = 1.6f;
        public const float BossThrowSpeed = 28f;
        public const int BossThrowPower = 7;
        public const float ThrowBreakWindow = 0.2f;
        public static readonly Color BossTerrainColor = new(0.42f, 0.4f, 0.5f, 1f);
        public static readonly Color BossTerrainRisingColor = new(0.75f, 0.45f, 0.55f, 1f);
        //피아노 건반 물결(연속 대지 올리기). 결투장 바닥 전체가 건반이 되어 박에 맞춰 파도처럼 계속 오르내린다
        //건반 폭 · 그림 틈 · 모서리 둥글기(칸) — 모서리를 둥글게 해서 조금 높은 옆 건반으로 걸어 넘어간다
        public const float BossPianoKeyWidth = 2.2f;
        public const float BossPianoKeyGap = 0.06f;
        public const float BossPianoKeyEdgeRadius = 0.12f;
        //결투장이 없을 때 플레이어 둘레에 까는 건반 수
        public const int BossPianoFallbackKeys = 13;
        //나타나기 · 사라지기(박) — 건반이 바닥에서 부드럽게 올라오고 끝나면 부드럽게 가라앉는다
        public const float BossPianoIntroBeats = 2f;
        public const float BossPianoOutroBeats = 2f;
        //잔물결: 늘 깔린 높이 + 출렁임 높이(칸), 한 바퀴 박 수, 옆 건반마다 늦는 위상(라디안) — 오른쪽으로 흐르는 잔잔한 물결
        public const float BossPianoBaseHeight = 0.2f;
        public const float BossPianoAmbientHeight = 0.4f;
        public const float BossPianoAmbientBeats = 4f;
        public const float BossPianoAmbientPhase = 0.35f;
        //큰 파도: 마디 첫 박에 플레이어 발밑 건반이 꼭대기에 닿도록 솟고, 옆 건반으로 번진다
        //예고(박. 솟기 전에 가운데를 정하고 빛낸다), 솟기 · 꼭대기 유지 · 가라앉기(박), 가운데 높이(칸) · 한 칸마다 곱하는 비율 · 최소 높이, 한 칸 번지는 늦음(박)
        public const float BossPianoLeadBeats = 0.5f;
        public const float BossPianoRiseBeats = 1f;
        public const float BossPianoHoldBeats = 0.25f;
        public const float BossPianoFallBeats = 1.5f;
        public const float BossPianoHeight = 3f;
        public const float BossPianoFalloff = 0.75f;
        public const float BossPianoMinHeight = 0.35f;
        public const float BossPianoRippleBeats = 0.25f;
        //천장 기둥: 그 건반 꼭대기 뒤 몇 박에 찍는지, 예고를 그리는 박 — 발밑 건반부터 하나 건너 하나씩 찍어 옆 건반으로 비킬 틈을 준다
        public const float BossPianoSpikeAfterBeats = 1f;
        public const float BossPianoSpikeTelegraphBeats = 1f;
        //파도 소리 크기 · 높이
        public const float BossPianoSfxVolume = 0.45f;
        public const float BossPianoSfxPitch = 0.7f;
        //건반이 가장 높이 솟아도 천장(좁혀진 천장 포함) 아래 남기는 틈(칸). 틈이 모자라면 물결 전체를 그만큼 낮춘다
        public const float BossPianoMinRoom = 3f;
        public static readonly Color BossPianoWhite = new(0.86f, 0.84f, 0.9f, 1f);
        public static readonly Color BossPianoBlack = new(0.18f, 0.16f, 0.22f, 1f);
        public static readonly Color BossPianoWhiteRising = new(1f, 0.78f, 0.9f, 1f);
        public static readonly Color BossPianoBlackRising = new(0.55f, 0.3f, 0.5f, 1f);
        #endregion

        #region Title
        //타이틀 화면 프리팹. AssetPathUI 아래에 있다. 에디터 메뉴 UI > Build Title View가 만든다
        public const string UITitleView = "TitleView";
        #endregion

        #region Loading
        //씬을 넘어갈 때 화면을 덮는 로딩 화면 프리팹. AssetPathUI 아래에 있다. 에디터 메뉴 UI > Build Loading View가 만든다
        public const string UILoadingView = "LoadingView";
        //로딩 화면은 씬이 준비되는 동안 그 씬의 UI를 모두 덮어야 하므로 가장 위에 둔다
        public const int SortingOrderLoading = 200;
        //새 씬이 준비를 마친 뒤 로딩 화면이 걷히는 시간(초)
        public const float LoadingFadeDuration = 0.3f;
        //로딩 글 끝의 점이 하나씩 늘어나는 간격(초). 멈춘 것이 아니라 불러오는 중임을 알린다
        public const float LoadingDotInterval = 0.3f;
        #endregion

        #region Dialogue
        //말풍선 프리팹. AssetPathUI 아래에 있다. 에디터 메뉴 UI > Build Dialogue View가 만든다
        public const string UIDialogueView = "DialogueView";
        //대사가 한 글자씩 나오는 간격(초)
        public const float DialogueCharInterval = 0.03f;
        //이 거리(좌우) 안에서 Interact를 누르면 NPC에게 말을 건다
        public const float InteractDistance = 1.5f;
        //이 거리(좌우) 안에 들어오면 일반 대화를 할 수 있는 NPC 위에 대화 아이콘을 띄운다.
        //말을 걸 수 있는 거리보다 조금만 넓게 둔다. 바로 앞까지 다가갔을 때 뜨고, 뜬 뒤 한 걸음이면 말을 걸 수 있다
        public const float TalkMarkerDistance = 2.5f;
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

        #region Hit Feel
        //mori-kit 타격감 (테이블로 차후 관리해야하는 부분). 히트스톱(초)은 그 동안 시간이 HitStopTimeScale 배로 느려지고,
        //흔들림은 1080p 기준 px(시간이 지나며 줄어든다), 섬광은 화면을 덮는 색의 진하기다
        public const float HitStopTimeScale = 0.12f;
        //전투 전체 빠르기. 1이면 mori-kit 그대로, 낮을수록 모든 것(움직임 · 박 · 패턴)이 같이 느려진다
        public const float BattleTimeScale = 1f;
        public const float ShakeDecay = 9f;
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
        public const float KitFxUnitScale = 3f / 0.64f;
        //플레이어 휘두르기 · 대시의 그림을 mori-kit 연출 카드(hero.slash1~3 · hero.dash)로 그린다.
        //켜면 메인 이펙트 프리팹은 공격 판정만 들고 다니고 그림은 숨긴다. 끄면 예전처럼 메인 이펙트를 그린다
        public const bool UseKitSwingFx = true;
        public const float KitFxSpritePpu = 100f;
        #endregion

        #region Ultimate
        //mori-kit 궁극기 (테이블로 차후 관리해야하는 부분). 키는 C (킷과 같음)
        public const float UltMax = 200f;
        public const float UltCost = 100f;
        //채움: 기본 공격 적중, 반격 적중, 카운터 성공(+근접), 크래시, 맞음
        public const float UltGainHit = 1f;
        public const float UltGainCounterAttack = 2f;
        public const float UltGainCounter = 4f;
        public const float UltGainNear = 2f;
        public const float UltGainCrash = 8f;
        public const float UltGainHurt = 5f;
        //시전: 전체 시간(컷씬 포함, 그동안 제자리 고정 · 무적), 컷씬, 끝난 뒤 무적(초)
        public const float UltDuration = 9f;
        public const float UltCutscene = 3.5f;
        public const float UltAfterInvincible = 0.5f;
        //레이저: 몇 박마다 때리는지, 한 번 위력(킷 180 ÷ 킷 결투자 체력 10000 × 메인 보스 체력 300 ≈ 5), 반폭(칸), 따라가는 늦음(초)
        public const float UltTickBeats = 1f;
        public const int UltPower = 105;      //한 번에 100(결투자 방어력 5를 뺀 값) × 약 15번 = 약 1500 (결투자 전체 체력의 약 10%)
        public const float UltHalfWidth = 1.4f;
        public const float UltFollow = 0.35f;
        public const float UltDim = 0.45f;
        public static readonly Color UltBeamColor = new(0.55f, 0.95f, 1f, 0.85f);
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

        #region Story
        //플레이어 캐릭터의 Object 번호. 플레이어는 하나뿐이라 Actor 표에 두지 않고 표에는 Player로만 적는다
        //테이블로 차후 관리해야하는 부분
        public const long PlayerObjectId = 1001;
        //말풍선에 띄우는 플레이어 이름. 다른 대상의 이름은 Actor 표의 Name 칸에 적는다
        //테이블로 차후 관리해야하는 부분
        public const string PlayerDisplayName = "플레이어";
        //시나리오와 퀘스트 명령의 분류. 대상은 Spawn으로 월드에 들어와서 Despawn이나 Clear로 나가고, 그 사이의 줄은 월드에 있는 대상에만 쓸 수 있다
        public enum StoryStepKind
        {
            //대상을 월드에 세운다 (Spawn)
            Start,
            //월드에 있는 대상을 다루거나 대상 없이 연출한다
            Content,
            //대상을 월드에서 없앤다 (Despawn)
            End,
            //플레이어가 해내야 넘어가는 퀘스트 목표 (Interact, Reach, Clear)
            Goal,
        }
        //대상의 종류. 플레이어는 표에 Player로 적고, 나머지는 Actor 표의 Type 칸에 적는다
        public enum StoryActorType
        {
            //대상이 없는 줄 (Wait, Reach 등)
            None,
            Player,
            //컨트롤러가 없어서 Move로 움직이지 않으면 제자리에 서 있다. 중립이라 싸움에 끼지 않는다
            Npc,
            //AI가 붙는다. Clear가 기다리는 대상이다
            Enemy,
        }
        //시나리오와 퀘스트 번호는 챕터 × 이 값 + 순번이다 (1장 2번 → 102). 한 챕터에 99개까지 둔다
        public const long StoryChapterRange = 100;
        //시나리오와 퀘스트 줄의 Id는 번호 × 이 값 + 줄 번호다 (102 → 102010, 102020, ...).
        //10 단위로 띄워 적어서 줄을 끼울 때 뒤 번호를 밀지 않고 사이 번호(102015)를 쓴다
        public const long StoryLineIdRange = 1000;
        //Actor 표의 번호는 챕터 × 이 값 + 순번이다 (1장 1번 → 10001). 한 챕터에 9999명까지 둔다.
        //다섯 자리라서 시나리오/퀘스트 번호(101), Object 번호(1001), 대화 번호(1001)와 눈으로 구분된다
        public const long StoryActorChapterRange = 10000;
        //화면에 띄우는 아이콘의 종류. 퀘스트와 시나리오는 지금 목표가 가리키는 곳에 뜨고 멀리서도 보인다
        public enum StoryMarkerKind
        {
            //퀘스트 목표 (말을 걸 Npc, 가야 할 곳, 쓰러뜨릴 적)
            Quest,
            //퀘스트 목표인데, 채우면 바로 시나리오(연출)가 이어진다
            Scenario,
            //일반 대화를 할 수 있는 Npc. 가까이 가야 보인다
            Talk,
        }
        //Reach 목표의 목적지는 발밑 기준이라, 아이콘은 이만큼 위(캐릭터 머리 높이)에 띄운다
        public const float GoalPointMarkerHeight = 2.5f;
        //Move가 도착했다고 보는 거리. 시간을 정해 빠르게 걸으면 한 물리 스텝에 이보다 멀리 가므로, 목표를 지나친 것도 도착으로 본다
        public const float ScenarioArriveDistance = 0.1f;
        #endregion

        #region World
        //메인 씬에서 시작할 맵. 맵 이동이 생기면 씬 파라미터나 진행 저장으로 넘긴다
        //테이블로 차후 관리해야하는 부분
        public const long StartMapId = 1;
        //Main 씬에 들어오면 플레이어가 서는 Zone과 자리 (Zone 로컬 좌표). 지금은 이 Zone이 그대로 보스 스테이지가 되어서,
        //보스(BossBattleBossPosition, Zone 가운데)의 첫 공격이 바로 닿지 않게 왼쪽으로 떨어진 자리에 선다
        //테이블로 차후 관리해야하는 부분
        public const long PlayerStartZoneId = 1002;
        public static readonly Vector2 PlayerStartPosition = new(45.6f, 5.95f);
        //Zone 번호는 맵 × 이 값 + 순번이다 (1번 맵 1번 Zone → 1001). 한 맵에 999칸까지 둔다
        public const long ZoneMapRange = 1000;
        //Zone 컬링 거리. 플레이어가 있는 Zone에서 상하좌우와 대각선으로 이 칸 수 이상 떨어진 Zone은 내린다.
        //2면 자기 Zone과 둘레 8칸(3×3)만 올라와 있다. 경계를 넘는 순간 넘어간 쪽의 이웃이 이미 올라와 있어서 빈 곳이 보이지 않는다
        public const int ZoneCullDistance = 2;
        //옆에 Zone이 없는 쪽에 세우는 보이지 않는 벽의 두께. 빠르게 움직이는 대시가 한 물리 스텝에 뚫고 지나가지 않을 만큼 두껍게 둔다
        public const float ZoneWallThickness = 4f;
        //보스가 서 있는 Zone에 플레이어가 경계에서 이만큼 안쪽으로 들어와야 보스전이 시작된다.
        //경계에 걸친 채 Zone을 잠그면 막는 벽이 몸 위에 선다
        public const float BossArenaEnterMargin = 3f;
        //결투장 범위(BattleArenaBounds)가 있을 때: 끝 벽 안쪽으로 이만큼(칸) 들어와야 보스전이 시작된다 (닫히는 벽이 몸 위에 서지 않게)
        public const float BattleArenaEnterMargin = 1.5f;
        #endregion
    }
}
