using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Overdrive : 큰 스킬 (보스전 타임아웃 퀘스트, BossOverdriveQuest). 게이지가 다 차면 퀘스트가 이 줄이 든 패턴(OverdrivePatternId)을 낸다.
    ///  1. 결투장 가운데 위(바닥에서 Param2칸)로 OverdriveCastRiseBeats 동안 떠오른다
    ///  2. 다음 정박부터 Param1 박 동안 모은다. 퀘스트가 핵을 띄우고 바닥에 안전지대를 표시한다. 몸에는 예고가 차오른다
    ///  3. 핵을 모두 부수면 그 자리에서 끊기고 떨어지며 크게 굳는다 (퀘스트가 굳힌다)
    ///  4. 못 막으면 정박에 결투장 전체가 터진다 (안전지대 안은 무사). 그 뒤 떨어져 내려선다 — 다음 줄에 Recover를 두면 큰 틈이 된다
    /// 퀘스트가 없으면(보스전 밖) 아무것도 하지 않는다.
    /// Param1 = 모으는 박, Param2 = 떠오르는 높이(칸)
    /// </summary>
    public class BossOverdriveCommand : BossCommand
    {
        #region Fields
        private float _channelBeats;
        private float _height;
        #endregion

        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            var quest = BossOverdriveQuest.Instance;
            if (quest == null) return;
            var context = boss.Context;
            bool finished = false;
            boss.StopMove();
            try
            {
                //1. 결투장 가운데 위로 떠오른다
                float groundY = boss.transform.position.y;
                var arena = boss.Arena;
                float centerX = arena.width > 1f ? arena.center.x : boss.transform.position.x;
                var hover = new Vector2(centerX, groundY + _height);
                context.BeginScriptedMotion(0f);
                float riseEnd = Time.time + OverdriveCastRiseBeats * BattleBeat.BeatSeconds;
                while (Time.time < riseEnd)
                {
                    float remain = Mathf.Max(Time.fixedDeltaTime, riseEnd - Time.time);
                    Vector2 position = boss.transform.position;
                    var velocity = (hover - position) / remain;
                    context.SetScriptedVelocity(Vector2.ClampMagnitude(velocity, BossAirMaxSpeedX));
                    boss.FaceTarget();
                    await UniTask.WaitForFixedUpdate(cancellationToken);
                }

                //2. 모은다
                float strikeTime = BattleBeat.TimeOf(System.Math.Ceiling(BattleBeat.Now - 1e-6) + _channelBeats);
                quest.BeginCast(strikeTime);
                context.SetMovePhase(BossMovePhase.Windup, Time.time, strikeTime, BattleCues.ThreatKind.Projectile);
                int step = 0;
                while (Time.time < strikeTime)
                {
                    Vector2 position = boss.transform.position;
                    context.SetScriptedVelocity((hover - position) * BossHoverRise);
                    boss.FaceTarget();
                    //모으는 기운
                    if (step++ % 6 == 0)
                        BattleStageView.Ring((Vector2)boss.transform.position + context.ColliderOffset, new Color(1f, 0.5f, 0.3f), 4f, 0.5f, 0.35f, 2f);
                    //3. 핵을 모두 부쉈다: 끊기고 굳는다
                    if (quest.IsCastBroken)
                    {
                        finished = true;
                        quest.ApplyBreak(boss);
                        return;
                    }
                    await UniTask.WaitForFixedUpdate(cancellationToken);
                }

                //4. 터진다
                finished = true;
                quest.Blast(boss);
                context.SetMovePhase(BossMovePhase.Strike, Time.time, Time.time + BattleBeat.BeatSeconds * 0.5f, BattleCues.ThreatKind.Projectile);
                context.SetScriptedVelocity(Vector2.zero);
                context.EndScriptedMotion();
                float landBy = Time.time + 2f;
                while (!context.IsGrounded && Time.time < landBy) await UniTask.WaitForFixedUpdate(cancellationToken);
            }
            finally
            {
                if (!finished && quest != null) quest.AbortCast();
                context.EndScriptedMotion();
            }
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader)
            => reader.ReadPositiveFloat(1, "ChannelBeats", out _channelBeats) & reader.ReadPositiveFloat(2, "Height", out _height);
        #endregion
    }
}
