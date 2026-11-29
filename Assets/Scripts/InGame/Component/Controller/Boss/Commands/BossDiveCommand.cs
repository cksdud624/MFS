using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Dive : 떠 있는 자리에서 플레이어 발밑으로 내리꽂혀 정한 박 길이 뒤에 착지한다 (mori-kit 공중 내려찍기).
    /// 내리꽂을 자리(플레이어 자리, 시작 자리에서 BossLeapMaxDistance까지)는 시작하는 순간 정하고 따라가지 않는다 (2026/11/28 피드백). 세로는 점점 빨라진다.
    /// 땅에 닿으면 끝난다. 앞에 Hover를 두고, 다음 줄에 Attack을 두면 착지하며 내려찍는다.
    /// Param1 = 내리꽂는 시간(박)
    /// </summary>
    public class BossDiveCommand : BossCommand
    {
        #region Fields
        private float _beats;
        //내리꽂기 박 (착지까지). 착지 타격 예고가 읽는다
        public float Beats => _beats;
        #endregion

        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            var context = boss.Context;
            float duration = Mathf.Max(0.05f, _beats * BattleBeat.BeatSeconds);
            Vector2 from = boss.transform.position;
            //내리꽂을 자리는 앞 줄 예고(Windup)를 시작한 순간의 플레이어 자리
            float targetX = BossAirMotion.GetLockedX(boss, from.x);
            float groundY = boss.Target != null ? boss.Target.position.y : from.y - 1f;

            boss.StopMove();
            context.BeginScriptedMotion(0f);
            float elapsed = 0f;
            try
            {
                while (elapsed < duration * 2f)
                {
                    if (elapsed > 0.02f && context.IsGrounded) return;

                    float progress = elapsed / duration;
                    Vector2 position = boss.transform.position;
                    float remain = Mathf.Max(Time.fixedDeltaTime, duration - elapsed);
                    float velocityX = Mathf.Clamp((targetX - position.x) / remain, -BossAirMaxSpeedX, BossAirMaxSpeedX);
                    //세로는 k² 곡선(처음엔 천천히, 끝에 빠르게). 정한 시간이 지나도 땅이 없으면 계속 떨어진다
                    float k = Mathf.Clamp01(progress);
                    float velocityY = -2f * Mathf.Max(0.5f, from.y - groundY) * Mathf.Max(k, 0.15f) / duration;
                    if (progress >= 1f) velocityY = -MaxFallSpeed * 2f;
                    context.SetScriptedVelocity(new Vector2(velocityX, velocityY));

                    await UniTask.WaitForFixedUpdate(cancellationToken);
                    elapsed += Time.fixedDeltaTime;
                }
            }
            finally
            {
                context.EndScriptedMotion();
            }
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader) => reader.ReadPositiveFloat(1, "Beats", out _beats);
        #endregion
    }
}
