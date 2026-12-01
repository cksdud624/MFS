#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    //SpriteEditor의 머리 줄 펼침 메뉴, 편집기 위에 뜨는 창, 그림 칸 아래 단추 줄 묶기
    public sealed partial class SpriteEditor
    {
        #region Private - Menu
        /// <summary>머리 줄에 펼침 메뉴 단추를 달고, 펼쳐지는 칸을 돌려준다. 칸의 모양은 KitStage.uss(ae-menu-pop)다.</summary>
        private VisualElement Menu(VisualElement bar, string label)
        {
            var panel = El(Root, "ae-col");
            panel.AddToClassList("ae-menu-pop");
            panel.style.display = DisplayStyle.None;
            Button trigger = null;
            trigger = Btn(bar, label + " ▾", null);
            trigger.AddToClassList("wb-menu");
            trigger.clicked += () =>
            {
                bool open = panel.resolvedStyle.display == DisplayStyle.None;
                HideMenus();
                if (!open) return;
                var tb = trigger.worldBound; var rb = Root.worldBound;
                panel.style.left = tb.xMin - rb.xMin;
                panel.style.top = tb.yMax - rb.yMin + 2;
                panel.style.display = DisplayStyle.Flex;
                panel.BringToFront();
            };
            _menus.Add((trigger, panel));
            if (!_menuHooked)
            {
                _menuHooked = true;
                //메뉴 밖을 누르면 닫는다
                Root.RegisterCallback<PointerDownEvent>(e =>
                {
                    var t = e.target as VisualElement;
                    foreach (var (tr, pn) in _menus) if (Inside(t, tr) || Inside(t, pn)) return;
                    HideMenus();
                }, TrickleDown.TrickleDown);
            }
            return panel;
        }

        private static bool Inside(VisualElement t, VisualElement p) { for (var x = t; x != null; x = x.parent) if (x == p) return true; return false; }

        private void HideMenus() { foreach (var (_, pn) in _menus) pn.style.display = DisplayStyle.None; }

        /// <summary>메뉴 칸에 항목을 단다. 누르면 메뉴를 닫고 실행한다.</summary>
        private Button MenuItem(VisualElement panel, string text, Action a, string tip)
        {
            var b = Btn(panel, text, () => { HideMenus(); a(); }, tip);
            b.style.unityTextAlign = TextAnchor.MiddleLeft;
            return b;
        }
        #endregion

        #region Private - Dialog
        /// <summary>편집기 위에 뜨는 창(닫기 단추 · 바깥을 누르면 닫힘)을 만든다. 처음엔 숨겨 둔다.</summary>
        private VisualElement Dlg(string titleText, float width, out VisualElement card)
        {
            var d = El(Root, "ae-dlg");
            d.style.display = DisplayStyle.None;
            card = El(d, "ae-dlg-card");
            card.style.width = width;
            var head = El(card, "ae-row");
            var t = Lbl(head, titleText, "ae-dlg-t"); t.style.flexGrow = 1;
            Btn(head, "닫기", () => d.style.display = DisplayStyle.None, "닫기 · 창 바깥을 눌러도 닫혀요");
            d.RegisterCallback<PointerDownEvent>(e => { if (e.target == d) d.style.display = DisplayStyle.None; });
            return d;
        }

        private static void ShowDlg(VisualElement d)
        {
            if (d == null) return;
            d.style.display = DisplayStyle.Flex;
            d.BringToFront();
        }
        #endregion

        #region Private - Layout
        /// <summary>
        /// 그림 칸과 타임라인 사이의 줄들(재생 · 프레임 · 레이어 · 어니언 · 레이어 속성 …)을 한 흐름으로 묶는다.
        /// 한 줄에 들어가는 만큼 붙여 놓고 넘치면 다음 줄로 간다. 줄마다 따로 두면 빈자리가 많이 남는다.
        /// </summary>
        private void PackControlRows(VisualElement main)
        {
            int from = main.IndexOf(_view) + 1, to = main.IndexOf(_tlBox);
            if (from <= 0 || to <= from) return;
            var rows = new List<VisualElement>();
            for (int i = from; i < to; i++)
            {
                var e = main[i];
                if (e.ClassListContains("ae-row") || e.ClassListContains("ae-wrap")) rows.Add(e);
            }
            if (rows.Count == 0) return;
            var flow = new VisualElement();
            flow.style.flexDirection = FlexDirection.Row;
            flow.style.flexWrap = Wrap.Wrap;
            flow.style.alignItems = Align.Center;
            flow.style.flexShrink = 0;
            main.Insert(main.IndexOf(rows[0]), flow);
            foreach (var e in rows)
            {
                flow.Add(e);
                e.style.marginRight = 10;
                e.style.marginBottom = 2;
                e.style.flexShrink = 0;
                e.style.flexWrap = Wrap.Wrap;            //줄 하나가 칸보다 넓으면 그 줄만 안에서 접는다
                e.style.maxWidth = Length.Percent(100);
                foreach (var c in e.Children()) c.style.flexShrink = 0;
            }
        }
        #endregion
    }
}
#endif
