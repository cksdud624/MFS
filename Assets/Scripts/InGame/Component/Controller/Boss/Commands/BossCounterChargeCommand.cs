using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle.Hazard;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// P1-06 단독 스킬: 카운터 차징 ("CounterCharge"). 1 · 2 · 3박 동안 카운터를 차징하고 정확한 4박에 거대한 광범위 카운터 베기.
    /// 카운터를 누른 시각이 맞으면 크래시(결투자가 오래 굳는다), 아니면 튕김. 가만히 범위 안이면 맞는다. 앞에 Sync 4를 둔다. Param 없음
    /// </summary>
    public class BossCounterChargeCommand : BossCommand
    {
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            var context = boss.Context;
            boss.StopMove();
            boss.FaceTarget();
            float swing = BossBeatKit.BeatTime(boss, 4);
            BossBeatKit.ShowTimeline(boss, "cccK", 1);
            context.SetCounterAttackTime(swing);
            BossBeatKit.Telegraph(boss, swing, ThreatKind.Counter);
            BossAreaWarning.Spawn(context, boss.transform, new Vector2(0f, SpecCounterChargeHeight * 0.5f), new Vector2(SpecCounterChargeRadius * 2f, SpecCounterChargeHeight), swing, swing, StageColorStance);
            try
            {
                for (int level = 1; level <= 3; level++)
                {
                    await BossBeatKit.Until(BossBeatKit.BeatTime(boss, level), cancellationToken);
                    BossBeatKit.ChargeFx(boss, level, StageColorStance);
                }
                await BossBeatKit.Until(swing, cancellationToken);
                BossBeatKit.CounterSwing(boss, SpecCounterChargeRadius, SpecCounterChargeHeight, StageColorStance);
                boss.Battle.RequestFeel(0.05f, 16f);
            }
            finally
            {
                context.SetCounterAttackTime(-1f);
                BossBeatKit.HideTimeline(boss);
            }
        }

        protected override bool Parse(BossParamReader reader) => true;
    }
}
