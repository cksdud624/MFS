using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle.Feel;
using InGame.Battle.Hazard;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Throw : 맵 덩어리를 뽑아 들고 예고 박 뒤에 플레이어 쪽으로 아주 빠르게 던진다 (mori-kit 맵 뽑아 던지기).
    /// 점프로 넘을 수 있는 높이다. 카운터 자세로는 막지 못하지만, 닿기 직전 ThrowBreakWindow 안에 카운터 자세면 부서진다(카운터 성공은 아님).
    /// 세우고 바로 끝난다.
    /// Param1 = 예고(박)
    /// </summary>
    public class BossThrowCommand : BossCommand
    {
        #region Fields
        private float _leadBeats;
        #endregion

        #region Public
        public override UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            boss.FaceTarget();
            float direction = boss.Context.Direction == Direction.Left ? -1f : 1f;
            Vector2 position = boss.transform.position;
            float floorY = BossAirMotion.FindFloor(boss, position.x, position.y);
            float halfBody = boss.Context.ObjectData.ColliderSize.x * 0.5f;
            var center = new Vector2(position.x + direction * (halfBody + BossThrowWidth * 0.5f), floorY + 0.15f + BossThrowHeight * 0.5f);
            float armTime = Time.time + BossAirMotion.Beats(_leadBeats);
            BossWallHazard.Spawn(boss.GameContext, boss.Context, center, new Vector2(BossThrowWidth, BossThrowHeight),
                direction * BossThrowSpeed, armTime, boss.Arena, true, BossThrowPower);
            boss.Battle.PlaySound(BattleSynth.DrumTom, 0.6f, 0.7f);
            return UniTask.CompletedTask;
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader) => reader.ReadPositiveFloat(1, "LeadBeats", out _leadBeats);
        #endregion
    }
}
