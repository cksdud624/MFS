using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Spike : 찌르는 데미지 기둥 하나를 세운다 (mori-kit 폭격). 플레이어 움직임을 앞질러 그 자리를 찌른다.
    /// 기둥을 세우고 바로 끝난다(찌르는 것은 기둥이 알아서). 그래서 Hover · Wait 사이에 여러 줄 두면 반박마다 찌를 수 있다.
    /// 피할 시간 보장: 기둥 폭 밖으로 걸어 나갈 시간보다 예고가 짧으면 다음 반박으로 미룬다.
    /// Floor = 플레이어 발밑 바닥에서 위로 BossSpikeFloorLength만큼, Ceiling = 결투장 천장에서 플레이어 발밑까지 아래로.
    /// Param1 = Floor 또는 Ceiling (폭을 바꾸려면 Ceiling:7 처럼 칸 수를 붙인다), Param2 = 예고(박)
    /// </summary>
    public class BossSpikeCommand : BossCommand
    {
        #region Fields
        private string _side;
        private float _width = BossSpikeWidth;
        private float _leadBeats;
        #endregion

        #region Public
        public override UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = boss.Target;
            if (target == null) return UniTask.CompletedTask;

            float now = Time.time;
            float lead = _leadBeats * BattleBeat.BeatSeconds;
            //바닥에서 찌르는 기둥은 바닥 깜빡임 예고를 넉넉히 본다 (반응할 틈)
            if (_side == "Floor") lead = Mathf.Max(lead, BossSpikeFloorMinLeadBeats * BattleBeat.BeatSeconds);
            //앞질러 찌른다: 지금 가로 속도로 예고 시간(최대 0.5초)만큼 간 자리의 80%
            float velocityX = target.TryGetComponent<Rigidbody2D>(out var body) ? body.linearVelocity.x : 0f;
            float x = target.position.x + velocityX * Mathf.Min(0.5f, lead) * 0.8f;
            var arena = boss.Arena;
            if (arena.width > 1f) x = Mathf.Clamp(x, arena.xMin + 0.5f, arena.xMax - 0.5f);

            float halfWidth = _width * 0.5f;
            float strikeTime = now + lead;
            float need = (halfWidth + BossSpikeDodgeMargin) / Mathf.Max(0.1f, BossSpikeDodgeSpeed) + 0.08f;
            if (strikeTime - now < need)
            {
                double beat = BattleBeat.Now + need / BattleBeat.BeatSeconds;
                strikeTime = BattleBeat.TimeOf(System.Math.Ceiling(beat * 2 - 1e-6) / 2);
            }

            float floorY = BossAirMotion.FindFloor(x, target.position.y);
            bool up = _side == "Floor";
            float ceilingY = BossAirMotion.GetCeiling(boss, floorY, x);
            float baseY = up ? floorY : ceilingY;
            float length = up ? BossSpikeFloorLength : ceilingY - floorY;
            BossSpike.Spawn(boss.GameContext, boss.Context, x, halfWidth, baseY, length, up, strikeTime);
            return UniTask.CompletedTask;
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader)
        {
            bool ok = reader.ReadText(1, "Side", out _side) & reader.ReadPositiveFloat(2, "LeadBeats", out _leadBeats);
            if (!ok) return false;
            //폭을 바꾸려면 Ceiling:7 처럼 뒤에 칸 수를 붙인다
            int colon = _side.IndexOf(':');
            if (colon > 0)
            {
                if (!float.TryParse(_side.Substring(colon + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _width) || _width <= 0f)
                    return reader.Error($"Side width must be a positive number (was '{_side}').");
                _side = _side.Substring(0, colon);
            }
            if (_side != "Floor" && _side != "Ceiling")
                return reader.Error($"Side must be Floor or Ceiling (was '{_side}').");
            return true;
        }
        #endregion
    }
}
