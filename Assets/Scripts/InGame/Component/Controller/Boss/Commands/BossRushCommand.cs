using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Rush : 결투장 끝에서 끝까지 정한 번수만큼 왕복 돌진한다 (거대 패턴 2막: 결투장을 가로지르는 동작).
    /// 2026/11/28 피드백: 돌진마다 플레이어를 다시 겨누지 않는다. 방향은 정해져 있고(첫 돌진 = 앞 줄 Windup이 굳힌 방향), 끝에 닿으면 돌아서서 반대쪽 끝으로 간다.
    /// 그래서 플레이어는 돌진 길을 보고 대시로 꿰뚫거나 비켜서 피한다.
    /// 박힌 떨어지는 기둥은 들이받아 부수고 그 자리에서 바로 터뜨린다 (돌진이 기둥에 막혀 멈추지 않는다). 결투장 벽 · 계단에서는 멈춘다.
    /// 첫 돌진은 앞 줄의 Windup이 예고하므로 바로 나간다. 다음 돌진부터는 Param2 박만큼 돌아선 채로 예고한다 (반박 격자에 맞춰 정박에 나간다).
    /// 몸으로 치는 동작이라 카운터 자세로 막을 수 없다 (닿으면 자세가 풀리고 맞는다). 대시 무적으로 꿰뚫고 지나가며 피한다. 한 번 돌진에 한 번만 맞는다.
    /// 맞혔는지는 갈림길(Branch)이 읽는다.
    /// Param1 = 번수, Param2 = 다음 돌진 예고(박)
    /// </summary>
    public class BossRushCommand : BossCommand
    {
        #region Fields
        private float _passes;
        private float _gapBeats;
        private static readonly Collider2D[] Overlaps = new Collider2D[8];
        #endregion

        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            var context = boss.Context;
            int passes = Mathf.Max(1, Mathf.RoundToInt(_passes));
            context.ClearAttackHit();
            //첫 방향: 앞 줄 Windup이 예고를 시작할 때 굳힌 방향 (바라보는 쪽)
            float direction = context.Direction == Direction.Right ? 1f : -1f;
            try
            {
                for (int pass = 0; pass < passes; pass++)
                {
                    //이미 그쪽 끝에 붙어 있으면 반대쪽으로
                    if (RoomAhead(boss, direction) < 1f) direction = -direction;
                    if (pass > 0) await Windup(boss, direction, _gapBeats, cancellationToken);
                    await Dash(boss, direction, cancellationToken);
                    direction = -direction;
                }
            }
            finally
            {
                context.EndScriptedMotion();
                boss.StopMove();
            }
        }
        #endregion

        #region Private
        //그 방향 끝(결투장 끝에서 BossRushEdgeMargin 안쪽)까지 남은 거리
        private static float RoomAhead(ControllerBossAI boss, float direction)
        {
            var arena = boss.Arena;
            if (arena.width <= BossRushEdgeMargin * 2f) return 0f;
            float x = boss.transform.position.x;
            return direction > 0f ? arena.xMax - BossRushEdgeMargin - x : x - (arena.xMin + BossRushEdgeMargin);
        }

        //다음 돌진 예고: 돌진할 쪽으로 돌아서서(플레이어를 따라 돌지 않는다) 반박 격자에 맞춰 박만큼 몸에 예고를 채운다
        private static async UniTask Windup(ControllerBossAI boss, float direction, float beats, CancellationToken cancellationToken)
        {
            var context = boss.Context;
            boss.StopMove();
            Face(boss, direction);
            double start = System.Math.Ceiling(BattleBeat.Now * 2.0 - 1e-6) / 2.0;
            float strikeTime = BattleBeat.TimeOf(start + beats);
            BattleCues.SetThreat(boss.transform, strikeTime, BattleCues.ThreatKind.Charge);
            context.SetMovePhase(BossMovePhase.Windup, Time.time, strikeTime, BattleCues.ThreatKind.Charge);
            while (Time.time < strikeTime) await UniTask.WaitForFixedUpdate(cancellationToken);
        }

        //그 방향 끝까지 내달린다. 앞을 막은 박힌 기둥은 부수고 터뜨린다
        private static async UniTask Dash(ControllerBossAI boss, float direction, CancellationToken cancellationToken)
        {
            var context = boss.Context;
            if (RoomAhead(boss, direction) < 1f) return;
            var arena = boss.Arena;
            float endX = direction > 0f ? arena.xMax - BossRushEdgeMargin : arena.xMin + BossRushEdgeMargin;

            Face(boss, direction);
            context.SetMovePhase(BossMovePhase.Strike, Time.time, Time.time + BattleBeat.BeatSeconds * 0.5f, BattleCues.ThreatKind.Charge);
            BattleSfx.Play(BattleSynth.DrumKick, 0.8f, 1.2f);
            context.BeginScriptedMotion(Gravity);
            bool checkedHit = false;
            float elapsed = 0f;
            int step = 0;
            while (elapsed < BossRushMaxSeconds)
            {
                float x = boss.transform.position.x;
                if ((endX - x) * direction <= 0f) break;
                SmashPillars(boss, direction);
                if (boss.IsWallAhead(direction) && !IsPillarAhead(boss, direction)) break;
                context.SetScriptedVelocity(new Vector2(direction * BossRushSpeed, 0f));
                if (!checkedHit) checkedHit = TryHit(boss);
                //지나간 자리에 흙먼지
                if (step++ % 3 == 0)
                    BattleStageView.Sparks(boss.transform.position, BattleStageView.ColDash, 2, direction > 0f ? 180f : 0f, 30f, 80f, 200f, 0.3f, 2.5f, true, 0f);
                await UniTask.WaitForFixedUpdate(cancellationToken);
                elapsed += Time.fixedDeltaTime;
            }
            //멈춰 선다 (미끄러지지 않게)
            context.SetScriptedVelocity(Vector2.zero);
            context.EndScriptedMotion();
            boss.StopMove();
            BattleStageView.HLine(boss.transform.position, BattleStageView.ColDash, 0.4f, 1.6f, 0.25f, 3f);
        }

        //바로 앞(몸 폭 + BossRushSmashReach)에 박힌 기둥이 있으면 부수고 터뜨린다
        private static void SmashPillars(ControllerBossAI boss, float direction)
        {
            float x = boss.transform.position.x;
            for (int i = BossFallingPillar.Active.Count - 1; i >= 0; i--)
            {
                var pillar = BossFallingPillar.Active[i];
                if (pillar == null || !pillar.IsStanding) continue;
                float ahead = (pillar.X - x) * direction;
                if (ahead < -FallingPillarWidth * 0.5f || ahead > FallingPillarWidth * 0.5f + BossRushSmashReach) continue;
                pillar.Detonate();
                BattleFeel.Feel(0.05f, 18f);
            }
        }

        private static bool IsPillarAhead(ControllerBossAI boss, float direction)
        {
            float x = boss.transform.position.x;
            foreach (var pillar in BossFallingPillar.Active)
            {
                if (pillar == null || !pillar.IsStanding) continue;
                float ahead = (pillar.X - x) * direction;
                if (ahead > -FallingPillarWidth * 0.5f && ahead < FallingPillarWidth * 0.5f + BossRushSmashReach) return true;
            }
            return false;
        }

        //돌진하는 쪽을 본다 (플레이어 쪽이 아니라)
        private static void Face(ControllerBossAI boss, float direction)
        {
            boss.Context.SetDirection(direction > 0f ? Direction.Right : Direction.Left);
        }

        //몸에 닿은 플레이어를 친다. 닿아서 판정을 냈으면(맞음 · 대시로 피함 모두) true: 한 번 돌진에 한 번만 본다
        private static bool TryHit(ControllerBossAI boss)
        {
            var context = boss.Context;
            var gameContext = boss.GameContext;
            if (gameContext == null) return false;
            Vector2 center = (Vector2)boss.transform.position + context.ColliderOffset;
            //작업 도구 판정 보기 (2026/11/30): 에디터 · 개발용 빌드에서 켜져 있을 때만 기록한다
            HitShapeLog.Box(center, BossRushHitSize, 0f, "돌진");
            int count = Physics2D.OverlapBoxNonAlloc(center, BossRushHitSize, 0f, Overlaps);
            for (int i = 0; i < count; i++)
            {
                var other = Overlaps[i];
                if (other == null || !gameContext.TryGetHurtBoxOwner(other, out var target)) continue;
                if (target == context || target.IsDead || !context.IsHostileTo(target)) continue;
                if (target.IsCountering) target.SetCountering(false);
                var side = context.ResolveAttackerSide(center, other.bounds.center);
                target.SetIncomingAttacker(center);
                var result = target.RequestDamage(side, new InGame.Context.AttackHit(AttackType.Machine, BossRushPower, BossRushStagger, false));
                context.NotifyAttackLanded(target, result, other.bounds.center);
                if (result == DamageResult.Hit) context.ReportAttackHit();
                return true;
            }
            return false;
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader)
            => reader.ReadPositiveFloat(1, "Passes", out _passes) & reader.ReadPositiveFloat(2, "GapBeats", out _gapBeats);
        #endregion
    }
}
