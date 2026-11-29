using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Shot : 에너지탄 (mori-kit 기본 패턴). 플레이어 몸 가운데를 겨눠 곧게 날아가는 탄을 박 간격으로 쏜다 — 무빙, 카운터 자세에 닿으면 무효화.
    /// 탄은 유도탄(BossMissile)과 같고 꺾이지만 않는다.
    /// Param1 = 발 수, Param2 = 간격(박)
    /// </summary>
    public class BossShotCommand : BossCommand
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
                var origin = (Vector2)boss.transform.position + new Vector2(0f, BossMissileOriginY);
                Vector2 aim = boss.Target != null ? (Vector2)boss.Target.position + Vector2.up * 1.15f - origin : Vector2.right;
                if (aim.sqrMagnitude < 0.01f) aim = Vector2.right;
                BossMissile.Spawn(boss.GameContext, boss.Context, boss.Target, origin, aim.normalized * BossShotSpeed, 0f);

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
