using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle.Feel;
using InGame.Battle.Hazard;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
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
        #region Fields
        private bool _laser;
        #endregion

        #region Public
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
                boss.Battle.PlaySound(BattleSynth.SfxGate, 0.6f, 1.2f);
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
                    float sweep = SpecLaserSweepBeats * BeatSeconds;
                    float gap = SpecLaserGapBeats * BeatSeconds;
                    var laser = BossSweepLaser.Spawn(boss.GameContext, context, boss.transform, context.ColliderOffset, player, target, angle, BossBeatKit.BeatTime(boss, 4), sweep, gap);
                    boss.Battle.PlaySound(BattleSynth.SfxGate, 0.7f, 0.8f);
                    while (Time.time < laser.EndTime)
                    {
                        Hold(boss, hover, 0.2f);
                        await UniTask.WaitForFixedUpdate(cancellationToken);
                    }
                    beat = System.Math.Ceiling(boss.Battle.Beat.Now - boss.PatternOriginBeat - 1e-6);
                }

                //3. 낙뢰 16박 (그 박의 SpecLightningLeadBeats 전 플레이어 자리에 예고)
                for (int k = 1; k <= SpecLightningCount; k++)
                {
                    float strike = BossBeatKit.BeatTime(boss, beat + k);
                    float spawn = strike - SpecLightningLeadBeats * BeatSeconds;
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
                double origin = System.Math.Ceiling((boss.Battle.Beat.Now + 0.5) / 4.0 - 1e-6) * 4.0;
                float lockTime = boss.Battle.Beat.TimeOf(origin + 2);
                float diveStart = boss.Battle.Beat.TimeOf(origin + 3);
                float impact = boss.Battle.Beat.TimeOf(origin + 4);
                float firstBeat = boss.Battle.Beat.TimeOf(origin + 1);
                boss.Battle.Phrase.Begin(boss.transform, "cccX", false, firstBeat, firstBeat, BeatSeconds, false);
                BossBeatKit.Telegraph(boss, impact, ThreatKind.Melee);
                int level = 0;
                while (Time.time < lockTime)
                {
                    Follow(boss, target, groundY);
                    boss.FaceTarget();
                    for (; level < 3 && Time.time >= boss.Battle.Beat.TimeOf(origin + level + 1); level++) BossBeatKit.ChargeFx(boss, level + 1, StageColorGold);
                    await UniTask.WaitForFixedUpdate(cancellationToken);
                }
                hover = boss.transform.position;
                float landX = Mathf.Clamp(target.position.x, boss.Arena.xMin + 1f, boss.Arena.xMax - 1f);
                float floorY = BossBeatKit.FindSolidGround(boss, landX, boss.transform.position.y);
                BossAreaWarning.SpawnFixed(new Vector2(landX, floorY + SpecDiveHeight * 0.5f), new Vector2(SpecDiveWidth, SpecDiveHeight), impact, StageColorCounter);
                while (Time.time < diveStart)
                {
                    for (; level < 3 && Time.time >= boss.Battle.Beat.TimeOf(origin + level + 1); level++) BossBeatKit.ChargeFx(boss, level + 1, StageColorGold);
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
                context.SetMovePhase(BossMovePhase.Strike, impact, impact + BeatSeconds * 0.5f, ThreatKind.Melee);
                var result = BossBeatKit.HitBox(boss, new Vector2(landX, floorY + SpecDiveHeight * 0.5f), new Vector2(SpecDiveWidth, SpecDiveHeight), SpecDivePower, 0.6f, true);
                BossBeatKit.MarkTimeline(boss, 3, result);
                boss.Battle.PlaySound(BattleSynth.DrumCrash, 0.9f, 0.8f);
                boss.Battle.RequestFeel(0.05f, 18f);
                boss.Battle.RequestHLine(new Vector3(landX, floorY, 0f), StageColorGold, 0.5f, SpecDiveWidth * 0.5f, 0.3f, 4f);
            }
            finally
            {
                BossBeatKit.HideTimeline(boss);
                //떠 있는 동안 끊기는 일은 없다(무적). 끊겼으면 무적은 그 상태(페이즈 전환 등)가 정한다
                if (invincible && !cancellationToken.IsCancellationRequested) context.SetInvincible(false);
                context.EndScriptedMotion();
            }
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader)
        {
            if (!reader.ReadText(1, "Mode", out string mode)) return false;
            if (mode != "None" && mode != "Laser") return reader.Error($"Mode must be None or Laser (was '{mode}').");
            _laser = mode == "Laser";
            return true;
        }
        #endregion

        #region Private
        //플레이어 머리 위 (플레이어 아래 단단한 땅에서 SpecSkyHeight, 결투장 안)
        private static Vector2 Overhead(ControllerBossAI boss, Transform target, float fallbackGround)
        {
            var arena = boss.Arena;
            float x = arena.width > 4f ? Mathf.Clamp(target.position.x, arena.xMin + 2f, arena.xMax - 2f) : target.position.x;
            float ground = BossBeatKit.FindSolidGround(boss, x, target.position.y + 1f);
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
            float floorY = BossAirMotion.FindFloor(boss, x, target.position.y);
            float ceilingY = BossAirMotion.GetCeiling(boss, floorY, x);
            BossSpike.Spawn(boss.GameContext, boss.Context, x, BossMapColumnWidth * 0.5f, ceilingY, ceilingY - floorY, false, strikeTime, SpecLightningPower);
        }
        #endregion
    }
}
