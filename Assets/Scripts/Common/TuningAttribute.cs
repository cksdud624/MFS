using System;

namespace Common
{
    /// <summary>
    /// 전투 수치(CombatTuning) 칸에 붙여 작업 오버레이의 수치 조절 창이 읽는 한국어 이름, 묶음, 범위를 적는다. 게임 동작에는 쓰지 않는다
    /// </summary>
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class TuningAttribute : Attribute
    {
        #region Fields
        //조절 창에서 묶어 보여줄 이름
        public readonly string Group;
        //조절 창에 띄울 이름
        public readonly string Label;
        //슬라이더 범위와 한 칸
        public readonly float Min, Max, Step;
        #endregion

        #region Init
        public TuningAttribute(string group, string label, float min, float max, float step = 0f)
        {
            Group = group;
            Label = label;
            Min = min;
            Max = max;
            Step = step;
        }
        #endregion
    }
}
