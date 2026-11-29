using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Hop : 플레이어에게서 멀어지는 쪽으로 정한 거리만큼 뛰어 물러난다 (거대 패턴 1막: 거리를 벌려 판을 깐다 · 2막: 다음 돌진 자리 잡기).
    /// 최고 높이(BossHopHeight)와 체공 박으로 궤도를 정해서 착지가 박에 맞는다. 뒤가 막혀 물러날 곳이 모자라면 플레이어 머리 위를 넘어 반대편으로 뛴다.
    /// 땅에 닿으면 끝난다. 뛰는 동안은 플레이어 쪽을 본다.
    /// Param1 = 거리(칸), Param2 = 체공(박)
    /// </summary>
    public class BossHopCommand : BossCommand
    {
        #region Fields
        private float _distance;
        private float _beats;
        #endregion

        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            var context = boss.Context;
            float startX = boss.transform.position.x;
            float toward = boss.GetTargetDirectionX();
            if (toward == 0f) toward = context.Direction == Direction.Right ? 1f : -1f;
            var arena = boss.Arena;
            float min = arena.width > 3f ? arena.xMin + 1.5f : float.MinValue;
            float max = arena.width > 3f ? arena.xMax - 1.5f : float.MaxValue;
            float targetX = Mathf.Clamp(startX - toward * _distance, min, max);
            //뒤가 막혔으면 플레이어 머리 위를 넘어 반대편으로
            if (Mathf.Abs(targetX - startX) < _distance * 0.4f && boss.Target != null)
                targetX = Mathf.Clamp(boss.Target.position.x + toward * Mathf.Max(4f, _distance * 0.6f), min, max);

            float airTime = Mathf.Max(0.1f, _beats * BattleBeat.BeatSeconds);
            float height = BossHopHeight;
            float velocityY = 4f * height / airTime;
            float gravity = 8f * height / (airTime * airTime);
            float velocityX = (targetX - startX) / airTime;

            boss.StopMove();
            boss.FaceTarget();
            context.BeginScriptedMotion(gravity);
            context.SetJumpVelocity(velocityY);
            float elapsed = 0f;
            try
            {
                while (elapsed < airTime * 2f)
                {
                    if (elapsed > 0.1f && context.IsGrounded) return;
                    context.SetScriptedVelocity(new Vector2(elapsed < airTime ? velocityX : 0f, 0f));
                    boss.FaceTarget();
                    await UniTask.WaitForFixedUpdate(cancellationToken);
                    elapsed += Time.fixedDeltaTime;
                }
            }
            finally
            {
                context.EndScriptedMotion();
                boss.StopMove();
                boss.FaceTarget();
            }
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader)
            => reader.ReadPositiveFloat(1, "Distance", out _distance) & reader.ReadPositiveFloat(2, "Beats", out _beats);
        #endregion
    }
}
