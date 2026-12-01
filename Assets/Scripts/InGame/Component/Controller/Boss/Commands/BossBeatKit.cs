using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle;
using InGame.Battle.Beat;
using InGame.Battle.Feel;
using InGame.Battle.Hazard;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// 명세서 패턴의 공통 뼈대 (2026/11/28 보스 전투 패턴 명세서 · 리듬 프레이즈의 박 예약 · 판정 엔진을 다시 쓴 것).
    ///  · 박 : 같은 패턴 맨 앞의 Sync 4가 정한 마디 첫 박이 0박이다. "n박"은 0박 + n박 (전투의 박자 BattleContext.Beat 위, 패턴이 바뀌어도 초기화되지 않는다).
    ///         그래서 4 · 8 · 12 · 16박 타격은 늘 마디 첫 박(강박)에 떨어진다
    ///  · 예고 : 머리 위 박 막대(BattleContext.Phrase, 칸 = 1박), 플레이어 둘레 타이밍 고리(BattleContext.SetThreat), 바닥의 범위 예고(BossAreaWarning)
    ///  · 판정 : 치는 박에 정확히 한 번 본다. 카운터로 받을 수 있는 공격은 기존 카운터 규칙(CounterRules)을 그대로 따른다
    /// </summary>
    public static class BossBeatKit
    {
        #region Fields
        private static readonly Collider2D[] Overlaps = new Collider2D[8];
        #endregion

        #region Public
        /// <summary>이 패턴의 n박 시각 (Time.time)</summary>
        public static float BeatTime(ControllerBossAI boss, double beat) => boss.Battle.Beat.TimeOf(boss.PatternOriginBeat + beat);

        public static async UniTask Until(float time, CancellationToken cancellationToken)
        {
            while (Time.time < time) await UniTask.WaitForFixedUpdate(cancellationToken);
        }

        /// <summary>
        /// 머리 위 박 막대를 띄운다. cells의 한 글자가 1박 (firstBeat박부터). c 차징 · x 베기 · X 큰 베기 · d 슬라이드 · s 회전 베기 · k/K 카운터 어택 · . 빈 박
        /// </summary>
        public static void ShowTimeline(ControllerBossAI boss, string cells, double firstBeat)
        {
            float start = BeatTime(boss, firstBeat);
            boss.Battle.Phrase.Begin(boss.transform, cells, false, start, start, BeatSeconds, false);
        }

        public static void HideTimeline(ControllerBossAI boss)
        {
            //결투자가 사라진 뒤(보스전 끝) 패턴의 finally에서 불려도 아무것도 하지 않는다
            if (boss == null) return;
            boss.Battle.Phrase.End();
        }

        /// <summary>박 막대 칸의 결과 (막았다 · 맞았다 · 피했다)</summary>
        public static void MarkTimeline(ControllerBossAI boss, int cell, DamageResult? result)
        {
            var mark = result switch
            {
                DamageResult.Countered => BossPhraseState.Result.Parried,
                DamageResult.Hit => BossPhraseState.Result.Hit,
                _ => BossPhraseState.Result.Dodged,
            };
            boss.Battle.Phrase.SetResult(cell, mark);
        }

        /// <summary>칠 시각을 알린다: 플레이어 둘레 타이밍 고리 · 머리 위 표식 · 몸에 차오르는 예고</summary>
        public static void Telegraph(ControllerBossAI boss, float strikeTime, ThreatKind kind)
        {
            boss.Battle.SetThreat(boss.transform, strikeTime, kind);
            boss.Context.SetMovePhase(BossMovePhase.Windup, Time.time, strikeTime, kind);
        }

        public static float Facing(ControllerBossAI boss) => boss.Context.Direction == Direction.Right ? 1f : -1f;

        /// <summary>
        /// 앞쪽 베기 (바라보는 쪽으로 reach, 등 뒤로 back, 발에서 height). 범위 안의 플레이어를 한 번 친다.
        /// counterable이면 카운터 자세에 받아내져 결투자가 굳는다(기존 규칙). 아니면 카운터 자세를 풀고 맞힌다. 닿지 않았으면 null
        /// </summary>
        public static DamageResult? Slash(ControllerBossAI boss, float reach, float back, float height, int power, float stagger, bool counterable, Color color)
        {
            float facing = Facing(boss);
            Vector2 feet = boss.transform.position;
            var center = new Vector2(feet.x + facing * (reach - back) * 0.5f, feet.y + height * 0.5f);
            var size = new Vector2(reach + back, height);
            boss.Battle.PlaySound(BattleSynth.AtkMech, 0.8f, reach > 6f ? 0.8f : 1f);
            boss.Battle.RequestHLine(new Vector3(center.x, feet.y + height * 0.55f, 0f), color, 0.4f, (reach + back) * 0.5f, 0.18f, 4f);
            boss.Battle.RequestSparks(new Vector3(feet.x + facing * reach * 0.6f, feet.y + height * 0.5f, 0f), color, 10, facing > 0f ? 0f : 180f, 50f, 150f, 420f, 0.3f, 3f, true);
            return HitBox(boss, center, size, power, stagger, counterable);
        }

        /// <summary>몸 둘레 원(가로 반폭 radius, 높이 height)을 친다 (회전 베기 · 카운터 어택)</summary>
        public static DamageResult? Around(ControllerBossAI boss, float radius, float height, int power, float stagger, bool counterable, Color color)
        {
            Vector2 feet = boss.transform.position;
            var center = new Vector2(feet.x, feet.y + height * 0.5f);
            boss.Battle.RequestRing(center, color, 0.3f, radius, 0.22f, 3f);
            return HitBox(boss, center, new Vector2(radius * 2f, height), power, stagger, counterable);
        }

        /// <summary>몸 가운데에서 플레이어 쪽 8방향 중 가장 가까운 방향 (도, 0 = 오른쪽)</summary>
        public static float Snap8(ControllerBossAI boss, Transform target) => Snap8(boss, (Vector2)target.position + Vector2.up * 1.2f);

        /// <summary>몸 가운데에서 그 자리 쪽 8방향 중 가장 가까운 방향 (도)</summary>
        public static float Snap8(ControllerBossAI boss, Vector2 point)
        {
            Vector2 to = point - Center(boss);
            float angle = Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg;
            return Mathf.Round(angle / 45f) * 45f;
        }

        public static Vector2 Center(ControllerBossAI boss) => (Vector2)boss.transform.position + boss.Context.ColliderOffset;

        public static Vector2 DirectionOf(float angle) => new(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));

        /// <summary>8방향 베기의 판정 사각형 (몸 가운데에서 angle 쪽으로 reach, 뒤로 back, 두께 width)</summary>
        public static void SlashShape(ControllerBossAI boss, float angle, float reach, float back, float width, out Vector2 center, out Vector2 size)
        {
            center = Center(boss) + DirectionOf(angle) * (reach - back) * 0.5f;
            size = new Vector2(reach + back, width);
        }

        /// <summary>8방향 베기 (명세서 P1-02 · P1-03). 몸 가운데에서 angle 쪽으로 돌린 사각형 안의 플레이어를 한 번 친다</summary>
        public static DamageResult? SlashDir(ControllerBossAI boss, float angle, float reach, float back, float width, int power, float stagger, bool counterable, Color color)
        {
            SlashShape(boss, angle, reach, back, width, out var center, out var size);
            var direction = DirectionOf(angle);
            boss.Battle.PlaySound(BattleSynth.AtkMech, 0.8f, 0.95f);
            boss.Battle.RequestRays(Center(boss), color, 5, 0.5f, reach, 0.18f, 4f, angle - 20f);
            boss.Battle.RequestSparks(Center(boss) + direction * reach * 0.6f, color, 10, angle, 50f, 150f, 420f, 0.3f, 3f, true);
            return HitBox(boss, center, size, power, stagger, counterable, angle);
        }

        /// <summary>
        /// 결투자가 패턴으로 움직이는 동안 박힌 낙하 기둥을 통과하게 한다 (명세서: 추적 · 돌진이 기둥에 막히거나 갇히지 않게). 치는 순간 · 끝나면 다시 막는다(월 바운스는 그대로)
        /// </summary>
        public static void PassThroughPillars(ControllerBossAI boss, bool pass)
        {
            //결투자가 사라진 뒤(보스전 끝) 패턴의 finally에서 불려도 아무것도 하지 않는다
            if (boss == null) return;
            var body = boss.GetComponent<Collider2D>();
            if (body == null) return;
            foreach (var pillar in boss.Battle.FallingPillars)
                if (pillar != null && pillar.Wall != null) Physics2D.IgnoreCollision(body, pillar.Wall, pass);
        }

        /// <summary>정한 사각형 안의 플레이어를 친다</summary>
        public static DamageResult? HitBox(ControllerBossAI boss, Vector2 center, Vector2 size, int power, float stagger, bool counterable, float angle = 0f)
        {
            var context = boss.Context;
            var gameContext = boss.GameContext;
            if (gameContext == null) return null;
            //작업 오버레이의 판정 보기가 그린다. 에디터에서 기록을 켰을 때만 남는다
            HitShapeLog.Box(center, size, angle, "보스 공격");
            int count = Physics2D.OverlapBoxNonAlloc(center, size, angle, Overlaps);
            for (int i = 0; i < count; i++)
            {
                var other = Overlaps[i];
                if (other == null || !gameContext.TryGetHurtBoxOwner(other, out var target)) continue;
                if (target == context || target.IsDead || !context.IsHostileTo(target)) continue;
                //카운터는 치기 직전(SpecCounterAcceptBeats 안)에 누른 것만 받아낸다. 차징 중에 미리 누른 것은 공격에 대한 카운터가 아니다 (2026/11/28 명세서 P1-01)
                bool earlyPress = counterable && target.IsCountering && Time.time - target.CounterPressTime > SpecCounterAcceptBeats * BeatSeconds;
                if ((!counterable || earlyPress) && target.IsCountering) target.SetCountering(false);
                var side = context.ResolveAttackerSide(center, other.bounds.center);
                target.SetIncomingAttacker(center);
                var result = target.RequestDamage(side, new AttackHit(AttackType.Machine, power, stagger, false));
                context.NotifyAttackLanded(target, result, other.bounds.center);
                if (result == DamageResult.Countered) PassThroughPillars(boss, false);
                if (result == DamageResult.Countered)
                {
                    context.EndScriptedMotion();
                    CounterRules.OnCountered(context, target);
                }
                return result;
            }
            return null;
        }

        /// <summary>
        /// 결투자 카운터 어택 (기존 카운터 규칙): 플레이어가 카운터 자세면 크래시/튕김 판정(누른 시각 vs 치는 시각), 아니면 범위 안에서 맞는다.
        /// 크래시면 결투자가 오래 굳는다
        /// </summary>
        public static void CounterSwing(ControllerBossAI boss, float radius, float height, Color color)
        {
            var context = boss.Context;
            var player = boss.Brain != null ? boss.Brain.PlayerContext : null;
            var target = boss.Target;
            Vector2 feet = boss.transform.position;
            boss.Battle.PlaySound(BattleSynth.SfxHook, 0.9f, 0.8f);
            boss.Battle.RequestRing(new Vector2(feet.x, feet.y + height * 0.5f), color, 0.3f, radius, 0.3f, 5f);
            boss.Battle.RequestHLine(new Vector3(feet.x, feet.y + height * 0.5f, 0f), color, 0.5f, radius, 0.25f, 5f);
            if (player == null || target == null || player.IsDead) return;
            bool inRange = Mathf.Abs(target.position.x - feet.x) <= radius && target.position.y - feet.y <= height && target.position.y >= feet.y - 1f;
            //차징(1 · 2 · 3박) 중에는 치는 공격이 없다. 그때 미리 누른 카운터는 성공 조건이 아니다: 치기 직전(SpecCounterAcceptBeats 안)에 누른 것만 받아낸다 (2026/11/28 명세서 P1-06)
            if (inRange && player.IsCountering && Time.time - player.CounterPressTime > SpecCounterAcceptBeats * BeatSeconds)
                player.SetCountering(false);
            if (inRange && player.IsCountering)
            {
                context.EndScriptedMotion();
                CounterRules.Clash(player, context);
                return;
            }
            if (inRange) CounterRules.BossCounterHit(player, context);
        }

        /// <summary>
        /// 몸 앞뒤 halfReach 안에 박혀 있는 낙하 기둥을 그 자리에서 바로 터뜨린다 (명세서: 슬라이드 · 내려찍기 경로가 기둥에 막히지 않게)
        /// </summary>
        public static void SmashPillars(ControllerBossAI boss, float halfReach)
        {
            float x = boss.transform.position.x;
            float y = boss.transform.position.y;
            for (int i = boss.Battle.FallingPillars.Count - 1; i >= 0; i--)
            {
                var pillar = boss.Battle.FallingPillars[i];
                if (pillar == null || !pillar.IsStanding) continue;
                if (Mathf.Abs(pillar.X - x) > FallingPillarWidth * 0.5f + halfReach) continue;
                if (y > pillar.TopY + 0.5f) continue;
                pillar.Detonate();
                boss.Battle.RequestFeel(0.04f, 14f);
            }
        }

        /// <summary>그 가로 자리에서 위(fromY)부터 내려가며 처음 만나는 단단한 땅 (한쪽 발판 · 움직이는 덩어리는 지나친다). 없으면 fromY 아래 FindFloor</summary>
        public static float FindSolidGround(ControllerBossAI boss, float x, float fromY) => FindSolidGround(boss, x, fromY, false);

        /// <summary>skipPillars면 박힌 낙하 기둥도 지나친다. 압축 바닥을 정할 때 기둥 윗면을 바닥으로 잡으면 압축 공간이 공중에 생긴다</summary>
        public static float FindSolidGround(ControllerBossAI boss, float x, float fromY, bool skipPillars)
        {
            var hits = Physics2D.RaycastAll(new Vector2(x, fromY), Vector2.down, 60f);
            foreach (var hit in hits)
            {
                var collider = hit.collider;
                if (collider == null || collider.isTrigger || hit.distance < 0.01f || hit.normal.y < 0.5f || !collider.CompareTag(TagMap)) continue;
                if (collider.TryGetComponent<InGame.World.OneWayPlatform>(out _)) continue;
                if (skipPillars && collider.GetComponentInParent<BossFallingPillar>() != null) continue;
                var body = collider.attachedRigidbody;
                if (body != null && body.bodyType != RigidbodyType2D.Static) continue;
                return hit.point.y;
            }
            return BossAirMotion.FindFloor(boss, x, fromY);
        }

        /// <summary>차징 연출 (단계마다 고리가 커지고 음이 올라간다)</summary>
        public static void ChargeFx(ControllerBossAI boss, int level, Color color)
        {
            Vector2 center = (Vector2)boss.transform.position + boss.Context.ColliderOffset;
            boss.Battle.PlaySound(BattleSynth.DrumTom, 0.7f, 0.9f + 0.15f * level);
            boss.Battle.RequestRing(center, color, 4f + level * 1.2f, 0.4f, 0.3f, 2f + level);
            boss.Battle.RequestSparks(center, color, 4 + level * 3, 90f, 360f, 40f, 120f + level * 40f, 0.35f, 2.5f, false);
        }

        /// <summary>
        /// 2페이즈부터: 마지막 베기에 잔상을 남겨 다음 강박에 참격을 쏜다 (보스 패턴과 따로 돈다: 패턴은 기다리지 않는다)
        /// </summary>
        /// angle = 마지막 베기 방향(8방향, 도). 참격은 그 방향으로 날아간다
        public static void LeaveAfterimage(ControllerBossAI boss, float angle)
        {
            if (boss.Context.Phase < AfterimageFromPhase) return;
            BossAfterimage.Spawn(boss.GameContext, boss.Context, boss.transform, angle, boss.Arena);
        }
        #endregion
    }
}
