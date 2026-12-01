using System.Collections.Generic;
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
    /// Phrase : 리듬 프레이즈 (2026/11/28 결투자 리듬 프레이즈 설계). 부르기 마디에 리듬을 들려주고, 받기 마디에 같은 리듬으로 친다.
    ///  · 칸 하나 = 반박, 한 마디 = 8칸. 다음 마디 첫 박에 시작한다
    ///  · 부르기 : 공격 없이 칸마다 음표 소리를 내고(리듬 막대가 켜진다), 그동안 칠 거리까지 다가간다. 칠 방향은 부르기 끝에 굳힌다
    ///  · 받기 : x 베기 · X 강타는 박에 맞춘 카운터로 받아넘긴다 (판정 창 ± BossPhraseParryWindowBeats, 안쪽 BossPhrasePerfectBeats는 정박).
    ///          받아넘겨도 프레이즈는 이어진다. X를 받아넘기면 카운터 크래시(월 바운스). x를 전부 받고 X까지 받으면 완성 = 결투자가 길게 굳는다
    ///          j 낮게 쓸기(양옆 충격파) = 점프, d 꿰뚫는 돌진 = 대시로 통과 (카운터로 못 막는다)
    ///  · 음표가 없는 때 카운터를 누르면(헛누름) 다음 음표는 받아넘길 수 없다 (연타 막기)
    ///  · x · X에 맞으면 피해를 입고 프레이즈는 그 자리에서 끝난다. 끝나면(맞든 다 받든) 한 마디 쉰다
    /// Param1 = 리듬 ("x.x.x.X.", 두 마디면 16칸), Param2 = 부르기 마디를 보여줄지 (1 · 0)
    /// </summary>
    public class BossPhraseCommand : BossCommand
    {
        #region Fields
        private string _notes;
        private bool _hasCall;
        private static readonly Collider2D[] Overlaps = new Collider2D[8];
        #endregion

        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            var context = boss.Context;
            var player = boss.Brain != null ? boss.Brain.PlayerContext : null;
            var target = boss.Target;
            if (player == null || target == null) return;

            float cell = BeatSeconds * 0.5f;
            int cells = _notes.Length;
            int bars = Mathf.CeilToInt(cells / 8f);
            //다음 마디 첫 박에 시작한다
            double startBeat = System.Math.Ceiling(boss.Battle.Beat.Now / 4.0 - 1e-6) * 4.0;
            float callStart = boss.Battle.Beat.TimeOf(startBeat);
            float responseStart = _hasCall ? boss.Battle.Beat.TimeOf(startBeat + bars * 4.0) : callStart;
            boss.Battle.Phrase.Begin(boss.transform, _notes, _hasCall, callStart, responseStart, cell);

            var presses = new List<float>();
            void HandlePress() => presses.Add(Time.time);
            player.OnCounterPressed += HandlePress;
            boss.StopMove();
            context.BeginScriptedMotion(Gravity);
            bool ended = false;
            try
            {
                //부르기 (없으면 다음 마디까지 자리만 잡는다)
                int sound = 0;
                float lockTime = responseStart - BeatSeconds * 0.5f;
                while (Time.time < responseStart)
                {
                    float now = Time.time;
                    if (now < lockTime) boss.FaceTarget();
                    KeepInRange(boss, target, responseStart - now, now < lockTime);
                    while (_hasCall && sound < cells && now >= callStart + sound * cell)
                    {
                        PlayCallSound(boss, _notes[sound]);
                        sound++;
                    }
                    await UniTask.WaitForFixedUpdate(cancellationToken);
                }
                context.SetScriptedVelocity(Vector2.zero);

                //받기
                float window = BossPhraseParryWindowBeats * BeatSeconds;
                float perfect = BossPhrasePerfectBeats * BeatSeconds;
                float judgedUntil = responseStart - cell;
                int parried = 0, counterable = 0;
                for (int i = 0; i < cells && !ended; i++)
                {
                    char note = _notes[i];
                    if (note == '.') continue;
                    float strike = responseStart + i * cell;
                    var kind = KindOf(note);
                    boss.Battle.SetThreat(boss.transform, strike, kind);
                    context.SetMovePhase(BossMovePhase.Windup, Time.time, strike, kind);
                    //치기 전까지: 칠 거리를 지킨다 (방향은 그대로)
                    while (Time.time < strike)
                    {
                        KeepInRange(boss, target, strike - Time.time, false);
                        await UniTask.WaitForFixedUpdate(cancellationToken);
                    }
                    context.SetScriptedVelocity(Vector2.zero);
                    context.SetMovePhase(BossMovePhase.Strike, strike, strike + cell, kind);

                    if (note == 'j')
                    {
                        Sweep(boss);
                        boss.Battle.Phrase.SetResult(i, BossPhraseState.Result.Dodged);
                        judgedUntil = strike + cell * 0.5f;
                        continue;
                    }
                    if (note == 'd')
                    {
                        bool hit = await Dash(boss, player, strike + cell, cancellationToken);
                        boss.Battle.Phrase.SetResult(i, hit ? BossPhraseState.Result.Hit : BossPhraseState.Result.Dodged);
                        boss.FaceTarget();
                        judgedUntil = Time.time;
                        if (hit) ended = true;
                        continue;
                    }

                    //x · X: 박에 맞춘 카운터로 받아넘긴다. 앞 음표 판정 뒤 ~ 판정 창 앞에 누른 것(헛누름)이 있으면 받아넘길 수 없다
                    counterable++;
                    bool mashed = presses.Exists(p => p > judgedUntil && p < strike - window);
                    float press = -1f;
                    while (Time.time <= strike + window)
                    {
                        if (!mashed && TryFindPress(presses, strike, window, out press)) break;
                        await UniTask.WaitForFixedUpdate(cancellationToken);
                    }
                    judgedUntil = Mathf.Max(Time.time, strike + window * 0.5f);
                    bool isParried = !mashed && press >= 0f;
                    bool heavy = note == 'X';
                    if (isParried)
                    {
                        parried++;
                        bool isPerfect = Mathf.Abs(press - strike) <= perfect;
                        boss.Battle.Phrase.SetResult(i, isPerfect ? BossPhraseState.Result.Perfect : BossPhraseState.Result.Parried);
                        if (heavy)
                        {
                            Crash(boss, player, parried == counterable);
                            ended = true;
                        }
                        else Parry(boss, player, parried, isPerfect);
                        continue;
                    }
                    //받아넘기지 못했다: 닿는 자리에 있으면 맞고 프레이즈가 끝난다
                    if (TryStrikePlayer(boss, player, target, heavy))
                    {
                        boss.Battle.Phrase.SetResult(i, BossPhraseState.Result.Hit);
                        ended = true;
                    }
                    else boss.Battle.Phrase.SetResult(i, BossPhraseState.Result.Dodged);
                }

                //한 마디 쉰다 (자리를 고르고 다음 프레이즈를 기다리는 틈)
                context.SetScriptedVelocity(Vector2.zero);
                float restEnd = boss.Battle.Beat.TimeOf(System.Math.Ceiling(boss.Battle.Beat.Now / 4.0 - 1e-6) * 4.0);
                if (restEnd - Time.time < BeatSeconds) restEnd += BeatSeconds * 4f;
                context.SetMovePhase(BossMovePhase.Recovery, Time.time, restEnd, ThreatKind.None);
                boss.Battle.Phrase.End();
                while (Time.time < restEnd) await UniTask.WaitForFixedUpdate(cancellationToken);
            }
            finally
            {
                player.OnCounterPressed -= HandlePress;
                boss.Battle.Phrase.End();
                boss.Battle.ClearThreat(boss.transform);
                context.EndScriptedMotion();
                boss.StopMove();
            }
        }
        #endregion

        #region Private
        private static ThreatKind KindOf(char note) => note switch
        {
            'j' => ThreatKind.Low,
            'd' => ThreatKind.Charge,
            _ => ThreatKind.Melee,
        };

        //판정 창 안에 누른 것 중 가장 가까운 것 (한 번 쓴 것은 지운다)
        private static bool TryFindPress(List<float> presses, float strike, float window, out float press)
        {
            press = -1f;
            int best = -1;
            for (int i = 0; i < presses.Count; i++)
            {
                float gap = Mathf.Abs(presses[i] - strike);
                if (gap > window || (best >= 0 && gap >= Mathf.Abs(presses[best] - strike))) continue;
                best = i;
            }
            if (best < 0) return false;
            press = presses[best];
            presses.RemoveAt(best);
            return true;
        }

        //칠 거리(BossPhraseReach 안쪽)를 지킨다. 멀면 남은 시간 안에 닿도록 다가간다. canTurn이 아니면 바라보는 쪽으로만
        private static void KeepInRange(ControllerBossAI boss, Transform target, float timeLeft, bool canTurn)
        {
            var context = boss.Context;
            float facing = context.Direction == Direction.Right ? 1f : -1f;
            float ahead = (target.position.x - boss.transform.position.x) * facing;
            float want = BossPhraseReach - 0.8f;
            if (ahead <= want || (!canTurn && ahead < 0f) || !boss.CanMove(facing))
            {
                context.SetScriptedVelocity(Vector2.zero);
                return;
            }
            float speed = Mathf.Min(BossPhraseApproachSpeed, (ahead - want) / Mathf.Max(0.12f, timeLeft - 0.05f));
            context.SetScriptedVelocity(new Vector2(facing * speed, 0f));
        }

        private static void PlayCallSound(ControllerBossAI boss, char note)
        {
            switch (note)
            {
                case 'x': boss.Battle.PlaySound(BattleSynth.DrumTom, 0.7f, 1.1f); break;
                case 'X': boss.Battle.PlaySound(BattleSynth.DrumSnare, 0.8f, 1f); boss.Battle.PlaySound(BattleSynth.DrumKick, 0.6f, 1f); break;
                case 'j': boss.Battle.PlaySound(BattleSynth.DrumKick, 0.8f, 0.8f); break;
                case 'd': boss.Battle.PlaySound(BattleSynth.SfxD, 0.7f, 0.8f); break;
            }
        }

        //받아넘기기: 프레이즈는 이어진다. 받아넘길 때마다 음이 하나씩 올라간다
        private static void Parry(ControllerBossAI boss, ObjectContext player, int count, bool perfect)
        {
            Vector2 middle = ((Vector2)boss.transform.position + player.Position) * 0.5f + Vector2.up * 1.3f;
            var color = perfect ? StageColorGold : Color.white;
            boss.Battle.PlaySound(BattleSynth.SfxS, 0.9f, 1f + 0.12f * (count - 1));
            if (perfect) boss.Battle.PlaySound(BattleSynth.DrumHat, 0.6f, 1.2f);
            boss.Battle.RequestFeel(perfect ? 0.04f : 0.02f, perfect ? 8f : 5f);
            boss.Battle.RequestRing(middle, color, 8f, perfect ? 70f : 50f, 0.25f, perfect ? 4f : 3f);
            boss.Battle.RequestSparks(middle, color, perfect ? 14 : 8, 90f, 360f, 150f, 420f, 0.3f, 2.5f, true);
            //받아넘길 때마다 조금 깎인다 (정박이면 더)
            boss.Context.ApplyDirectDamage(perfect ? BossPhrasePerfectParryDamage : BossPhraseParryDamage);
        }

        //강타를 받아넘겼다: 카운터 크래시(월 바운스). 프레이즈를 완성했으면 더 오래 굳고 더 아프다
        private static void Crash(ControllerBossAI boss, ObjectContext player, bool complete)
        {
            var context = boss.Context;
            context.EndScriptedMotion();
            CounterRules.OnCountered(context, player);
            if (!complete) return;
            //완성: 굳는 시간을 늘리고(밀려남은 그대로) 데미지를 더한다
            var side = player.Position.x < context.Position.x ? Direction.Left : Direction.Right;
            context.ApplyDirectDamage(BossPhraseCompleteDamage);
            context.RequestKnock(side, CounterSuccessStun + BossPhraseCompleteStunBonus, 0f, 0f);
            Vector2 middle = ((Vector2)boss.transform.position + player.Position) * 0.5f + Vector2.up * 1.5f;
            boss.Battle.PlaySound(BattleSynth.SfxFinish, 0.8f, 1.3f);
            boss.Battle.RequestFlash(new Color(1f, 0.85f, 0.4f, 0.45f));
            boss.Battle.RequestRing(middle, StageColorGold, 10f, 220f, 0.55f, 8f);
            boss.Battle.RequestRays(middle, StageColorGold, 16, 30f, 220f, 0.5f, 4f, 40f);
        }

        //받아넘기지 못한 베기 · 강타: 앞쪽 닿는 자리에 있으면 맞힌다 (대시 · 피격 무적이면 피한 것)
        private static bool TryStrikePlayer(ControllerBossAI boss, ObjectContext player, Transform target, bool heavy)
        {
            var context = boss.Context;
            float facing = context.Direction == Direction.Right ? 1f : -1f;
            Vector2 from = (Vector2)boss.transform.position + context.ColliderOffset;
            float ahead = (target.position.x - boss.transform.position.x) * facing;
            float height = Mathf.Abs(target.position.y - boss.transform.position.y);
            boss.Battle.PlaySound(BattleSynth.AtkMech, 0.7f, heavy ? 0.8f : 1f);
            boss.Battle.RequestHLine(from + new Vector2(facing * BossPhraseReach * 0.5f, 0f), StageColorCounter, 0.5f, BossPhraseReach * 0.5f, 0.15f, 3f);
            if (ahead < -0.6f || ahead > BossPhraseReach || height > 2.6f) return false;
            if (player.IsDead || player.IsInvincible || player.IsDashing || player.IsHurtInvincible) return false;
            int damage = heavy ? BossPhraseHeavyDamage : BossPhraseHitDamage;
            player.ApplyDirectDamage(damage);
            player.SetIncomingAttacker(from);
            var side = facing > 0f ? Direction.Left : Direction.Right;
            player.RequestKnock(side, BossPhraseHitStun, BounceOffKnockbackSpeed, CrashKnockbackLift);
            boss.Battle.RequestFeel(0.03f, ShakePlayerHurt);
            boss.Battle.PlaySound(BattleSynth.SfxMiss, 0.9f, 0.85f);
            boss.Battle.RequestCross(player.Position + player.ColliderOffset, StageColorHurt, 46f, 0.45f);
            return true;
        }

        //낮게 쓸기: 발밑에서 양옆으로 바닥을 타는 충격파 (점프)
        private static void Sweep(ControllerBossAI boss)
        {
            Vector2 feet = boss.transform.position;
            float floorY = BossAirMotion.FindFloor(boss, feet.x, feet.y + 0.5f);
            var size = new Vector2(BossQuakeThickness, BossQuakeHeight);
            for (int side = -1; side <= 1; side += 2)
                BossWallHazard.Spawn(boss.GameContext, boss.Context, new Vector2(feet.x + side * 0.9f, floorY + BossQuakeHeight * 0.5f), size, side * BossQuakeSpeed, Time.time, boss.Arena, false, BossQuakePower);
            boss.Battle.PlaySound(BattleSynth.DrumKick, 0.9f, 0.75f);
            boss.Battle.RequestHLine(new Vector3(feet.x, floorY, 0f), StageColorJump, 0.5f, 5f, 0.3f, 3f);
        }

        //꿰뚫는 돌진: 바라보는 쪽으로 BossPhraseDashDistance를 칸 하나(반박) 안에 꿰뚫는다. 몸에 닿으면 맞힌다(대시 무적이면 피함). 맞혔으면 true
        private static async UniTask<bool> Dash(ControllerBossAI boss, ObjectContext player, float endTime, CancellationToken cancellationToken)
        {
            var context = boss.Context;
            float facing = context.Direction == Direction.Right ? 1f : -1f;
            float startX = boss.transform.position.x;
            float endX = startX + facing * BossPhraseDashDistance;
            var arena = boss.Arena;
            if (arena.width > 4f) endX = Mathf.Clamp(endX, arena.xMin + 2f, arena.xMax - 2f);
            float duration = Mathf.Max(0.05f, endTime - Time.time);
            float speed = Mathf.Abs(endX - startX) / duration;
            boss.Battle.PlaySound(BattleSynth.DrumKick, 0.8f, 1.2f);
            bool checkedHit = false, hit = false;
            while (Time.time < endTime && (endX - boss.transform.position.x) * facing > 0.05f)
            {
                context.SetScriptedVelocity(new Vector2(facing * speed, 0f));
                if (!checkedHit) checkedHit = TryDashHit(boss, player, out hit);
                boss.Battle.RequestSparks(boss.transform.position, StageColorDash, 2, facing > 0f ? 180f : 0f, 30f, 80f, 200f, 0.3f, 2.5f, true, 0f);
                await UniTask.WaitForFixedUpdate(cancellationToken);
            }
            context.SetScriptedVelocity(Vector2.zero);
            return hit;
        }

        private static bool TryDashHit(ControllerBossAI boss, ObjectContext player, out bool hit)
        {
            hit = false;
            var context = boss.Context;
            var gameContext = boss.GameContext;
            if (gameContext == null) return false;
            Vector2 center = (Vector2)boss.transform.position + context.ColliderOffset;
            int count = Physics2D.OverlapBoxNonAlloc(center, BossRushHitSize, 0f, Overlaps);
            for (int i = 0; i < count; i++)
            {
                if (Overlaps[i] == null || !gameContext.TryGetHurtBoxOwner(Overlaps[i], out var owner) || owner != player) continue;
                if (player.IsDead || player.IsInvincible || player.IsDashing || player.IsHurtInvincible) return true;
                player.ApplyDirectDamage(BossPhraseHitDamage);
                player.SetIncomingAttacker(center);
                var side = player.Position.x < center.x ? Direction.Right : Direction.Left;
                player.RequestKnock(side, BossPhraseHitStun, BounceOffKnockbackSpeed, CrashKnockbackLift);
                boss.Battle.PlaySound(BattleSynth.SfxMiss, 0.9f, 0.85f);
                hit = true;
                return true;
            }
            return false;
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader)
        {
            bool ok = reader.ReadText(1, "Notes", out string notes) & reader.ReadText(2, "Call", out string call);
            if (!ok) return false;
            _notes = notes.Replace("|", string.Empty);
            foreach (char c in _notes)
                if (c != 'x' && c != 'X' && c != 'j' && c != 'd' && c != '.')
                    return reader.Error($"Notes may only use x X j d . (was '{notes}').");
            if (_notes.Length == 0 || _notes.Length % 8 != 0) return reader.Error($"Notes must be 8 or 16 cells (was '{notes}').");
            if (call != "1" && call != "0") return reader.Error($"Call must be 1 or 0 (was '{call}').");
            _hasCall = call == "1";
            return true;
        }
        #endregion
    }
}
