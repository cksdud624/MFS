using InGame.Component;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle
{
    /// <summary>
    /// 카운터의 결과 (mori-kit 결투의 카운터 규칙을 옮긴 것). 결과가 정해지는 순간 바로 적용한다. 반격 휘두르기는 연출이라 다시 때리지 않는다.
    ///  · 카운터 성공: 공격이 상대의 카운터 자세에 닿았다 → 공격한 쪽이 데미지를 받고 굳고 밀려난다(벽에 부딪히면 월 바운스). 가까우면 더 굳는다
    ///      플레이어가 받아내면 결투자에게(CounterSuccess), 결투자가 받아내면 플레이어에게(반격당함) — 데미지 배율이 다르다
    ///  · 크래시: 결투자 카운터 공격 순간 ± 판정 창 안에서 플레이어가 카운터를 시작했다 → 결투자가 오래 굳고 데미지(퍼펙트면 더), 플레이어는 짧게 밀린다
    ///  · 튕김: 판정 창보다 빨리(또는 늦게) 카운터해서 자세끼리 부딪쳤다 → 둘 다 짧게 밀려나 굳는다
    ///  · 결투자 카운터 공격을 가만히 맞음: 플레이어가 데미지와 짧은 경직
    /// </summary>
    public static class CounterRules
    {
        #region Fields
        //같은 순간에 같은 결과가 두 번 적용되지 않게 (마법 · 기계 판정이 한 번에 닿는 등)
        private static ObjectContext _lastAttacker, _lastCounterer;
        private static int _lastFrame = -1;
        #endregion

        #region Public
        /// <summary>attacker의 공격이 counterer의 카운터 자세에 받아내졌다 (DamageResult.Countered)</summary>
        public static void OnCountered(ObjectContext attacker, ObjectContext counterer)
        {
            if (attacker == null || counterer == null) return;
            //무적인 쪽(맵 패턴 체공 · 페이즈 전환)은 받지 않는다
            if (attacker.IsInvincible || attacker.IsDead) return;
            if (_lastFrame == Time.frameCount && _lastAttacker == attacker && _lastCounterer == counterer) return;
            _lastFrame = Time.frameCount;
            _lastAttacker = attacker;
            _lastCounterer = counterer;

            bool near = counterer.IsNearCounter;
            bool playerCountered = counterer.Team == Team.Player;
            float damage = playerCountered
                ? CounterDamageBaseToBoss * CounterSuccessDamageMultiplier * OnBeatBonus(counterer)
                : CounterDamageBaseToPlayer * BossCounterSuccessDamageMultiplier;
            attacker.ApplyDirectDamage(Mathf.RoundToInt(damage));
            float stun = CounterSuccessStun + (near ? NearCounterStunBonus : 0f);
            //플레이어가 받아낸 결투자는 더 세게 날아가 기둥 · 벽에 부딪히기 쉽다 (월 바운스)
            attacker.SetIncomingAttacker(counterer.Position + counterer.ColliderOffset);
            attacker.RequestKnock(SideOf(attacker, counterer), stun, playerCountered ? CounterKnockbackSpeedToBoss : CounterKnockbackSpeed, CounterKnockbackLift);
            //카운터 성공 도트 연출: 플레이어와 결투자 사이 (카드의 mid 기준)
            if (playerCountered)
                KitFxBridge.PlayFor(counterer, "counter.success", attacker, (counterer.Position + attacker.Position) * 0.5f + counterer.ColliderOffset);
            Debug.Log($"[카운터] {(playerCountered ? "성공" : "반격당함")}{(near ? " (근접)" : "")} : 데미지 {Mathf.RoundToInt(damage)}, 경직 {stun}초");
        }

        /// <summary>크래시 판정 창 안인지 (카운터를 누른 시각과 결투자 카운터 공격 시각의 차이)</summary>
        public static bool IsJustCrash(float pressTime, float attackTime) => Mathf.Abs(pressTime - attackTime) <= CrashGoodBeats * BattleBeat.BeatSeconds;

        public static bool IsPerfectCrash(float pressTime, float attackTime) => Mathf.Abs(pressTime - attackTime) <= CrashPerfectBeats * BattleBeat.BeatSeconds;

        /// <summary>플레이어의 카운터와 결투자의 카운터 자세가 부딪쳤다: 판정 창 안이면 크래시, 아니면 튕김</summary>
        public static void Clash(ObjectContext player, ObjectContext boss)
        {
            float attackTime = boss.CounterAttackTime;
            if (attackTime >= 0f && IsJustCrash(player.CounterPressTime, attackTime)) Crash(player, boss, IsPerfectCrash(player.CounterPressTime, attackTime));
            else BounceOff(player, boss);
        }

        /// <summary>크래시 (플레이어 승리): 결투자는 오래 굳고 데미지, 플레이어는 짧게 밀렸다가 먼저 움직인다</summary>
        public static void Crash(ObjectContext player, ObjectContext boss, bool perfect)
        {
            EndBossCounter(boss);
            player.SetCountering(false);
            int damage = Mathf.RoundToInt(CounterDamageBaseToBoss * (perfect ? CrashPerfectDamageMultiplier : CrashGoodDamageMultiplier) * OnBeatBonus(player));
            boss.ApplyDirectDamage(damage);
            boss.SetIncomingAttacker(player.Position + player.ColliderOffset);
            boss.RequestKnock(SideOf(boss, player), CrashStun + (perfect ? CrashPerfectStunBonus : 0f), CrashKnockbackSpeed, CrashKnockbackLift);
            player.SetIncomingAttacker(boss.Position + boss.ColliderOffset);
            player.RequestKnock(SideOf(player, boss), CrashStun * (perfect ? CrashPerfectPlayerStunMultiplier : CrashPlayerStunMultiplier), CrashKnockbackSpeed, CrashKnockbackLift);
            //크래시 뒤 결투자는 한동안 카운터를 못 쓴다 (같은 장면이 연달아 반복되지 않게)
            boss.RequestCounterLockout(CrashBossCounterCooldown);

            Vector2 middle = (player.Position + boss.Position) * 0.5f + Vector2.up * 1.2f;
            KitFxBridge.PlayFor(player, perfect ? "counter.crash.perfect" : "counter.crash.good", boss, middle);
            //킷 크래시 코드 이펙트: 금빛 고리 · 빛줄기 · 사방 불꽃 (퍼펙트는 더 크게)
            BattleStageView.Ring(middle, BattleStageView.ColGold, 10f, perfect ? 200f : 140f, 0.5f, perfect ? 8f : 6f);
            BattleStageView.Ring(middle, Color.white, 6f, perfect ? 130f : 90f, 0.32f, 3f);
            BattleStageView.Rays(middle, BattleStageView.ColGold, perfect ? 16 : 12, 30f, perfect ? 200f : 150f, 0.45f, 4f, 40f);
            BattleStageView.Sparks(middle, BattleStageView.ColGold, perfect ? 36 : 26, 90f, 360f, 200f, 850f, 0.6f, 3f, true, 500f);
            BattleFeel.Feel(HitStopCrash, ShakeCrash);
            BattleFeel.Flash(FlashCrash);
            BattleSfx.Play(BattleSynth.SfxFinish, 0.7f, perfect ? 1.4f : 1.2f);
            BattleCues.Show(middle + Vector2.up * 2f, perfect ? "PERFECT CRASH!" : "COUNTER CRASH!", CueGoodColor, perfect ? 1.4f : 1.2f);
            Debug.Log($"[카운터] 크래시{(perfect ? " (퍼펙트)" : "")} : 결투자 데미지 {damage}");
        }

        /// <summary>튕김: 판정 창 밖에서 자세끼리 부딪쳤다. 둘 다 짧게 밀려나 굳는다. 얼마나 빨랐는지 · 늦었는지 알려 준다</summary>
        public static void BounceOff(ObjectContext player, ObjectContext boss)
        {
            float attackTime = boss.CounterAttackTime;
            EndBossCounter(boss);
            player.SetCountering(false);
            boss.SetIncomingAttacker(player.Position + player.ColliderOffset);
            boss.RequestKnock(SideOf(boss, player), BounceOffStun, BounceOffKnockbackSpeed, CrashKnockbackLift);
            player.SetIncomingAttacker(boss.Position + boss.ColliderOffset);
            player.RequestKnock(SideOf(player, boss), BounceOffStun, BounceOffKnockbackSpeed, CrashKnockbackLift);

            Vector2 middle = (player.Position + boss.Position) * 0.5f + Vector2.up * 1.2f;
            KitFxBridge.PlayFor(player, "counter.bounce", boss, middle);
            //킷 튕김 코드 이펙트: 보라 고리 + 가로 충격파
            BattleStageView.Ring(middle, BattleStageView.ColStance, 12f, 100f, 0.35f, 5f);
            BattleStageView.HLine(middle, BattleStageView.ColStance, 10f, 140f, 0.3f, 4f);
            BattleSfx.Play(BattleSynth.SfxD, 0.6f, 1.5f);
            string text = "튕김";
            if (attackTime >= 0f)
            {
                float beats = (player.CounterPressTime - attackTime) / BattleBeat.BeatSeconds;
                text = beats < 0f ? $"튕김 — {-beats:0.00}박 빨랐어요" : $"튕김 — {beats:0.00}박 늦었어요";
            }
            BattleCues.Show(middle + Vector2.up * 2f, text, CueInfoColor, 0.9f);
            Debug.Log($"[카운터] {text}");
        }

        /// <summary>결투자 카운터 공격을 가만히 맞았다: 데미지와 짧은 경직</summary>
        public static void BossCounterHit(ObjectContext player, ObjectContext boss)
        {
            if (player.IsDead || player.IsInvincible || player.IsDashing || player.IsHurtInvincible) return;
            int damage = Mathf.RoundToInt(CounterDamageBaseToPlayer * BossCounterHitDamageMultiplier);
            player.ApplyDirectDamage(damage);
            player.SetIncomingAttacker(boss.Position + boss.ColliderOffset);
            player.RequestKnock(SideOf(player, boss), BossCounterHitStun, BounceOffKnockbackSpeed, CrashKnockbackLift);
            BattleFeel.Feel(0f, ShakePlayerHurt);
            BattleSfx.Play(BattleSynth.SfxMiss, 0.9f, 0.85f);
            BattleCues.Show(player.Position + Vector2.up * 3f, "카운터로 받아치기!", CueTipColor);
            //킷 결투자 반격 맞음: 내 몸에 보라 X
            BattleStageView.Cross(player.Position + player.ColliderOffset, BattleStageView.ColStance, 46f, 0.45f);
            Debug.Log($"[카운터] 결투자 카운터 공격에 맞음 : 데미지 {damage}");
        }
        #endregion

        #region Private
        //결투자 카운터 자세를 끝낸다 (카운터 공격은 나가지 않는다)
        private static void EndBossCounter(ObjectContext boss)
        {
            boss.SetCountering(false);
            boss.SetCounterAttackTime(-1f);
        }

        //who가 볼 때 other가 있는 쪽
        private static Direction SideOf(ObjectContext who, ObjectContext other)
            => other.Position.x < who.Position.x ? Direction.Left : Direction.Right;

        //정박에 누른 카운터는 더 아프다 (플레이어만)
        private static float OnBeatBonus(ObjectContext player)
            => player.Team == Team.Player && BattleBeat.IsOnBeat(player.CounterPressTime) ? BattleBeat.OnBeatPowerMultiplier : 1f;
        #endregion
    }
}
