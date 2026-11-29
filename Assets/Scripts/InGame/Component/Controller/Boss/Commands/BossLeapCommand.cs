using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Leap : 뛰어올라 정한 박 길이 뒤에 착지한다 (mori-kit 도약 내려찍기). 내려앉을 자리(플레이어 자리)는 뛰는 순간 정하고 공중에서는 따라가지 않는다.
    /// 최고 높이와 체공 시간으로 처음 세로 속도와 중력을 정해서 착지가 박에 맞는다. 따라가는 거리는 시작 자리에서 BossLeapMaxDistance까지,
    /// 체공 중 가로 속도는 BossAirMaxSpeedX까지다. 땅에 닿으면 끝난다. 다음 줄에 Attack을 두면 착지하며 내려찍는다.
    /// 보스의 입력만으로는 높이 · 체공 시간을 맞출 수 없어서 몸(PhysicsController)의 정해진 궤도를 쓴다.
    /// Param1 = 최고 높이(칸), Param2 = 체공 시간(박)
    /// </summary>
    public class BossLeapCommand : BossCommand
    {
        #region Fields
        private float _height;
        private float _beats;
        //체공 박 (뛰어서 착지까지). 착지 타격 예고가 읽는다
        public float Beats => _beats;
        #endregion

        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            var context = boss.Context;
            float airTime = Mathf.Max(0.1f, _beats * BattleBeat.BeatSeconds);
            //오르는 데 체공의 절반: v = 4h / T, g = 8h / T²
            float velocityY = 4f * _height / airTime;
            float gravity = 8f * _height / (airTime * airTime);
            float startX = boss.transform.position.x;
            //내려앉을 자리는 앞 줄 예고(Windup)를 시작한 순간의 플레이어 자리 (2026/11/28 피드백: 공중에서 끝까지 플레이어를 따라오면 피할 수 없다)
            float targetX = BossAirMotion.GetLockedX(boss, startX);
            float velocityX = Mathf.Clamp((targetX - startX) / airTime, -BossAirMaxSpeedX, BossAirMaxSpeedX);

            boss.StopMove();
            context.BeginScriptedMotion(gravity);
            context.SetJumpVelocity(velocityY);
            float elapsed = 0f;
            try
            {
                while (elapsed < airTime * 2f)
                {
                    if (elapsed > 0.1f && context.IsGrounded) return;

                    context.SetScriptedVelocity(new Vector2(elapsed < airTime ? velocityX : 0f, 0f));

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
        protected override bool Parse(BossParamReader reader)
            => reader.ReadPositiveFloat(1, "Height", out _height) & reader.ReadPositiveFloat(2, "Beats", out _beats);
        #endregion
    }
}
