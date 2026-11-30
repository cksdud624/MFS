using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Squeeze : 결투장을 좁힌다 (mori-kit 대지 · 천장 좁히기). 반 박에 걸쳐 바닥 전체가 올라오거나 천장 전체가 내려와 정한 박 동안 유지한다.
    /// 세우고 바로 끝나므로 유지하는 동안 다른 패턴과 겹친다. 몸 두 배 남짓(BossSqueezeMinGap)은 늘 남긴다.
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
        //좁혀진 맵이 다 돌아오는 시각 (Time.time). 그 전에는 좁혀져 있다
        private static float _squeezedUntil = -1f;
        //플레이를 다시 시작하면 Time.time이 처음부터 세므로 지난 플레이의 값은 무시한다
        public static bool IsSqueezed => Time.time < _squeezedUntil && _squeezedUntil - Time.time < 120f;
        //천장이 내려와 있는 좁히기인지 (아래쪽 패턴으로 몰아붙인다)
        private static bool _ceilingSqueezed;
        public static bool IsCeilingSqueezed => IsSqueezed && _ceilingSqueezed;
        //2026/11/29 : 마지막 좁히기가 다 됐을 때의 바닥 윗면 · 천장 아랫면 (명세서 P2-02 데미지 기둥이 이 공간 안에서만 나오게 그대로 쓴다)
        public static float SqueezedFloorTop { get; private set; }
        public static float SqueezedCeilingBottom { get; private set; }
        //2026/11/30 : 마지막 좁히기로 세운 덩어리들 (압축 패턴이 길어지면 유지를 늘린다)
        private static readonly System.Collections.Generic.List<BossTerrainBlock> _blocks = new();

        /// <summary>
        /// 지금 좁혀져 있으면 그 시각(Time.time)까지 유지를 늘린다 (2026/11/30). 압축 패턴(CompressCycles)의 고화질 그림이 길게 지나가
        /// 사이클이 표의 유지 박보다 늦게 끝날 때 맵이 먼저 풀리지 않게 한다. 표의 유지가 더 길면 그대로 둔다
        /// </summary>
        public static void ExtendHold(float holdEnd)
        {
            if (!IsSqueezed) return;
            bool extended = false;
            foreach (var block in _blocks)
                if (block != null && block.ExtendHold(holdEnd)) extended = true;
            if (extended) _squeezedUntil = Mathf.Max(_squeezedUntil, holdEnd + BossAirMotion.Beats(BossSqueezeLeadBeats));
        }

        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var arena = boss.Arena;
            if (arena.width <= 1f) return;
            //2026/11/29 : 결투자 발밑이 아니라 결투장 위에서부터 내려가며 찾은 단단한 땅(한쪽 발판 · 움직이는 덩어리는 지나침).
            //예전에는 결투자가 가운데 높은 발판 위(또는 공중)에 있으면 그 발판 높이에서 바닥이 솟아 좁혀진 공간이 엉뚱한 높이에 생겼다
            //박힌 낙하 기둥도 지나친다 (기둥 윗면에서 바닥이 솟아 플레이어가 그 아래로 빠져나가던 것)
            float floorY = BossBeatKit.FindSolidGround(arena.center.x, arena.yMax - 0.5f, true);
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

            //좁혀져 있는 동안은 다른 좁히기를 고르지 않는다 (mori-kit)
            if (floorRise > 0f || ceilingDrop > 0f) _squeezedUntil = Mathf.Max(_squeezedUntil, lowerEnd);
            if (floorRise > 0f || ceilingDrop > 0f)
            {
                SqueezedFloorTop = floorY + floorRise;
                SqueezedCeilingBottom = ceilingY - ceilingDrop;
            }
            if (floorRise > 0f || ceilingDrop > 0f) _blocks.Clear();
            if (ceilingDrop > 0f) _ceilingSqueezed = true;
            else if (floorRise > 0f) _ceilingSqueezed = false;
            if (floorRise > 0f)
                _blocks.Add(BossTerrainBlock.SpawnFloor(arena.xMin, arena.xMax, floorY, floorRise, riseEnd, holdEnd, lowerEnd, 0f, false).WithWarning(riseStart));
            if (ceilingDrop > 0f)
                _blocks.Add(BossTerrainBlock.SpawnCeiling(arena.xMin, arena.xMax, ceilingY, ceilingDrop, riseEnd, holdEnd, lowerEnd).WithWarning(riseStart));
            BattleSfx.Play(BattleSynth.SfxGate, 0.8f, 0.7f);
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
