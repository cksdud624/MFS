using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle.Feel;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Name : 체력바 아래에 띄운 패턴 이름을 바꾼다 (mori-kit 페이크).
    ///  · Fake = 다른 패턴인 척 그 단계에서 쓰는 다른 보스 1장 패턴 이름을 아무거나 띄운다
    ///  · Real = 이 패턴의 진짜 이름으로 되돌리고 진짜 신호(번쩍 · 금속음)를 준다 — 이 직후 카운터 자세
    /// Param1 = Fake · Real
    /// </summary>
    public class BossNameCommand : BossCommand
    {
        #region Fields
        private string _mode;
        #endregion

        #region Public
        public override UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_mode == "Fake")
            {
                string name = PickFakeName(boss);
                if (!string.IsNullOrEmpty(name))
                {
                    boss.Context.SetPatternName(name);
                    boss.Battle.ShowCueAbove(boss.transform, CueThreatHeight + 1.4f, name, CueInfoColor, 0.85f);
                }
                return UniTask.CompletedTask;
            }

            if (boss.TryGetPattern(boss.CurrentPatternId, out var pattern)) boss.Context.SetPatternName(pattern.Name);
            boss.Battle.RequestFlash(BossFakeRevealFlash);
            boss.Battle.ShowCueAbove(boss.transform, CueThreatHeight + 1.4f, "페이크!", CueStanceColor, 1.1f);
            boss.Battle.PlaySound(BattleSynth.AtkMech, 0.8f, 1.6f);
            return UniTask.CompletedTask;
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader)
        {
            bool ok = reader.ReadText(1, "Mode", out _mode);
            if (ok && _mode != "Fake" && _mode != "Real")
                return reader.Error($"Mode must be Fake or Real (was '{_mode}').");
            return ok;
        }
        #endregion

        #region Private
        //지금 단계에서 쓰는 다른 보스 1장 패턴 이름 하나 (카운터 패턴은 빼서 진짜처럼 보이게)
        private static string PickFakeName(ControllerBossAI boss)
        {
            string picked = null;
            int seen = 0;
            foreach (long id in BossChapterOnePatterns)
            {
                if (id == boss.CurrentPatternId || id == 111 || id == 112) continue;
                if (!boss.TryGetPattern(id, out var pattern) || !boss.IsPatternInPhase(pattern, boss.Phase)) continue;
                seen++;
                if (Random.Range(0, seen) == 0) picked = pattern.Name;
            }
            return picked;
        }
        #endregion
    }
}
