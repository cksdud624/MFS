using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle.Hazard;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// P1-02 4회 연속 베기 ("QuadSlash"). 플레이어를 빠르고 정확하게 쫓아가며(공중까지 날아서) 4 · 8 · 12 · 16박에 같은 베기. 카운터로 받을 수 있다.
    /// 2026/11/28 수정 명세: 베기는 플레이어 쪽 8방향 중 하나로 나간다. 4박 사이클의 첫 1박 동안만 쫓아가고(범위 예고가 방향을 따라 돈다),
    /// 첫 1박이 끝나면 멈춰 방향을 굳힌다 (또또 추가: 끝까지 쫓으면 유도처럼 피할 수 없다). 굳힌 범위는 3박 동안 보인다.
    /// 쫓는 동안은 돌진처럼 박힌 낙하 기둥을 통과하고 닿으면 터뜨린다(막히거나 갇히지 않게).
    /// 또또또 추가: 허공에서 베지 않게, 첫 1박 안에 반드시 플레이어 옆 SpecQuadStandOff까지 들어간다(남은 시간에 맞춰 SpecQuadChaseMaxSpeed까지 빨라진다).
    /// 2페이즈부터 마지막 베기에 잔상 참격이 남는다. 앞에 Sync 4를 둔다. Param 없음
    /// </summary>
    public class BossQuadSlashCommand : BossCommand
    {
        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            var context = boss.Context;
            var target = boss.Target;
            if (target == null) return;
            BossBeatKit.ShowTimeline(boss, "...x...x...x...X", 1);
            boss.StopMove();
            context.BeginScriptedMotion(0f);
            try
            {
                for (int n = 1; n <= 4; n++)
                {
                    float strike = BossBeatKit.BeatTime(boss, n * 4);
                    //사이클의 첫 1박 끝에 방향을 굳힌다
                    float lockTime = BossBeatKit.BeatTime(boss, (n - 1) * 4 + 1);
                    BossBeatKit.Telegraph(boss, strike, ThreatKind.Melee);
                    var area = BossAreaWarning.Spawn(context, null, Vector2.zero, Vector2.one, 0f, strike, StageColorCounter);
                    float angle = 0f;
                    //쫓아간다 (공중까지)
                    while (Time.time < lockTime)
                    {
                        BossBeatKit.PassThroughPillars(boss, true);
                        BossBeatKit.SmashPillars(boss, 1.6f);
                        Chase(boss, target, lockTime - Time.time);
                        angle = BossBeatKit.Snap8(boss, target);
                        Face(boss, angle);
                        BossBeatKit.SlashShape(boss, angle, SpecQuadReach, SpecQuadBack, SpecQuadHeight, out var center, out var size);
                        area.SetPose(center, size, angle);
                        await UniTask.WaitForFixedUpdate(cancellationToken);
                    }
                    //멈춰서 방향을 굳힌다
                    context.SetScriptedVelocity(Vector2.zero);
                    BossBeatKit.SlashShape(boss, angle, SpecQuadReach, SpecQuadBack, SpecQuadHeight, out var lockCenter, out var lockSize);
                    area.SetPose(lockCenter, lockSize, angle);
                    while (Time.time < strike)
                    {
                        context.SetScriptedVelocity(Vector2.zero);
                        await UniTask.WaitForFixedUpdate(cancellationToken);
                    }
                    BossBeatKit.PassThroughPillars(boss, false);
                    context.SetMovePhase(BossMovePhase.Strike, strike, strike + BeatSeconds * 0.5f, ThreatKind.Melee);
                    var result = BossBeatKit.SlashDir(boss, angle, SpecQuadReach, SpecQuadBack, SpecQuadHeight, SpecQuadPower, 0.4f, true, StageColorCounter);
                    BossBeatKit.MarkTimeline(boss, n * 4 - 1, result);
                    if (result == DamageResult.Countered) return;
                    if (n == 4) BossBeatKit.LeaveAfterimage(boss, angle);
                }
            }
            finally
            {
                BossBeatKit.HideTimeline(boss);
                BossBeatKit.PassThroughPillars(boss, false);
                context.EndScriptedMotion();
                //보스전이 끝나 결투자가 사라졌으면 멈출 몸이 없다
                if (boss != null) boss.StopMove();
            }
        }

        //베는 방향으로 돌아선다 (바로 위 · 아래면 그대로)
        public static void Face(ControllerBossAI boss, float angle)
        {
            float x = Mathf.Cos(angle * Mathf.Deg2Rad);
            if (Mathf.Abs(x) < 0.1f) return;
            boss.Context.SetDirection(x > 0f ? Direction.Right : Direction.Left);
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader) => true;
        #endregion

        #region Private
        //플레이어 옆(SpecQuadStandOff, 지금 있는 쪽) · 같은 높이로 날아간다. 남은 시간 안에 반드시 닿도록 빨라진다. 결투장 안, 바닥 아래로는 가지 않는다
        private static void Chase(ControllerBossAI boss, Transform target, float timeLeft)
        {
            var arena = boss.Arena;
            float side = boss.transform.position.x >= target.position.x ? 1f : -1f;
            var want = new Vector2(target.position.x + side * SpecQuadStandOff, target.position.y);
            if (arena.width > 4f) want.x = Mathf.Clamp(want.x, arena.xMin + 1.5f, arena.xMax - 1.5f);
            float ground = BossBeatKit.FindSolidGround(boss, want.x, Mathf.Max(want.y, boss.transform.position.y) + 1f);
            want.y = Mathf.Max(want.y, ground);
            if (arena.height > 1f) want.y = Mathf.Min(want.y, arena.yMax - 3f);
            Vector2 position = boss.transform.position;
            var gap = want - position;
            float need = gap.magnitude / Mathf.Max(Time.fixedDeltaTime * 2f, timeLeft - Time.fixedDeltaTime);
            float speed = Mathf.Clamp(Mathf.Max(need, gap.magnitude * 6f), 0f, Mathf.Max(SpecQuadChaseSpeed, Mathf.Min(need, SpecQuadChaseMaxSpeed)));
            boss.Context.SetScriptedVelocity(gap.sqrMagnitude > 0.0001f ? gap.normalized * Mathf.Min(speed, gap.magnitude / Time.fixedDeltaTime) : Vector2.zero);
        }
        #endregion
    }
}
