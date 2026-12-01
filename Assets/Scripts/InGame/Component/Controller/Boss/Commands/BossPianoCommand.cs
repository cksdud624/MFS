using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle.Hazard;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Piano : 피아노 건반 물결 (mori-kit 보스 1장 연속 대지 올리기). 결투장 바닥 전체가 건반이 되어 정한 박 동안 박에 맞춰 파도처럼 계속 오르내린다.
    /// 잔잔한 물결이 늘 흐르고, 파도 간격마다 플레이어 발밑 건반이 박에 맞춰 가장 높이 솟으며 옆 건반이 차례로 따라 솟았다 가라앉는다.
    /// 큰 파도가 지나간 뒤 천장 기둥이 발밑 건반부터 하나 건너 하나씩 찍는다 — 바로 옆 건반으로 비키면 산다. (자세한 움직임은 BossPianoField)
    /// 물결을 깔고 바로 끝난다. 물결은 혼자 이어지므로 보스는 다음 커맨드(대개 Perch로 체공)를 한다.
    /// Param1 = 길이(박), Param2 = 큰 파도 간격(박)
    /// </summary>
    public class BossPianoCommand : BossCommand
    {
        #region Fields
        private float _beats;
        private float _waveBeats;
        #endregion

        #region Public
        public override UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = boss.Target;
            if (target == null) return UniTask.CompletedTask;

            //결투장 바닥 전체에 건반을 깐다. 결투장이 없으면 플레이어 둘레에 깐다
            var arena = boss.Arena;
            float x0, x1;
            if (arena.width > BossPianoKeyWidth)
            {
                x0 = arena.xMin;
                x1 = arena.xMax;
            }
            else
            {
                float half = BossPianoFallbackKeys * BossPianoKeyWidth * 0.5f;
                x0 = target.position.x - half;
                x1 = target.position.x + half;
            }
            //원래 바닥 · 천장을 넘기고, 좁히기 등으로 바뀐 높이는 물결이 매 스텝 다시 잰다
            float floorY = BossAirMotion.FindStaticFloor(target.position.x, target.position.y);
            float ceilingY = BossAirMotion.GetCeiling(boss, floorY);
            BossPianoField.Begin(boss.GameContext, boss.Context, target, x0, x1, floorY, ceilingY, _beats, _waveBeats);
            return UniTask.CompletedTask;
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader)
            => reader.ReadPositiveFloat(1, "Beats", out _beats) & reader.ReadPositiveFloat(2, "WaveBeats", out _waveBeats);
        #endregion
    }
}
