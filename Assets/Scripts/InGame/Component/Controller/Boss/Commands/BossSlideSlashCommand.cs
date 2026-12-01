using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle.Beat;
using InGame.Battle.Feel;
using InGame.Battle.Hazard;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// P1-03 3회 슬라이드 돌진 후 베기 ("SlideSlash"). 2 · 4 · 6박에 플레이어 쪽 8방향 중 하나로 길게 돌진(카운터 불가, 대시 · 점프로 피한다), 8박에 8방향 베기(카운터 가능).
    /// 2026/11/28 수정 명세: 돌진은 8방향, 거리는 SpecSlideDistance를 끝까지 간다. 가다가 바닥 · 천장에 닿으면 남은 거리를 가로로 간다.
    /// 또또 추가: 돌진할 좌표는 2박 전(첫 돌진은 0박, 다음은 앞 돌진이 나가는 박)에 그때 플레이어 자리로 굳히고 표시한다. 돌진 1박 전에 그 좌표 쪽 8방향으로 길을 깔고,
    /// 그 뒤로는 플레이어를 다시 겨누지 않는다.
    /// 한쪽 발판 · 박힌 낙하 기둥에 막히거나 갇히지 않는다(발판은 뚫고, 기둥은 통과 · 닿으면 터뜨린다). 방향은 1박 전에 굳히고 지나갈 길을 깐다.
    /// 2페이즈부터 마지막 베기에 잔상 참격이 남는다. 앞에 Sync 4를 둔다. Param 없음
    /// </summary>
    public class BossSlideSlashCommand : BossCommand
    {
        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            var context = boss.Context;
            var target = boss.Target;
            if (target == null) return;
            BossBeatKit.ShowTimeline(boss, ".d.d.d.X", 1);
            boss.StopMove();
            context.BeginScriptedMotion(0f);
            try
            {
                Vector2 aim = (Vector2)target.position + Vector2.up * 1.2f;
                for (int n = 1; n <= 3; n++)
                {
                    float slide = BossBeatKit.BeatTime(boss, n * 2);
                    float lockTime = slide - BeatSeconds;
                    //첫 돌진의 좌표는 지금(0박) 굳힌다. 다음 돌진들의 좌표는 앞 돌진이 나갈 때 굳혔다
                    if (n == 1)
                    {
                        aim = (Vector2)target.position + Vector2.up * 1.2f;
                        BossAreaWarning.SpawnFixed(aim, new Vector2(1.6f, 1.6f), slide, StageColorDash);
                    }
                    await Hold(boss, lockTime, cancellationToken);
                    float angle = BossBeatKit.Snap8(boss, aim);
                    BossQuadSlashCommand.Face(boss, angle);
                    var direction = BossBeatKit.DirectionOf(angle);
                    BossBeatKit.Telegraph(boss, slide, ThreatKind.Charge);
                    var warning = BossAreaWarning.Spawn(context, null, Vector2.zero, Vector2.one, 0f, slide, StageColorDash);
                    warning.SetPose(BossBeatKit.Center(boss) + direction * SpecSlideDistance * 0.5f, new Vector2(SpecSlideDistance + 1.5f, SpecSlideHitSize.y), angle);
                    await Hold(boss, slide, cancellationToken);
                    //다음 돌진의 좌표: 이 돌진이 나가는 순간의 플레이어 자리 (표시)
                    if (n < 3)
                    {
                        aim = (Vector2)target.position + Vector2.up * 1.2f;
                        BossAreaWarning.SpawnFixed(aim, new Vector2(1.6f, 1.6f), BossBeatKit.BeatTime(boss, (n + 1) * 2), StageColorDash);
                    }
                    bool hit = await Slide(boss, direction, slide + BeatSeconds * SpecSlideBeats, cancellationToken);
                    boss.Battle.Phrase.SetResult(n * 2 - 1, hit ? BossPhraseState.Result.Hit : BossPhraseState.Result.Dodged);
                }

                //8박 8방향 베기
                float strike = BossBeatKit.BeatTime(boss, 8);
                await Hold(boss, strike - BeatSeconds, cancellationToken);
                float slashAngle = BossBeatKit.Snap8(boss, target);
                BossQuadSlashCommand.Face(boss, slashAngle);
                BossBeatKit.Telegraph(boss, strike, ThreatKind.Melee);
                BossBeatKit.SlashShape(boss, slashAngle, SpecSlideSlashReach, SpecQuadBack, SpecQuadHeight, out var center, out var size);
                var area = BossAreaWarning.Spawn(context, null, Vector2.zero, Vector2.one, 0f, strike, StageColorCounter);
                area.SetPose(center, size, slashAngle);
                await Hold(boss, strike, cancellationToken);
                BossBeatKit.PassThroughPillars(boss, false);
                context.SetMovePhase(BossMovePhase.Strike, strike, strike + BeatSeconds * 0.5f, ThreatKind.Melee);
                var result = BossBeatKit.SlashDir(boss, slashAngle, SpecSlideSlashReach, SpecQuadBack, SpecQuadHeight, SpecSlideSlashPower, 0.5f, true, StageColorCounter);
                BossBeatKit.MarkTimeline(boss, 7, result);
                if (result != DamageResult.Countered) BossBeatKit.LeaveAfterimage(boss, slashAngle);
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
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader) => true;
        #endregion

        #region Private
        //그 자리에 멈춰 기다린다 (떠 있으면 떠 있는 채로)
        private static async UniTask Hold(ControllerBossAI boss, float until, CancellationToken cancellationToken)
        {
            while (Time.time < until)
            {
                boss.Context.SetScriptedVelocity(Vector2.zero);
                await UniTask.WaitForFixedUpdate(cancellationToken);
            }
        }

        //정한 방향으로 SpecSlideDistance를 간다. 바닥 · 천장에 막히면 남은 거리를 가로로. 결투장 끝 · 벽이면 멈춘다. 몸에 닿은 플레이어를 한 번 친다. 맞혔으면 true
        private static async UniTask<bool> Slide(ControllerBossAI boss, Vector2 direction, float endTime, CancellationToken cancellationToken)
        {
            var context = boss.Context;
            var arena = boss.Arena;
            float remaining = SpecSlideDistance;
            float facing = BossBeatKit.Facing(boss);
            bool horizontal = Mathf.Abs(direction.y) < 0.01f;
            bool checkedHit = false, hit = false;
            boss.Battle.PlaySound(BattleSynth.DrumKick, 0.8f, 1.3f);
            Vector2 last = boss.transform.position;
            float expectedStep = 0f;
            while (remaining > 0.05f && Time.time < endTime + 0.2f)
            {
                float timeLeft = Mathf.Max(Time.fixedDeltaTime, endTime - Time.time);
                float speed = Mathf.Min(SpecSlideMaxSpeed, remaining / timeLeft);
                BossBeatKit.PassThroughPillars(boss, true);
                BossBeatKit.SmashPillars(boss, 1.6f);
                if (direction.y < -0.01f) context.RequestDropThrough();
                context.SetScriptedVelocity(direction * speed);
                expectedStep = speed * Time.fixedDeltaTime;
                if (!checkedHit)
                {
                    float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
                    var result = BossBeatKit.HitBox(boss, BossBeatKit.Center(boss), SpecSlideHitSize, SpecSlidePower, 0.3f, false, angle);
                    if (result != null)
                    {
                        checkedHit = true;
                        hit = result == DamageResult.Hit;
                    }
                }
                boss.Battle.RequestSparks(boss.transform.position, StageColorDash, 2, Mathf.Atan2(-direction.y, -direction.x) * Mathf.Rad2Deg, 30f, 80f, 200f, 0.3f, 2.5f, true, 0f);
                await UniTask.WaitForFixedUpdate(cancellationToken);

                Vector2 now = boss.transform.position;
                var moved = now - last;
                last = now;
                remaining -= moved.magnitude;
                //바닥 · 천장에 막혔다: 남은 거리는 가로로
                if (!horizontal && Mathf.Abs(moved.y) < Mathf.Abs(direction.y) * expectedStep * 0.3f)
                {
                    float x = Mathf.Abs(direction.x) > 0.01f ? Mathf.Sign(direction.x) : facing;
                    direction = new Vector2(x, 0f);
                    horizontal = true;
                    continue;
                }
                //옆이 막혔거나 결투장 끝: 멈춘다
                bool atEdge = arena.width > 4f && ((direction.x > 0f && now.x > arena.xMax - 1.5f) || (direction.x < 0f && now.x < arena.xMin + 1.5f));
                if (atEdge || (horizontal && Mathf.Abs(moved.x) < expectedStep * 0.2f)) break;
            }
            context.SetScriptedVelocity(Vector2.zero);
            return hit;
        }
        #endregion
    }
}
