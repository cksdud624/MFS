using System.Collections.Generic;
using Common;
using Common.Template.FSM;
using Common.Template.Interface;
using Generated.Table;
using InGame.Component.State;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component
{
    public class ObjectStateController : MonoBehaviour, IFixedUpdateable
    {
        #region Fields
        private StateMachine<FSMState> _stateMachine;
        private InputContext _inputContext;
        private ObjectContext _objectContext;

        private int _dashStack = DashMaxStack;
        private float _dashChargeTimer;
        //다시 대시할 수 있는 시각(초). 대시가 끝난 뒤 DashReuseDelay만큼 기다린다 (mori-kit)
        private float _dashReadyTime;
        //다시 카운터할 수 있는 시각(초)
        private float _counterReadyTime;

        private int _counterStack = CounterMaxStack;
        private float _counterChargeTimer;
        //카운터에 성공했을 때 나갈 반격. 없는 오브젝트는 카운터 자체를 쓸 수 없다
        private IReadOnlyList<AttackCommandData> _counterAttackCommands;
        private bool CanCounter => _counterAttackCommands is { Count: > 0 };
        //반격 중인지. 반격은 끝날 때까지 맞지 않고, 대시나 카운터로 끊기지도 않는다
        private bool IsCounterAttacking =>
            _stateMachine.CurrentKey == FSMState.Action && _objectContext.ActionType is ActionType.CounterAttack;

        //지금까지 쌓인 공격 커맨드. 공격 버튼을 누를 때마다 그 번호가 뒤에 붙는다 ("1" → "11" → "111")
        private string _attackCommand = string.Empty;
        //마지막 공격이 끝난 뒤 흐른 시간. 유예 시간을 넘기면 커맨드를 처음으로 되돌린다
        private float _attackCommandTimer;
        //공격 중에 들어온 재입력. 지금 단계가 끝날 때 다음 단계로 이어붙인다. 0이면 예약 없음
        private int _bufferedAttackButton;
        #endregion

        #region Init
        public void Init(InputContext inputContext, ObjectContext objectContext)
        {
            _inputContext = inputContext;
            _objectContext = objectContext;
            //반격은 테이블 값이라 도중에 바뀌지 않으므로 처음에 한 번만 찾아둔다
            _counterAttackCommands = Global.Instance.TableManager.AttackCommandRecord
                .GetCommands(objectContext.ObjectData, CounterAttackCommand);

            _stateMachine = new StateMachine<FSMState>();
            _stateMachine.AddState(FSMState.Ground, new GroundState(_stateMachine, inputContext, objectContext));
            _stateMachine.AddState(FSMState.Air, new AirState(_stateMachine, inputContext, objectContext));
            _stateMachine.AddState(FSMState.Action, new ActionState(_stateMachine, inputContext, objectContext));
            _stateMachine.AddState(FSMState.Damage, new DamageState(_stateMachine, inputContext, objectContext));
            _stateMachine.AddState(FSMState.Event, new EventState(_stateMachine, inputContext, objectContext));
            _stateMachine.AddState(FSMState.Dead, new DeadState(_stateMachine, inputContext, objectContext));
            _stateMachine.ChangeState(objectContext.IsGrounded ? FSMState.Ground : FSMState.Air);

            //핸들러가 상태 머신을 바로 보므로 첫 상태에 들어간 뒤에 구독한다
            _objectContext.OnGroundedChanged += OnGroundedChanged;
            _objectContext.OnAttackEnd += OnAttackEnd;
            _objectContext.OnDamage += OnDamage;
            _objectContext.OnInEventChanged += OnInEventChanged;
            _objectContext.OnDead += OnDead;
            _objectContext.OnCrash += OnCrash;
            _objectContext.OnStunRequested += OnStunRequested;
            _objectContext.OnCounterSwingRequested += OnCounterSwingRequested;
            _objectContext.OnCounterLockout += OnCounterLockout;
            _inputContext.OnDash += OnDash;
            _inputContext.OnAttack += OnAttack;
            _inputContext.OnCounter += OnCounter;
            Global.Instance.BindFixedUpdate(this);
        }
        #endregion

        #region LifeCycle
        public void OnFixedUpdate()
        {
            UpdateDashCharge();
            UpdateCounterCharge();
            UpdateAttackCommand();
            _objectContext.TickCounterHold(Time.fixedDeltaTime);
            _objectContext.SetCounterStack(_counterStack);
            _objectContext.SetDashStack(_dashStack);
            _objectContext.SetChargeProgress(_dashStack >= DashMaxStack ? 1f : _dashChargeTimer / DashChargeInterval,
                _counterStack >= CounterMaxStack ? 1f : _counterChargeTimer / CounterChargeInterval);
            _stateMachine.OnFixedUpdate();
        }

        private void OnDestroy()
        {
            Global.Instance?.UnBindFixedUpdate(this);
            if (_objectContext != null)
            {
                _objectContext.OnGroundedChanged -= OnGroundedChanged;
                _objectContext.OnAttackEnd -= OnAttackEnd;
                _objectContext.OnDamage -= OnDamage;
                _objectContext.OnInEventChanged -= OnInEventChanged;
                _objectContext.OnDead -= OnDead;
                _objectContext.OnCrash -= OnCrash;
                _objectContext.OnStunRequested -= OnStunRequested;
                _objectContext.OnCounterSwingRequested -= OnCounterSwingRequested;
                _objectContext.OnCounterLockout -= OnCounterLockout;
            }
            if (_inputContext != null)
            {
                _inputContext.OnDash -= OnDash;
                _inputContext.OnAttack -= OnAttack;
                _inputContext.OnCounter -= OnCounter;
            }
        }
        #endregion

        #region Event Handlers
        private void OnGroundedChanged(bool grounded)
        {
            if (_stateMachine.CurrentKey >= FSMState.Action) return;
            _stateMachine.ChangeState(grounded ? FSMState.Ground : FSMState.Air);
        }

        /// <summary>
        /// 카운터 크래시로 튕겨 나간다 (때린 쪽 · 받은 쪽 둘 다). 크래시 모션이 있으면 한 번 틀고 서 있거나 공중 모션으로 돌아간다
        /// </summary>
        private void OnCrash()
        {
            //결투자(플레이어가 아닌 쪽)는 크래시로 굳는다 (mori-kit 카운터 크래시 경직)
            if (_objectContext.Team != Team.Player && _stateMachine.CurrentKey is not (FSMState.Dead or FSMState.Event))
            {
                _objectContext.SetStaggerDuration(CrashStun);
                ResetAttackCommand();
                _stateMachine.ChangeState(FSMState.Damage);
                return;
            }
            if (!_objectContext.HasAnimation(AnimationType.CounterCrash)) return;
            _objectContext.SetAnimation(AnimationType.CounterCrash,
                () => _objectContext.SetAnimation(_objectContext.IsGrounded ? AnimationType.Idle : AnimationType.Fly));
        }

        /// <summary>
        /// 카운터 결과로 굳는다 (CounterRules → ObjectContext.RequestKnock). 굳는 시간은 StaggerDuration에 들어 있다. 하던 것을 끊고 Damage로 간다
        /// </summary>
        private void OnStunRequested()
        {
            if (_stateMachine.CurrentKey is FSMState.Dead or FSMState.Event) return;
            if (_objectContext.StaggerDuration <= 0f) return;
            _objectContext.SetCountering(false);
            ResetAttackCommand();
            if (_stateMachine.CurrentKey == FSMState.Damage)
            {
                //이미 굳어 있으면 다시 들어가서 시간을 새로 센다
                _stateMachine.ChangeState(_objectContext.IsGrounded ? FSMState.Ground : FSMState.Air);
            }
            _stateMachine.ChangeState(FSMState.Damage);
        }

        //카운터 자세에서 스스로 반격을 휘두른다 (결투자 카운터 공격 연출). 자세는 거기서 끝난다
        private void OnCounterSwingRequested(Direction attackerSide)
        {
            if (!CanCounter || _stateMachine.CurrentKey is FSMState.Damage or FSMState.Dead or FSMState.Event) return;
            StartCounterAttack(attackerSide);
        }

        private void OnCounterLockout(float seconds) => _counterReadyTime = Mathf.Max(_counterReadyTime, Time.time + seconds);

        //테스트용 무한 대시 (플레이어만)
        private bool UsesInfiniteDash => PlayerDashInfinite && _objectContext.Team == Team.Player;

        private void OnDash()
        {
            if (_dashStack <= 0 || Time.time < _dashReadyTime) return;
            //카운터 대시 캔슬 (플레이어만) (2026/12/02 되살림, 기획 결정):
            // · 카운터로 제자리에 묶인 동안 대시를 누르면 카운터를 접고 대시로 나간다. 카운터 자세 · 남은 받아내기 · 둘레 타격은 없어지고
            //   카운터 충전 · 재사용 대기는 이미 쓴 그대로 남는다 (판단이 틀린 대가로 대시 충전까지 쓴다)
            // · 반격은 치는 순간까지는 끊을 수 없고, 후딜부터 대시로 끊을 수 있다. 끊는 순간 반격 무적은 풀린다 — 의도된 대가
            //결투자 등 다른 오브젝트는 그대로: 카운터 묶임 · 반격 중에는 대시를 받지 않는다
            bool player = _objectContext.Team == Team.Player;
            if (!player && _stateMachine.CurrentKey == FSMState.Action && _objectContext.ActionType == ActionType.Counter) return;
            if (IsCounterAttacking && !(player && _objectContext.IsCounterAttackRecovering)) return;
            switch (_stateMachine.CurrentKey)
            {
                case FSMState.Damage:
                case FSMState.Event:
                case FSMState.Dead:
                    return;
                case FSMState.Action:
                    //공격 중에 대시를 넣으면 대시로 캔슬된다. 콤보도 거기서 끊긴다
                    if (!UsesInfiniteDash) _dashStack--;
                    _dashReadyTime = Time.time + DashDuration + DashReuseDelay;
                    ResetAttackCommand();
                    _objectContext.SetActionType(ActionType.Dash);
                    _objectContext.RequestDashRestart();
                    return;
            }

            if (!UsesInfiniteDash) _dashStack--;
            _dashReadyTime = Time.time + DashDuration + DashReuseDelay;
            ResetAttackCommand();
            _objectContext.SetActionType(ActionType.Dash);
            _stateMachine.ChangeState(FSMState.Action);
        }

        private void OnAttack(int attackButton)
        {
            switch (_stateMachine.CurrentKey)
            {
                case FSMState.Damage:
                case FSMState.Event:
                case FSMState.Dead:
                    return;
                case FSMState.Action:
                    //대시 중에는 받지 않는다.
                    //공격 중 재입력은 지금 단계가 끝날 때 이어붙이도록 예약만 해둔다.
                    //반격 중에 누르면 반격이 끝날 때 콤보 첫 단계로 이어진다
                    if (_objectContext.ActionType is ActionType.Attack or ActionType.CounterAttack)
                        _bufferedAttackButton = attackButton;
                    return;
            }

            TryStartAttack(attackButton);
        }

        /// <summary>
        /// 맞았다. Damage는 Ground, Air, Action보다 우선하므로 무엇을 하던 중이든 끊고 들어간다.
        /// 굳는 시간은 맞은 공격과 상태 효과가 정해서 ObjectContext.StaggerDuration에 들어 있다.
        /// 어떻게 받았는지는 때린 쪽이 히트로 셀지 정할 수 있도록 결과로 남긴다.
        /// 결과를 남기지 않고 빠져나가면 맞지 않은 것(Ignored)이 된다
        /// </summary>
        private void OnDamage(Direction attackerSide, bool counterable)
        {
            //연출 중이거나 쓰러진 뒤에는 맞지 않는다. 마법과 기계가 같이 들어와서 앞의 것에 쓰러졌으면 뒤의 것은 여기서 걸린다
            if (_stateMachine.CurrentKey is FSMState.Event or FSMState.Dead) return;
            //무적일 때와 대시하는 동안에도 맞지 않는다. 대시는 공격을 뚫고 지나가는 회피 수단이다
            if (_objectContext.IsInvincible || _objectContext.IsDashing || _objectContext.IsHurtInvincible) return;

            //이미 Damage 상태면 굳는 시간은 상태가 알아서 다시 정하므로 맞았다는 것만 남긴다
            if (_stateMachine.CurrentKey == FSMState.Damage)
            {
                _objectContext.ReportDamageResult(DamageResult.Hit);
                return;
            }

            //카운터 크래시(mori-kit 결투): 카운터 대기 중에 상대의 반격이 들어오면 받아내지도 맞지도 않고 서로 부딪쳐 튕겨 나간다.
            //때린 쪽은 결과(Crashed)를 보고 자기도 튕겨 나간다 (HitBoxController)
            if (_objectContext.IsCountering && !counterable)
            {
                _objectContext.ReportDamageResult(DamageResult.Crashed);
                Debug.Log($"[카운터 크래시] {_objectContext.ObjectData.Id}");
                _stateMachine.ChangeState(_objectContext.IsGrounded ? FSMState.Ground : FSMState.Air);
                _objectContext.RequestCrash(attackerSide);
                return;
            }

            //카운터 대기 중이면 맞지 않고 받아내서 공격한 쪽으로 반격한다.
            //반격은 받아내지 못하고 그대로 맞는다. 받아내면 양쪽이 서로 반격을 주고받으며 끝나지 않는다
            if (_objectContext.IsCountering && counterable)
            {
                _objectContext.ReportDamageResult(DamageResult.Countered);
                StartCounterAttack(attackerSide);
                return;
            }

            //반격 중에는 맞지 않는다. 받아낸 공격과 같이 들어온 판정(마법+기계)이나
            //다른 적의 공격에 반격이 끊기지 않도록 반격이 끝날 때까지 받아내기만 한다
            if (IsCounterAttacking) return;

            //굳히지 않는 피격(경직 면역, 경직이 없는 공격)은 맞기만 하고 하던 행동을 이어간다. 콤보도 끊기지 않는다.
            //카운터 대기보다 뒤에서 본다. 면역이어도 받아내서 반격하는 것은 그대로 할 수 있어야 한다
            if (_objectContext.StaggerDuration <= 0f)
            {
                _objectContext.ReportDamageResult(DamageResult.Hit);
                return;
            }

            //맞으면 콤보도 끊긴다. 예약해둔 공격이 피격이 끝난 뒤에 튀어나오지 않도록 같이 비운다
            ResetAttackCommand();
            _objectContext.ReportDamageResult(DamageResult.Hit);
            _stateMachine.ChangeState(FSMState.Damage);
        }

        /// <summary>
        /// 카운터 대기에 들어간다. 카운터는 Action 단계라 Ground, Air에서는 물론이고
        /// 같은 단계인 대시, 공격 도중에도 끊고 들어갈 수 있다. Damage, Event, 반격 중에는 받지 않는다
        /// </summary>
        private void OnCounter()
        {
            //결투자 리듬 프레이즈의 받기 마디 동안은 박마다 받아넘길 수 있게 스택 · 재사용 대기를 보지 않는다 (2026/11/28 리듬 프레이즈 설계)
            bool rhythm = _objectContext.Team == Team.Player && _objectContext.Battle.Phrase.IsResponding;
            //반격이 없으면 받아내기만 하는 무적 구간이 되므로 대기에 들어가지 않는다
            if (!CanCounter || (!rhythm && _counterStack <= 0)) return;
            //카운터를 쓴 뒤 1초는 다시 쓸 수 없다 (mori-kit)
            if (!rhythm && Time.time < _counterReadyTime) return;
            //반격을 카운터 대기로 끊으면 반격이 나가다 마므로 받지 않는다
            if (IsCounterAttacking) return;
            switch (_stateMachine.CurrentKey)
            {
                case FSMState.Damage:
                case FSMState.Event:
                case FSMState.Dead:
                    return;
                case FSMState.Action:
                    //대시나 공격 중이면 상태를 다시 들어가지 않고 카운터 대기로 갈아탄다. 콤보도 거기서 끊긴다
                    if (!rhythm)
                    {
                        _counterStack--;
                        _counterReadyTime = Time.time + CounterCooldown;
                    }
                    ResetAttackCommand();
                    _objectContext.SetActionType(ActionType.Counter);
                    _objectContext.RequestCounterRestart();
                    return;
            }

            if (!rhythm)
            {
                _counterStack--;
                _counterReadyTime = Time.time + CounterCooldown;
            }
            ResetAttackCommand();
            _objectContext.SetActionType(ActionType.Counter);
            _stateMachine.ChangeState(FSMState.Action);
        }

        /// <summary>
        /// 연출이 시작되면 무엇을 하던 중이든 끊고 Event로 들어가고, 끝나면 Ground나 Air로 돌아간다.
        /// Event는 Damage보다 높은 단계라 연출 중에는 입력도 피격도 받지 않는다. 쓰러진 뒤에는 연출로도 일으키지 않는다
        /// </summary>
        private void OnInEventChanged(bool inEvent)
        {
            if (_stateMachine.CurrentKey == FSMState.Dead) return;

            if (inEvent)
            {
                //연출이 끝난 뒤에 예약해둔 공격이 튀어나오지 않도록 콤보를 비운다
                ResetAttackCommand();
                _stateMachine.ChangeState(FSMState.Event);
                return;
            }

            if (_stateMachine.CurrentKey != FSMState.Event) return;
            _stateMachine.ChangeState(_objectContext.IsGrounded ? FSMState.Ground : FSMState.Air);
        }

        /// <summary>
        /// 쓰러졌다. Dead는 가장 높은 단계라 무엇을 하던 중이든 끊고 들어가고, 거기서 나오지 않는다.
        /// 하던 공격은 상태를 나가면서 판정까지 거둔다
        /// </summary>
        private void OnDead()
        {
            ResetAttackCommand();
            _stateMachine.ChangeState(FSMState.Dead);
        }

        /// <summary>공격 한 단계가 끝났다. 예약해둔 입력이 있으면 여기서 다음 단계로 이어붙인다</summary>
        private void OnAttackEnd()
        {
            if (_bufferedAttackButton == 0) return;

            int attackButton = _bufferedAttackButton;
            _bufferedAttackButton = 0;
            TryStartAttack(attackButton);
        }
        #endregion

        #region Private
        private void UpdateDashCharge()
        {
            if (_dashStack >= DashMaxStack) return;

            _dashChargeTimer += Time.fixedDeltaTime;
            if (_dashChargeTimer < DashChargeInterval) return;

            Debug.Log($"스택 충전 : {_dashChargeTimer}");
            _dashChargeTimer = 0f;
            _dashStack++;
        }

        private void UpdateCounterCharge()
        {
            if (_counterStack >= CounterMaxStack) return;

            _counterChargeTimer += Time.fixedDeltaTime;
            if (_counterChargeTimer < CounterChargeInterval) return;

            _counterChargeTimer = 0f;
            _counterStack++;
        }

        /// <summary>공격이 끝난 뒤 한동안 다음 입력이 없으면 쌓인 커맨드를 처음으로 되돌린다</summary>
        private void UpdateAttackCommand()
        {
            if (_attackCommand.Length == 0) return;

            //공격이 이어지는 동안에는 유예 시간을 세지 않는다
            if (_stateMachine.CurrentKey == FSMState.Action && _objectContext.ActionType is ActionType.Attack)
            {
                _attackCommandTimer = 0f;
                return;
            }

            _attackCommandTimer += Time.fixedDeltaTime;
            if (_attackCommandTimer < AttackCommandResetTime) return;

            ResetAttackCommand();
        }

        private void ResetAttackCommand()
        {
            _attackCommand = string.Empty;
            _attackCommandTimer = 0f;
            _bufferedAttackButton = 0;
        }

        /// <summary>
        /// 받아낸 공격에 반격한다. 공격한 쪽으로 돌아선 뒤 카운터 대기를 끊고 반격을 이어붙인다.
        /// 반격이 없는 오브젝트는 대기에 들어가지 못하므로 여기서는 반격이 있다고 본다.
        /// 반격은 콤보가 아니므로 쌓인 커맨드에는 남기지 않는다
        /// </summary>
        private void StartCounterAttack(Direction attackerSide)
        {
            //근접 카운터인지 (받아낸 순간 상대 몸이 가까웠는지). 반격의 경직이 늘어난다
            _objectContext.SetNearCounter(GetCounterDistance() <= NearCounterDistance);
            //공격이 시작되면 방향이 잠기므로 반격을 걸기 전에 돌려둔다. 공격 판정 상자 쪽이 아니라 가장 가까운 적 몸 쪽으로 돈다.
            //큰 베기(명세서 패턴)는 판정 상자 가운데가 몸 반대편에 있어서, 상자 쪽으로 돌면 적을 등지고 반격한다
            _objectContext.SetDirection(GetNearestEnemySide(attackerSide));
            _objectContext.SetAttackCommands(_counterAttackCommands);
            _objectContext.SetActionType(ActionType.CounterAttack);
            //묶임이 끝나 움직이던 중(카운터 자세만 남음)에 받아냈으면 행동 상태로 들어가 반격한다. 행동 상태면 그 상태가 알림을 받고 반격한다
            if (_stateMachine.CurrentKey == FSMState.Action)
            {
                _objectContext.NotifyCounterSuccess();
                return;
            }
            _objectContext.SetCountering(false);
            _objectContext.NotifyCounterSuccess();
            _stateMachine.ChangeState(FSMState.Action);
        }

        //가장 가까운 적 몸이 내 왼쪽인지 오른쪽인지. 적이 없거나 바로 위나 아래면 fallback
        private Direction GetNearestEnemySide(Direction fallback)
        {
            Vector2 myCenter = _objectContext.Position + _objectContext.ColliderOffset;
            float best = float.MaxValue;
            float dx = 0f;
            var fighters = _objectContext.Battle.Fighters;
            for (int i = 0; i < fighters.Count; i++)
            {
                var other = fighters[i].Context;
                if (other == null || other == _objectContext || other.IsDead || !_objectContext.IsHostileTo(other)) continue;
                Vector2 center = other.Position + other.ColliderOffset;
                float distance = (center - myCenter).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                dx = center.x - myCenter.x;
            }
            if (best == float.MaxValue || Mathf.Abs(dx) < NearestEnemySideDeadZone) return fallback;
            return dx < 0f ? Direction.Left : Direction.Right;
        }

        /// <summary>
        /// 근접 카운터 거리 (2026/11/29): 받아낸 순간 내 몸과 가장 가까운 적 몸의 가장자리 사이 거리 (몸 상자끼리, 붙어 있으면 0).
        /// 예전에는 공격 판정 상자 가운데까지 재서 큰 베기(명세서 패턴)는 바로 앞에서 받아내도 근접이 되지 않았다. 적을 못 찾으면 예전 방식
        /// </summary>
        private float GetCounterDistance()
        {
            Vector2 myCenter = _objectContext.Position + _objectContext.ColliderOffset;
            Vector2 myHalf = _objectContext.HurtBoxSize * 0.5f;
            float best = float.MaxValue;
            var fighters = _objectContext.Battle.Fighters;
            for (int i = 0; i < fighters.Count; i++)
            {
                var other = fighters[i].Context;
                if (other == null || other == _objectContext || other.IsDead || !_objectContext.IsHostileTo(other)) continue;
                Vector2 center = other.Position + other.ColliderOffset;
                Vector2 half = other.HurtBoxSize * 0.5f;
                float dx = Mathf.Max(0f, Mathf.Abs(center.x - myCenter.x) - myHalf.x - half.x);
                float dy = Mathf.Max(0f, Mathf.Abs(center.y - myCenter.y) - myHalf.y - half.y);
                best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dy * dy));
            }
            return best < float.MaxValue ? best : Vector2.Distance(myCenter, _objectContext.IncomingAttackerPosition);
        }

        /// <summary>쌓인 커맨드에 누른 버튼을 이어붙여 나갈 공격을 정한다</summary>
        private void TryStartAttack(int attackButton)
        {
            var attackCommands = FindAttackCommand(attackButton);
            if (attackCommands == null)
            {
                ResetAttackCommand();
                return;
            }

            //TODO : 커맨드 확인용. 콤보가 자리잡으면 지운다
            Debug.Log($"공격 커맨드 : {_attackCommand} + {attackButton} → {attackCommands[0].Command} ({attackCommands.Count}종)");

            _attackCommand = attackCommands[0].Command;
            _attackCommandTimer = 0f;
            _objectContext.SetAttackCommands(attackCommands);
            _objectContext.SetActionType(ActionType.Attack);

            //이미 공격 중이면 상태를 다시 들어가지 않고 다음 단계로 이어붙인다
            if (_stateMachine.CurrentKey == FSMState.Action)
                _objectContext.RequestAttackRestart();
            else
                _stateMachine.ChangeState(FSMState.Action);
        }

        /// <summary>
        /// 쌓인 커맨드 뒤에 누른 버튼을 붙여서 찾는다. 마법과 기계가 한 세트로 나오므로 목록으로 받는다.
        /// 콤보가 끝까지 갔거나 없는 조합이면 그 입력은 그냥 버린다. 커맨드는 처음으로 돌아간다.
        /// </summary>
        private IReadOnlyList<AttackCommandData> FindAttackCommand(int attackButton)
        {
            var record = Global.Instance.TableManager.AttackCommandRecord;
            var next = record.GetCommands(_objectContext.ObjectData, _attackCommand + attackButton);
            if (next == null || next.Count == 0) return null;

            //이어지는 단계가 히트를 요구하면 직전 공격이 맞았는지 본다.
            //타입이 하나라도 요구하면 세트로 막는다. 첫 단계는 직전 공격이 없으므로 따지지 않는다
            //mori-kit: 맞히지 못했으면 콤보가 처음(1타)으로 돌아가 그 입력으로 1타가 나간다 (입력을 버리지 않는다)
            if (_attackCommand.Length > 0 && !_objectContext.IsAttackHit && IsHitRequired(next))
                return record.GetCommands(_objectContext.ObjectData, attackButton.ToString());

            return next;
        }

        private static bool IsHitRequired(IReadOnlyList<AttackCommandData> attackCommands)
        {
            foreach (var attackCommand in attackCommands)
            {
                if (attackCommand.IsHitRequired)
                    return true;
            }
            return false;
        }
        #endregion
    }
}
