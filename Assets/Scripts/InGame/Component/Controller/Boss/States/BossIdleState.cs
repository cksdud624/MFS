using Common.Template.FSM;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.States
{
    /// <summary>
    /// 패턴 사이에 쉰다. 쉬는 동안 결투자의 머리(BossBrain, mori-kit)가 간격을 재며 걷고, 빈틈을 찌르고, 피하고, 구석이면 넘어간다.
    /// 쉬는 시간이 지나고 마디 첫 박이 오면(쉬는 마디가 아니면) 패턴 상태로 넘어간다.
    /// 쉬는 시간은 바로 앞 패턴이 끝까지 갔으면 그 패턴의 RecoveryDuration, 아니면 Boss 표의 IdleDuration이다
    /// </summary>
    public class BossIdleState : BossStateBase
    {
        #region Fields
        private readonly BossState _patternState;
        //이번에 쉬는 시간(초)
        private float _duration;
        #endregion

        #region Init
        public BossIdleState(StateMachine<BossState> stateMachine, ControllerBossAI controller, BossState patternState)
            : base(stateMachine, controller)
        {
            _patternState = patternState;
        }
        #endregion

        #region LifeCycle
        public override void OnEnter()
        {
            base.OnEnter();
            _duration = Controller.ConsumeNextIdleDuration();
            Controller.StopMove();
        }

        public override void OnExit()
        {
            base.OnExit();
            Controller.Brain?.StopIdle();
            Controller.StopMove();
            Controller.SetSpeedFactor(1f);
        }

        public override void OnFixedUpdate()
        {
            base.OnFixedUpdate();
            var brain = Controller.Brain;

            //반응 패턴(추격 · 빈틈 찌르기 · 밀쳐내기, mori-kit)은 쉬는 시간 · 마디를 기다리지 않고 바로 시작한다
            if (Controller.ConsumeReaction())
            {
                StateMachine.ChangeState(_patternState);
                return;
            }

            //결투자의 머리(mori-kit): 빈틈 찌르기 · 회피 · 구석 넘어가기 · 멀면 대시. 했으면 이 스텝은 걷지 않는다
            if (brain != null && (brain.TickIdle() || brain.IsBusy)) return;

            if (brain != null) brain.Walk();
            else Controller.FaceTarget();

            //넘어가는 것은 들어온 다음 스텝부터다. 고를 패턴이 없어도 쉬기와 패턴을 한 스텝 안에서 끝없이 오가지 않는다
            if (StateTime < _duration) return;
            //패턴은 마디 첫 박 근처에서만, 쉬는 마디가 아닐 때 시작한다
            if (brain != null && !brain.CanStartPattern()) return;

            StateMachine.ChangeState(_patternState);
        }
        #endregion
    }
}
