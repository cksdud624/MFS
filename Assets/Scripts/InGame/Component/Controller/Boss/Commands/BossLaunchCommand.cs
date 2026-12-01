using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle.Hazard;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Launch : 바닥이 ‘통’ 솟아 위에 선 몸을 띄운다 (mori-kit 대지 올려 팅겨내기). 예고 박 뒤에 솟고, 반 박 유지한 뒤 들어간다.
    /// Player = 플레이어 발밑 BossLaunchWidth 폭, Full = 결투장 전체. 세우고 바로 끝난다.
    /// Param1 = Player 또는 Full, Param2 = 예고(박)
    /// </summary>
    public class BossLaunchCommand : BossCommand
    {
        #region Fields
        private string _range;
        private float _leadBeats;
        #endregion

        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = boss.Target;
            if (target == null) return;
            var arena = boss.Arena;
            float x0, x1;
            if (_range == "Full" && arena.width > 1f)
            {
                x0 = arena.xMin;
                x1 = arena.xMax;
            }
            else
            {
                float x = BossAirMotion.GetChaseX(boss, target.position.x);
                x0 = x - BossLaunchWidth * 0.5f;
                x1 = x + BossLaunchWidth * 0.5f;
            }
            float floorY = BossAirMotion.FindFloor(boss, target.position.x, target.position.y);
            //바닥에 깜빡이는 예고를 먼저 띄우고 그 뒤에 솟는다 (반응할 틈)
            float riseStart = Time.time + BossAirMotion.Beats(BossFloorWarningBeats);
            float riseEnd = riseStart + Mathf.Max(0.02f, BossAirMotion.Beats(_leadBeats));
            float holdEnd = riseEnd + BossAirMotion.Beats(BossLaunchHoldBeats);
            BossTerrainBlock.SpawnFloor(boss.Battle, x0, x1, floorY, BossLaunchHeight, riseEnd, holdEnd, holdEnd + 0.25f, BossLaunchSpeed, true)
                .WithWarning(riseStart);
            //예고가 끝나 솟기 시작할 때까지 기다린 뒤 다음 명령으로 (뒤의 천장 찌르기가 솟은 뒤에 오게)
            while (Time.time < riseStart) await UniTask.Yield(PlayerLoopTiming.FixedUpdate, cancellationToken);
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader)
        {
            bool ok = reader.ReadText(1, "Range", out _range) & reader.ReadPositiveFloat(2, "LeadBeats", out _leadBeats);
            if (ok && _range != "Player" && _range != "Full")
                return reader.Error($"Range must be Player or Full (was '{_range}').");
            return ok;
        }
        #endregion
    }
}
