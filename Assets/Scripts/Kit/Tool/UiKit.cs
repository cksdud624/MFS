#if UNITY_EDITOR
using UnityEngine.UIElements;

namespace Kit.Tool
{
    /// <summary>모든 창이 같이 쓰는 UI 도구. 스크롤 영역은 반드시 여기서 만든다 (막대 모양, 여백, 휠 속도를 하나로 맞춘다).</summary>
    public static class UiKit
    {
        //휠 한 칸에 넘어가는 거리(px). 창마다 따로 주면 스크롤 속도가 달라진다
        private const float WheelScrollSize = 60;

        /// <summary>
        /// 스크롤 영역을 만든다. 막대는 KitStage.uss의 '스크롤 막대' 규칙 하나로 통일되고,
        /// 안쪽 여백은 contentClass(내용 상자에 붙는 클래스)로 준다.
        /// USS에서 '.x > .unity-scroll-view__content-viewport'처럼 내부 구조를 짐작해 고르면 Unity 버전에 따라 맞지 않는다 (tools/uss_lint.py E4).
        /// </summary>
        public static ScrollView Scroll(string cls, string contentClass, ScrollViewMode mode = ScrollViewMode.Vertical)
        {
            var sv = new ScrollView(mode);
            sv.AddToClassList("mori-scroll");
            if (!string.IsNullOrEmpty(cls)) foreach (var c in cls.Split(' ')) sv.AddToClassList(c);
            if (!string.IsNullOrEmpty(contentClass)) sv.contentContainer.AddToClassList(contentClass);
            sv.mouseWheelScrollSize = WheelScrollSize;
            sv.verticalScrollerVisibility = mode == ScrollViewMode.Horizontal ? ScrollerVisibility.Hidden : ScrollerVisibility.Auto;
            sv.horizontalScrollerVisibility = mode == ScrollViewMode.Vertical ? ScrollerVisibility.Hidden : ScrollerVisibility.Auto;
            return sv;
        }
    }
}
#endif
