using System.Collections.Generic;
using Common.Template.FSM;
using InGame.Component.Controller.Boss;
using InGame.Component.Controller.Boss.Patterns;
using InGame.Component.Controller.Boss.Planning;
using InGame.Component.Controller.Boss.States;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller
{
    /// <summary>
    /// 보스용 컨트롤러. 모든 보스가 이 하나를 쓰고, 보스마다 다른 것(페이즈, 패턴, 커맨드)은 표에서 만든 설계(BossDefinition)로 받는다.
    /// - 큰 상태는 상태 머신이 맡는다 : 시작 전 → 쉬기 ⇄ 패턴, 그리고 끼어드는 굳음, 페이즈 전환, 쓰러짐 (GameDefine.BossState)
    /// - 패턴은 커맨드를 차례로 기다리며 실행하는 비동기 작업이다 (BossCommandPattern). 공격 하나하나를 상태로 두지 않는다
    /// - 패턴 고르기는 조건(거리, 쿨타임, 페이즈) + 우선순위 + 가중치다 (BossPatternSelector)
    /// 보스도 처음에는 일반 AI(ControllerAI)가 붙어 있고, 보스전이 시작될 때 BossBattleController가 이것으로 바꾼 뒤 설계를 넣고(SetDefinition) 깨운다(Engage).
    /// 입력은 일반 AI와 같은 함수로만 낸다
    /// </summary>
    public class ControllerBossAI : ControllerAI
    {
        #region Fields
        private StateMachine<BossState> _stateMachine;
        private readonly BossPatternSelector _patternSelector = new();
        //다음 쉬기 한 번에만 쓸 쉬는 시간(초). 패턴이 끝까지 갔을 때만 그 패턴이 정한다
        private float? _requestedIdleDuration;
        //마지막으로 공격 단계가 끝난 시각(초. Time.time). 앞 공격의 콤보가 풀렸는지 볼 때 쓴다
        private float _lastAttackEndTime = float.NegativeInfinity;

        //이 보스의 설계. BossBattleController가 Character 표의 Boss 칸 이름으로 BossFactory에서 만들어 넣는다
        public BossDefinition Definition { get; private set; }
        //전투를 시작했는지. Engage부터다. 그 전에는 시작 전 상태에서 서 있기만 한다
        public bool IsEngaged { get; private set; }
        //싸우는 구역(보스가 서 있는 Zone). 구석 탈출처럼 구역을 보는 패턴이 쓴다
        public Rect Arena { get; private set; }

        //패턴 상태가 다음 패턴을 고를 때 쓴다
        public BossPatternSelector PatternSelector => _patternSelector;
        //커맨드가 공격 중인지, 카운터 대기 중인지 보고 예고를 걸 때 쓴다
        public ObjectContext Context => ObjectContext;
        //보스가 쏜 탄(유도탄)이 맞은 콜라이더로 대상을 찾을 때 쓴다
        public InGameContext GameContext => InGameContext;
        //전투 전체가 같이 쓰는 상태와 이벤트. 커맨드가 박자, 타격감, 소리, 화면, 위험물에 닿을 때 거친다
        public BattleContext Battle => InGameContext.Battle;
        //지금 패턴의 0박(박 번호). Sync가 정하고 UntilBeat가 이 박부터 센다. 보스마다 따로 든다(보스가 둘이어도 서로의 0박을 건드리지 않는다).
        //UntilBeat는 같은 패턴의 Sync 뒤에 둔다. 앞에 Sync가 없으면 앞 패턴의 0박으로 세고, 정한 적이 없으면 처음 물은 지금이 0박이다
        public double PatternOriginBeat
        {
            get
            {
                if (double.IsNaN(_patternOriginBeat)) _patternOriginBeat = Battle.Beat.Now;
                return _patternOriginBeat;
            }
        }
        private double _patternOriginBeat = double.NaN;
        //예고(Windup)를 시작한 순간의 플레이어 자리(가로)와 그 시각. 뒤따르는 도약 · 내리꽂기가 이 자리로 간다 (예고한 뒤로는 따라가지 않는다)
        private float _lockedTargetX;
        private float _lockedTargetTime = float.NegativeInfinity;
        //지금 페이즈 (0부터). 체력바가 넘어가면 ObjectContext가 올린다
        public int Phase => ObjectContext.Phase;
        //반격을 맞고 굳어 있는지
        public bool IsStaggered => ObjectContext.IsDamaged;
        //마지막 공격 단계가 끝난 뒤 지난 시간(초)
        public float TimeSinceAttackEnd => Time.time - _lastAttackEndTime;
        #endregion

        #region Public
        /// <summary>지금 패턴의 0박을 정한다 (Sync)</summary>
        public void SetPatternOriginBeat(double beat) => _patternOriginBeat = beat;

        /// <summary>플레이어 자리를 굳힌다 (Windup이 예고를 시작할 때)</summary>
        public void LockTarget(float x)
        {
            _lockedTargetX = x;
            _lockedTargetTime = Time.time;
        }

        /// <summary>굳힌 자리를 꺼낸다. 굳힌 지 lifetime(초) 안일 때만 true이고, 한 번 꺼내면 지운다</summary>
        public bool TryConsumeLockedTarget(float lifetime, out float x)
        {
            x = _lockedTargetX;
            if (Time.time - _lockedTargetTime > lifetime) return false;
            _lockedTargetTime = float.NegativeInfinity;
            return true;
        }

        /// <summary>
        /// 이 보스의 설계를 넣는다. 체력바 수를 정하고 설계의 패턴을 페이즈마다 등록한다. 보스전을 시작하기 전(Engage 전)에 한 번 부른다.
        /// 패턴은 보스마다 새로 만든다. 쿨타임을 들고 있어서 같은 설계를 쓰는 보스끼리 나눠 쓰면 서로의 쿨타임을 건다
        /// </summary>
        public void SetDefinition(BossDefinition definition)
        {
            if (Definition != null)
            {
                Debug.LogWarning($"{name} already has boss definition '{Definition.Name}'.");
                return;
            }

            Definition = definition;
            ObjectContext.SetPhaseCount(definition.PhaseCount);

            foreach (var patternDefinition in definition.Patterns)
            {
                //여러 페이즈에 같은 객체를 등록해서 페이즈가 바뀌어도 쿨타임이 이어지게 한다
                var pattern = new BossCommandPattern(this, patternDefinition);
                _patternsById[patternDefinition.Id] = pattern;
                if (patternDefinition.Phases.Count == 0)
                {
                    for (int phase = 0; phase < definition.PhaseCount; phase++)
                        _patternSelector.AddPattern(phase, pattern);
                    continue;
                }

                foreach (int phase in patternDefinition.Phases)
                    _patternSelector.AddPattern(phase, pattern);
            }
            RegisterPatterns(_patternSelector);
        }

        /// <summary>전투를 시작한다. arena는 전투가 벌어지는 구역(보스가 서 있는 Zone)이다. 설계를 넣기 전에는 시작하지 않는다</summary>
        public void Engage(Rect arena)
        {
            if (Definition == null)
            {
                Debug.LogError($"{name} has no boss definition. Call SetDefinition before Engage.");
                return;
            }

            Arena = arena;
            IsEngaged = true;
            ApplyPhaseSpeed(Phase);
            WatchPlayer();
        }

        #region Reaction (mori-kit)
        //결투자의 머리 (mori-kit 결투자 AI). 자연 이동 · 빈틈 찌르기 · 회피 · 카운터 심리전 · 패턴 시작 박과 쉬는 마디
        public BossBrain Brain { get; private set; }
        //체공(Hover)의 높이를 잴 바닥 높이. 떠 있는 채로 Hover를 다시 부르면 처음 뜬 자리의 높이를 그대로 쓴다
        public float HoverGroundY { get; set; }
        //맵 패턴 체공(Perch)이 비켜선 결투장 끝 (1 오른쪽 · -1 왼쪽 · 0 아직 안 고름). 콤보로 이어지는 동안은 같은 끝을 지킨다
        public int PerchSide { get; set; }
        //갈림길(Branch)이 정한, 패턴에서 건너뛸 다음 줄 수 (패턴이 읽고 0으로 되돌린다)
        public int PendingSkip { get; set; }
        public bool HasPerchSide => PerchSide != 0;
        //콤보로 이어 쓴 패턴 수
        public int ComboCount { get; set; }
        //지금 하는 패턴의 표 번호 (하는 중이 아니면 0). 패턴마다 다른 규칙(다가가는 빠르기 등)을 커맨드가 찾을 때 쓴다
        public long CurrentPatternId { get; set; }
        //표 번호로 패턴 찾기 (콤보 짝 · 반응 패턴 · 맵 패턴)
        private readonly System.Collections.Generic.Dictionary<long, BossCommandPattern> _patternsById = new();
        //바로 시작할 반응 패턴이 정해졌는지. 쉬기가 쉬는 시간 · 마디를 기다리지 않고 바로 패턴으로 넘어간다
        private bool _reactionPending;

        public bool TryGetPattern(long id, out BossCommandPattern pattern) => _patternsById.TryGetValue(id, out pattern);

        /// <summary>
        /// 반응 패턴(추격 · 빈틈 찌르기 · 밀쳐내기)을 끼워 넣는다 (mori-kit). 다음에 반드시 그 패턴을 하고, 쉬는 시간 · 마디를 기다리지 않는다.
        /// interrupt면 하던 패턴을 끊고, 아니면 쉬는 중에만 낸다. 패턴의 Sync가 반 박에 맞춘다
        /// </summary>
        public bool StartReaction(long patternId, bool interrupt = true)
        {
            if (!IsEngaged || IsStaggered || !TryGetPattern(patternId, out var pattern)) return false;
            if (_stateMachine == null || _stateMachine.CurrentKey is not (BossState.Idle or BossState.Pattern)) return false;
            //하던 패턴을 끊지 않는 반응은 쉬는 중에만 낸다
            if (!interrupt && _stateMachine.CurrentKey != BossState.Idle) return false;
            _patternSelector.ForceNextPattern(pattern);
            _reactionPending = true;
            if (_stateMachine.CurrentKey == BossState.Pattern) _stateMachine.ChangeState(BossState.Idle);
            return true;
        }

        /// <summary>
        /// 맵 패턴처럼 다음에 반드시 할 패턴을 정한다. 쉬기의 마디 기다림은 그대로 지킨다 (BossBrain이 마디 첫 박에 부른다)
        /// </summary>
        public bool ForcePattern(long patternId)
        {
            if (!TryGetPattern(patternId, out var pattern)) return false;
            _patternSelector.ForceNextPattern(pattern);
            return true;
        }

        /// <summary>다음 패턴(콤보로 이어 쓸 패턴)을 쉬기의 마디 기다림 없이 바로 시작하게 한다. 패턴의 Sync가 박을 맞춘다 (mori-kit)</summary>
        public void RequestImmediatePattern() => _reactionPending = true;

        /// <summary>그 패턴을 그 단계(0부터)에서 쓰는지</summary>
        public bool IsPatternInPhase(BossCommandPattern pattern, int phase)
        {
            var phases = pattern.Phases;
            if (phases == null || phases.Count == 0) return true;
            for (int i = 0; i < phases.Count; i++)
                if (phases[i] == phase) return true;
            return false;
        }

        /// <summary>반응 패턴이 정해졌으면 true를 돌려주고 지운다 (쉬기가 매 스텝 묻는다)</summary>
        public bool ConsumeReaction()
        {
            if (!_reactionPending) return false;
            _reactionPending = false;
            return true;
        }

        private void WatchPlayer()
        {
            Brain ??= new BossBrain(this);
            var player = InGameContext?.Player;
            Brain.Watch(player != null ? player.Context : null, player != null ? player.transform : null);
        }

        private void UnwatchPlayer() => Brain?.Unwatch();

        /// <summary>반응(카운터 자세)을 내려고 하던 패턴을 끊는다. 쉬기로 돌아가 다시 판단한다</summary>
        public void InterruptForReaction()
        {
            if (_stateMachine?.CurrentKey == BossState.Pattern)
                _stateMachine.ChangeState(BossState.Idle);
        }
        #endregion

        /// <summary>
        /// 단계에 맞춰 걸음 속도를 정한다 (mori-kit 결투자: (기본 + BossSpeedPerPhase × 단계) × 단계 배율). 기본은 Object 표의 MoveSpeed
        /// </summary>
        private void ApplyPhaseSpeed(int phase)
        {
            float baseSpeed = ObjectContext.ObjectData.MoveSpeed;
            if (baseSpeed <= 0f) return;
            int step = Mathf.Clamp(phase, 0, BossPhaseSpeedMultipliers.Length - 1);
            float speed = (baseSpeed + BossSpeedPerPhase * step) * BossPhaseSpeedMultipliers[step];
            _phaseSpeedMultiplier = speed / baseSpeed;
            ObjectContext.SetMoveSpeedMultiplier(_phaseSpeedMultiplier * _speedFactor);
        }

        //단계 속도 배율과, 지금 하는 일(다가가기 · 쉬며 걷기)이 곱하는 배율
        private float _phaseSpeedMultiplier = 1f;
        private float _speedFactor = 1f;
        /// <summary>지금 하는 일의 걸음 배율을 정한다 (1 = 단계 속도 그대로). 커맨드 · 상태가 끝날 때 1로 돌려놓는다</summary>
        public void SetSpeedFactor(float factor)
        {
            _speedFactor = Mathf.Max(0f, factor);
            ObjectContext.SetMoveSpeedMultiplier(_phaseSpeedMultiplier * _speedFactor);
        }

        /// <summary>다음 쉬기 한 번에만 쓸 쉬는 시간(초)을 정한다. 패턴이 끝까지 갔을 때 패턴 상태가 그 패턴의 RecoveryDuration으로 부른다</summary>
        public void RequestNextIdleDuration(float seconds) => _requestedIdleDuration = Mathf.Max(0f, seconds);

        /// <summary>
        /// 쉬기에 들어올 때 부른다. 정해진 시간이 있으면 그것을, 없으면 Boss 표의 IdleDuration을 돌려주고 정해진 것은 지운다.
        /// 그래서 굳음이나 페이즈 전환 뒤의 쉬기는 기본 시간을 쓴다
        /// </summary>
        public float ConsumeNextIdleDuration()
        {
            float duration = _requestedIdleDuration ?? Definition?.IdleDuration ?? 0f;
            _requestedIdleDuration = null;
            return duration;
        }

        /// <summary>패턴을 고를 때 쓸 판단 값을 지금 순간으로 만든다. 대상이 없으면 거리를 따지는 패턴은 뽑히지 않는다</summary>
        public BossPatternContext CreatePatternContext()
        {
            var target = Target;
            bool hasTarget = TryGetHorizontalDistance(out float distance);
            Vector2 targetPosition = hasTarget ? (Vector2)target.position : Vector2.zero;
            return new BossPatternContext(Phase, hasTarget, targetPosition, distance, Time.time);
        }

        /// <summary>
        /// 대상과의 좌우 거리. 옆에서 보는 게임이라 높이 차이는 보지 않는다. 뛰어오른 플레이어를 멀리 있다고 보면 다가가다가 공격을 놓친다.
        /// 대상이 없으면 false
        /// </summary>
        public bool TryGetHorizontalDistance(out float distance)
        {
            var target = Target;
            if (target == null)
            {
                distance = 0f;
                return false;
            }
            distance = Mathf.Abs(target.position.x - transform.position.x);
            return true;
        }

        /// <summary>그 방향으로 걸어갈 수 있는지 (벽, 낭떠러지)</summary>
        //발판(한쪽 발판) 위 · 얕은 단차(계단 끝)에서는 끝을 낭떠러지로 보지 않고 걸어 내려간다 (발판 · 계단에 갇히지 않게). 깊은 구멍 앞에서만 선다
        //낙하 기둥 위에 올라서 있으면 높아도 걸어 내려갈 수 있다 (2026/11/28 명세서 2-1: 기둥 위에 갇히지 않게)
        public bool CanMove(float directionX) => !IsWallAhead(directionX)
            && (ObjectContext.IsOnOneWayPlatform || !IsLedgeAhead(directionX) || IsSafeDropAhead(directionX, BossSafeDropHeight)
                || Battle.IsStandingOnPillar(transform.position));
        #endregion

        #region Protected
        //시나리오가 보스를 붙잡으면 하던 패턴을 내려놓는다. 패턴은 상태 머신 밖에서 비동기로 돌기 때문에 판단을 멈추는 것만으로는 서지 않고,
        //그대로 두면 패턴의 입력이 시나리오의 입력을 덮어쓴다
        protected override void OnSuspended()
        {
            if (_stateMachine?.CurrentKey == BossState.Pattern)
                _stateMachine.ChangeState(BossState.Idle);
            base.OnSuspended();
        }

        /// <summary>
        /// 보스의 상태를 모두 등록한다. Init에서 한 번 불린다.
        /// 그 보스만 쓰는 상태가 필요하면 상속해서 base 뒤에 더한다. 키는 BossState의 100번부터 쓴다
        /// </summary>
        protected virtual void RegisterStates(StateMachine<BossState> stateMachine)
        {
            stateMachine.AddState(BossState.Intro, new BossIntroState(stateMachine, this, BossState.Idle));
            stateMachine.AddState(BossState.Idle, new BossIdleState(stateMachine, this, BossState.Pattern));
            stateMachine.AddState(BossState.Pattern, new BossPatternState(stateMachine, this, BossState.Idle));
            stateMachine.AddState(BossState.Groggy, new BossGroggyState(stateMachine, this, BossState.Idle));
            stateMachine.AddState(BossState.PhaseTransition, new BossPhaseTransitionState(stateMachine, this, BossState.Idle));
            stateMachine.AddState(BossState.Dead, new BossDeadState(stateMachine, this));
        }

        /// <summary>표로 나타낼 수 없어서 코드로 만든 패턴을 더 등록한다. 설계의 패턴을 등록한 뒤에 한 번 불린다</summary>
        protected virtual void RegisterPatterns(BossPatternSelector patternSelector) { }
        #endregion

        #region Protected - Brain
        //일반 AI의 행동(대기 → 순찰 → 추격 → 공격) 대신 보스의 상태 머신을 쓴다
        protected override void InitBrain()
        {
            _stateMachine = new StateMachine<BossState>();
            RegisterStates(_stateMachine);
            _stateMachine.ChangeState(BossState.Intro);

            ObjectContext.OnPhaseChanged += HandlePhaseChanged;
            ObjectContext.OnDead += HandleDead;
            ObjectContext.OnAttackEnd += HandleAttackEnd;
#if UNITY_EDITOR
            Common.Test.EditorTestKeys.OnForceBossPattern += HandleTestPattern;
            Common.Test.EditorTestKeys.OnListBossPatterns += HandleTestPatternList;
            Common.Test.EditorTestKeys.OnSkipBossPhase += HandleTestSkipPhase;
#endif
        }

        protected override void FixedUpdateBrain()
        {
            if (IsEngaged && _stateMachine.CurrentKey is not (BossState.Dead or BossState.PhaseTransition or BossState.Intro))
                Brain?.Tick();
            _stateMachine.OnFixedUpdate();
        }

        /// <summary>
        /// 맞아서 굳었을 때, 시나리오가 놓아줬을 때 불린다. 굳었으면 굳음으로, 아니면 쉬기로 가서 처음부터 다시 판단한다.
        /// 페이즈 전환과 쓰러짐은 이어간다. 끊으면 전환 중의 무적이 풀리거나 쓰러진 보스가 다시 움직인다
        /// </summary>
        protected override void ResetBrain()
        {
            if (!IsEngaged) return;
            if (_stateMachine.CurrentKey is BossState.PhaseTransition or BossState.Dead) return;

            _stateMachine.ChangeState(IsStaggered ? BossState.Groggy : BossState.Idle);
        }

        protected override void DisposeBrain()
        {
            if (ObjectContext != null)
            {
                ObjectContext.OnPhaseChanged -= HandlePhaseChanged;
                ObjectContext.OnDead -= HandleDead;
                ObjectContext.OnAttackEnd -= HandleAttackEnd;
            }
#if UNITY_EDITOR
            Common.Test.EditorTestKeys.OnForceBossPattern -= HandleTestPattern;
            Common.Test.EditorTestKeys.OnListBossPatterns -= HandleTestPatternList;
            Common.Test.EditorTestKeys.OnSkipBossPhase -= HandleTestSkipPhase;
#endif
            UnwatchPlayer();

            //하던 패턴의 취소가 상태의 OnExit에 있으므로 떨어져 나갈 때도 지금 상태를 끝낸다
            _stateMachine.Stop();
            _stateMachine = null;
        }
        #endregion

        #region Event Handlers
        //체력바 하나가 다 깎였다. 하던 패턴을 끊고 전환한다. 체력바는 쓰러질 때까지 하나씩만 넘어가므로 전환 중에 다시 올 일은 없다
        private void HandlePhaseChanged(int phase)
        {
            ApplyPhaseSpeed(phase);
            if (_stateMachine.CurrentKey == BossState.Dead) return;
            _stateMachine.ChangeState(BossState.PhaseTransition);
        }

        private void HandleDead() => _stateMachine.ChangeState(BossState.Dead);

        private void HandleAttackEnd() => _lastAttackEndTime = Time.time;
        #endregion

        #region Editor
#if UNITY_EDITOR
        /// <summary>
        /// 테스트 키와 작업 오버레이가 고를 수 있는 패턴: 이 보스 설계(표)의 패턴 중 스스로 고르지 않는 것(BossForcedOnlyPatterns)을 뺀 것. 표 번호순.
        /// 1페이즈를 깨지 않고도 2, 3페이즈 패턴을 바로 시험하게 페이즈와 상관없이 늘 같은 번호로 모두 고른다
        /// </summary>
        public List<BossPatternDefinition> GetTestPatterns()
        {
            var list = new List<BossPatternDefinition>();
            if (Definition == null) return list;
            foreach (var patternDefinition in Definition.Patterns)
            {
                if (BossForcedOnlyPatterns.Contains(patternDefinition.Id)) continue;
                if (!TryGetPattern(patternDefinition.Id, out _)) continue;
                list.Add(patternDefinition);
            }
            list.Sort((a, b) => a.Id.CompareTo(b.Id));
            return list;
        }

        /// <summary>지금 큰 상태의 이름 (작업 오버레이 표시용)</summary>
        public string TestStateName => _stateMachine != null ? _stateMachine.CurrentKey.ToString() : "-";

        /// <summary>하던 것을 끊고 그 패턴을 바로 실행한다. 쉬는 시간과 마디를 기다리지 않는다. 박은 패턴의 Sync가 맞춘다. 시작했으면 true</summary>
        public bool RunTestPattern(long patternId)
        {
            if (!IsEngaged) return false;
            string name = TryGetPattern(patternId, out var pattern) ? pattern.Name : patternId.ToString();
            bool started = StartReaction(patternId, true);
            Debug.Log($"[테스트] 보스 패턴 {patternId} {name} " + (started ? "실행" : "지금은 못 함 (굳음, 페이즈 전환, 연출 중)"));
            if (started) Battle.ShowCueAbove(transform, BossTestCueHeight, $"[테스트] {name}", Color.white, BossTestCueScale);
            return started;
        }

        /// <summary>체력바 하나를 비워 다음 페이즈로 넘긴다 (평소 페이즈 전환과 같이 하던 패턴을 끊고 전환한다). 넘겼으면 true</summary>
        public bool SkipPhaseForTest()
        {
            if (!IsEngaged || ObjectContext == null) return false;
            if (Phase >= ObjectContext.PhaseCount - 1)
            {
                Debug.Log($"[테스트] 이미 마지막 페이즈({Phase + 1}/{ObjectContext.PhaseCount})다");
                return false;
            }
            ObjectContext.SetHp(0);
            Debug.Log($"[테스트] 보스 페이즈 {Phase + 2}/{ObjectContext.PhaseCount}로");
            return true;
        }

        //` + 숫자: 그 번호의 패턴을 바로 실행한다
        private void HandleTestPattern(int index)
        {
            if (!IsEngaged) return;
            var list = GetTestPatterns();
            if (index < 0 || index >= list.Count)
            {
                Debug.Log($"[테스트 키] {Definition?.Name}의 패턴은 {list.Count}개라 {index + 1}번째가 없다 (` + L로 번호표)");
                return;
            }
            RunTestPattern(list[index].Id);
        }

        //` + L: 고를 수 있는 패턴 번호표를 찍는다
        private void HandleTestPatternList()
        {
            var list = GetTestPatterns();
            var text = new System.Text.StringBuilder($"[테스트 키] {Definition?.Name} 보스 패턴 (` + 숫자, 지금 페이즈 {Phase + 1}/{ObjectContext.PhaseCount}, ` + N 다음 페이즈):");
            for (int i = 0; i < list.Count; i++)
                text.Append($"\n  `+{(i + 1) % 10} → {list[i].Id} {list[i].Name}");
            Debug.Log(text.ToString());
        }

        //` + N: 다음 페이즈로 넘긴다
        private void HandleTestSkipPhase() => SkipPhaseForTest();
#endif
        #endregion
    }
}
