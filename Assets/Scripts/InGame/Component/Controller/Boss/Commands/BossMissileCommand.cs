using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Missile : 유도탄을 정한 박 간격으로 여러 발 쏜다 (mori-kit 보스 1장 유도탄 소량 · 대량).
    /// 한 발씩 위쪽 양옆으로 번갈아 퍼져 나가 플레이어를 따라가다가 방향을 고정하고, 지형에 박히면 잠시 남았다 사라진다.
    /// 카운터 자세에 닿으면 무효화되어 없어진다(받아내기로 세지 않는다). 첫 발은 바로 나가고 마지막 발을 쏘면 끝난다.
    /// 속도 · 유도 · 수명 · 위력은 GameDefine의 BossMissile 값이다.
    /// Param1 = 발 수, Param2 = 간격(박)
    /// </summary>
    public class BossMissileCommand : BossCommand
    {
        #region Fields
        private float _count;
        private float _intervalBeats;
        #endregion

        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(_count));
            float interval = _intervalBeats * BattleBeat.BeatSeconds;
            boss.StopMove();
            for (int i = 0; i < count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                boss.FaceTarget();
                float facing = boss.Context.Direction == Direction.Left ? -1f : 1f;
                float angle = Mathf.PI * 0.5f + (i % 2 == 0 ? 1f : -1f) * BossMissileSpread;
                var velocity = new Vector2(Mathf.Cos(angle) * facing, Mathf.Sin(angle)) * BossMissileSpeed;
                var origin = (Vector2)boss.transform.position + new Vector2(0f, BossMissileOriginY);
                BossMissile.Spawn(boss.GameContext, boss.Context, boss.Target, origin, velocity);

                if (i == count - 1) break;
                float until = Time.time + interval;
                while (Time.time < until)
                    await UniTask.WaitForFixedUpdate(cancellationToken);
            }
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader)
            => reader.ReadPositiveFloat(1, "Count", out _count) & reader.ReadPositiveFloat(2, "IntervalBeats", out _intervalBeats);
        #endregion
    }
}
