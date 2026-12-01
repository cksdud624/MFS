using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Sync : 다음 박 격자까지 기다렸다가, 그 박을 이 패턴의 0박으로 삼는다. 패턴이 음악의 마디나 박에 맞춰 시작하게 한다.
    /// 뒤의 UntilBeat가 이 0박부터 센다. 패턴의 맨 앞에 둔다. 박은 전투의 박자 시계(BattleContext.Beat)로 세고, 0박은 보스가 든다(ControllerBossAI.PatternOriginBeat).
    /// Param1 = 격자(박). 4면 마디 첫 박, 2면 반 마디, 1이면 다음 박
    /// </summary>
    public class BossSyncCommand : BossCommand
    {
        #region Fields
        private float _grid;
        #endregion

        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            double now = boss.Battle.Beat.Now;
            //바로 그 박 위에 있으면 기다리지 않는다
            double origin = Math.Ceiling(now / _grid - 1e-4) * _grid;
            boss.SetPatternOriginBeat(origin);
            float until = boss.Battle.Beat.TimeOf(origin);
            //보스 AI는 물리 스텝마다 판단하므로 기다림도 물리 스텝에 맞춘다
            while (Time.time < until)
                await UniTask.WaitForFixedUpdate(cancellationToken);
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader) => reader.ReadPositiveFloat(1, "Grid", out _grid);
        #endregion
    }
}
