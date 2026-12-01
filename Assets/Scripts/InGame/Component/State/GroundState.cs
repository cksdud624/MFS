using Common.Template.FSM;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.State
{
    public class GroundState : ObjectStateBase
    {
        #region Init
        public GroundState(StateMachine<FSMState> stateMachine, InputContext inputContext, ObjectContext objectContext)
            : base(stateMachine, inputContext, objectContext)
        {
        }
        #endregion

        #region Fields
        //mori-kit 캐릭터 흐름의 어디쯤인지. 준비(Ready)와 대기(Idle)는 시간이 지나면 다음 모션으로 넘어가고,
        //연결 모션(착지 · 준비 끝 · 긴 대기 · 걷기 시작/멈춤)이 도는 동안(Transition)은 끝날 때까지 기다린다
        private enum Flow { None, Transition, Ready, Idle }
        private Flow _flow;
        private bool _isMoving;
        //준비 자세 · 대기 · 걷기를 이어온 시간(초)
        private float _readyTime, _idleTime, _runTime;
        #endregion

        #region LifeCycle
        public override void OnEnter()
        {
            ObjectContext.SetJumpCount(GroundJumpCount + (ObjectContext.Team == Team.Player ? PlayerExtraAirJumps : 0));
            //땅에 서면 다음 체공에서 다시 더블 점프 도약 모션을 틀 수 있다 (mori-kit)
            ObjectContext.SetDoubleJumpShown(false);
            InputContext.OnMove += OnMove;
            InputContext.OnMove += OnMoveAnimation;
            InputContext.OnJump += OnJump;
            SyncMove();

            _isMoving = InputContext.MoveDirection.x != 0f;
            _runTime = 0f;
            var previous = StateMachine.PreviousKey;
            //공중에서 내려오면 착지 모션을 한 번 틀고 이어간다 (mori-kit 연결 표: 공중 > 대기 · 걷기 = 착지)
            if (previous == FSMState.Air && ObjectContext.HasAnimation(AnimationType.Land))
            {
                _flow = Flow.Transition;
                ObjectContext.SetAnimation(AnimationType.Land, ContinueAfterTransition);
                return;
            }
            //행동(공격 · 대시 · 카운터)이 끝나고 서 있으면 준비 자세로 (공격이었으면 그 타의 준비 모션을 먼저 한 번)
            if (previous == FSMState.Action && !_isMoving)
            {
                int variant = ObjectContext.Animation == AnimationType.Attack ? ObjectContext.AnimationVariant : 0;
                if (variant > 0 && ObjectContext.HasAnimation(AnimationType.ReadyAttack, variant))
                {
                    _flow = Flow.Transition;
                    ObjectContext.SetAnimation(AnimationType.ReadyAttack, variant, () => { if (IsCurrent) StartReady(); });
                    return;
                }
                StartReady();
                return;
            }
            ContinueAfterTransition();
        }

        public override void OnExit()
        {
            InputContext.OnMove -= OnMove;
            InputContext.OnMove -= OnMoveAnimation;
            InputContext.OnJump -= OnJump;
        }

        public override void OnFixedUpdate()
        {
            float deltaTime = Time.fixedDeltaTime;
            if (_isMoving) _runTime += deltaTime;
            switch (_flow)
            {
                case Flow.Ready:
                    _readyTime += deltaTime;
                    if (_readyTime < ReadyLoopDuration) return;
                    //준비를 충분히 했으면 준비 끝 모션을 거쳐 대기로
                    if (ObjectContext.HasAnimation(AnimationType.ReadyEnd))
                    {
                        _flow = Flow.Transition;
                        ObjectContext.SetAnimation(AnimationType.ReadyEnd, () => { if (IsCurrent) EnterIdle(); });
                    }
                    else EnterIdle();
                    break;
                case Flow.Idle:
                    _idleTime += deltaTime;
                    if (_idleTime < LongWaitDuration || !ObjectContext.HasAnimation(AnimationType.IdleLong)) return;
                    //오래 서 있으면 긴 대기 모션을 한 번
                    _flow = Flow.Transition;
                    ObjectContext.SetAnimation(AnimationType.IdleLong, () => { if (IsCurrent) EnterIdle(); });
                    break;
            }
        }
        #endregion

        #region Event Handlers
        /// <summary>
        /// 걷기 입력이 바뀌었다. 서 있다가 걸으면 걷기 시작 모션을 거쳐 걷고(대기에서만), 충분히 걷다 멈추면 멈춤 모션을 거쳐 선다.
        /// 걷는 중에 위아래만 바뀌거나 서 있는 중에 같은 입력이 오면 흐름(준비 · 긴 대기)을 끊지 않는다
        /// </summary>
        private void OnMoveAnimation(Vector2 moveDirection)
        {
            bool moving = moveDirection.x != 0f;
            if (moving == _isMoving) return;
            _isMoving = moving;

            if (moving)
            {
                bool fromIdle = _flow == Flow.Idle;
                _flow = Flow.None;
                _runTime = 0f;
                if (fromIdle && ObjectContext.HasAnimation(AnimationType.MoveStart))
                    ObjectContext.SetAnimation(AnimationType.MoveStart, () => { if (IsCurrent && _isMoving) ObjectContext.SetAnimation(AnimationType.Move); });
                else
                    ObjectContext.SetAnimation(AnimationType.Move);
                return;
            }

            if (_runTime >= MoveStopMinRunTime && ObjectContext.HasAnimation(AnimationType.MoveStop))
            {
                _flow = Flow.Transition;
                ObjectContext.SetAnimation(AnimationType.MoveStop, () => { if (IsCurrent && !_isMoving) EnterIdle(); });
            }
            else EnterIdle();
        }

        private void OnJump()
        {
            //한쪽 발판 위에서 아래 + 점프면 뛰지 않고 내려간다 (mori-kit)
            if (InputContext.MoveDirection.y < -DropThroughInputThreshold && ObjectContext.IsOnOneWayPlatform)
            {
                ObjectContext.RequestDropThrough();
                return;
            }
            if (ObjectContext.SetJumpCount(ObjectContext.JumpCount - 1))
            {
                //결투자는 더 높이 뛴다 (기둥 · 계단 넘기)
                ObjectContext.SetJumpVelocity(ObjectContext.IsBoss ? JumpPower * BossJumpPowerMultiplier : JumpPower);
                //mori-kit 흐름: 뛰어오르는 순간 도약 모션(hero-jump)을 한 번 끝까지 틀고(정점을 넘겨도 끊지 않음), 끝나면 공중 몸통(Fly)이 그때 속도의 프레임으로 잇는다.
                //도약 모션이 없으면 바로 공중 몸통으로
                if (ObjectContext.HasAnimation(AnimationType.Jump))
                    ObjectContext.SetAnimation(AnimationType.Jump, OnJumpAnimationEnd);
                else
                    ObjectContext.SetAnimation(AnimationType.Fly);
            }
        }
        #endregion

        #region Private
        //아직 이 상태인지. 연결 모션이 끝났다는 알림이 상태가 바뀐 뒤에 오면 무시한다
        private bool IsCurrent => StateMachine.CurrentKey == FSMState.Ground;

        //연결 모션(착지)이 끝났다. 걷고 있으면 걷기, 아니면 대기
        private void ContinueAfterTransition()
        {
            if (!IsCurrent) return;
            if (_isMoving)
            {
                _flow = Flow.None;
                ObjectContext.SetAnimation(AnimationType.Move);
            }
            else EnterIdle();
        }

        //준비 자세. 클립이 없으면 바로 대기
        private void StartReady()
        {
            if (_isMoving) { ContinueAfterTransition(); return; }
            if (!ObjectContext.HasAnimation(AnimationType.Ready)) { EnterIdle(); return; }
            _flow = Flow.Ready;
            _readyTime = 0f;
            ObjectContext.SetAnimation(AnimationType.Ready);
        }

        private void EnterIdle()
        {
            _flow = Flow.Idle;
            _idleTime = 0f;
            ObjectContext.SetAnimation(AnimationType.Idle);
        }
        #endregion
    }
}
