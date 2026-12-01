using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle.Feel;
using InGame.Battle.Hazard;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Quake : 결투자 발밑에서 양옆으로 바닥을 타고 퍼지는 충격파를 보낸다 (거대 패턴 3막: 내려찍기의 여파 — 점프로 넘는다).
    /// 대개 내려찍기(Leap · Dive → Attack) 바로 뒤에 두어, 앞 줄의 예고가 그대로 이 충격파의 예고가 된다.
    /// 첫 충격파는 바로 나가고, 여러 번이면 그 뒤로 Param2 박 간격(정박)마다 다시 보낸다. 카운터 자세로 막을 수 없다.
    /// Param1 = 번수, Param2 = 간격(박)
    /// </summary>
    public class BossQuakeCommand : BossCommand
    {
        #region Fields
        private float _waves;
        private float _gapBeats;
        #endregion

        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            int waves = Mathf.Max(1, Mathf.RoundToInt(_waves));
            for (int wave = 0; wave < waves; wave++)
            {
                if (wave > 0)
                {
                    //다음 충격파는 정박에 (그 전 반 박 동안 몸에 예고)
                    double next = System.Math.Ceiling(boss.Battle.Beat.Now + _gapBeats - 1e-6);
                    float strikeTime = boss.Battle.Beat.TimeOf(next);
                    boss.Context.SetMovePhase(BossMovePhase.Windup, Time.time, strikeTime, ThreatKind.Low);
                    boss.Battle.SetThreat(boss.transform, strikeTime, ThreatKind.Low);
                    while (Time.time < strikeTime) await UniTask.WaitForFixedUpdate(cancellationToken);
                }
                cancellationToken.ThrowIfCancellationRequested();
                Send(boss);
            }
        }
        #endregion

        #region Private
        private static void Send(ControllerBossAI boss)
        {
            Vector2 feet = boss.transform.position;
            float floorY = BossAirMotion.FindFloor(boss, feet.x, feet.y + 0.5f);
            var size = new Vector2(BossQuakeThickness, BossQuakeHeight);
            float now = Time.time;
            for (int side = -1; side <= 1; side += 2)
            {
                var center = new Vector2(feet.x + side * 0.9f, floorY + BossQuakeHeight * 0.5f);
                BossWallHazard.Spawn(boss.GameContext, boss.Context, center, size, side * BossQuakeSpeed, now, boss.Arena, false, BossQuakePower);
            }
            boss.Context.SetMovePhase(BossMovePhase.Strike, now, now + BeatSeconds * 0.5f, ThreatKind.Low);
            var at = new Vector3(feet.x, floorY, 0f);
            boss.Battle.PlaySound(BattleSynth.DrumKick, 0.9f, 0.75f);
            boss.Battle.RequestFeel(0.03f, 12f);
            boss.Battle.RequestHLine(at, StageColorJump, 0.5f, 6f, 0.35f, 3f);
            boss.Battle.RequestSparks(at, StageColorJump, 10, -90f, 80f, 120f, 320f, 0.4f, 2.5f, false);
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader)
            => reader.ReadPositiveFloat(1, "Waves", out _waves) & reader.ReadPositiveFloat(2, "GapBeats", out _gapBeats);
        #endregion
    }
}
