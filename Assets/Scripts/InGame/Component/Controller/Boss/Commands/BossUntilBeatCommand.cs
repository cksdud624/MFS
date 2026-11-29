using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// UntilBeat : 이 패턴의 0박(Sync)부터 센 박이 될 때까지 기다린다. 이미 지났으면 바로 끝난다.
    /// Wait(초)와 달리 앞의 Approach가 일찍 끝나든 늦게 끝나든 정한 박에 맞춰 다음 커맨드(대개 Attack)가 나간다.
    /// 반박은 0.5로 적는다. 같은 패턴의 앞에 Sync를 둔다. 박 시계는 BossBeatClock이다.
    /// Param1 = 박
    /// </summary>
    public class BossUntilBeatCommand : BossCommand
    {
        #region Fields
        private float _beat;
        //기다리는 박 (패턴의 0박부터). 다음 타격 예고(BattleCues)가 읽는다
        public float Beat => _beat;
        #endregion

        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            float until = BossBeatClock.TimeOf(boss, BossBeatClock.GetPatternOrigin(boss) + _beat);
            while (Time.time < until)
                await UniTask.WaitForFixedUpdate(cancellationToken);
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader) => reader.ReadPositiveFloat(1, "Beat", out _beat);
        #endregion
    }
}
