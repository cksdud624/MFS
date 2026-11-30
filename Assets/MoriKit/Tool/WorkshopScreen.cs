using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Client
{
    /// <summary>
    /// 작업실: 왼쪽 = 도트 편집기, 오른쪽 = 실제 전투 화면 미리보기(메인 카메라) + ‘이 그림 · 연출’ 탭.
    /// 2026/11/30 정리 2묶음: 킷 자체 결투장(시뮬레이션 · 곡 · 소리 · 조작 키)은 지웠다 — 미리보기는 늘 실제 게임.
    /// </summary>
    public sealed class WorkshopScreen
    {
        readonly VisualElement el, previewHost;
        readonly SpriteEditor editor;
        readonly Label note, ctl;
        readonly Button foeBtn;

        /// <summary>미리보기가 조작을 가짐(실제 플레이처럼 움직이기). 편집기를 누르면 편집기로 돌아감.</summary>
        bool play;
        readonly CardPanel cards;
        int tab;
        public bool IsOpen { get; private set; }
        //2026/11/30 : 미리보기 = 실제 전투 화면 (메인 카메라를 미리보기 칸에 그린다). 킷 결투장은 숨기고 계산도 멈춘다
        readonly RealGameView gameView;
        readonly bool realView = true;
        /// <summary>미리보기(실제 게임)를 조작 중인지. 작업 오버레이가 읽어서 이때만 게임을 진행시키고, 아니면 게임을 멈춰 둔다</summary>
        public bool PlayingGame => IsOpen && play && realView;
        /// <summary>메인 카메라를 게임 화면으로 돌려준다 (킷을 숨기거나 닫을 때)</summary>
        /// <summary>킷을 숨기거나 닫을 때: 메인 카메라 · 게임 화면 정보를 돌려주고, 실제 게임 위에 띄워 둔 연출 카드 미리보기도 지운다</summary>
        public void ReleaseGameView()
        {
            gameView?.Release();
            cards?.Close();
            RealFx.Enabled = false;
            pinApplied = false;
            // 킷을 숨기면 결투자 멈춤도 푼다(게임이 멈춘 채로 남지 않게)
            if (RealFx.FoeFrozen?.Invoke() ?? false) RealFx.SetFoeFrozen?.Invoke(false);
            foeBtn?.RemoveFromClassList("ae-btn--on");
        }

        VisualElement sweepRow;
        string sweepBuiltFor;

        Button SweepBtn(VisualElement p, string text, Action a, string tip, bool on = false)
        {
            var b = new Button(a) { text = text, tooltip = tip };
            b.AddToClassList("ae-btn");
            if (on) b.AddToClassList("ae-btn--on");
            p.Add(b);
            return b;
        }

        static Label SweepLabel(VisualElement p, string text, string cls = "ws-sw-k") { var l = new Label(text); l.AddToClassList(cls); p.Add(l); return l; }

        static VisualElement SweepLine(VisualElement p) { var r = new VisualElement(); r.AddToClassList("ws-sw-row"); p.Add(r); return r; }

        /// <summary>‘이 그림’ 탭의 압축 패턴 설정(2026/11/30 시안): 지나가기 미리보기 · 지나가는 시간(박) · 빠르기 변화 · 초당 프레임
        /// (값은 메인 압축 그림 설정 — 작업 오버레이가 잇는다)</summary>
        void BuildSweepRow()
        {
            sweepRow.Clear();
            string k = editor.Key;
            sweepBuiltFor = k;
            if (!BossArtExport.IsSweepKey(k)) return;
            bool front = k == BossArtExport.SweepKeys[0];
            var dir = SweepLine(sweepRow); dir.AddToClassList("ws-sw-dir");
            SweepBtn(dir, "→ 지나가기", () => RealFx.SweepPreview?.Invoke(front, 1f), "지금 그리는 그림이 오른쪽으로 한 번 지나가요(저장 안 한 것도) — 그동안만 게임이 움직여요").AddToClassList("ae-btn--main");
            SweepBtn(dir, "← 지나가기", () => RealFx.SweepPreview?.Invoke(front, -1f), "왼쪽으로 한 번 지나가요");
            float beats = RealFx.GetSweepBeats?.Invoke(front) ?? 0f;
            var r1 = SweepLine(sweepRow);
            SweepLabel(r1, "지나가는 시간");
            SweepBtn(r1, "−", () => { RealFx.SetSweepBeats?.Invoke(front, (RealFx.GetSweepBeats?.Invoke(front) ?? 4f) - 0.5f); BuildSweepRow(); }, "0.5박 짧게(빨리)");
            SweepLabel(r1, $"{beats:0.#}박", "ws-sw-v");
            SweepBtn(r1, "+", () => { RealFx.SetSweepBeats?.Invoke(front, (RealFx.GetSweepBeats?.Invoke(front) ?? 4f) + 0.5f); BuildSweepRow(); }, "0.5박 길게(천천히)");
            int ease = RealFx.GetSweepEase?.Invoke(front) ?? 0;
            string[] eases = { "일정", "빠르게", "느리게", "부드럽게", "가운데 느리게" };
            string[] easeTips = { "같은 빠르기로", "점점 빠르게", "점점 느리게", "부드럽게 시작 · 끝", "가운데에서 느리게" };
            var r2 = SweepLine(sweepRow);
            SweepLabel(r2, "빠르기 변화");
            for (int i = 0; i < eases.Length; i++)
            {
                int ii = i;
                SweepBtn(r2, eases[i], () => { RealFx.SetSweepEase?.Invoke(front, ii); BuildSweepRow(); }, easeTips[i] + " — 지나가는 빠르기 변화(세밀한 커브는 작업 오버레이 ‘압축 그림’)", ease == i);
            }
            float fps = RealFx.GetSweepFps?.Invoke() ?? 12f;
            var r3 = SweepLine(sweepRow);
            SweepLabel(r3, "초당 프레임");
            SweepBtn(r3, "−", () => { RealFx.SetSweepFps?.Invoke((RealFx.GetSweepFps?.Invoke() ?? 12f) - 1f); BuildSweepRow(); }, "초당 한 장 적게 — 컷 1칸이 길어져요");
            SweepLabel(r3, $"{fps:0}장", "ws-sw-v");
            SweepBtn(r3, "+", () => { RealFx.SetSweepFps?.Invoke((RealFx.GetSweepFps?.Invoke() ?? 12f) + 1f); BuildSweepRow(); }, "초당 한 장 많게 — 컷 1칸이 짧아져요");
        }

        // ‘이 그림’ 탭: 지금 연 그림 종류에 맞는 것만
        Label kindLbl, charHint, tbNote;
        VisualElement ppuRowEl;
        string kindFor = "\u0001";

        static string KindName(string k)
        {
            if (string.IsNullOrEmpty(k)) return "—";
            if (BossArtExport.IsSweepKey(k)) return k == BossArtExport.SweepKeys[0] ? "압축 패턴 근경" : "압축 패턴 원경";
            if (k.StartsWith("hero-")) return "플레이어 동작";
            if (k.StartsWith("foe-")) return "결투자 동작";
            if (k.StartsWith("boss-")) return "보스 연출";
            if (k.StartsWith("ally-")) return "동료 동작";
            return "이펙트 그림";
        }

        void TickSweepRow()
        {
            string k = editor.Key;
            bool sweepKey = BossArtExport.IsSweepKey(k);
            bool show = realView && editor.Open && sweepKey && RealFx.SweepPreview != null;
            sweepRow.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show && k != sweepBuiltFor) BuildSweepRow();
            if (kindLbl == null || k == kindFor) return;
            kindFor = k;
            kindLbl.text = "그림 종류에 맞는 것만 나와요 — 지금: " + KindName(k);
            var d = sweepKey ? DisplayStyle.None : DisplayStyle.Flex;
            if (ppuRowEl != null) ppuRowEl.style.display = d;
            if (tbNote != null) tbNote.style.display = d;
            if (charHint != null) charHint.style.display = k != null && (k.StartsWith("hero-") || k.StartsWith("foe-") || k.StartsWith("ally-")) ? DisplayStyle.Flex : DisplayStyle.None;
        }

        bool pinApplied;
        /// <summary>‘캐릭터가 이 동작 고정’: 편집 중인 플레이어 그림을 실제 플레이어에 입혀 보기 (연출 탭 순간 미리보기 중엔 그쪽이 우선)</summary>
        void TickPin()
        {
            string k = editor.Key;
            bool want = editor.Open && editor.Pin && !play && !RealFx.MomentOn && k != null && k.StartsWith("hero-");
            if (want)
            {
                RealFx.HeroArt = k;
                RealFx.HeroMs = editor.FrameStartMs + 0.5f;
                pinApplied = true;
            }
            else if (pinApplied)
            {
                if (!RealFx.MomentOn) RealFx.HeroArt = null;
                pinApplied = false;
            }
        }
        /// <summary>실제 전투 화면 칸 (작업실이 열려 있을 때만). 작업 오버레이가 게임 화면 정보 텍스처를 메인에 넘길 때 쓴다</summary>
        public RealGameView GameView => IsOpen && realView ? gameView : null;
        /// <summary>작업 오버레이(MFS) 칸에 글을 쓰는 중 — 그동안 작업실 단축키를 하나도 받지 않는다. 오버레이가 매 프레임 넣는다</summary>
        public bool ExternalTyping { get; set; }
        public bool TextFocus => editor.TextFocus;

        public WorkshopScreen(VisualElement root)
        {
            el = new VisualElement();
            el.AddToClassList("ws");
            root.Add(el);
            el.style.display = DisplayStyle.None;

            // 2026/11/30 : 위쪽 ‘작업실’ 제목 · 설명 줄은 없앴다(칸만 차지). ‘게임으로 (F10)’ 은 미리보기 줄로

            var body = new VisualElement(); body.AddToClassList("ws-body"); el.Add(body);
            var left = new VisualElement(); left.AddToClassList("ws-left"); body.Add(left);
            editor = new SpriteEditor(left, true);
            editor.OnFocus = () => SetPlay(false);

            var right = new VisualElement(); right.AddToClassList("ws-right"); body.Add(right);
            var pr = new VisualElement(); pr.AddToClassList("ae-wrap"); right.Add(pr);
            var pl = new Label("미리보기"); pl.AddToClassList("ae-sec"); pr.Add(pl);
            fullBtn = new Button(() => SetFull(!full)) { text = "전체화면 F4", tooltip = "F4 = 전체화면 + 바로 조작 · 다시 F4 = 돌아와서 도트 편집기로(Esc 도)" }; fullBtn.AddToClassList("ae-btn"); pr.Add(fullBtn); var toGame = new Button(() => { SaveAll(); KitRoot.Main?.SetVisible(false); }) { text = "게임으로 F10", tooltip = "킷을 숨기고 실제 게임으로 돌아가요(그리던 그림은 저장 · 결투자 멈춤은 풀림). F10 을 다시 누르면 보던 그대로 작업실이 열려요" }; toGame.AddToClassList("ae-btn"); pr.Add(toGame);
            var sw = new Button(() => RealFx.SwapSides?.Invoke()) { text = "자리 바꾸기" }; sw.AddToClassList("ae-btn"); pr.Add(sw);
            foeBtn = new Button(() =>
            {
                // 2026/11/30 : 실제 결투자 AI 멈춤 · 다시 움직임 (오버레이가 결투자 컨트롤러를 멈춘다)
                bool frozen = RealFx.FoeFrozen?.Invoke() ?? false;
                RealFx.SetFoeFrozen?.Invoke(!frozen);
                foeBtn.EnableInClassList("ae-btn--on", RealFx.FoeFrozen?.Invoke() ?? false);
            }) { text = "결투자 멈춤", tooltip = "켜면 실제 결투자가 패턴을 멈추고 서 있어요 · 끄면 다시 움직여요(킷을 숨기면 저절로 꺼져요)" };
            foeBtn.AddToClassList("ae-btn"); pr.Add(foeBtn);

            ctl = new Label(""); ctl.AddToClassList("ws-ctl"); right.Add(ctl);
            previewHost = new VisualElement { focusable = true }; previewHost.AddToClassList("ws-preview"); right.Add(previewHost);
            //2026/11/30 : 미리보기 칸 = 실제 전투 화면
            gameView = new RealGameView();
            previewHost.Add(gameView.Image);
            sw.tooltip = "실제 플레이어와 결투자 자리를 맞바꿔요(서로 마주 보게)";
            editor.HideStageOnlyButtons();
            // 게임 UI: 실제 전투 화면 위에 게임 화면 정보 · 표시 그림을 겹칠지 (미리보기 설명 줄 바로 위)
            var uiRow = new VisualElement(); uiRow.AddToClassList("ae-wrap");
            var uil = new Label("게임 UI"); uil.AddToClassList("ae-k"); uiRow.Add(uil);
            Button uiPanel = null, uiGui = null;
            void SyncUi()
            {
                uiPanel.EnableInClassList("ae-btn--on", gameView.ShowPanel);
                uiGui.EnableInClassList("ae-btn--on", gameView.ShowGui);
            }
            uiPanel = new Button(() => { gameView.SetShowPanel(!gameView.ShowPanel); SyncUi(); })
            { text = "화면 정보", tooltip = "체력 카드 · 결투자 체력바 · 배너(패턴 이름 · 승패) · 콤보 · 대쉬 · 카운터 · 궁극기 행 — 켜기 · 끄기" };
            uiGui = new Button(() => { gameView.SetShowGui(!gameView.ShowGui); SyncUi(); })
            { text = "표시 그림", tooltip = "박 점 · 궁극기 게이지 · 신호 원 · 알림 글자 · 화면 번쩍임 — 켜기 · 끄기" };
            var uiAll = new Button(() => { gameView.SetShowPanel(true); gameView.SetShowGui(true); SyncUi(); }) { text = "모두 켜기", tooltip = "게임 UI 전부 켜기" };
            var uiNone = new Button(() => { gameView.SetShowPanel(false); gameView.SetShowGui(false); SyncUi(); }) { text = "모두 끄기", tooltip = "게임 UI 전부 끄기 — 전투 그림만 보기" };
            foreach (var b in new[] { uiPanel, uiGui, uiAll, uiNone }) { b.AddToClassList("ae-btn"); uiRow.Add(b); }
            right.Insert(right.IndexOf(ctl), uiRow);
            SyncUi();
            // 2026/11/30 : 압축 패턴 결투자 그림(boss-compress-front / back)을 열고 있으면 — 그 그림이 실제로 지나가는 모습 · 속도
            sweepRow = new VisualElement(); sweepRow.AddToClassList("ws-sweep"); sweepRow.style.display = DisplayStyle.None;
            right.Insert(right.IndexOf(ctl), sweepRow);
            // 미리보기를 누르면 조작이 이쪽으로(키보드로 플레이어 움직이기). 키가 화면 단추로 새지 않게 막는다.
            previewHost.RegisterCallback<PointerDownEvent>(e => { SetPlay(true); e.StopPropagation(); });
            // 전체화면에서 돌아가기(미리보기 위 오른쪽 위에 뜸)
            fullExit = new Button(ExitFull) { text = "돌아가기 (F4 · Esc)", tooltip = "전체화면 끝내고 도트 편집기로" };
            fullExit.AddToClassList("ae-btn"); fullExit.AddToClassList("ws-full-exit");
            fullExit.style.display = DisplayStyle.None;
            el.Add(fullExit);
            previewHost.RegisterCallback<KeyDownEvent>(e => { if (play) e.StopPropagation(); });
            el.RegisterCallback<NavigationMoveEvent>(e => { if (play) e.StopImmediatePropagation(); }, TrickleDown.TrickleDown);
            el.RegisterCallback<NavigationSubmitEvent>(e => { if (play) e.StopImmediatePropagation(); }, TrickleDown.TrickleDown);
            el.RegisterCallback<NavigationCancelEvent>(e => { if (play) e.StopImmediatePropagation(); }, TrickleDown.TrickleDown);

            // 아래 칸: ‘그림 크기’ · ‘프리팹’ · ‘연출’ 탭(넘치면 스크롤 — 미리보기가 찌그러지지 않게)
            var tabs = new VisualElement(); tabs.AddToClassList("ae-wrap"); right.Add(tabs);
            var sv = new ScrollView(ScrollViewMode.Vertical); sv.AddToClassList("ws-tunesv"); right.Add(sv);
            if (realView)
            {
                // 2026/11/30 : 미리보기 칸은 게임 화면 비율로 고정, 아래 탭 칸이 남는 높이를 다 쓰고 넘치면 스크롤(탭마다 칸 크기가 바뀌지 않게)
                sv.style.flexGrow = 1;
                sv.style.flexShrink = 1;
                sv.style.maxHeight = new StyleLength(StyleKeyword.None);
                previewHost.style.flexGrow = 0;
                previewHost.style.flexShrink = 0;
                previewHost.RegisterCallback<GeometryChangedEvent>(_ => ApplyPreviewAspect());
            }
            // 2026/11/30 : 컬러 창을 작업실 위에 띄운다 — 처음 자리는 오른쪽 칸 아래(탭 칸 자리, 폭 = 오른쪽 칸). 끌어서 옮기면 이번 플레이 동안 그 자리
            editor.FloatColorsIn(el, () =>
            {
                var hostB = el.worldBound; var rb = right.worldBound; var sb = sv.worldBound;
                if (float.IsNaN(rb.width) || rb.width < 10f) return default;
                return new Rect(rb.x - hostB.x, sb.y - hostB.y, rb.width, 0f);
            });
            var tb = new VisualElement(); tb.AddToClassList("ws-tune"); sv.Add(tb);
            var cardHost = new VisualElement(); sv.Add(cardHost);
            cards = new CardPanel(cardHost, () => null, () => null, () => play);
            RealFx.Install();                        // 2026/11/30 : 실제 게임 연출 재생기에도 빠른 조율 값을 입힌다
            Button tabSize = null, tabCard = null;
            void Tab(int k)
            {
                tab = k;
                tb.style.display = k == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                cardHost.style.display = k == 3 ? DisplayStyle.Flex : DisplayStyle.None;
                sv.EnableInClassList("ws-tunesv--tall", k == 3);      // 연출 칸은 시간표 · 수치가 많아 더 높게
                tabSize.EnableInClassList("ae-btn--on", k == 0); tabCard.EnableInClassList("ae-btn--on", k == 3);
                if (k == 3) cards.Rebuild();
            }
            tabSize = new Button(() => Tab(0)) { text = "그림 크기", tooltip = "1U = px(PPU) · 내리기 · 보이는 크기 배율" }; tabSize.AddToClassList("ae-btn"); tabs.Add(tabSize);
            tabCard = new Button(() => Tab(3)) { text = "연출", tooltip = "연출 카드: 순간마다 이펙트 · 그림 · 히트스톱 · 흔들림 · 줌 · 섬광을 시간표로(프레임 단위)" }; tabCard.AddToClassList("ae-btn"); tabs.Add(tabCard);
            Tab(0);
            PpuRow(tb);
            ppuRowEl = tb[tb.childCount - 1];
            if (realView)
            {
                tbNote = new Label("1U = px(PPU) 는 메인 클립 내보내기 크기에 쓰여요. 실제 게임의 그림 크기 · 위치는 메인 클립이 정해요.");
                tbNote.AddToClassList("ae-note"); tbNote.style.whiteSpace = WhiteSpace.Normal; tb.Add(tbNote);
            }
            note = new Label(""); note.AddToClassList("ae-note"); right.Add(note);
            if (realView) LayoutRight(right, pr, pl, sw, toGame, uiRow, () => SyncUi(), tabs, sv, tb, tabSize, tabCard);
        }

        // ───────── 오른쪽 칸 (2026/11/30 — 시안 ‘작업실 재구성’ 그대로) ─────────
        //  머리 줄: 미리보기 · 게임 UI ▾ · 결투자 ▾ · 전체화면 F4 · 게임으로 (F10)
        //  미리보기(16:9 액자, 안내 문장은 왼쪽 위에 얹음) → 바로 아래 붙은 탭 ‘이 그림 · 연출 · 프리팹’ → 탭 몸통(한 장의 면)
        void LayoutRight(VisualElement right, VisualElement pr, Label pl, Button sw, Button toGame, VisualElement uiRow, Action syncUi,
            VisualElement tabs, ScrollView sv, VisualElement tb, Button tabSize, Button tabCard)
        {
            right.AddToClassList("ws-right--panel");
            pr.RemoveFromClassList("ae-wrap"); pr.AddToClassList("ws-hd"); pr.AddToClassList("wb-bar");
            pl.AddToClassList("ws-hd-t");
            var gap = new VisualElement(); gap.style.flexGrow = 1; pr.Insert(pr.IndexOf(pl) + 1, gap);
            sw.style.display = DisplayStyle.None;
            foeBtn.style.display = DisplayStyle.None;
            uiRow.style.display = DisplayStyle.None;
            var uiDd = new Button { text = "게임 UI ▾", tooltip = "실제 전투 화면 위에 게임 화면 정보 · 표시 그림 겹치기 — 켜기 · 끄기" };
            var foeDd = new Button { text = "결투자 ▾", tooltip = "결투자 멈춤 · 자리 바꾸기" };
            foreach (var b in new[] { uiDd, foeDd }) { b.AddToClassList("ae-btn"); pr.Insert(pr.IndexOf(fullBtn), b); }
            uiDd.clicked += () => WsPopOpen(uiDd, new List<(string, Func<bool>, Action, string)>
            {
                ("화면 정보", () => gameView.ShowPanel, () => { gameView.SetShowPanel(!gameView.ShowPanel); syncUi(); }, "체력 카드 · 결투자 체력바 · 배너 · 콤보 · 대쉬 · 카운터 · 궁극기 행"),
                ("표시 그림", () => gameView.ShowGui, () => { gameView.SetShowGui(!gameView.ShowGui); syncUi(); }, "박 점 · 궁극기 게이지 · 신호 원 · 알림 글자 · 화면 번쩍임"),
                ("모두 켜기", null, () => { gameView.SetShowPanel(true); gameView.SetShowGui(true); syncUi(); }, "게임 UI 전부 켜기"),
                ("모두 끄기", null, () => { gameView.SetShowPanel(false); gameView.SetShowGui(false); syncUi(); }, "게임 UI 전부 끄기 — 전투 그림만 보기"),
            });
            foeDd.clicked += () => WsPopOpen(foeDd, new List<(string, Func<bool>, Action, string)>
            {
                ("결투자 멈춤", () => RealFx.FoeFrozen?.Invoke() ?? false, () => RealFx.SetFoeFrozen?.Invoke(!(RealFx.FoeFrozen?.Invoke() ?? false)), "켜면 실제 결투자가 패턴을 멈추고 서 있어요(킷을 숨기면 저절로 꺼져요)"),
                ("자리 바꾸기", null, () => RealFx.SwapSides?.Invoke(), "실제 플레이어와 결투자 자리를 맞바꿔요(서로 마주 보게)"),
            });
            fullBtn.text = "전체화면 F4";
            // 안내 문장은 미리보기 왼쪽 위에 얹음(줄 하나 차지하지 않게)
            previewHost.Add(ctl);
            ctl.AddToClassList("ws-ctl--over");
            ctl.pickingMode = PickingMode.Ignore;
            // 탭: 이 그림 · 연출 · 프리팹 — 미리보기 바로 아래에 붙은 탭
            tabs.RemoveFromClassList("ae-wrap"); tabs.AddToClassList("ws-tabs");
            tabSize.text = "이 그림";
            tabSize.tooltip = "지금 연 그림 종류에 맞는 설정만 — 압축 패턴이면 지나가기 · 시간 · 빠르기 · 초당 프레임, 캐릭터 동작이면 그림 크기(PPU)";
            foreach (var b in new[] { tabSize, tabCard }) b.AddToClassList("ws-tab");
            sv.AddToClassList("ws-tabbody");
            // 이 그림: 종류 안내 → 압축 패턴 설정 → 그림 크기 → 도움말
            kindLbl = new Label(); kindLbl.AddToClassList("ws-kind"); tb.Insert(0, kindLbl);
            sweepRow.RemoveFromHierarchy(); tb.Insert(1, sweepRow);
            charHint = new Label("캐릭터 동작: ‘캐릭터가 이 동작 고정’ 은 타임라인 오른쪽 위 · 발밑 선 · 기준점은 캔버스 ▸ 그림 설정");
            charHint.AddToClassList("ws-hint"); tb.Add(charHint);
            note.RemoveFromHierarchy(); note.AddToClassList("ws-hint"); tb.Add(note);
            // 바깥을 누르면 펼침 목록 닫기
            el.RegisterCallback<PointerDownEvent>(e =>
            {
                if (wsPop == null) return;
                if (e.target is VisualElement t && (t == wsPop || wsPop.Contains(t))) return;
                if (e.target is VisualElement t2 && wsPop.userData is VisualElement an && (t2 == an || an.Contains(t2))) return;
                WsPopClose();
            }, TrickleDown.TrickleDown);
        }

        VisualElement wsPop;

        // 미리보기 위 안내 글: 글이 바뀔 때마다 몇 초 보였다가 흐려지며 사라짐
        string ctlShown;
        float ctlT;
        const float CTL_SHOW = 3f, CTL_FADE = 0.6f;
        void TickCtl()
        {
            if (ctl == null || !ctl.ClassListContains("ws-ctl--over")) return;
            if (ctl.text != ctlShown)
            {
                ctlShown = ctl.text;
                ctlT = string.IsNullOrEmpty(ctlShown) ? 0f : CTL_SHOW + CTL_FADE;
                ctl.style.display = ctlT > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                ctl.style.opacity = 1f;
                return;
            }
            if (ctlT <= 0f) return;
            ctlT -= Time.unscaledDeltaTime;
            if (ctlT <= 0f) { ctl.style.display = DisplayStyle.None; return; }
            ctl.style.opacity = Mathf.Clamp01(ctlT / CTL_FADE);
        }

        /// <summary>머리 줄 펼침 목록. 켜고 끄는 항목(on 이 있음)은 눌러도 목록이 열린 채로 — 여러 개를 연달아 바꾸기 쉽게</summary>
        void WsPopOpen(Button anchor, List<(string label, Func<bool> on, Action act, string tip)> items)
        {
            bool same = wsPop != null && wsPop.userData == anchor;
            WsPopClose();
            if (same) return;
            var p = new VisualElement { userData = anchor };
            p.AddToClassList("fd-pop");
            var btns = new List<(Button b, Func<bool> on)>();
            void Sync() { foreach (var (b, on) in btns) if (on != null) b.EnableInClassList("ae-btn--on", on()); }
            foreach (var (label, on, act, tip) in items)
            {
                var a = act; var o = on;
                var b = new Button(() => { a(); if (o == null) WsPopClose(); else Sync(); }) { text = label, tooltip = tip };
                b.AddToClassList("ae-btn");
                p.Add(b);
                btns.Add((b, o));
            }
            Sync();
            el.Add(p);
            var ab = anchor.worldBound; var eb = el.worldBound;
            p.style.top = ab.yMax - eb.y + 4;
            p.style.right = eb.xMax - ab.xMax;
            wsPop = p;
        }

        void WsPopClose()
        {
            wsPop?.RemoveFromHierarchy();
            wsPop = null;
        }

        /// <summary>F4: 전체화면 + 미리보기 조작 ↔ 원래 화면 + 도트 편집기.</summary>
        void ToggleF4()
        {
            if (full) { ExitFull(); return; }
            SetFull(true);
            SetPlay(true);
        }

        void ExitFull()
        {
            SetFull(false);
            SetPlay(false);
            editor.Root.Focus();
        }

        /// <summary>그림 크기 = 1U 에 몇 px(MFS 스프라이트 Pixels Per Unit). 모든 캔버스 · 연출 그림에 같이 적용.</summary>
        void PpuRow(VisualElement p)
        {
            var row = new VisualElement(); row.AddToClassList("ws-tune-row"); p.Add(row);
            row.tooltip = "1U 에 몇 px — MFS 캐릭터 스프라이트의 Pixels Per Unit 과 같게(기본 100). 캔버스를 키워도 캐릭터 · 이펙트 픽셀 크기는 그대로";
            var l = new Label("1U = px(PPU)"); l.AddToClassList("ae-k"); row.Add(l);
            var v = new Label(PostSettings.Ppu.ToString("0")); v.AddToClassList("ws-tune-v");
            void Do(float d) { PostSettings.F.ppu = Mathf.Clamp(Mathf.Round(PostSettings.Ppu + d), 1, 2000); v.text = PostSettings.Ppu.ToString("0"); PostSettings.Save(); }
            var m = new Button(() => Do(-1)) { text = "−" }; m.AddToClassList("ae-btn"); row.Add(m);
            row.Add(v);
            var pl = new Button(() => Do(1)) { text = "+" }; pl.AddToClassList("ae-btn"); row.Add(pl);
            var r = new Button(() => Do(100 - PostSettings.Ppu)) { text = "100", tooltip = "MFS 기본값(100)으로" }; r.AddToClassList("ae-btn"); row.Add(r);
        }

        void SetPlay(bool on)
        {
            editor.KeysOff = on;
            if (on) previewHost.Focus();             // 미리보기를 누를 때마다 키는 미리보기로
            if (play == on) return;
            play = on;
            editor.KeysOff = on;                     // 미리보기 조작 중엔 편집기 단축키 끔
            previewHost.EnableInClassList("ws-preview--on", on);
            if (on) previewHost.Focus();
            ctl.text = on ? "▶ 게임 진행 중 · 편집기 누르면(Esc) 멈춤" : "칸을 누르면 게임 진행 · 편집 중엔 멈춤";
        }

        /// <summary>Esc: 조작 중이면 편집으로 돌아가기, 아니면 작업실 나가기.</summary>
        // ───────── 미리보기 전체화면 ─────────
        bool full;
        Button fullBtn, fullExit;
        VisualElement fullParent;
        int fullIndex;

        /// <summary>미리보기를 작업실 화면 가득(편집기 · 탭을 가림). 끄면 원래 자리로.</summary>
        /// <summary>미리보기 칸 높이 = 칸 폭 × 게임 화면 비율 (실제 전투 화면이 칸에 꽉 차게 · 탭과 상관없이 같은 크기)</summary>
        void ApplyPreviewAspect()
        {
            if (!realView) return;
            if (full)
            {
                if (previewHost.style.height.keyword != StyleKeyword.Null) previewHost.style.height = StyleKeyword.Null;
                return;
            }
            float w = previewHost.resolvedStyle.width;
            if (float.IsNaN(w) || w < 10f) return;
            float aspect = Screen.width > 0 ? (float)Screen.height / Screen.width : 9f / 16f;
            float h = Mathf.Round(w * aspect);
            var cur = previewHost.style.height;
            if (cur.keyword == StyleKeyword.Undefined && Mathf.Abs(cur.value.value - h) < 1f) return;
            previewHost.style.height = h;
        }

        void SetFull(bool on)
        {
            if (on == full) return;
            full = on;
            if (on)
            {
                fullParent = previewHost.parent;
                fullIndex = fullParent != null ? fullParent.IndexOf(previewHost) : 0;
                el.Add(previewHost);
                previewHost.AddToClassList("ws-preview--full");
                fullExit.style.display = DisplayStyle.Flex;
                fullExit.BringToFront();
            }
            else
            {
                previewHost.RemoveFromClassList("ws-preview--full");
                if (fullParent != null) fullParent.Insert(Mathf.Clamp(fullIndex, 0, fullParent.childCount), previewHost);
                fullExit.style.display = DisplayStyle.None;
            }
            ApplyPreviewAspect();
            fullBtn.EnableInClassList("ae-btn--on", full);
        }

        public void Back()
        {
            if (full) { ExitFull(); return; }
            if (play) { SetPlay(false); editor.Root.Focus(); return; }
            if (editor.BackHandled()) return;          // 단축키 바꾸는 중 · 단축키 창
            if (!TextFocus) Hide();
        }


        public void Show()
        {
            IsOpen = true;
            el.style.display = DisplayStyle.Flex;
            el.BringToFront();
            play = true; SetPlay(false);
            editor.Show();
            editor.HideStageOnlyButtons();
            note.text = ArtLib.LastError != null ? "읽기 오류: " + ArtLib.LastError : $"그림 폴더: {ArtLib.Dir}";
        }

        public void Hide()
        {
            if (!IsOpen) return;
            gameView?.Release();
            SetPlay(false);
            SetFull(false);
            editor.Hide();
            IsOpen = false;
            el.style.display = DisplayStyle.None;
            cards.Close();
            RealFx.Enabled = false;
        }

        /// <summary>킷을 닫을 때: 편집 중인 그림이 바뀌었으면 저장.</summary>
        public void SaveAll() { try { editor?.SaveIfDirty(); } catch (System.Exception e) { Debug.LogWarning("[Mori 킷] 닫을 때 저장 실패: " + e.Message); } }

        public void OnUpdate(float dt)
        {
            if (!IsOpen) return;
            // F4 = 전체화면 조작 켜고 끄기(값 입력 중엔 무시)
            bool typing = editor.TextFocus || ExternalTyping;
            if (!typing && Keys.Down(Keys.K.F4)) ToggleF4();
            editor.KeysOff = play || ExternalTyping;      // 미리보기 조작 · 오버레이 글 입력 중엔 편집기 단축키 끔
            ArtLib.Tick(Time.unscaledDeltaTime);   // 2026/11/30 : 그림 폴더 읽기 — 킷 결투장을 숨겨도(실제 전투 화면) 계속(파일 열기 미리 그림 · 결투자 그림)
            editor.Tick(dt);
            RealFx.Enabled = realView;               // 2026/11/30 : 연출 카드 미리보기를 실제 게임 재생기 · 실제 캐릭터로
            cards.Tick(tab == 3, dt);
            if (realView) { TickPin(); TickSweepRow(); TickCtl(); }
            //실제 전투 화면: 메인 카메라를 칸에 그린다
            gameView.Tick(previewHost);
        }
    }
}
