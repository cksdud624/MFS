using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle.Feel;
using InGame.Battle.Hazard;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Squeeze : 결투장을 좁힌다 (mori-kit 대지 · 천장 좁히기). 반 박에 걸쳐 바닥 전체가 올라오거나 천장 전체가 내려와 정한 박 동안 유지한다.
    /// 세우고 바로 끝나므로 유지하는 동안 다른 패턴과 겹친다. 좁혀 둔 상태는 전투(BattleContext.IsSqueezed)가 든다. 몸 두 배 남짓(BossSqueezeMinGap)은 늘 남긴다.
    /// Floor = 바닥 BossSqueezeFloorHeight, Ceiling = 천장 BossSqueezeCeilingDrop, Both = 바닥 BossSqueezeBothFloor + 천장 BossSqueezeBothCeiling.
    /// Param1 = Floor · Ceiling · Both, Param2 = 유지(박)
    /// </summary>
    public class BossSqueezeCommand : BossCommand
    {
        #region Fields
        private string _side;
        private float _holdBeats;
        #endregion

        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var arena = boss.Arena;
            if (arena.width <= 1f) return;
            //2026/11/29 : 결투자 발밑이 아니라 결투장 위에서부터 내려가며 찾은 단단한 땅(한쪽 발판 · 움직이는 덩어리는 지나침).
            //예전에는 결투자가 가운데 높은 발판 위(또는 공중)에 있으면 그 발판 높이에서 바닥이 솟아 좁혀진 공간이 엉뚱한 높이에 생겼다.
            //박힌 낙하 기둥도 지나친다. 기둥 윗면에서 바닥이 솟으면 플레이어가 그 아래로 빠져나간다
            float floorY = BossBeatKit.FindSolidGround(boss, arena.center.x, arena.yMax - 0.5f, true);
            float ceilingY = BossAirMotion.GetCeiling(boss, floorY, arena.center.x);
            //바닥(천장)에 깜빡이는 예고를 먼저 띄우고 그 뒤에 움직인다 (반응할 틈)
            float riseStart = Time.time + BossAirMotion.Beats(BossFloorWarningBeats);
            float riseEnd = riseStart + BossAirMotion.Beats(BossSqueezeLeadBeats);
            float holdEnd = riseEnd + BossAirMotion.Beats(_holdBeats);
            float lowerEnd = holdEnd + BossAirMotion.Beats(BossSqueezeLeadBeats);

            bool both = _side == "Both";
            float floorRise = _side == "Floor" ? BossSqueezeFloorHeight : both ? BossSqueezeBothFloor : 0f;
            float ceilingDrop = _side == "Ceiling" ? BossSqueezeCeilingDrop : both ? BossSqueezeBothCeiling : 0f;
            //천장은 결투장 높이와 상관없이 BossSqueezeCeilingRoom만 남기고 내려온다 (결투장이 높으면 정해진 칸 수로는 거의 안 내려와 압박이 없다)
            float room = ceilingY - floorY - floorRise;
            if (ceilingDrop > 0f) ceilingDrop = Mathf.Max(0f, room - BossSqueezeCeilingRoom);

            //좁혀져 있는 동안은 다른 좁히기를 고르지 않는다 (mori-kit). 다 좁혀졌을 때의 바닥 윗면 · 천장 아랫면도 같이 남긴다
            //(2026/11/29 명세서 P2-02 데미지 기둥이 이 공간 안에서만 나오게 그대로 쓴다)
            if (floorRise > 0f || ceilingDrop > 0f)
                boss.Battle.SetSqueeze(lowerEnd, floorY + floorRise, ceilingY - ceilingDrop, ceilingDrop > 0f);
            if (floorRise > 0f)
                boss.Battle.AddSqueezeBlock(BossTerrainBlock.SpawnFloor(boss.Battle, arena.xMin, arena.xMax, floorY, floorRise, riseEnd, holdEnd, lowerEnd, 0f, false).WithWarning(riseStart));
            if (ceilingDrop > 0f)
                boss.Battle.AddSqueezeBlock(BossTerrainBlock.SpawnCeiling(boss.Battle, arena.xMin, arena.xMax, ceilingY, ceilingDrop, riseEnd, holdEnd, lowerEnd).WithWarning(riseStart));
            boss.Battle.PlaySound(BattleSynth.SfxGate, 0.8f, 0.7f);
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
        {
            bool ok = reader.ReadText(1, "Side", out _side) & reader.ReadPositiveFloat(2, "HoldBeats", out _holdBeats);
            if (ok && _side != "Floor" && _side != "Ceiling" && _side != "Both")
                return reader.Error($"Side must be Floor, Ceiling or Both (was '{_side}').");
            return ok;
        }
        #endregion
    }
}
