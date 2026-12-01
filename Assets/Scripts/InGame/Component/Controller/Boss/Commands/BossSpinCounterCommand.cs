using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle.Feel;
using InGame.Battle.Hazard;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// P1-05 제자리 연속 회전 베기 후 카운터 어택 ("SpinCounter"). 다른 패턴이 끝난 뒤 가끔(BossFollowUpChance) 이어지는 후속 공격.
    /// 0 ~ 3박: 제자리에서 전기톱 · 분쇄기처럼 도는 회전 베기. 넓은 범위(SpecSpinRadius) 안에 있으면 SpecGrinderTickBeats마다 박히듯 계속 깎인다
    /// (대시 무적이면 안 깎인다. 회전 베기 판정은 레이저와 같아 카운터할 수 없다: 카운터 자세는 풀리고 그대로 깎인다).
    /// 3박부터 카운터 어택을 준비해 정확한 4박에 넓게 휘두른다 (누른 시각이 맞으면 크래시, 아니면 튕김. 가만히 범위 안이면 맞는다). 앞에 Sync 4를 둔다. Param 없음
    /// </summary>
    public class BossSpinCounterCommand : BossCommand
    {
        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            var context = boss.Context;
            var player = boss.Brain != null ? boss.Brain.PlayerContext : null;
            var target = boss.Target;
            boss.StopMove();
            BossBeatKit.ShowTimeline(boss, "sssK", 1);
            float spinEnd = BossBeatKit.BeatTime(boss, 3);
            float swing = BossBeatKit.BeatTime(boss, 4);
            //카운터할 수 없는 공격이라 레이저와 같은 색으로 예고한다
            BossAreaWarning.Spawn(context, boss.transform, new Vector2(0f, SpecSpinHeight * 0.5f), new Vector2(SpecSpinRadius * 2f, SpecSpinHeight), spinEnd, spinEnd, BossMapLaserColor);
            try
            {
                //분쇄기 회전 베기
                float tick = SpecGrinderTickBeats * BeatSeconds;
                float nextTick = BossBeatKit.BeatTime(boss, 0);
                int step = 0;
                while (Time.time < spinEnd)
                {
                    if (Time.time >= nextTick)
                    {
                        nextTick += tick;
                        Vector2 center = (Vector2)boss.transform.position + Vector2.up * SpecSpinHeight * 0.5f;
                        boss.Battle.RequestRays(center, BossMapLaserColor, 6, 0.6f, SpecSpinRadius, 0.12f, 3f, step * 23f);
                        if (step % 2 == 0) boss.Battle.PlaySound(BattleSynth.AtkMech, 0.35f, 1.6f + (step % 4) * 0.05f);
                        step++;
                        if (player != null && target != null && !player.IsDead && InZone(boss, target))
                        {
                            //회전 베기 판정은 레이저와 같아 카운터할 수 없다 (2026/11/28 명세서 P1-05). 카운터 어택(4박)은 카운터 조건을 채우면 받아칠 수 있다
                            if (player.IsCountering) player.SetCountering(false);
                            if (!player.IsDashing && !player.IsInvincible)
                            {
                                player.ApplyDirectDamage(SpecGrinderTickDamage);
                                boss.Battle.RequestSparks((Vector2)target.position + player.ColliderOffset, StageColorHurt, 4, 90f, 360f, 120f, 300f, 0.2f, 2f, true);
                            }
                        }
                    }
                    await UniTask.WaitForFixedUpdate(cancellationToken);
                }
                //카운터 어택 준비 → 4박
                context.SetCounterAttackTime(swing);
                BossBeatKit.Telegraph(boss, swing, ThreatKind.Counter);
                BossAreaWarning.Spawn(context, boss.transform, new Vector2(0f, SpecSpinHeight * 0.5f), new Vector2(SpecCounterRadius * 2f, SpecSpinHeight), swing, swing, StageColorStance);
                BossBeatKit.ChargeFx(boss, 3, StageColorStance);
                await BossBeatKit.Until(swing, cancellationToken);
                BossBeatKit.CounterSwing(boss, SpecCounterRadius, SpecSpinHeight, StageColorStance);
                boss.Battle.RequestFeel(0.04f, 14f);
            }
            finally
            {
                context.SetCounterAttackTime(-1f);
                BossBeatKit.HideTimeline(boss);
            }
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader) => true;
        #endregion

        #region Private
        private static bool InZone(ControllerBossAI boss, Transform target)
        {
            Vector2 feet = boss.transform.position;
            return Mathf.Abs(target.position.x - feet.x) <= SpecSpinRadius && target.position.y >= feet.y - 1f && target.position.y - feet.y <= SpecSpinHeight;
        }
        #endregion
    }
}
