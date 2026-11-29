using Common.Template.FSM;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.State
{
    public class AirState : ObjectStateBase
    {
        #region Init
        public AirState(StateMachine<FSMState> stateMachine, InputContext inputContext, ObjectContext objectContext)
            : base(stateMachine, inputContext, objectContext)
        {
        }
        #endregion

        #region LifeCycle
        public override void OnEnter()
        {
            switch (StateMachine.PreviousKey)
            {
                case FSMState.Ground:
                    ObjectContext.SetJumpCount(FallJumpCount + (ObjectContext.Team == Team.Player ? PlayerExtraAirJumps : 0));
                    break;
            }

            InputContext.OnMove += OnMove;
            InputContext.OnJump += OnJump;
            SyncMove();

            if (ObjectContext.Animation is not (AnimationType.Jump or AnimationType.DoubleJump))
                ObjectContext.SetAnimation(AnimationType.Fly);
        }

        public override void OnExit()
        {
            InputContext.OnMove -= OnMove;
            InputContext.OnJump -= OnJump;
        }
        #endregion

        #region Event Handlers
        private void OnJump()
        {
            if (!ObjectContext.SetJumpCount(ObjectContext.JumpCount - 1)) return;

            //공중 점프는 누르고 있는 쪽으로 밀어주면서 뛴다. 누른 쪽이 없으면 보는 쪽으로 간다
            float inputX = InputContext.MoveDirection.x;
            float directionX = inputX != 0f ? Mathf.Sign(inputX)
                : ObjectContext.Direction == Direction.Right ? 1f : -1f;
            ObjectContext.RequestAirJump(directionX);
            //mori-kit 흐름: 더블 점프 도약 모션(hero-doublejump, 없으면 hero-jump)은 한 체공에 한 번만 끝까지 튼다. 끝나면 공중 몸통(Fly)이 속도로 잇는다.
            //그 뒤의 공중 점프(한 번 더)는 그림을 바꾸지 않는다 — 재생 중인 도약은 끝까지 가고, 아니면 공중 몸통이 속도로 이어 간다
            if (ObjectContext.IsDoubleJumpShown) return;
            ObjectContext.SetDoubleJumpShown(true);
            if (ObjectContext.HasAnimation(AnimationType.DoubleJump))
                ObjectContext.SetAnimation(AnimationType.DoubleJump, OnJumpAnimationEnd);
            else if (ObjectContext.HasAnimation(AnimationType.Jump))
                ObjectContext.SetAnimation(AnimationType.Jump, OnJumpAnimationEnd);
            else if (ObjectContext.Animation != AnimationType.Fly)
                ObjectContext.SetAnimation(AnimationType.Fly);
        }
        #endregion
    }
}
