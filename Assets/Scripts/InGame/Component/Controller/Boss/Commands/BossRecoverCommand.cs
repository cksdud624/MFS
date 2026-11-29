using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Recover : 기술의 후딜 (반격할 틈). 정한 박 동안 그 자리에 서서 열려 있다. 이때 맞으면 데미지가 더 들어간다(BossOpenDamageMultiplier).
    /// 결투자 몸이 어둡게 가라앉고 발밑에 금빛 반원이 남은 틈만큼 줄어든다 (BattleStageView, ObjectContext.MovePhase)
    /// Param1 = 박
    /// </summary>
    public class BossRecoverCommand : BossCommand
    {
        #region Fields
        private float _beats;
        #endregion

        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var context = boss.Context;
            boss.StopMove();
            float now = Time.time;
            float end = now + _beats * BattleBeat.BeatSeconds;
            context.SetMovePhase(BossMovePhase.Recovery, now, end, BattleCues.ThreatKind.None);
            try
            {
                while (Time.time < end) await UniTask.WaitForFixedUpdate(cancellationToken);
            }
            finally
            {
                if (context.MovePhase == BossMovePhase.Recovery) context.SetMovePhase(BossMovePhase.None, Time.time, Time.time, BattleCues.ThreatKind.None);
            }
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader) => reader.ReadPositiveFloat(1, "Beats", out _beats);
        #endregion
    }
}
