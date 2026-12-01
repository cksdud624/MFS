using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle.Hazard;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// P1-01 3단계 차징 범위 베기 ("ChargeSlash"). 1 · 2 · 3박에 한 단계씩 차징하고 정확한 4박에 가장 넓은 베기. 카운터로 받을 수 있다.
    /// 2026/11/28 수정 명세: 차징 단계마다 바닥 범위 예고가 커지고(SpecChargeStageScale), 범위는 대시 · 더블 점프로 벗어나거나 카운터해야 할 만큼 압도적이다.
    /// 2026/11/29 수정: 시작(0박)에 플레이어 자리를 한 번 찍고(금빛 표식), 그 좌표 쪽으로 차징하고 그 좌표 쪽으로 벤다. 차징 중에 플레이어가 움직여도 방향은 바뀌지 않는다.
    /// 2페이즈부터 마지막 베기에 잔상 참격(P2-01)이 남는다(8방향). 앞에 Sync 4를 둔다. Param 없음
    /// </summary>
    public class BossChargeSlashCommand : BossCommand
    {
        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            float strike = BossBeatKit.BeatTime(boss, 4);
            var target = boss.Target;
            boss.StopMove();
            //좌표를 한 번 찍는다 (플레이어 몸 가운데). 이후로는 플레이어를 따라가지 않는다
            Vector2 aim = target != null ? (Vector2)target.position + Vector2.up * 1.2f : BossBeatKit.Center(boss) + Vector2.right * BossBeatKit.Facing(boss);
            Vector2 to = aim - BossBeatKit.Center(boss);
            float angle = to.sqrMagnitude > 0.01f ? Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg : (BossBeatKit.Facing(boss) > 0f ? 0f : 180f);
            BossQuadSlashCommand.Face(boss, angle);
            BossAreaWarning.SpawnFixed(aim, new Vector2(1.6f, 1.6f), strike, StageColorGold);
            BossBeatKit.ShowTimeline(boss, "cccX", 1);
            BossBeatKit.Telegraph(boss, strike, ThreatKind.Melee);
            var area = BossAreaWarning.Spawn(boss.Context, null, Vector2.zero, Vector2.one, 0f, strike, StageColorCounter);
            SetArea(boss, area, angle, 0.25f);
            try
            {
                for (int level = 1; level <= 3; level++)
                {
                    await BossBeatKit.Until(BossBeatKit.BeatTime(boss, level), cancellationToken);
                    //단계마다 범위가 커진다 (찍은 좌표 쪽 그대로)
                    SetArea(boss, area, angle, SpecChargeStageScale[level - 1]);
                    BossBeatKit.ChargeFx(boss, level, StageColorGold);
                }
                await BossBeatKit.Until(strike, cancellationToken);
                boss.Context.SetMovePhase(BossMovePhase.Strike, strike, strike + BeatSeconds * 0.5f, ThreatKind.Melee);
                var result = BossBeatKit.SlashDir(boss, angle, SpecChargeReach, SpecChargeBack, SpecChargeHeight, SpecChargePower, 0.6f, true, StageColorGold);
                BossBeatKit.MarkTimeline(boss, 3, result);
                boss.Battle.RequestFeel(0.04f, 14f);
                if (result != DamageResult.Countered) BossBeatKit.LeaveAfterimage(boss, Mathf.Round(angle / 45f) * 45f);
            }
            finally
            {
                BossBeatKit.HideTimeline(boss);
            }
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader) => true;
        #endregion

        #region Private
        //찍은 좌표 쪽으로 돌린 베기 범위 예고 (scale = 차징 단계 크기)
        private static void SetArea(ControllerBossAI boss, BossAreaWarning area, float angle, float scale)
        {
            if (area == null) return;
            BossBeatKit.SlashShape(boss, angle, SpecChargeReach * scale, SpecChargeBack * scale, SpecChargeHeight * scale, out var center, out var size);
            area.SetPose(center, size, angle);
        }
        #endregion
    }
}
