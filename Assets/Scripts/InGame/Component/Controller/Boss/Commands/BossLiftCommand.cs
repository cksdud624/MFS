using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle.Feel;
using InGame.Battle.Hazard;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Lift : 플레이어 발밑의 넓은 바닥이 순식간에 솟는다 (mori-kit 대지 올리기). BossLiftLeadBeats 뒤에 다 솟고 BossLiftHoldBeats 동안 유지한 뒤 한 박에 걸쳐 들어간다.
    /// 솟는 동안 그 위 공중의 플레이어를 아래로 끌어당기고, 다 솟은 순간 위에 선 몸을 ‘통’ 튕겨 올린다(BossLiftBounce).
    /// 세우고 바로 끝난다. 뒤에 Spike Ceiling을 두면 솟은 바닥을 찍어 누른다.
    /// Param1 = 폭(칸), Param2 = 높이(칸)
    /// </summary>
    public class BossLiftCommand : BossCommand
    {
        #region Fields
        private float _width;
        private float _height;
        #endregion

        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = boss.Target;
            if (target == null) return;
            float x = BossAirMotion.GetChaseX(boss, target.position.x);
            float floorY = BossAirMotion.FindFloor(boss, x, target.position.y);
            //맵이 좁혀져 있으면 남은 높이에 맞춘다 (천장과 사이에 몸이 들어갈 틈은 남긴다)
            float ceilingY = BossAirMotion.GetCeiling(boss, floorY, x);
            float height = Mathf.Min(_height, ceilingY - floorY - BossLiftMinRoom);
            if (height < 0.5f) return;
            float now = Time.time;
            //바닥에 깜빡이는 예고를 먼저 띄우고 그 뒤에 솟는다 (반응할 틈)
            float riseStart = now + BossAirMotion.Beats(BossFloorWarningBeats);
            float riseEnd = riseStart + BossAirMotion.Beats(BossLiftLeadBeats);
            float holdEnd = riseEnd + BossAirMotion.Beats(BossLiftHoldBeats);
            BossTerrainBlock.SpawnFloor(boss.Battle, x - _width * 0.5f, x + _width * 0.5f, floorY, height, riseEnd, holdEnd, holdEnd + BossAirMotion.Beats(1f), BossLiftBounce, true)
                .WithWarning(riseStart);
            boss.Battle.PlaySound(BattleSynth.SfxGate, 0.5f, 0.7f);
            //예고가 끝나 솟기 시작할 때까지 기다린 뒤 다음 명령으로 (뒤 명령 · 패턴 순서가 예고만큼 같이 밀린다)
            await WaitUntil(riseStart, cancellationToken);
        }
        #endregion

        #region Private
        //그 시각(Time.time)까지 물리 스텝마다 기다린다
        private static async UniTask WaitUntil(float time, CancellationToken cancellationToken)
        {
            while (Time.time < time) await UniTask.Yield(PlayerLoopTiming.FixedUpdate, cancellationToken);
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader)
            => reader.ReadPositiveFloat(1, "Width", out _width) & reader.ReadPositiveFloat(2, "Height", out _height);
        #endregion
    }
}
