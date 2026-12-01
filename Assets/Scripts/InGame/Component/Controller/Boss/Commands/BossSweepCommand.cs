using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle.Hazard;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Sweep : 결투자 쪽 끝에서 반대쪽 끝으로 데미지 기둥을 쓸어 보낸다 (mori-kit 움직이는 데미지 기둥).
    /// Floor = 바닥에서 BossSweepFloorHeight 높이(점프로 넘는다), Ceiling = 천장에서 바닥 + BossSweepCeilingGap까지(서 있으면 지나간다), Random = 둘 중 무작위.
    /// 예고 박 동안 끝에서 옅게 보이다가 날아간다. 세우고 바로 끝난다. 앞에 Perch를 두면 결투자가 끝 위로 비켜서 체공한다.
    /// Param1 = Floor · Ceiling · Random, Param2 = 예고(박)
    /// </summary>
    public class BossSweepCommand : BossCommand
    {
        #region Fields
        private string _side;
        private float _leadBeats;
        #endregion

        #region Public
        public override UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var arena = boss.Arena;
            var target = boss.Target;
            if (arena.width <= 1f || target == null) return UniTask.CompletedTask;

            //결투자가 플레이어 오른쪽이면 오른쪽 끝에서 왼쪽으로
            float side = boss.transform.position.x >= target.position.x ? 1f : -1f;
            bool top = _side == "Ceiling" || (_side == "Random" && Random.value < 0.5f);
            float floorY = BossAirMotion.FindFloor(boss, target.position.x, target.position.y);
            float ceilingY = BossAirMotion.GetCeiling(boss, floorY, target.position.x);
            float topLength = ceilingY - (floorY + BossSweepCeilingGap);
            if (top && topLength < 0.5f) top = false;

            float height = top ? topLength : BossSweepFloorHeight;
            float centerY = top ? ceilingY - height * 0.5f : floorY + height * 0.5f;
            float startX = side > 0f ? arena.xMax - BossSweepWidth * 0.5f : arena.xMin + BossSweepWidth * 0.5f;
            float armTime = Time.time + BossAirMotion.Beats(_leadBeats);
            BossWallHazard.Spawn(boss.GameContext, boss.Context, new Vector2(startX, centerY), new Vector2(BossSweepWidth, height),
                -side * BossSweepSpeed, armTime, arena, false, BossSweepPower);
            return UniTask.CompletedTask;
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader)
        {
            bool ok = reader.ReadText(1, "Side", out _side) & reader.ReadPositiveFloat(2, "LeadBeats", out _leadBeats);
            if (ok && _side != "Floor" && _side != "Ceiling" && _side != "Random")
                return reader.Error($"Side must be Floor, Ceiling or Random (was '{_side}').");
            return ok;
        }
        #endregion
    }
}
