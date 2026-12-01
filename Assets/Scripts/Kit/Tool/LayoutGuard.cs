#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    /// <summary>
    /// 칸이 눌려 글자가 잘리거나 서로 겹치는 것(겹친 칸 때문에 버튼이 안 눌리는 것 포함)을 막는 실행 중 안전장치다.
    ///
    /// 원인: UI Toolkit은 세로로 쌓인 칸들이 부모보다 길면 기본값(flex-shrink 1)으로 각 칸을 내용보다 작게 눌러 버린다.
    ///       그러면 제목 · 탭 · 버튼이 겹쳐 그려지고, 위에 겹친 칸이 클릭을 가로챈다.
    /// 처리: 화면 크기 · 구성이 바뀔 때마다 한 번 훑어서, 내용이 필요로 하는 높이(글자 크기 · 자식 칸 합 · 여백)보다
    ///       작게 눌린 칸은 더 줄어들지 않게(flex-shrink 0) 고친다. 넘치는 부분은 스크롤 영역이 맡는다.
    ///       개발 중에는 고친 칸을 Console로 알려 준다. 스타일에서도 flex-shrink: 0을 주라는 신호다.
    /// FitInside: 스크롤이 없는 고정 화면(타이틀 메뉴 등)은 내용이 넘치면 통째로 줄여(scale) 겹치지 않게 한다.
    /// 짝: tools/uss_lint.py (E6 고정 높이 · E8 Unity가 못 읽는 값), TextGuard(자간 · 좁은 글자).
    /// </summary>
    public static class LayoutGuard
    {
        #region Fields
        //크기가 바뀐 뒤 검사하기까지 모으는 시간(ms). 연달아 바뀌는 동안에는 마지막 한 번만 검사한다
        private const int QueueDelayMs = 120;
        //화면을 연 뒤 그 범위를 검사하기까지 기다리는 시간(ms)
        private const int CheckDelayMs = 80;
        //하나를 고친 뒤 다시 검사하기까지 기다리는 시간(ms). 고치면 배치가 다시 잡힌다
        private const int RecheckDelayMs = 60;
        //필요한 높이가 실제 높이를 이만큼(px)까지 넘는 것은 눌린 것으로 보지 않는다
        private const float SquashTolerance = 1.5f;
        //FitInside가 배율을 다시 넣는 최소 차이. 지금 배율과 이보다 덜 다르면 그대로 둔다
        private const float ScaleEpsilon = 0.01f;
        //로그에 적는 글자의 최대 길이. 넘으면 줄인다
        private const int LogTextLength = 16;

        //예약해 둔 검사. 새로 예약할 때 앞의 것을 멈춘다
        private static IVisualElementScheduledItem _pending;
        //칸마다 내용 때문에 필요한 최소 높이. 검사 한 번 동안만 기억한다
        private static readonly Dictionary<VisualElement, float> RequiredHeights = new();
        //이미 Console에 알린 칸(클래스 + 이름). 같은 칸은 한 번만 알린다
        private static readonly HashSet<string> Told = new();
        #endregion

        #region Public
        /// <summary>루트에 걸어 두면 크기 · 구성이 바뀔 때마다(잠깐 모아서) 검사한다.</summary>
        public static void Watch(VisualElement root)
        {
            root.RegisterCallback<GeometryChangedEvent>(_ => Queue(root), TrickleDown.TrickleDown);
            Queue(root);
        }

        /// <summary>화면을 연 뒤 그 범위만 검사한다. 고친 칸이 있으면 한 번 더 본다.</summary>
        public static void Check(VisualElement scope)
        {
            if (scope == null) return;
            scope.schedule.Execute(() => { if (Fix(scope) > 0) scope.schedule.Execute(() => Fix(scope)).StartingIn(RecheckDelayMs); }).StartingIn(CheckDelayMs);
        }

        /// <summary>검사를 예약한다. 앞서 예약한 검사가 있으면 그것을 멈추고 새로 건다.</summary>
        public static void Queue(VisualElement root)
        {
            _pending?.Pause();
            _pending = root.schedule.Execute(() =>
            {
                //하나를 고치면 배치가 다시 잡히므로 한 번 더 본다 (최대 3번)
                int n = Fix(root);
                if (n > 0) root.schedule.Execute(() => { if (Fix(root) > 0) root.schedule.Execute(() => Fix(root)).StartingIn(RecheckDelayMs); }).StartingIn(RecheckDelayMs);
            }).StartingIn(QueueDelayMs);
        }

        /// <summary>눌린 칸을 더 줄어들지 않게 고치고, 고친 개수를 돌려준다.</summary>
        public static int Fix(VisualElement scope)
        {
            if (scope == null || scope.panel == null) return 0;
            RequiredHeights.Clear();
            MeasureRequiredHeight(scope);
            int n = 0;
            foreach (var kv in RequiredHeights)
            {
                var e = kv.Key;
                var p = e.parent;
                if (p == null || !IsShown(e) || IsScrollInner(p) || IsScrollInner(e)) continue;
                var rs = e.resolvedStyle;
                if (rs.position == Position.Absolute || rs.flexShrink <= 0) continue;
                var pd = p.resolvedStyle.flexDirection;
                //세로로 쌓인 칸만 높이가 눌린다
                if (pd != FlexDirection.Column && pd != FlexDirection.ColumnReverse) continue;
                float h = e.layout.height;
                if (float.IsNaN(h) || kv.Value <= h + SquashTolerance) continue;
                e.style.flexShrink = 0;
                n++;
                string key = string.Join(".", e.GetClasses()) + "|" + e.name;
                if (Told.Add(key))
                    Debug.Log($"[킷 LayoutGuard] 눌린 칸을 고침: {Describe(e)} (높이 {h:0} < 내용 {kv.Value:0}) — 스타일에 flex-shrink: 0 을 주세요.");
            }
            return n;
        }

        /// <summary>
        /// 스크롤이 없는 고정 화면용이다. container의 자식들(세로로 쌓인 것)이 container 안쪽 높이보다 크면 통째로 줄여서(scale) 넘치지 않게 한다.
        /// 창이 커지면 다시 1배로 돌아간다.
        /// </summary>
        public static void FitInside(VisualElement container, float minScale = 0.55f)
        {
            container.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                var rs = container.resolvedStyle;
                float avail = container.layout.height - rs.paddingTop - rs.paddingBottom;
                if (float.IsNaN(avail) || avail <= 0) return;
                float need = 0;
                foreach (var c in container.Children())
                {
                    if (!IsShown(c) || c.resolvedStyle.position == Position.Absolute) continue;
                    need += c.layout.height + c.resolvedStyle.marginTop + c.resolvedStyle.marginBottom;
                }
                float s = need > avail ? Mathf.Max(minScale, avail / need) : 1f;
                var cur = container.resolvedStyle.scale.value;
                if (Mathf.Abs(cur.x - s) > ScaleEpsilon) container.style.scale = new Scale(new Vector2(s, s));
            });
        }
        #endregion

        #region Private
        private static bool IsShown(VisualElement e) => e != null && e.resolvedStyle.display != DisplayStyle.None && e.resolvedStyle.visibility != Visibility.Hidden;

        //ScrollView가 안에 만들어 두는 칸인지. 이 칸들은 내용이 넘치는 것이 정상이라 고치지 않는다
        private static bool IsScrollInner(VisualElement e) =>
            e != null && (e.ClassListContains("unity-scroll-view__content-viewport") || e.ClassListContains("unity-scroll-view__content-container")
                          || e.ClassListContains("unity-scroll-view__content-and-vertical-scroll-container") || e is Scroller);

        /// <summary>칸이 내용 때문에 필요한 최소 높이를 잰다 (재귀. 이번 검사 동안 기억한다).</summary>
        private static float MeasureRequiredHeight(VisualElement e)
        {
            if (RequiredHeights.TryGetValue(e, out var have)) return have;
            if (!IsShown(e)) { RequiredHeights[e] = 0; return 0; }
            var rs = e.resolvedStyle;
            float pad = rs.paddingTop + rs.paddingBottom + rs.borderTopWidth + rs.borderBottomWidth;
            float need = 0;
            if (e is ScrollView)
            {
                //스크롤 영역은 내용이 넘쳐도 된다. 자기 최소 높이만 본다
                need = MinHeightOf(rs);
                foreach (var c in e.Query<VisualElement>().Build()) if (c != e) MeasureRequiredHeight(c);
                RequiredHeights[e] = need;
                return need;
            }
            if (e is TextElement te && !string.IsNullOrEmpty(te.text) && !(e is TextField) && !(e.parent is TextElement))
            {
                float w = e.layout.width - rs.paddingLeft - rs.paddingRight - rs.borderLeftWidth - rs.borderRightWidth;
                if (w > 1 && !float.IsNaN(w))
                    need = te.MeasureTextSize(te.text, w, VisualElement.MeasureMode.Exactly, 0, VisualElement.MeasureMode.Undefined).y + pad;
            }
            bool col = rs.flexDirection == FlexDirection.Column || rs.flexDirection == FlexDirection.ColumnReverse;
            bool wrap = rs.flexWrap != Wrap.NoWrap;
            float sum = 0, max = 0, rowsBottom = 0;
            int kids = 0;
            foreach (var c in e.hierarchy.Children())
            {
                float r = MeasureRequiredHeight(c);
                if (!IsShown(c) || c.resolvedStyle.position == Position.Absolute) continue;
                var cs = c.resolvedStyle;
                float hc = Math.Max(r, MinHeightOf(cs)) + cs.marginTop + cs.marginBottom;
                sum += hc;
                max = Math.Max(max, hc);
                //줄바꿈되는 가로 줄(탭 등)은 실제 놓인 아래 끝까지 본다
                if (wrap && !col && !float.IsNaN(c.layout.yMax)) rowsBottom = Math.Max(rowsBottom, c.layout.y + hc - cs.marginTop);
                kids++;
            }
            if (kids > 0) need = Math.Max(need, (col ? sum : wrap ? Math.Max(max, rowsBottom - rs.paddingTop) : max) + pad);
            need = Math.Max(need, MinHeightOf(rs));
            RequiredHeights[e] = need;
            return need;
        }

        //스타일에 적힌 최소 높이. 적지 않았으면(auto) 0이다
        private static float MinHeightOf(IResolvedStyle rs)
        {
            float m = rs.minHeight.value;
            return float.IsNaN(m) || rs.minHeight.keyword == StyleKeyword.Auto ? 0 : m;
        }

        //로그에 적을 칸의 모습 (형식, 클래스, 글자 앞부분)
        private static string Describe(VisualElement e)
        {
            string cls = string.Join(" ", e.GetClasses());
            string t = e is TextElement te && !string.IsNullOrEmpty(te.text) ? $" \"{(te.text.Length > LogTextLength ? te.text.Substring(0, LogTextLength) + "…" : te.text)}\"" : "";
            return $"{e.GetType().Name}({cls}){t}";
        }
        #endregion
    }
}
#endif
