#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    /// <summary>
    /// 글자가 한두 자씩 세로로 떨어지는 것을 막는 실행 중 안전장치다 (스타일 검사 tools/uss_lint.py와 짝).
    /// 화면을 그린 다음 프레임에 한 번 훑어서
    ///  · 자간이 있는데 줄바꿈이 켜진 글자 → 한 줄로 (Unity가 자간을 빼고 폭을 재서 마지막 글자가 떨어진다)
    ///  · 줄 안에서 눌려 글자 두 개 폭보다 좁아진 짧은 글자 → 한 줄 + 줄어들지 않게
    /// 로 고친다. 고친 것이 있으면 개발 중에 Console로 알려 준다 (스타일을 고치라는 신호다).
    /// 또 개발 중에는 글자가 자기 칸이나 부모 칸 밖으로 나가는지 점검해 경고한다 (LayoutGuard).
    /// </summary>
    public static class TextGuard
    {
        #region Fields
        //화면을 그린 뒤 검사하기까지 기다리는 시간(ms). 그린 다음 프레임에 본다
        private const int FixDelayMs = 30;
        //이보다 큰 자간이 걸려 있으면 자간이 있는 글자로 본다
        private const float LetterSpacingMin = 0.01f;
        //폭이 글자 크기의 이 배수보다 좁으면 눌린 글자로 본다 (글자 두 개 남짓)
        private const float SqueezedWidthPerFontSize = 2.2f;
        //이 글자 수 이하의 글자는 좁아도 눌린 것으로 보지 않는다
        private const int SqueezedTextLengthMin = 2;
        //칸 높이나 부모 칸을 이만큼(px)까지 넘는 것은 잘린 것으로 보지 않는다
        private const float ClipTolerance = 2;
        //로그에 적는 글자의 최대 길이. 넘으면 줄인다
        private const int LogTextLength = 24;

        //이미 알린 것(글자 + 이유). 같은 글자는 한 번만 알린다
        private static readonly HashSet<string> Told = new();
        #endregion

        #region Public
        /// <summary>scope 아래의 글자를 다음 프레임에 한 번 검사하도록 걸어 둔다. 칸 배치 검사(LayoutGuard)도 같이 건다.</summary>
        public static void Schedule(VisualElement scope)
        {
            if (scope == null) return;
            scope.schedule.Execute(() => Fix(scope)).StartingIn(FixDelayMs);
            LayoutGuard.Check(scope);
        }

        /// <summary>세로로 떨어지는 글자를 한 줄로 고치고, 고친 개수를 돌려준다.</summary>
        public static int Fix(VisualElement scope)
        {
            int n = 0;
            scope.Query<Label>().ForEach(l =>
            {
                if (l.resolvedStyle.display == DisplayStyle.None || string.IsNullOrEmpty(l.text)) return;
                bool wraps = l.resolvedStyle.whiteSpace == WhiteSpace.Normal;
                if (!wraps) return;
                float ls = l.resolvedStyle.letterSpacing;
                float fs = l.resolvedStyle.fontSize;
                float w = l.layout.width;
                bool spaced = ls > LetterSpacingMin;
                bool squeezed = !float.IsNaN(w) && w > 0 && w < fs * SqueezedWidthPerFontSize && l.text.Length > SqueezedTextLengthMin && l.text.IndexOf('\n') < 0;
                if (!spaced && !squeezed) return;
                l.style.whiteSpace = WhiteSpace.NoWrap;
                if (squeezed) l.style.flexShrink = 0;
                n++;
                Debug.Log($"[킷 TextGuard] 한 줄로 고침: \"{Short(l.text)}\" (클래스 {string.Join(" ", l.GetClasses())}, 자간 {ls:0.#}, 폭 {w:0})");
            });
            CheckClip(scope);
            return n;
        }
        #endregion

        #region Private
        private static string Short(string t) => t.Length > LogTextLength ? t.Substring(0, LogTextLength) + "…" : t;

        /// <summary>
        /// 개발 중 점검이다. 글자가 자기 칸보다 크거나(고정 높이) 부모 칸 밖으로 나가면 Console에 알린다.
        /// 같은 글자는 한 번만 알린다.
        /// </summary>
        private static void CheckClip(VisualElement scope)
        {
            scope.Query<Label>().ForEach(l =>
            {
                if (l.resolvedStyle.display == DisplayStyle.None || string.IsNullOrEmpty(l.text) || l.resolvedStyle.position == Position.Absolute) return;
                var r = l.layout;
                if (float.IsNaN(r.width) || r.width <= 0 || r.height <= 0) return;
                var need = l.MeasureTextSize(l.text, r.width - l.resolvedStyle.paddingLeft - l.resolvedStyle.paddingRight, VisualElement.MeasureMode.Exactly, 0, VisualElement.MeasureMode.Undefined);
                float inner = r.height - l.resolvedStyle.paddingTop - l.resolvedStyle.paddingBottom;
                string why = null;
                if (need.y > inner + ClipTolerance) why = $"칸 높이 {inner:0} < 글자 {need.y:0}";
                else
                {
                    //부모 칸 밖으로 삐져나온 글자다 (부모가 잘라 내면 잘려 보이고, 아니면 옆 칸을 덮는다)
                    var p = l.parent;
                    if (p != null && !p.ClassListContains("unity-scroll-view__content-container"))
                    {
                        var wb = l.worldBound; var pb = p.worldBound;
                        if (wb.yMax > pb.yMax + ClipTolerance || wb.xMax > pb.xMax + ClipTolerance || wb.yMin < pb.yMin - ClipTolerance || wb.xMin < pb.xMin - ClipTolerance)
                            why = $"부모 칸({string.Join(" ", p.GetClasses())}) 밖으로 나감";
                    }
                }
                if (why == null || !Told.Add(l.text + why)) return;
                Debug.LogWarning($"[킷 LayoutGuard] 글자가 잘림: \"{Short(l.text)}\" (클래스 {string.Join(" ", l.GetClasses())}) — {why}");
            });
        }
        #endregion
    }
}
#endif
