using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Mori.Core.Art;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Client
{
    // 도트 편집기(SpriteEditor) 나눈 파일 — 머리 줄 펼침 메뉴 · 단추 줄 묶기 · 떠 있는 컬러 창 (2026/11/30 정리: 한 파일 35만 자를 역할별로 나눔. 필드는 모두 SpriteEditor.cs 에)
    public sealed partial class SpriteEditor
    {
        VisualElement Menu(VisualElement bar, string label)
        {
            var panel = El(Root, "ae-col");
            panel.style.position = Position.Absolute;
            panel.style.display = DisplayStyle.None;
            panel.style.backgroundColor = new Color(0.086f, 0.102f, 0.141f, 0.99f);
            panel.style.borderTopWidth = panel.style.borderBottomWidth = panel.style.borderLeftWidth = panel.style.borderRightWidth = 1;
            var bc = new Color(0.36f, 0.41f, 0.52f);
            panel.style.borderTopColor = panel.style.borderBottomColor = panel.style.borderLeftColor = panel.style.borderRightColor = bc;
            panel.style.borderTopLeftRadius = panel.style.borderTopRightRadius = panel.style.borderBottomLeftRadius = panel.style.borderBottomRightRadius = 6;
            panel.style.paddingTop = panel.style.paddingBottom = panel.style.paddingLeft = panel.style.paddingRight = 4;
            panel.style.minWidth = 220;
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
            menus.Add((trigger, panel));
            if (!menuHooked)
            {
                menuHooked = true;
                // 메뉴 밖을 누르면 닫는다
                Root.RegisterCallback<PointerDownEvent>(e =>
                {
                    var t = e.target as VisualElement;
                    foreach (var (tr, pn) in menus) if (Inside(t, tr) || Inside(t, pn)) return;
                    HideMenus();
                }, TrickleDown.TrickleDown);
            }
            return panel;
        }

        static bool Inside(VisualElement t, VisualElement p) { for (var x = t; x != null; x = x.parent) if (x == p) return true; return false; }

        void HideMenus() { foreach (var (_, pn) in menus) pn.style.display = DisplayStyle.None; }

        Button MenuItem(VisualElement panel, string text, Action a, string tip)
        {
            var b = Btn(panel, text, () => { HideMenus(); a(); }, tip);
            b.style.unityTextAlign = TextAnchor.MiddleLeft;
            return b;
        }

        // ───────── 그림 칸 아래 단추 줄들을 빈틈없이(2026/11/30) ─────────
        /// <summary>그림 칸과 타임라인 사이의 줄들(재생 · 프레임 · 레이어 · 어니언 · 레이어 속성 …)을 한 흐름으로 — 한 줄에 들어가는 만큼 붙여 놓고 넘치면 다음 줄</summary>
        void PackControlRows(VisualElement main)
        {
            int from = main.IndexOf(view) + 1, to = main.IndexOf(tlBox);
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
                e.style.flexWrap = Wrap.Wrap;            // 줄 하나가 칸보다 넓으면 그 줄만 안에서 접힘
                e.style.maxWidth = Length.Percent(100);
                foreach (var c in e.Children()) c.style.flexShrink = 0;
            }
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetColorWindowState() { colorPos = null; colorMin = false; }

        void BuildColorWindow()
        {
            colorWin = new VisualElement { name = "color-window" };
            var st = colorWin.style;
            st.position = Position.Absolute;
            st.backgroundColor = new Color(0.071f, 0.082f, 0.114f, 0.98f);
            st.borderTopWidth = st.borderBottomWidth = st.borderLeftWidth = st.borderRightWidth = 1;
            var bc = new Color(0.23f, 0.26f, 0.34f);
            st.borderTopColor = st.borderBottomColor = st.borderLeftColor = st.borderRightColor = bc;
            st.borderTopLeftRadius = st.borderTopRightRadius = st.borderBottomLeftRadius = st.borderBottomRightRadius = 6;
            st.paddingLeft = st.paddingRight = 6; st.paddingBottom = 4;
            st.flexDirection = FlexDirection.Column;
            var head = new VisualElement();
            head.style.flexDirection = FlexDirection.Row;
            head.style.alignItems = Align.Center;
            head.style.minHeight = 30;
            colorWin.Add(head);
            var grip = new Label("컬러  ·  여기를 끌어서 옮기기");
            grip.AddToClassList("ae-k");
            grip.style.flexGrow = 1;
            grip.style.color = new Color(0.66f, 0.7f, 0.78f);
            head.Add(grip);
            Btn(head, "처음 자리", ResetColorPos, "처음 자리로 되돌리기");
            colorMinBtn = Btn(head, "접기", () => SetColorMin(!colorMin), "접기 · 펴기");
            // 몸통은 스크롤 칸 — 화면이 낮아 창이 다 안 들어가면 창 높이를 화면에 맞추고 안에서 굴림(아래가 잘려 안 보이던 것 고침)
            //(ScrollView 대신 휠로만 굴림 — 펜으로 서클을 끌 때 칸이 같이 끌려가지 않게)
            colorScroll = new VisualElement();
            colorScroll.style.flexShrink = 1;
            colorScroll.style.flexGrow = 0;
            colorScroll.style.minHeight = 0;
            colorScroll.style.overflow = Overflow.Hidden;
            colorWin.Add(colorScroll);
            colorBody = new VisualElement();
            colorBody.style.flexDirection = FlexDirection.Column;
            colorBody.style.flexShrink = 0;
            colorScroll.Add(colorBody);
            colorScroll.RegisterCallback<WheelEvent>(e =>
            {
                float max = Mathf.Max(0f, colorBody.layout.height - colorScroll.layout.height);
                if (max <= 0f) return;
                colorOff = Mathf.Clamp(colorOff + e.delta.y * 24f, 0f, max);
                colorBody.style.top = -colorOff;
                e.StopPropagation();
            });
            colorScroll.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                float max = Mathf.Max(0f, colorBody.layout.height - colorScroll.layout.height);
                if (colorOff > max) { colorOff = max; colorBody.style.top = -colorOff; }
            });
            // 끌어서 옮기기(머리 줄)
            head.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || e.target is Button) return;
                colorDrag = true;
                colorGrab = (Vector2)e.position - new Vector2(colorWin.layout.x, colorWin.layout.y) - colorHost.worldBound.position;
                head.CapturePointer(e.pointerId);
                e.StopPropagation();
            });
            head.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!colorDrag) return;
                PlaceColor((Vector2)e.position - colorHost.worldBound.position - colorGrab);
                colorPos = new Vector2(colorWin.style.left.value.value, colorWin.style.top.value.value);   // 끄는 동안 바로 기억(안 그러면 처음 자리로 끌려감)
                e.StopPropagation();
            });
            head.RegisterCallback<PointerUpEvent>(e =>
            {
                if (!colorDrag) return;
                colorDrag = false;
                head.ReleasePointer(e.pointerId);
                if (colorPos == null) colorPos = new Vector2(colorWin.style.left.value.value, colorWin.style.top.value.value);
                e.StopPropagation();
            });
            colorWin.RegisterCallback<GeometryChangedEvent>(_ => { if (colorPos == null) GoColorHome(); else PlaceColor(colorPos.Value); });
            colorHost = Root;
            Root.Add(colorWin);
            SetColorMin(colorMin);
        }

        /// <summary>컬러 창을 다른 칸(작업실 전체) 위로 옮겨 띄운다. home = 처음 자리(그 칸 안 좌표 · 폭)</summary>
        public void FloatColorsIn(VisualElement host, Func<Rect> home)
        {
            if (colorWin == null || host == null) return;
            colorHost = host;
            colorHome = home;
            host.Add(colorWin);
            colorWin.BringToFront();
            host.RegisterCallback<GeometryChangedEvent>(_ => { if (colorPos == null) GoColorHome(); else PlaceColor(colorPos.Value); });
            if (colorPos != null) PlaceColor(colorPos.Value); else GoColorHome();
        }

        void SetColorMin(bool min)
        {
            colorMin = min;
            colorScroll.style.display = min ? DisplayStyle.None : DisplayStyle.Flex;
            colorMinBtn.text = min ? "펴기" : "접기";
            colorMinBtn.tooltip = min ? "펴기" : "접기";
            if (colorPos == null) GoColorHome(); else PlaceColor(colorPos.Value);
        }

        void ResetColorPos()
        {
            colorPos = null;
            GoColorHome();
        }

        //처음 자리: 받은 칸(작업실 오른쪽 아래)의 폭에 맞추고 아래쪽에 붙인다. 없으면 왼쪽 아래
        void GoColorHome()
        {
            if (colorWin == null || colorHost == null) return;
            float hostW = colorHost.layout.width, hostH = colorHost.layout.height;
            if (float.IsNaN(hostW) || hostW < 10f) return;
            FitColorHeight(hostH);
            float winH = colorWin.layout.height;
            if (float.IsNaN(winH)) winH = 0f;
            // 늘 화면 아래쪽에 붙임 — 창 아래가 화면 밖으로 나가지 않게
            if (colorHome != null)
            {
                var home = colorHome();
                if (home.width > 10f && !Mathf.Approximately(colorWin.style.width.value.value, home.width)) colorWin.style.width = home.width;
                SetColorXY(home.x, Mathf.Max(0f, hostH - winH - 2f));
            }
            else
            {
                if (colorWin.style.width.keyword != StyleKeyword.Undefined || colorWin.style.width.value.value < 10f) colorWin.style.width = 560;
                SetColorXY(4f, Mathf.Max(0f, hostH - winH - 4f));
            }
        }

        void PlaceColor(Vector2 p)
        {
            if (colorHost == null) return;
            float hostW = colorHost.layout.width, hostH = colorHost.layout.height;
            if (float.IsNaN(hostW)) return;
            FitColorHeight(hostH);
            float w = colorWin.layout.width, h = colorWin.layout.height;
            if (float.IsNaN(w)) w = 0f;
            if (float.IsNaN(h)) h = 0f;
            //창 전체가 화면 안에(아래가 잘리지 않게)
            SetColorXY(Mathf.Clamp(p.x, 0f, Mathf.Max(0f, hostW - w)), Mathf.Clamp(p.y, 0f, Mathf.Max(0f, hostH - h)));
        }

        //화면보다 높으면 창 높이를 화면에 맞춤(몸통은 안에서 굴림)
        void FitColorHeight(float hostH)
        {
            if (float.IsNaN(hostH) || hostH < 60f) return;
            float mh = hostH - 4f;
            if (colorWin.style.maxHeight.keyword != StyleKeyword.Undefined || Mathf.Abs(colorWin.style.maxHeight.value.value - mh) > 0.5f) colorWin.style.maxHeight = mh;
        }

        void SetColorXY(float x, float y)
        {
            if (Mathf.Abs(colorWin.style.left.value.value - x) > 0.5f || colorWin.style.left.keyword != StyleKeyword.Undefined) colorWin.style.left = x;
            if (Mathf.Abs(colorWin.style.top.value.value - y) > 0.5f || colorWin.style.top.keyword != StyleKeyword.Undefined) colorWin.style.top = y;
        }

        static void ShowDlg(VisualElement d)
        {
            if (d == null) return;
            d.style.display = DisplayStyle.Flex;
            d.BringToFront();
        }

        void OpenFiles()
        {
            ShowDlg(fdDlg);
            BuildFiles();
        }

        static List<string> Recent() => PlayerPrefs.GetString(PREF_RECENT, "").Split('|').Where(x => x.Length > 0).ToList();

        static void PushRecent(string k)
        {
            if (string.IsNullOrEmpty(k)) return;
            var list = Recent();
            list.Remove(k);
            list.Insert(0, k);
            if (list.Count > 12) list.RemoveRange(12, list.Count - 12);
            PlayerPrefs.SetString(PREF_RECENT, string.Join("|", list));
        }

        static string CatOf(string k)
        {
            if (k.StartsWith("boss-")) return "boss";
            if (k.StartsWith("hero-")) return "hero";
            if (k.StartsWith("foe-")) return "foe";
            if (k.StartsWith("ally-")) return "ally";
            return "etc";
        }

        static string GroupOf(string k)
        {
            int dash = k.IndexOf('-');
            string n = dash >= 0 ? k.Substring(dash + 1) : k;
            if (n.Contains("counter")) return "카운터";
            if (n.Contains("attack") || n.Contains("shoot") || n.Contains("windup") || n.Contains("charge") || n == "stance") return "공격";
            if (n.Contains("ult") || n.Contains("cutin")) return "궁극기";
            if (n.Contains("jump") || n.Contains("fall") || n.Contains("air") || n.Contains("land") || n.Contains("fly")) return "공중 · 착지";
            if (n.Contains("run") || n.Contains("walk") || n.Contains("dash") || n == "start" || n == "stop" || n == "turn") return "이동";
            if (n.Contains("idle") || n.Contains("ready")) return "기본 · 준비";
            if (n.Contains("hurt") || n.Contains("down") || n.Contains("ko") || n.Contains("stun")) return "피격 · 쓰러짐";
            return "기타";
        }
    }
}
