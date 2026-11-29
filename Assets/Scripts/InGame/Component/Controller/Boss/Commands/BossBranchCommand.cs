using System.Threading;
using Cysharp.Threading.Tasks;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Branch : 갈림길. 바로 앞의 공격이 맞았는지(Hit) · 빗나갔는지(Miss) 보고, 조건이 맞으면 다음 줄을 정한 수만큼 건너뛴다.
    /// 예: "Branch Hit 1" 다음에 "Recover 1.5"를 두면 돌진이 빗나갔을(통과당했을) 때만 후딜이 생기고, 맞혔으면 바로 다음 기술로 밀어붙인다.
    /// 카운터로 받아내진 경우는 패턴 자체가 끊기므로 여기까지 오지 않는다.
    /// Param1 = Hit 또는 Miss, Param2 = 건너뛸 줄 수
    /// </summary>
    public class BossBranchCommand : BossCommand
    {
        #region Fields
        private bool _whenHit;
        private int _skip;
        #endregion

        #region Public
        public override UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool hit = boss.Context.IsAttackHit;
            if (hit == _whenHit) boss.PendingSkip = _skip;
            return UniTask.CompletedTask;
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader)
        {
            bool ok = reader.ReadText(1, "When", out string when) & reader.ReadPositiveFloat(2, "Skip", out float skip);
            if (!ok) return false;
            if (when != "Hit" && when != "Miss") return reader.Error($"When must be Hit or Miss (was '{when}').");
            _whenHit = when == "Hit";
            _skip = UnityEngine.Mathf.RoundToInt(skip);
            return true;
        }
        #endregion
    }
}
