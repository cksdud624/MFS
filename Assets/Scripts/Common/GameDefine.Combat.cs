using UnityEngine;

namespace Common
{
    //몸을 움직이고 싸우는 규칙의 값: 이동, 대시, 공격, 카운터, 넉백, 피해, 상태 효과, 일반 AI, 궁극기
    public static partial class GameDefine
    {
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
        //감속 비율은 킷(0.12 · 0.4 · 0.8)보다 크게 둬서 높이 떨어진 착지가 더 묵직하게 느껴지게 한다. 회복 시간은 킷과 같다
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
        //판정이 없는 반격이 치는 순간(휘두르는 시간 비율). 이 뒤가 후딜이라 플레이어가 대시로 끊을 수 있다
        public const float CounterAttackHitTimeRatio = 0.5f;
        //카운터를 누르면 받아내기와 따로, CounterPressStrikeDelay초 뒤 둘레를 한 번 친다 (mori-kit 카운터 공격: 공격하지 않는 상대에게 쓴 카운터 = 데미지만)
        //위력은 종류(마법 · 기계)마다 · 판정 반폭 · 반높이(칸, 몸 가운데 기준 양옆). 위력은 킷 비율(기본 데미지 × 4, 두 종류)에 맞춰 1타(5)의 4배
        public const float CounterPressStrikeDelay = 0.1f;
        public const int CounterPressStrikePower = 20;
        public const float CounterPressStrikeHalfWidth = 4.7f;
        public const float CounterPressStrikeHalfHeight = 3.3f;
        //카운터를 쓴 뒤 다시 쓸 수 있을 때까지(초). 연달아 누를 수 없다 (mori-kit Counter Cooldown)
        public const float CounterCooldown = 1f;
        //mori-kit 결투 규칙: 플레이어는 보통 공격에 맞아도 굳지 않고 잠깐 무적만 된다(이 시간, 초). 굳는 것은 결투자의 반격 · 크래시뿐
        //1박(170BPM 약 0.353초)보다 짧게 둔다. 길면 박마다 오는 공격(낙뢰 등)의 다음 타가 무적에 걸려 맞아도 데미지가 안 들어간다
        //전투 수치 에셋(CombatTuning)에서 읽는다. 작업 오버레이의 수치 조절 창이 플레이 중에 바꾼다 (기본 0.3f)
        public static float PlayerHurtInvincibleTime => CombatTuning.Current.PlayerHurtInvincibleTime;
        //카운터 성공 보상 (mori-kit). 플레이어의 반격에 맞은 쪽은 최소 이만큼(초) 굳고, 받아낼 때 상대가 이 거리(칸) 안이면(근접 카운터) 더 굳는다
        //전투 수치 에셋(CombatTuning)에서 읽는다. 작업 오버레이의 수치 조절 창이 플레이 중에 바꾼다 (기본 2f)
        public static float CounterSuccessStun => CombatTuning.Current.CounterSuccessStun;
        //근접 카운터 거리는 받아낸 순간 플레이어 몸과 상대 몸 가장자리 사이로 잰다. 공격 판정 상자 가운데까지 재면 큰 베기는 붙어 있어도 근접이 되지 않는다
        //전투 수치 에셋(CombatTuning)에서 읽는다. 작업 오버레이의 수치 조절 창이 플레이 중에 바꾼다 (기본 4f)
        public static float NearCounterDistance => CombatTuning.Current.NearCounterDistance;
        //전투 수치 에셋(CombatTuning)에서 읽는다. 작업 오버레이의 수치 조절 창이 플레이 중에 바꾼다 (기본 2f)
        public static float NearCounterStunBonus => CombatTuning.Current.NearCounterStunBonus;
        //받아낸 뒤 돌아설 쪽을 정할 때 가장 가까운 적이 이 거리(칸) 안에서 바로 위나 아래에 있으면 좌우를 정하지 않고 원래 쪽을 쓴다
        public const float NearestEnemySideDeadZone = 0.05f;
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
        //· 넉백: 때린 쪽 중심 → 맞은 쪽 중심 방향 + 위로 KnockLift(세로 성분 ±KnockLiftCap), 일정 속도 KnockSpeed로 곧게,
        //거리 = 두 몸 중심 거리 × KnockDistanceMultiplier (KnockMinDistance ~ KnockMaxDistance). 중력 없음. 다 가면 멈춤
        //· 처음 부딪힌 곳에서 한 번 튕김: 벽 · 기둥 옆면 = 좌우 반사, 바닥 · 천장 · 기둥 윗면 = 위아래 반사. 속도 = 반사 방향 × BounceSpeed
        //· 튕긴 뒤: 평소 중력으로 날다가 바닥에서는 BounceFriction으로 서서히 멈춘다 (BounceStopSpeed 아래거나 BounceMaxTime이 지나면 끝)
        //테이블로 차후 관리해야하는 부분
        public static readonly bool UseDistanceKnockback = true;
        //전투 수치 에셋(CombatTuning)에서 읽는다. 작업 오버레이의 수치 조절 창이 플레이 중에 바꾼다 (기본 30f)
        public static float KnockSpeed => CombatTuning.Current.KnockSpeed;
        //메인 결투장(88칸)이 킷(60칸)보다 약 1.47배 크고 결투자도 1.35배라서, 킷 비율을 지킨 채 배율 · 최소 · 최대를 함께 약 1.4배로 키웠다 (킷: 2 · 2.2 · 6)
        //전투 수치 에셋(CombatTuning)에서 읽는다. 작업 오버레이의 수치 조절 창이 플레이 중에 바꾼다 (기본 2.8f)
        public static float KnockDistanceMultiplier => CombatTuning.Current.KnockDistanceMultiplier;
        //넉백 최소 · 최대 거리. 짧으면 벽 · 바닥 · 낮은 지형 · 천장(결투장 높이 약 20칸)에 닿기 전에 멈춰서 월 바운스가 나지 않는다.
        //최소는 초근접 카운터도 제대로 날아가게, 최대는 먼 카운터가 홈런처럼 끝없이 나가지 않게 둔다
        //전투 수치 에셋(CombatTuning)에서 읽는다. 작업 오버레이의 수치 조절 창이 플레이 중에 바꾼다 (기본 6f)
        public static float KnockMinDistance => CombatTuning.Current.KnockMinDistance;
        //전투 수치 에셋(CombatTuning)에서 읽는다. 작업 오버레이의 수치 조절 창이 플레이 중에 바꾼다 (기본 16f)
        public static float KnockMaxDistance => CombatTuning.Current.KnockMaxDistance;
        //위로 뜨는 값 0 · 세로 제한 없음(1). 넉백은 때린 쪽 중심 → 맞은 쪽 중심 직선 그대로 날아가고, 그 직선에서 처음 닿는 실제 지형에서 튕긴다
        public const float KnockLift = 0f;
        public const float KnockLiftCap = 1f;
        public const float BounceSpeed = 15.5f;
        public const float BounceFriction = 40f;
        public const float BounceStopSpeed = 0.2f;
        public const float BounceMaxTime = 1.2f;
        //넉백 방향을 정할 때 때린 쪽 위치를 믿는 시간(초). 이보다 오래된 위치면 가로로만 날린다
        public const float KnockSourceFreshTime = 0.25f;
        //근접 월 바운스 (mori-kit): 넉백을 시작한 자리에서 이 거리 안에서 부딪히면 경직을 더 준다. 넉백 거리를 1.4배 키운 만큼 킷(6)도 1.4배
        //테이블로 차후 관리해야하는 부분
        //넉백 최대 거리(16)의 약 2/3까지를 근접으로 본다
        //전투 수치 에셋(CombatTuning)에서 읽는다. 작업 오버레이의 수치 조절 창이 플레이 중에 바꾼다 (기본 10f)
        public static float NearWallBounceDistance => CombatTuning.Current.NearWallBounceDistance;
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

        #region Ultimate
        //mori-kit 궁극기 (테이블로 차후 관리해야하는 부분). 키는 C (킷과 같음)
        public const UnityEngine.InputSystem.Key UltimateKey = UnityEngine.InputSystem.Key.C;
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
    }
}
