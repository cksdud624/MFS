using System.Runtime.CompilerServices;
using InGame.Battle;

namespace InGame.Component.Controller.Boss
{
    /// <summary>
    /// 보스전의 박자 시계. 보스의 패턴을 음악의 박에 맞추는 커맨드(Sync, UntilBeat)가 같이 쓴다. mori-kit 결투(Duel)의 박 시계를 옮긴 것이다.
    /// 박은 전투의 박자 시계(BattleBeat) 하나로 센다. 플레이어의 정박 판정과 같은 박이다.
    /// 패턴의 0박(Sync)만 보스마다 따로 든다(같은 설계를 쓰는 보스가 둘이어도 서로의 0박을 건드리지 않는다)
    /// </summary>
    public static class BossBeatClock
    {
        #region Fields
        private class State
        {
            //지금 패턴의 0박(박 번호). Sync가 정하고 UntilBeat가 이 박부터 센다
            public double PatternOrigin = double.NaN;
        }

        private static readonly ConditionalWeakTable<ControllerBossAI, State> States = new();
        #endregion

        #region Public
        /// <summary>지금이 몇 박째인지(소수 포함). 전투의 박(BattleBeat)이다</summary>
        public static double Now(ControllerBossAI boss) => BattleBeat.Now;

        /// <summary>박 번호의 시각(초. Time.time)</summary>
        public static float TimeOf(ControllerBossAI boss, double beat) => BattleBeat.TimeOf(beat);

        /// <summary>지금 패턴의 0박을 정한다 (Sync)</summary>
        public static void SetPatternOrigin(ControllerBossAI boss, double beat) => States.GetOrCreateValue(boss).PatternOrigin = beat;

        /// <summary>지금 패턴의 0박. UntilBeat는 같은 패턴의 Sync 뒤에 둔다(앞에 Sync가 없으면 앞 패턴의 0박으로 센다)</summary>
        public static double GetPatternOrigin(ControllerBossAI boss)
        {
            var state = States.GetOrCreateValue(boss);
            if (double.IsNaN(state.PatternOrigin)) state.PatternOrigin = Now(boss);
            return state.PatternOrigin;
        }

        #endregion
    }
}
