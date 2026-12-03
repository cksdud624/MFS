using System.Collections.Generic;
using Common;
using Common.Template.FSM;
using Generated.Table;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.State
{
    public class ActionState : ObjectStateBase
    {
        #region Fields
        private float _elapsed;
        //박 맞추기로 이번 단계의 판정을 미룬 시간(초)
        private float _beatDelay;
        //이번 단계가 끝나는 시각. 마법과 기계 중 늦게 끝나는 쪽에 맞춘다
        private float _attackTime;
        //이번 단계에서 켜야 하는 판정 박스와, 어느 타입의 판정인지, 지금 켜져 있는지
        private readonly List<AttackHitBoxData> _hitBoxes = new();
        private readonly List<AttackType> _hitBoxTypes = new();
        private readonly List<bool> _hitBoxActive = new();
        //이펙트를 쓰는 줄의 판정은 그 이펙트가 들고 다니고, 아니면 캐릭터가 직접 들고 있는다
        private readonly List<bool> _hitBoxByEffect = new();
        //이펙트는 타입마다 자기 첫 판정에 맞춰 한 번씩 띄운다. 아래 목록은 커맨드 줄 순서와 같다.
        //번호가 0인 줄은 이펙트를 쓰지 않는다
        private readonly List<float> _effectDelays = new();
        private readonly List<bool> _effectPlayed = new();
        //이번 프레임에 다음 커맨드로 이어졌는지. 이어졌으면 Action 상태를 빠져나가지 않는다
        private bool _attackRestarted;
        //대시가 움직이는 물리 스텝 수와 지나간 스텝 수. 몸은 물리 스텝 단위로만 움직여서, 대시 시간이 스텝의 배수가 아니면
        //시간으로 끊을 때 한 스텝만큼 거리가 달라진다. 그래서 스텝 수로 세고 그 스텝 수에 정해진 거리를 가게 속도를 맞춘다
        private int _dashSteps;
        private int _dashStepCount;
        //카운터로 그 자리에 얼려 둔 중인지 (mori-kit Counter Position Lock: 공중이어도 떨어지지 않고 멈춘다)
        private bool _counterFrozen;
        //이번 단계가 처음 치는 시각(초). 반격이면 이 뒤가 후딜이라 플레이어가 대시로 끊을 수 있다
        private float _counterAttackHitTime;
        #endregion

        #region Init
        public ActionState(StateMachine<FSMState> stateMachine, InputContext inputContext, ObjectContext objectContext)
            : base(stateMachine, inputContext, objectContext)
        {
        }
        #endregion

        #region LifeCycle
        public override void OnEnter()
        {
            ObjectContext.OnDashRestart += HandleDashRestart;
            ObjectContext.OnAttackRestart += HandleAttackRestart;
            ObjectContext.OnCounterRestart += HandleCounterRestart;
            ObjectContext.OnCounterSuccess += HandleCounterSuccess;

            switch (ObjectContext.ActionType)
            {
                case ActionType.Attack:
                case ActionType.CounterAttack:
                    ApplyAttack();
                    break;
                case ActionType.Counter:
                    ApplyCounter();
                    break;
                default:
                    ApplyDash();
                    break;
            }
        }

        public override void OnExit()
        {
            _beatDelay = 0f;
            ObjectContext.SetAnimationSpeed(1f);
            ObjectContext.OnDashRestart -= HandleDashRestart;
            ObjectContext.OnAttackRestart -= HandleAttackRestart;
            ObjectContext.OnCounterRestart -= HandleCounterRestart;
            ObjectContext.OnCounterSuccess -= HandleCounterSuccess;
            ReleaseCounterFreeze();
            ObjectContext.SetDashing(false);
            ObjectContext.SetAttacking(false);
            ObjectContext.SetCounterAttackRecovering(false);
            //제자리 묶임만 끝나고 나가는 카운터는 자세를 남긴다 (남은 시간은 ObjectStateController가 센다)
            if (ObjectContext.CounterHoldRemain <= 0f)
                ObjectContext.SetCountering(false);
            CloseHitBoxes();
        }

        public override void OnFixedUpdate()
        {
            _elapsed += Time.fixedDeltaTime;

            //대시나 카운터로 캔슬되면 ActionType이 바뀌므로 매번 지금 무엇을 하는 중인지 보고 판단한다
            switch (ObjectContext.ActionType)
            {
                case ActionType.Attack:
                case ActionType.CounterAttack:
                    UpdateAttack();
                    //반격이 치는 순간을 지나면 후딜이다. 플레이어는 여기서부터 대시로 끊을 수 있다
                    if (ObjectContext.ActionType is ActionType.CounterAttack && _elapsed >= _counterAttackHitTime)
                        ObjectContext.SetCounterAttackRecovering(true);

                    if (_elapsed < _attackTime) return;

                    //한 단계가 끝났다. 예약된 입력이 있으면 컨트롤러가 여기서 다음 단계를 이어붙인다
                    _attackRestarted = false;
                    ObjectContext.EndAttack();
                    if (_attackRestarted) return;
                    break;
                case ActionType.Counter:
                    //제자리에 묶이는 것은 CounterPositionLock까지다. 그 뒤로는 움직일 수 있고 자세는 남은 시간 동안 이어진다 (mori-kit)
                    if (_elapsed < CounterPositionLock) return;
                    ReleaseCounterFreeze();
                    ObjectContext.HoldCountering(CounterWaitDuration - _elapsed);
                    break;
                default:
                    if (++_dashStepCount <= _dashSteps) return;
                    break;
            }

            StateMachine.ChangeState(ObjectContext.IsGrounded ? FSMState.Ground : FSMState.Air);
        }
        #endregion

        #region Event Handlers
        private void HandleCounterRestart()
        {
            ApplyCounter();
        }

        /// <summary>
        /// 카운터 대기 중에 공격을 받아냈다. 컨트롤러가 공격한 쪽으로 돌려두고 넘겨준 반격을 바로 휘두른다.
        /// 반격이 시작되면 대기는 끝나므로 한 번의 대기에서 반격은 한 번만 나간다
        /// </summary>
        private void HandleCounterSuccess()
        {
            Debug.Log($"카운터 성공 : {_elapsed:F2}초");
            ApplyAttack();
        }

        private void HandleDashRestart()
        {
            ApplyDash();
        }

        private void HandleAttackRestart()
        {
            ApplyAttack();
            _attackRestarted = true;
        }
        #endregion

        #region Private
        /// <summary>
        /// 카운터 대기. 제자리에 서서 정해진 시간 동안 공격을 기다린다.
        /// 대시나 공격을 끊고 들어올 수 있으므로 둘이 남긴 것(대시 속도, 공격 잠금, 판정)을 먼저 거둔다
        /// </summary>
        private void ApplyCounter()
        {
            _elapsed = 0f;
            _beatDelay = 0f;
            ObjectContext.SetAnimationSpeed(1f);

            ObjectContext.SetDashing(false);
            ObjectContext.SetAttacking(false);
            CloseHitBoxes();
            SyncDirection();

            ObjectContext.SetMoveVelocity(0f);
            //카운터 자세 클립(mori-kit hero-counter)이 있으면 그것을, 없으면 지상에서는 대기 모션으로 대신한다. 공중은 지금 클립을 그대로 둔다
            if (ObjectContext.HasAnimation(AnimationType.Counter))
                ObjectContext.SetAnimation(AnimationType.Counter);
            else if (ObjectContext.IsGrounded)
                ObjectContext.SetAnimation(AnimationType.Idle);
            ObjectContext.SetCountering(true);
            ObjectContext.HoldCountering(0f);
            //묶이는 동안은 가던 속도도 중력도 없이 그 자리에 멈춘다 (mori-kit: 카운터를 누르면 Vx = Vy = 0, 위치 고정 동안 유지).
            //이미 정해진 궤도로 나는 중(보스 체공 등)이면 그 궤도를 건드리지 않는다
            if (!_counterFrozen && !ObjectContext.IsScriptedMotion)
            {
                _counterFrozen = true;
                ObjectContext.BeginScriptedMotion(0f);
            }
            if (_counterFrozen) ObjectContext.SetScriptedVelocity(Vector2.zero);
            //받아내기와 따로, 잠깐 뒤 둘레를 한 번 친다 (CounterPressStrike)
            ObjectContext.NotifyCounterPressed();
            Debug.Log($"카운터 대기 시작 (묶임 {CounterPositionLock}초 · 자세 {CounterWaitDuration}초)");
        }

        private void ApplyDash()
        {
            ReleaseCounterFreeze();
            _elapsed = 0f;
            _beatDelay = 0f;
            ObjectContext.SetAnimationSpeed(1f);

            //대시는 공격 잠금을 푸는 유일한 수단이다. 방향도 여기서 다시 입력에 맞춘다.
            //휘두르던 도중이면 켜둔 판정도 같이 거둔다. 카운터 대기 중이었으면 대기도 거기서 끝난다
            ObjectContext.SetAttacking(false);
            ObjectContext.SetCountering(false);
            ObjectContext.SetCounterAttackRecovering(false);
            CloseHitBoxes();
            SyncDirection();

            Vector2 moveDirection = InputContext.MoveDirection;
            Vector2 dashDirection = moveDirection.sqrMagnitude > 0f
                ? moveDirection.normalized
                : (ObjectContext.Direction == Direction.Right ? Vector2.right : Vector2.left);

            //전용 대시 클립이 없으므로 지상 대시는 이동 애니메이션으로 대신한다.
            //입력이 없어도(제자리 대시) 미끄러지는 모습이 되지 않게 이동으로 맞춘다.
            //공중은 이동 애니메이션을 쓰지 않으므로 지금 클립을 그대로 두고, 대시가 끝나면 Air 상태가 정리한다.
            //이미 이동 중이었거나 연속 대시면 클립을 처음부터 다시 틀지 않는다
            //대시 클립(mori-kit hero-dash)이 있으면 지상 · 공중 모두 그것을 쓴다
            if (ObjectContext.HasAnimation(AnimationType.Dash))
            {
                if (ObjectContext.Animation is not AnimationType.Dash)
                    ObjectContext.SetAnimation(AnimationType.Dash);
            }
            else if (ObjectContext.IsGrounded && ObjectContext.Animation is not AnimationType.Move)
                ObjectContext.SetAnimation(AnimationType.Move);

            _dashSteps = Mathf.Max(1, Mathf.RoundToInt(DashDuration / Time.fixedDeltaTime));
            _dashStepCount = 0;
            float dashTime = _dashSteps * Time.fixedDeltaTime;

            ObjectContext.SetDashVelocity(dashDirection * (DashDistance / dashTime));
            ObjectContext.SetDashing(true);
            //대시가 유지되는 동안만 파티클을 뿜는다.
            //꼬리가 뒤로 끌리는 모양은 프리팹이 들고 있으므로 대시 방향을 그대로 넘긴다.
            //오프셋은 대각선 대시도 있으므로 좌우로 뒤집지 않고 대시 방향을 그대로 따라간다
            ObjectContext.PlayEffect(EffectType.Dash, 0, dashDirection * DashEffectDistance, dashDirection, dashTime);
        }

        /// <summary>
        /// 제자리에서 휘두른다. 어떤 애니메이션을 얼마나, 어떤 판정 박스로 휘두를지는
        /// 컨트롤러가 정해서 넘겨준 커맨드가 들고 있다.
        /// 한 번의 커맨드에 마법과 기계가 같이 나가므로 줄마다 이펙트와 판정을 따로 굴린다.
        /// </summary>
        private void ApplyAttack()
        {
            ReleaseCounterFreeze();
            _elapsed = 0f;
            _beatDelay = 0f;
            ObjectContext.SetAnimationSpeed(1f);

            var attackCommands = ObjectContext.AttackCommands;

            //플레이어: 한 타가 시작될 때마다 지금 누르고 있는 방향으로 돌아서 휘두른다 (콤보 도중 뒤돌아 치기. 한 타 안에서는 방향이 잠긴다).
            //반격(카운터 성공 뒤)은 받아낸 상대 쪽을 보고 치므로 돌리지 않는다
            if (ObjectContext.Team == Team.Player && ObjectContext.ActionType is not ActionType.CounterAttack)
            {
                float inputX = InputContext.MoveDirection.x;
                if (inputX > 0f) ObjectContext.AimAttack(Direction.Right);
                else if (inputX < 0f) ObjectContext.AimAttack(Direction.Left);
            }

            //카운터 대기에서 반격으로 넘어오면 대기는 여기서 끝난다. 반격 중에 맞지 않는 것은 ActionType으로 따로 본다
            ObjectContext.SetCountering(false);
            ObjectContext.SetMoveVelocity(0f);
            //휘두르는 동안은 제자리에 고정한다. 커맨드가 이어져도 계속 묶인 채로 간다
            ObjectContext.SetAttacking(true);
            //애니메이션은 타입별로 나뉘지 않으므로 번호를 적어둔 첫 줄의 것을 쓴다
            ObjectContext.SetAnimation(AnimationType.Attack, ResolveAnimation(attackCommands));
            ObjectContext.StartAttack();
            StartAdvance(attackCommands);

            LoadHitBoxes(attackCommands);
            PlanBeatSync();

            ObjectContext.SetCounterAttackRecovering(false);
            _counterAttackHitTime = GetFirstHitTime();
        }

        //이번 단계가 처음 치는 시각(가장 이른 판정 시작). 판정이 없으면 휘두르는 시간의 CounterAttackHitTimeRatio 지점으로 본다
        private float GetFirstHitTime()
        {
            if (_hitBoxes.Count == 0) return _attackTime * CounterAttackHitTimeRatio;

            float first = _hitBoxes[0].StartTime;
            for (int i = 1; i < _hitBoxes.Count; i++) first = Mathf.Min(first, _hitBoxes[i].StartTime);
            return first;
        }

        /// <summary>
        /// 박 맞추기 (플레이어만): 이번 단계에서 처음 맞을 시각을 박 격자에 붙일지 정한다. 붙이면 판정을 그만큼 미루고 휘두르기를 아주 조금 늦춘다.
        /// 반격(카운터 성공 뒤)은 카운터가 성공한 순간에 이미 결과가 정해지므로 붙이지 않는다
        /// </summary>
        private void PlanBeatSync()
        {
            if (ObjectContext.Team != Team.Player || !ObjectContext.Battle.BeatSync.Enabled)
            {
                ObjectContext.SetBeatHit(-1f, 0f);
                return;
            }

            float now = Time.time;
            float closeness = ObjectContext.Battle.BeatSync.Closeness(now);
            if (ObjectContext.ActionType is ActionType.CounterAttack)
            {
                ObjectContext.SetBeatHit(-1f, closeness);
                return;
            }

            //처음 켜지는 판정의 시각
            float hitLead = 0f;
            for (int i = 0; i < _hitBoxes.Count; i++)
                hitLead = i == 0 ? _hitBoxes[i].StartTime : Mathf.Min(hitLead, _hitBoxes[i].StartTime);

            bool snapped = ObjectContext.Battle.BeatSync.TryPlan(now + hitLead, out float delay, out float gridTime);
            float swing = _attackTime;
            _beatDelay = delay;
            _attackTime += delay;
            float speed = ObjectContext.Battle.BeatSync.AnimationSpeedFor(swing, delay);
            ObjectContext.SetAnimationSpeed(speed);
            ObjectContext.SetBeatHit(snapped ? gridTime : -1f, closeness);
            ObjectContext.Battle.BeatSync.Report("공격", now, delay, speed, closeness, snapped);
        }

        /// <summary>
        /// 이 단계의 전진을 시작한다. 전진도 타입별로 나뉘지 않으므로 거리를 적어둔 첫 줄의 것을 쓴다.
        /// 거리는 오른쪽을 보는 기준이라 보는 방향에 맞춰 뒤집는다. 공격 중에는 방향이 잠기므로 시작할 때 한 번만 정하면 된다.
        /// 전진이 없는 단계도 0으로 알려서 앞 단계의 전진이 이어지지 않게 한다
        /// </summary>
        private void StartAdvance(IReadOnlyList<AttackCommandData> attackCommands)
        {
            for (int i = 0; attackCommands != null && i < attackCommands.Count; i++)
            {
                if (attackCommands[i].AdvanceDistance == 0f) continue;

                var offset = ObjectContext.GetDirectionalOffset(new Vector2(attackCommands[i].AdvanceDistance, 0f));
                ObjectContext.StartAttackAdvance(offset, attackCommands[i].AdvanceTime);
                return;
            }
            ObjectContext.StartAttackAdvance(Vector2.zero, 0f);
        }

        private static int ResolveAnimation(IReadOnlyList<AttackCommandData> attackCommands)
        {
            if (attackCommands == null) return 0;

            foreach (var attackCommand in attackCommands)
            {
                if (attackCommand.Animation > 0)
                    return attackCommand.Animation;
            }
            return 0;
        }

        /// <summary>
        /// 커맨드에 적힌 판정 박스를 타입별로 미리 꺼내둔다.
        /// 켜는 시점과 유지시간은 각 박스가 들고 있고, 단계 길이는 늦게 끝나는 줄에 맞춘다
        /// </summary>
        private void LoadHitBoxes(IReadOnlyList<AttackCommandData> attackCommands)
        {
            //콤보로 이어질 때 앞 단계의 판정이 남아있지 않도록 먼저 전부 끈다
            CloseHitBoxes();

            _hitBoxes.Clear();
            _hitBoxTypes.Clear();
            _hitBoxActive.Clear();
            _hitBoxByEffect.Clear();
            _effectDelays.Clear();
            _effectPlayed.Clear();
            _attackTime = 0f;

            if (attackCommands == null) return;

            var record = Global.Instance.TableManager.AttackHitBoxRecord;
            foreach (var attackCommand in attackCommands)
            {
                //마법이 끝나도 기계 판정이 남아있을 수 있으므로 가장 늦게 끝나는 줄까지 기다린다
                _attackTime = Mathf.Max(_attackTime, attackCommand.AttackTime);

                var attackType = (AttackType)attackCommand.Type;
                //이펙트는 이 줄에서 가장 먼저 나가는 판정에 맞춘다. 판정이 없는 줄이면 시작하자마자 띄운다
                float effectDelay = 0f;
                bool hasHitBox = false;

                foreach (long hitBoxId in attackCommand.AttackHitBox)
                {
                    var hitBox = record.GetRecord(hitBoxId);
                    //유지시간이 없는 판정은 켤 구간이 없으므로 넘긴다
                    if (hitBox == null || hitBox.Duration <= 0f) continue;

                    if (!hasHitBox || hitBox.StartTime < effectDelay)
                        effectDelay = hitBox.StartTime;
                    hasHitBox = true;

                    _hitBoxes.Add(hitBox);
                    _hitBoxTypes.Add(attackType);
                    _hitBoxActive.Add(false);
                    _hitBoxByEffect.Add(attackCommand.Effect > 0);
                }

                _effectDelays.Add(effectDelay);
                _effectPlayed.Add(false);
            }
        }

        /// <summary>때가 된 판정 박스를 켜고 이펙트를 띄운다. 마법과 기계가 각자 자기 시점에 나간다</summary>
        private void UpdateAttack()
        {
            var attackCommands = ObjectContext.AttackCommands;
            for (int i = 0; attackCommands != null && i < _effectPlayed.Count; i++)
            {
                if (_effectPlayed[i]) continue;

                //번호가 0인 줄은 이펙트를 쓰지 않으므로 더 보지 않는다
                int effectVariant = attackCommands[i].Effect;
                if (effectVariant <= 0)
                {
                    _effectPlayed[i] = true;
                    continue;
                }

                if (_elapsed < _effectDelays[i]) continue;

                _effectPlayed[i] = true;
                //공격 중에는 방향이 잠기므로 공격을 시작한 방향 그대로 오프셋을 맞춘다.
                //진행 방향을 넘기지 않으면 캐릭터가 보는 방향(좌/우)을 그대로 쓴다.
                //길이를 적어두면 그 시간에 딱 맞게 재생되고, 0이면 프리팹 수명대로 나간다
                //이 줄의 판정은 여기서 띄운 이펙트가 들고 다닌다
                ObjectContext.PlayEffect(EffectType.Attack, effectVariant,
                    ObjectContext.GetDirectionalOffset(attackCommands[i].EffectOffset),
                    duration: attackCommands[i].EffectDuration,
                    attackType: (AttackType)attackCommands[i].Type);
            }

            for (int i = 0; i < _hitBoxes.Count; i++)
            {
                var hitBox = _hitBoxes[i];
                //박 맞추기로 미룬 만큼 늦게 켠다. 물리 주기(20ms) 반 칸 앞당겨서 격자 시각 앞뒤로 고르게 맞춘다
                float hitClock = _beatDelay > 0f ? _elapsed - _beatDelay + Time.fixedDeltaTime * 0.5f : _elapsed;
                bool active = hitClock >= hitBox.StartTime
                              && hitClock < hitBox.StartTime + hitBox.Duration;
                SetHitBoxActive(i, active);
            }
        }

        /// <summary>판정 박스를 켜고 끈다. 상태가 바뀔 때만 알린다</summary>
        private void SetHitBoxActive(int index, bool active)
        {
            if (_hitBoxActive[index] == active) return;

            _hitBoxActive[index] = active;
            ObjectContext.SetAttackHitBoxActive(_hitBoxes[index], _hitBoxTypes[index], active, _hitBoxByEffect[index]);
        }

        /// <summary>켜둔 판정을 전부 끈다. 공격이 끝나거나 대시로 끊길 때 남기지 않는다</summary>
        //카운터로 얼려 둔 것을 푼다
        private void ReleaseCounterFreeze()
        {
            if (!_counterFrozen) return;
            _counterFrozen = false;
            ObjectContext.EndScriptedMotion();
        }

        private void CloseHitBoxes()
        {
            for (int i = 0; i < _hitBoxes.Count; i++)
                SetHitBoxActive(i, false);
        }
        #endregion
    }
}
