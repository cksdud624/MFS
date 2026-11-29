using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle;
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
            BossAreaWarning.SpawnFixed(aim, new Vector2(1.6f, 1.6f), strike, BattleStageView.ColGold);
            BossBeatKit.ShowTimeline(boss, "cccX", 1);
            BossBeatKit.Telegraph(boss, strike, BattleCues.ThreatKind.Melee);
            var area = BossAreaWarning.Spawn(boss.Context, null, Vector2.zero, Vector2.one, 0f, strike, BattleStageView.ColCounter);
            SetArea(boss, area, angle, 0.25f);
            try
            {
                for (int level = 1; level <= 3; level++)
                {
                    await BossBeatKit.Until(BossBeatKit.BeatTime(boss, level), cancellationToken);
                    //단계마다 범위가 커진다 (찍은 좌표 쪽 그대로)
                    SetArea(boss, area, angle, SpecChargeStageScale[level - 1]);
                    BossBeatKit.ChargeFx(boss, level, BattleStageView.ColGold);
                }
                await BossBeatKit.Until(strike, cancellationToken);
                boss.Context.SetMovePhase(BossMovePhase.Strike, strike, strike + BattleBeat.BeatSeconds * 0.5f, BattleCues.ThreatKind.Melee);
                var result = BossBeatKit.SlashDir(boss, angle, SpecChargeReach, SpecChargeBack, SpecChargeHeight, SpecChargePower, 0.6f, true, BattleStageView.ColGold);
                BossBeatKit.MarkTimeline(3, result);
                BattleFeel.Feel(0.04f, 14f);
                if (result != DamageResult.Countered) BossBeatKit.LeaveAfterimage(boss, Mathf.Round(angle / 45f) * 45f);
            }
            finally
            {
                BossBeatKit.HideTimeline();
            }
        }

        //찍은 좌표 쪽으로 돌린 베기 범위 예고 (scale = 차징 단계 크기)
        private static void SetArea(ControllerBossAI boss, BossAreaWarning area, float angle, float scale)
        {
            if (area == null) return;
            BossBeatKit.SlashShape(boss, angle, SpecChargeReach * scale, SpecChargeBack * scale, SpecChargeHeight * scale, out var center, out var size);
            area.SetPose(center, size, angle);
        }

        protected override bool Parse(BossParamReader reader) => true;
    }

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
                    BossBeatKit.Telegraph(boss, strike, BattleCues.ThreatKind.Melee);
                    var area = BossAreaWarning.Spawn(context, null, Vector2.zero, Vector2.one, 0f, strike, BattleStageView.ColCounter);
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
                    context.SetMovePhase(BossMovePhase.Strike, strike, strike + BattleBeat.BeatSeconds * 0.5f, BattleCues.ThreatKind.Melee);
                    var result = BossBeatKit.SlashDir(boss, angle, SpecQuadReach, SpecQuadBack, SpecQuadHeight, SpecQuadPower, 0.4f, true, BattleStageView.ColCounter);
                    BossBeatKit.MarkTimeline(n * 4 - 1, result);
                    if (result == DamageResult.Countered) return;
                    if (n == 4) BossBeatKit.LeaveAfterimage(boss, angle);
                }
            }
            finally
            {
                BossBeatKit.HideTimeline();
                BossBeatKit.PassThroughPillars(boss, false);
                context.EndScriptedMotion();
                //보스전이 끝나 결투자가 사라졌으면 멈출 몸이 없다
                if (boss != null) boss.StopMove();
            }
        }

        //플레이어 옆(SpecQuadStandOff, 지금 있는 쪽) · 같은 높이로 날아간다. 남은 시간 안에 반드시 닿도록 빨라진다. 결투장 안, 바닥 아래로는 가지 않는다
        private static void Chase(ControllerBossAI boss, Transform target, float timeLeft)
        {
            var arena = boss.Arena;
            float side = boss.transform.position.x >= target.position.x ? 1f : -1f;
            var want = new Vector2(target.position.x + side * SpecQuadStandOff, target.position.y);
            if (arena.width > 4f) want.x = Mathf.Clamp(want.x, arena.xMin + 1.5f, arena.xMax - 1.5f);
            float ground = BossBeatKit.FindSolidGround(want.x, Mathf.Max(want.y, boss.transform.position.y) + 1f);
            want.y = Mathf.Max(want.y, ground);
            if (arena.height > 1f) want.y = Mathf.Min(want.y, arena.yMax - 3f);
            Vector2 position = boss.transform.position;
            var gap = want - position;
            float need = gap.magnitude / Mathf.Max(Time.fixedDeltaTime * 2f, timeLeft - Time.fixedDeltaTime);
            float speed = Mathf.Clamp(Mathf.Max(need, gap.magnitude * 6f), 0f, Mathf.Max(SpecQuadChaseSpeed, Mathf.Min(need, SpecQuadChaseMaxSpeed)));
            boss.Context.SetScriptedVelocity(gap.sqrMagnitude > 0.0001f ? gap.normalized * Mathf.Min(speed, gap.magnitude / Time.fixedDeltaTime) : Vector2.zero);
        }

        //베는 방향으로 돌아선다 (바로 위 · 아래면 그대로)
        public static void Face(ControllerBossAI boss, float angle)
        {
            float x = Mathf.Cos(angle * Mathf.Deg2Rad);
            if (Mathf.Abs(x) < 0.1f) return;
            boss.Context.SetDirection(x > 0f ? Direction.Right : Direction.Left);
        }

        protected override bool Parse(BossParamReader reader) => true;
    }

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
                    float lockTime = slide - BattleBeat.BeatSeconds;
                    //첫 돌진의 좌표는 지금(0박) 굳힌다. 다음 돌진들의 좌표는 앞 돌진이 나갈 때 굳혔다
                    if (n == 1)
                    {
                        aim = (Vector2)target.position + Vector2.up * 1.2f;
                        BossAreaWarning.SpawnFixed(aim, new Vector2(1.6f, 1.6f), slide, BattleStageView.ColDash);
                    }
                    await Hold(boss, lockTime, cancellationToken);
                    float angle = BossBeatKit.Snap8(boss, aim);
                    BossQuadSlashCommand.Face(boss, angle);
                    var direction = BossBeatKit.DirectionOf(angle);
                    BossBeatKit.Telegraph(boss, slide, BattleCues.ThreatKind.Charge);
                    var warning = BossAreaWarning.Spawn(context, null, Vector2.zero, Vector2.one, 0f, slide, BattleStageView.ColDash);
                    warning.SetPose(BossBeatKit.Center(boss) + direction * SpecSlideDistance * 0.5f, new Vector2(SpecSlideDistance + 1.5f, SpecSlideHitSize.y), angle);
                    await Hold(boss, slide, cancellationToken);
                    //다음 돌진의 좌표: 이 돌진이 나가는 순간의 플레이어 자리 (표시)
                    if (n < 3)
                    {
                        aim = (Vector2)target.position + Vector2.up * 1.2f;
                        BossAreaWarning.SpawnFixed(aim, new Vector2(1.6f, 1.6f), BossBeatKit.BeatTime(boss, (n + 1) * 2), BattleStageView.ColDash);
                    }
                    bool hit = await Slide(boss, direction, slide + BattleBeat.BeatSeconds * SpecSlideBeats, cancellationToken);
                    BossPhraseState.SetResult(n * 2 - 1, hit ? BossPhraseState.Result.Hit : BossPhraseState.Result.Dodged);
                }

                //8박 8방향 베기
                float strike = BossBeatKit.BeatTime(boss, 8);
                await Hold(boss, strike - BattleBeat.BeatSeconds, cancellationToken);
                float slashAngle = BossBeatKit.Snap8(boss, target);
                BossQuadSlashCommand.Face(boss, slashAngle);
                BossBeatKit.Telegraph(boss, strike, BattleCues.ThreatKind.Melee);
                BossBeatKit.SlashShape(boss, slashAngle, SpecSlideSlashReach, SpecQuadBack, SpecQuadHeight, out var center, out var size);
                var area = BossAreaWarning.Spawn(context, null, Vector2.zero, Vector2.one, 0f, strike, BattleStageView.ColCounter);
                area.SetPose(center, size, slashAngle);
                await Hold(boss, strike, cancellationToken);
                BossBeatKit.PassThroughPillars(boss, false);
                context.SetMovePhase(BossMovePhase.Strike, strike, strike + BattleBeat.BeatSeconds * 0.5f, BattleCues.ThreatKind.Melee);
                var result = BossBeatKit.SlashDir(boss, slashAngle, SpecSlideSlashReach, SpecQuadBack, SpecQuadHeight, SpecSlideSlashPower, 0.5f, true, BattleStageView.ColCounter);
                BossBeatKit.MarkTimeline(7, result);
                if (result != DamageResult.Countered) BossBeatKit.LeaveAfterimage(boss, slashAngle);
            }
            finally
            {
                BossBeatKit.HideTimeline();
                BossBeatKit.PassThroughPillars(boss, false);
                context.EndScriptedMotion();
                //보스전이 끝나 결투자가 사라졌으면 멈출 몸이 없다
                if (boss != null) boss.StopMove();
            }
        }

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
            BattleSfx.Play(BattleSynth.DrumKick, 0.8f, 1.3f);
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
                BattleStageView.Sparks(boss.transform.position, BattleStageView.ColDash, 2, Mathf.Atan2(-direction.y, -direction.x) * Mathf.Rad2Deg, 30f, 80f, 200f, 0.3f, 2.5f, true, 0f);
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

        protected override bool Parse(BossParamReader reader) => true;
    }

    /// <summary>
    /// P1-04 공중 도약 · 부유 낙뢰 후 내려찍기 ("SkyStrike"), P2-03 회전 레이저 추가 ("SkyStrike Laser").
    ///  1. 0박에 플레이어 머리 위로 뛰어올라, 머리 위를 따라다니며 떠 있는다 (레이저를 쏘는 동안은 제자리). 떠 있는 동안 무적
    ///  2. (Laser) 2박에 플레이어 쪽으로 레이저 첫 방향을 정하고, 4박에 쏜다: 시계 한 바퀴 → 잠깐 멈춤 → 반시계 한 바퀴
    ///  3. 낙뢰: 1박마다 16번, 그 박에 플레이어가 있던 자리(예고 SpecLightningLeadBeats 전)에 위에서 떨어진다
    ///  4. 낙뢰가 끝나면 무적이 풀리고 다음 마디에 검을 차징한다. 2박에 플레이어 자리를 한 번 정하고, 정확한 4박에 그 자리로 내려찍는다 (카운터 가능, 압도적 범위).
    ///     내리꽂는 길의 한쪽 발판은 뚫고, 박힌 낙하 기둥은 바로 터뜨려 정한 자리(단단한 땅)를 정확히 친다
    /// 앞에 Sync 4를 둔다. Param1 = None · Laser
    /// </summary>
    public class BossSkyStrikeCommand : BossCommand
    {
        private bool _laser;

        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            var context = boss.Context;
            var target = boss.Target;
            var player = boss.Brain != null ? boss.Brain.PlayerContext : null;
            if (target == null) return;
            boss.StopMove();
            boss.FaceTarget();
            float groundY = boss.transform.position.y;
            var hover = Overhead(boss, target, groundY);
            context.BeginScriptedMotion(0f);
            context.SetInvincible(true);
            bool invincible = true;
            try
            {
                //1. 떠오른다 (1박)
                float riseEnd = BossBeatKit.BeatTime(boss, 1);
                BattleSfx.Play(BattleSynth.SfxGate, 0.6f, 1.2f);
                while (Time.time < riseEnd)
                {
                    hover = Overhead(boss, target, groundY);
                    Hold(boss, hover, riseEnd - Time.time);
                    await UniTask.WaitForFixedUpdate(cancellationToken);
                }

                double beat = 1;
                //2. 회전 레이저 (2페이즈)
                if (_laser && player != null)
                {
                    float aimTime = BossBeatKit.BeatTime(boss, 2);
                    while (Time.time < aimTime)
                    {
                        Hold(boss, hover, 0.2f);
                        await UniTask.WaitForFixedUpdate(cancellationToken);
                    }
                    Vector2 from = (Vector2)boss.transform.position + context.ColliderOffset;
                    Vector2 toPlayer = (Vector2)target.position + player.ColliderOffset - from;
                    float angle = Mathf.Atan2(toPlayer.y, toPlayer.x) * Mathf.Rad2Deg;
                    float sweep = SpecLaserSweepBeats * BattleBeat.BeatSeconds;
                    float gap = SpecLaserGapBeats * BattleBeat.BeatSeconds;
                    var laser = BossSweepLaser.Spawn(boss.GameContext, context, boss.transform, context.ColliderOffset, player, target, angle, BossBeatKit.BeatTime(boss, 4), sweep, gap);
                    BattleSfx.Play(BattleSynth.SfxGate, 0.7f, 0.8f);
                    while (Time.time < laser.EndTime)
                    {
                        Hold(boss, hover, 0.2f);
                        await UniTask.WaitForFixedUpdate(cancellationToken);
                    }
                    beat = System.Math.Ceiling(BossBeatClock.Now(boss) - BossBeatClock.GetPatternOrigin(boss) - 1e-6);
                }

                //3. 낙뢰 16박 (그 박의 SpecLightningLeadBeats 전 플레이어 자리에 예고)
                for (int k = 1; k <= SpecLightningCount; k++)
                {
                    float strike = BossBeatKit.BeatTime(boss, beat + k);
                    float spawn = strike - SpecLightningLeadBeats * BattleBeat.BeatSeconds;
                    while (Time.time < spawn)
                    {
                        Follow(boss, target, groundY);
                        await UniTask.WaitForFixedUpdate(cancellationToken);
                    }
                    Lightning(boss, target, strike);
                }
                float lastStrike = BossBeatKit.BeatTime(boss, beat + SpecLightningCount);
                while (Time.time < lastStrike)
                {
                    Follow(boss, target, groundY);
                    await UniTask.WaitForFixedUpdate(cancellationToken);
                }

                //4. 무적 해제 → 다음 마디: 차징, 2박에 자리를 정하고 4박에 내려찍기
                context.SetInvincible(false);
                invincible = false;
                double origin = System.Math.Ceiling((BossBeatClock.Now(boss) + 0.5) / 4.0 - 1e-6) * 4.0;
                float lockTime = BossBeatClock.TimeOf(boss, origin + 2);
                float diveStart = BossBeatClock.TimeOf(boss, origin + 3);
                float impact = BossBeatClock.TimeOf(boss, origin + 4);
                float firstBeat = BossBeatClock.TimeOf(boss, origin + 1);
                BossPhraseState.Begin(boss.transform, "cccX", false, firstBeat, firstBeat, BattleBeat.BeatSeconds, false);
                BossBeatKit.Telegraph(boss, impact, BattleCues.ThreatKind.Melee);
                int level = 0;
                while (Time.time < lockTime)
                {
                    Follow(boss, target, groundY);
                    boss.FaceTarget();
                    for (; level < 3 && Time.time >= BossBeatClock.TimeOf(boss, origin + level + 1); level++) BossBeatKit.ChargeFx(boss, level + 1, BattleStageView.ColGold);
                    await UniTask.WaitForFixedUpdate(cancellationToken);
                }
                hover = boss.transform.position;
                float landX = Mathf.Clamp(target.position.x, boss.Arena.xMin + 1f, boss.Arena.xMax - 1f);
                float floorY = BossBeatKit.FindSolidGround(landX, boss.transform.position.y);
                BossAreaWarning.SpawnFixed(new Vector2(landX, floorY + SpecDiveHeight * 0.5f), new Vector2(SpecDiveWidth, SpecDiveHeight), impact, BattleStageView.ColCounter);
                while (Time.time < diveStart)
                {
                    for (; level < 3 && Time.time >= BossBeatClock.TimeOf(boss, origin + level + 1); level++) BossBeatKit.ChargeFx(boss, level + 1, BattleStageView.ColGold);
                    Hold(boss, hover, 0.2f);
                    await UniTask.WaitForFixedUpdate(cancellationToken);
                }
                //내리꽂는다 (점점 빨라지며 정확히 4박에 닿는다)
                Vector2 start = boss.transform.position;
                var land = new Vector2(landX, floorY);
                float duration = Mathf.Max(0.05f, impact - Time.time);
                float begin = Time.time;
                while (Time.time < impact)
                {
                    //길의 한쪽 발판은 뚫고, 박힌 낙하 기둥은 터뜨린다
                    context.RequestDropThrough();
                    BossBeatKit.SmashPillars(boss, 1.6f);
                    float p = Mathf.Clamp01((Time.time + Time.fixedDeltaTime - begin) / duration);
                    var next = Vector2.Lerp(start, land, p * p);
                    context.SetScriptedVelocity((next - (Vector2)boss.transform.position) / Time.fixedDeltaTime);
                    await UniTask.WaitForFixedUpdate(cancellationToken);
                }
                context.SetScriptedVelocity(Vector2.zero);
                context.EndScriptedMotion();
                context.SetMovePhase(BossMovePhase.Strike, impact, impact + BattleBeat.BeatSeconds * 0.5f, BattleCues.ThreatKind.Melee);
                var result = BossBeatKit.HitBox(boss, new Vector2(landX, floorY + SpecDiveHeight * 0.5f), new Vector2(SpecDiveWidth, SpecDiveHeight), SpecDivePower, 0.6f, true);
                BossBeatKit.MarkTimeline(3, result);
                BattleSfx.Play(BattleSynth.DrumCrash, 0.9f, 0.8f);
                BattleFeel.Feel(0.05f, 18f);
                BattleStageView.HLine(new Vector3(landX, floorY, 0f), BattleStageView.ColGold, 0.5f, SpecDiveWidth * 0.5f, 0.3f, 4f);
            }
            finally
            {
                BossBeatKit.HideTimeline();
                //떠 있는 동안 끊기는 일은 없다(무적). 끊겼으면 무적은 그 상태(페이즈 전환 등)가 정한다
                if (invincible && !cancellationToken.IsCancellationRequested) context.SetInvincible(false);
                context.EndScriptedMotion();
            }
        }

        //플레이어 머리 위 (플레이어 아래 단단한 땅에서 SpecSkyHeight, 결투장 안)
        private static Vector2 Overhead(ControllerBossAI boss, Transform target, float fallbackGround)
        {
            var arena = boss.Arena;
            float x = arena.width > 4f ? Mathf.Clamp(target.position.x, arena.xMin + 2f, arena.xMax - 2f) : target.position.x;
            float ground = BossBeatKit.FindSolidGround(x, target.position.y + 1f);
            if (float.IsNaN(ground) || float.IsInfinity(ground)) ground = fallbackGround;
            float y = Mathf.Max(ground, target.position.y) + SpecSkyHeight;
            if (arena.height > 1f) y = Mathf.Min(y, arena.yMax - 2f);
            return new Vector2(x, y);
        }

        //플레이어 머리 위를 따라다닌다 (SpecSkyFollowSpeed까지)
        private static void Follow(ControllerBossAI boss, Transform target, float fallbackGround)
        {
            var hover = Overhead(boss, target, fallbackGround);
            Vector2 position = boss.transform.position;
            var velocity = (hover - position) * 4f;
            boss.Context.SetScriptedVelocity(Vector2.ClampMagnitude(velocity, SpecSkyFollowSpeed));
            boss.FaceTarget();
        }

        //떠 있는 자리를 지킨다
        private static void Hold(ControllerBossAI boss, Vector2 hover, float timeLeft)
        {
            Vector2 position = boss.transform.position;
            var velocity = (hover - position) / Mathf.Max(Time.fixedDeltaTime, timeLeft);
            boss.Context.SetScriptedVelocity(Vector2.ClampMagnitude(velocity, BossAirMaxSpeedX));
        }

        //위에서 떨어지는 낙뢰 (플레이어가 지금 있는 자리)
        private static void Lightning(ControllerBossAI boss, Transform target, float strikeTime)
        {
            float x = target.position.x;
            var arena = boss.Arena;
            if (arena.width > 1f) x = Mathf.Clamp(x, arena.xMin + 0.5f, arena.xMax - 0.5f);
            float floorY = BossAirMotion.FindFloor(x, target.position.y);
            float ceilingY = BossAirMotion.GetCeiling(boss, floorY, x);
            BossSpike.Spawn(boss.GameContext, boss.Context, x, BossMapColumnWidth * 0.5f, ceilingY, ceilingY - floorY, false, strikeTime, SpecLightningPower);
        }

        protected override bool Parse(BossParamReader reader)
        {
            if (!reader.ReadText(1, "Mode", out string mode)) return false;
            if (mode != "None" && mode != "Laser") return reader.Error($"Mode must be None or Laser (was '{mode}').");
            _laser = mode == "Laser";
            return true;
        }
    }

    /// <summary>
    /// P1-05 제자리 연속 회전 베기 후 카운터 어택 ("SpinCounter"). 다른 패턴이 끝난 뒤 가끔(BossFollowUpChance) 이어지는 후속 공격.
    /// 0 ~ 3박: 제자리에서 전기톱 · 분쇄기처럼 도는 회전 베기. 넓은 범위(SpecSpinRadius) 안에 있으면 SpecGrinderTickBeats마다 박히듯 계속 깎인다
    /// (대시 무적이면 안 깎인다. 회전 베기 판정은 레이저와 같아 카운터할 수 없다: 카운터 자세는 풀리고 그대로 깎인다).
    /// 3박부터 카운터 어택을 준비해 정확한 4박에 넓게 휘두른다 (누른 시각이 맞으면 크래시, 아니면 튕김. 가만히 범위 안이면 맞는다). 앞에 Sync 4를 둔다. Param 없음
    /// </summary>
    public class BossSpinCounterCommand : BossCommand
    {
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
                float tick = SpecGrinderTickBeats * BattleBeat.BeatSeconds;
                float nextTick = BossBeatKit.BeatTime(boss, 0);
                int step = 0;
                while (Time.time < spinEnd)
                {
                    if (Time.time >= nextTick)
                    {
                        nextTick += tick;
                        Vector2 center = (Vector2)boss.transform.position + Vector2.up * SpecSpinHeight * 0.5f;
                        BattleStageView.Rays(center, BossMapLaserColor, 6, 0.6f, SpecSpinRadius, 0.12f, 3f, step * 23f);
                        if (step % 2 == 0) BattleSfx.Play(BattleSynth.AtkMech, 0.35f, 1.6f + (step % 4) * 0.05f);
                        step++;
                        if (player != null && target != null && !player.IsDead && InZone(boss, target))
                        {
                            //회전 베기 판정은 레이저와 같아 카운터할 수 없다 (2026/11/28 명세서 P1-05). 카운터 어택(4박)은 카운터 조건을 채우면 받아칠 수 있다
                            if (player.IsCountering) player.SetCountering(false);
                            if (!player.IsDashing && !player.IsInvincible)
                            {
                                player.ApplyDirectDamage(SpecGrinderTickDamage);
                                BattleStageView.Sparks((Vector2)target.position + player.ColliderOffset, BattleStageView.ColHurt, 4, 90f, 360f, 120f, 300f, 0.2f, 2f, true);
                            }
                        }
                    }
                    await UniTask.WaitForFixedUpdate(cancellationToken);
                }
                //카운터 어택 준비 → 4박
                context.SetCounterAttackTime(swing);
                BossBeatKit.Telegraph(boss, swing, BattleCues.ThreatKind.Counter);
                BossAreaWarning.Spawn(context, boss.transform, new Vector2(0f, SpecSpinHeight * 0.5f), new Vector2(SpecCounterRadius * 2f, SpecSpinHeight), swing, swing, BattleStageView.ColStance);
                BossBeatKit.ChargeFx(boss, 3, BattleStageView.ColStance);
                await BossBeatKit.Until(swing, cancellationToken);
                BossBeatKit.CounterSwing(boss, SpecCounterRadius, SpecSpinHeight, BattleStageView.ColStance);
                BattleFeel.Feel(0.04f, 14f);
            }
            finally
            {
                context.SetCounterAttackTime(-1f);
                BossBeatKit.HideTimeline();
            }
        }

        private static bool InZone(ControllerBossAI boss, Transform target)
        {
            Vector2 feet = boss.transform.position;
            return Mathf.Abs(target.position.x - feet.x) <= SpecSpinRadius && target.position.y >= feet.y - 1f && target.position.y - feet.y <= SpecSpinHeight;
        }

        protected override bool Parse(BossParamReader reader) => true;
    }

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
            BossBeatKit.Telegraph(boss, swing, BattleCues.ThreatKind.Counter);
            BossAreaWarning.Spawn(context, boss.transform, new Vector2(0f, SpecCounterChargeHeight * 0.5f), new Vector2(SpecCounterChargeRadius * 2f, SpecCounterChargeHeight), swing, swing, BattleStageView.ColStance);
            try
            {
                for (int level = 1; level <= 3; level++)
                {
                    await BossBeatKit.Until(BossBeatKit.BeatTime(boss, level), cancellationToken);
                    BossBeatKit.ChargeFx(boss, level, BattleStageView.ColStance);
                }
                await BossBeatKit.Until(swing, cancellationToken);
                BossBeatKit.CounterSwing(boss, SpecCounterChargeRadius, SpecCounterChargeHeight, BattleStageView.ColStance);
                BattleFeel.Feel(0.05f, 16f);
            }
            finally
            {
                context.SetCounterAttackTime(-1f);
                BossBeatKit.HideTimeline();
            }
        }

        protected override bool Parse(BossParamReader reader) => true;
    }

    /// <summary>
    /// P2-02 천장 · 바닥 압축과 데미지 기둥 ("CompressCycles"). 앞 줄의 Squeeze Both가 압축을 시작한 뒤 결투자가 맵 구석으로 간다.
    ///  · 한 사이클 = 다음 마디 0박부터 2 · 4 · 6 · 8 · 10박에 데미지 기둥 5회 (위 · 아래 무작위, 결투자 쪽 끝에서 반대쪽으로). 발사 SpecCompressLeadBeats 전부터 지나갈 줄이 깜빡인다
    ///  · 사이클을 SpecCompressCycles(3)번, 사이클마다 왼쪽 · 오른쪽을 바꾼다. 옮겨 갈 때는 플레이어를 가로질러 지나간다 (그동안 무적, 맞히지 않는다)
    ///  · 원근 연출: 첫 사이클 뒤에는 플레이어 뒤를 지나가듯 작고 어둡게(뒤로 그림), 마지막 사이클 전에는 앞을 지나가듯 크게(앞으로 그림) 지나간다
    /// 앞에 Sync 4와 Squeeze Both(유지 박은 사이클을 다 덮게)를 둔다. Param 없음
    /// </summary>
    public class BossCompressCyclesCommand : BossCommand
    {
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            var context = boss.Context;
            var arena = boss.Arena;
            var target = boss.Target;
            if (arena.width <= 4f || target == null) return;
            var renderers = boss.GetComponentsInChildren<SpriteRenderer>();
            var scales = new Vector3[renderers.Length];
            var orders = new int[renderers.Length];
            var colors = new Color[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                scales[i] = renderers[i].transform.localScale;
                orders[i] = renderers[i].sortingOrder;
                colors[i] = renderers[i].color;
            }
            float side = boss.transform.position.x >= arena.center.x ? 1f : -1f;
            boss.StopMove();
            context.BeginScriptedMotion(0f);
            bool invincible = false;
            try
            {
                for (int cycle = 0; cycle < SpecCompressCycles; cycle++)
                {
                    var corner = Corner(boss, side);
                    if (cycle == 0)
                    {
                        await Fly(boss, corner, SpecCompressFirstMoveBeats * BattleBeat.BeatSeconds, null, cancellationToken);
                    }
                    else
                    {
                        //플레이어를 가로질러 반대쪽 구석으로 (원근: 첫 번째는 뒤로 작게, 마지막은 앞으로 크게)
                        bool front = cycle == SpecCompressCycles - 1;
                        context.SetInvincible(true);
                        invincible = true;
                        float peak = front ? SpecCompressFrontScale : SpecCompressBackScale;
                        int order = front ? SpecCompressSortOffset : -SpecCompressSortOffset;
                        float dim = front ? 1f : 0.55f;
                        await Fly(boss, corner, SpecCompressTravelBeats * BattleBeat.BeatSeconds, t =>
                        {
                            float k = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI);
                            for (int i = 0; i < renderers.Length; i++)
                            {
                                if (renderers[i] == null) continue;
                                renderers[i].transform.localScale = scales[i] * Mathf.Lerp(1f, peak, k);
                                renderers[i].sortingOrder = orders[i] + (k > 0.05f ? order : 0);
                                var c = colors[i];
                                renderers[i].color = new Color(c.r * Mathf.Lerp(1f, dim, k), c.g * Mathf.Lerp(1f, dim, k), c.b * Mathf.Lerp(1f, dim, k), c.a);
                            }
                        }, cancellationToken);
                        Restore(renderers, scales, orders, colors);
                        context.SetInvincible(false);
                        invincible = false;
                    }
                    boss.FaceTarget();

                    //사이클: 다음 마디 0박부터 2 · 4 · 6 · 8 · 10박
                    double origin = System.Math.Ceiling(BossBeatClock.Now(boss) / 4.0 - 1e-6) * 4.0;
                    for (int shot = 1; shot <= SpecCompressShots; shot++)
                    {
                        float arm = BossBeatClock.TimeOf(boss, origin + shot * 2);
                        float spawn = arm - SpecCompressLeadBeats * BattleBeat.BeatSeconds;
                        while (Time.time < spawn)
                        {
                            Hover(boss, corner);
                            await UniTask.WaitForFixedUpdate(cancellationToken);
                        }
                        Shoot(boss, side, arm);
                    }
                    float last = BossBeatClock.TimeOf(boss, origin + SpecCompressShots * 2);
                    while (Time.time < last)
                    {
                        Hover(boss, corner);
                        await UniTask.WaitForFixedUpdate(cancellationToken);
                    }
                    side = -side;
                }
            }
            finally
            {
                Restore(renderers, scales, orders, colors);
                if (invincible && !cancellationToken.IsCancellationRequested) context.SetInvincible(false);
                context.EndScriptedMotion();
            }
        }

        //그쪽 구석 (압축된 바닥 위 떠 있는 자리)
        private static Vector2 Corner(ControllerBossAI boss, float side)
        {
            var arena = boss.Arena;
            float x = side > 0f ? arena.xMax - BossPerchEdgeMargin : arena.xMin + BossPerchEdgeMargin;
            //압축된 바닥 위 (압축이 다 된 높이 기준)
            CompressedSpace(boss, x, out float floor, out _);
            return new Vector2(x, floor + SpecCompressHover);
        }

        private static void Hover(ControllerBossAI boss, Vector2 at)
        {
            Vector2 position = boss.transform.position;
            boss.Context.SetScriptedVelocity(Vector2.ClampMagnitude((at - position) * 4f, BossAirMaxSpeedX));
        }

        //정한 시간에 그 자리로 날아간다 (progress: 0 ~ 1)
        private static async UniTask Fly(ControllerBossAI boss, Vector2 to, float duration, System.Action<float> progress, CancellationToken cancellationToken)
        {
            Vector2 from = boss.transform.position;
            float begin = Time.time;
            duration = Mathf.Max(0.05f, duration);
            while (Time.time < begin + duration)
            {
                float t = (Time.time + Time.fixedDeltaTime - begin) / duration;
                float eased = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
                var next = Vector2.Lerp(from, to, eased);
                boss.Context.SetScriptedVelocity((next - (Vector2)boss.transform.position) / Time.fixedDeltaTime);
                progress?.Invoke(t);
                await UniTask.WaitForFixedUpdate(cancellationToken);
            }
            boss.Context.SetScriptedVelocity(Vector2.zero);
            progress?.Invoke(1f);
        }

        private static void Restore(SpriteRenderer[] renderers, Vector3[] scales, int[] orders, Color[] colors)
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                renderers[i].transform.localScale = scales[i];
                renderers[i].sortingOrder = orders[i];
                renderers[i].color = colors[i];
            }
        }

        //데미지 기둥 한 번: 결투자 쪽 끝에서 반대쪽으로 (위 · 아래 무작위). 지나갈 줄을 발사 전까지 깜빡인다
        private static void Shoot(ControllerBossAI boss, float side, float armTime)
        {
            var arena = boss.Arena;
            var target = boss.Target;
            bool top = Random.value < 0.5f;
            //압축이 다 된 공간 안에서만 (또또또 추가: 기둥이 압축된 천장 · 바닥에 겹쳐 묻히면 피하기 쉬워진다)
            float x = target.position.x;
            CompressedSpace(boss, x, out float floorY, out float ceilingY);
            float topLength = ceilingY - (floorY + BossSweepCeilingGap);
            if (top && topLength < 0.5f) top = false;
            float height = top ? topLength : BossSweepFloorHeight;
            float centerY = top ? ceilingY - height * 0.5f : floorY + height * 0.5f;
            float startX = side > 0f ? arena.xMax - BossSweepWidth * 0.5f : arena.xMin + BossSweepWidth * 0.5f;
            BossWallHazard.Spawn(boss.GameContext, boss.Context, new Vector2(startX, centerY), new Vector2(BossSweepWidth, height), -side * BossSweepSpeed, armTime, arena, false, BossSweepPower);
            BossAreaWarning.SpawnFixed(new Vector2(arena.center.x, centerY), new Vector2(arena.width, height), armTime, top ? BattleStageView.ColCounter : BattleStageView.ColJump);
            BattleSfx.Play(BattleSynth.DrumTom, 0.5f, top ? 1.3f : 0.9f);
        }

        //압축이 다 됐을 때의 바닥 윗면 · 천장 아랫면 (Squeeze Both: 바닥이 BossSqueezeBothFloor 오르고, 천장은 그 위 BossSqueezeCeilingRoom만 남기고 내려온다)
        private static void CompressedSpace(ControllerBossAI boss, float x, out float floor, out float ceiling)
        {
            //2026/11/29 : 실제로 좁혀진 공간(Squeeze가 만든 바닥 · 천장 덩어리)을 그대로 쓴다. 예전에는 플레이어 발밑을 위에서부터 다시 찾아서,
            //플레이어가 높은 발판 · 계단 밑에 있으면 그 윗면을 바닥으로 잡아 기둥이 좁혀진 공간 밖(위)에서 나왔다
            if (BossSqueezeCommand.IsSqueezed && BossSqueezeCommand.SqueezedCeilingBottom > BossSqueezeCommand.SqueezedFloorTop)
            {
                floor = BossSqueezeCommand.SqueezedFloorTop;
                ceiling = BossSqueezeCommand.SqueezedCeilingBottom;
                return;
            }
            var arena = boss.Arena;
            float baseFloor = BossBeatKit.FindSolidGround(x, arena.yMax - 0.5f);
            float baseCeiling = BossAirMotion.GetCeiling(boss, baseFloor);
            floor = baseFloor + BossSqueezeBothFloor;
            ceiling = Mathf.Min(baseCeiling, floor + BossSqueezeCeilingRoom);
        }

        protected override bool Parse(BossParamReader reader) => true;
    }
}
