using System;
using System.Collections.Generic;
using Mori.Core.Fight;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Client
{
    /// <summary>
    /// 작업실(타이틀 › 작업실): 게임 플레이 없이 그림만 작업하는 곳.
    /// 왼쪽 = 도트 편집기(화면 전체), 오른쪽 = 실제 결투 크기 미리보기(배경 · 지형 · 플레이어 · 결투자 — 결투는 돌지 않음).
    /// 편집 중인 상태를 캐릭터가 계속 재생하고, PSD 를 포토샵에서 저장해도 바로 바뀐다.
    /// </summary>
    public sealed class WorkshopScreen
    {
        readonly VisualElement el, previewHost;
        readonly StageField field;
        readonly SpriteEditor editor;
        readonly Label note, ctl;
        readonly Button foeBtn;
        StageWorld world;
        double t;
        float pvScale = Mathf.Clamp(PlayerPrefs.GetFloat("mori.kit.pvScale", 2f), 1f, 3f);

        /// <summary>미리보기 맵. halfW = 0 → 기본 결투장(튜닝 ‘결투장’ 그대로), 그 외 = 자유 평지(지형 없음 · 천장 뚫림 · 양 끝 벽).</summary>
        static readonly (string name, double halfW, string tip)[] MAPS =
        {
            ("기본 결투장", 0, "기둥 · 발판 · 천장이 있는 기본 결투장(F2 › 결투장 · 맵 패턴 › 결투장 값 그대로)"),
            ("평지 넓음", 60 * FightUnit.S, "지형 없는 평지 · 천장 뚫림 · 기본 결투장의 2배 넓이"),
            ("평지 아주 넓음", 120 * FightUnit.S, "지형 없는 평지 · 천장 뚫림 · 기본 결투장의 4배 넓이"),
            ("평지 끝없이", 400 * FightUnit.S, "지형 없는 평지 · 천장 뚫림 · 기본 결투장의 약 13배 — 벽을 거의 만날 일 없음(이동 · 점프 모션 확인용)"),
        };
        int mapIdx = Mathf.Clamp(PlayerPrefs.GetInt("mori.kit.map", 0), 0, MAPS.Length - 1);
        readonly List<(float s, Button b)> zoomBtns = new List<(float, Button)>();
        TunePanel tune;                                  // F2 전투 튜닝 패널(Mori 와 같음)
        PreviewHud hud;
        float overT;                                     // 결투가 끝난(K.O.) 뒤 흐른 시간 → 잠시 뒤 처음 위치로
        /// <summary>미리보기가 조작을 가짐(실제 플레이처럼 움직이기). 편집기를 누르면 편집기로 돌아감.</summary>
        bool play;
        bool freeMode = true;
        readonly FxPanel fx;
        readonly CardPanel cards;
        int tab;
        Button freeBtn;
        bool foeActive;
        Button allyBtn;

        void ToggleAlly()
        {
            var t = TuneStore.Current;
            t.AllyOn = t.AllyOn >= 0.5 ? 0 : 1;
            if (t.AllyOn >= 0.5 && world != null) world.D.A.Snap(world.D.P, world.D.E);     // 켤 때 플레이어 뒤에 바로 섬
            allyBtn.EnableInClassList("ae-btn--on", t.AllyOn >= 0.5);
            if (!TuneStore.Save(out string err)) Debug.LogWarning("[Mori] 저격수 설정 저장 실패: " + err);
            tune?.RefreshValues();
            note.text = t.AllyOn >= 0.5 ? "저격수 켬 — 기계 공격을 동료가 쏴요(실험)" : "저격수 끔 — 기계 공격은 예전처럼 플레이어 판정";
        }
        readonly List<ActInput.Press> presses = new List<ActInput.Press>();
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

        readonly AudioHub audio;
        Mori.Core.Rhythm.RhythmChart chart;
        string chartName = ChartStore.TEST;
        bool musicOn = PlayerPrefs.GetInt("mori.kit.music", 1) == 1;     // 끄면 소리만 없음(박자 시계는 그대로)
        readonly Button musicBtn;
        readonly DropdownField songDd;
        readonly ChartEditor notes;                      // 노트 에디터(Mori 에서 옮김) — 작업실 왼쪽을 덮음

        public WorkshopScreen(VisualElement root, AudioHub audio)
        {
            this.audio = audio;
            el = new VisualElement();
            el.AddToClassList("ws");
            root.Add(el);
            el.style.display = DisplayStyle.None;

            // 2026/11/30 : 위쪽 ‘작업실’ 제목 · 설명 줄은 없앴다(칸만 차지). ‘게임으로 (F10)’ 은 미리보기 줄로

            var body = new VisualElement(); body.AddToClassList("ws-body"); el.Add(body);
            var left = new VisualElement(); left.AddToClassList("ws-left"); body.Add(left);
            editor = new SpriteEditor(left, true);
            editor.OnFocus = () => { ReleaseTune(); SetPlay(false); };
            notes = new ChartEditor(audio, left);
            notes.OnPlay = c => { UseChart(c, null); SetPlay(true); };
            notes.OnClosed = () => { RefreshSongs(); if (IsOpen) editor.Root.Focus(); };

            var right = new VisualElement(); right.AddToClassList("ws-right"); body.Add(right);
            var pr = new VisualElement(); pr.AddToClassList("ae-wrap"); right.Add(pr);
            var pl = new Label("미리보기"); pl.AddToClassList("ae-sec"); pr.Add(pl);
            foreach (var s in new[] { 1f, 1.5f, 2f, 3f })
            {
                float ss = s;
                var b = new Button(() => { pvScale = ss; PlayerPrefs.SetFloat("mori.kit.pvScale", ss); ApplyScale(); })
                { text = $"{s:0.#}×", tooltip = "미리보기 카메라 확대 — 1× = 게임 카메라 넓이 · 플레이어를 따라가며 확대(도트를 크게 보기)" };
                b.AddToClassList("ae-btn"); pr.Add(b); zoomBtns.Add((ss, b));
            }
            fullBtn = new Button(() => SetFull(!full)) { text = "전체화면 F4", tooltip = "F4 = 전체화면 + 바로 조작 · 다시 F4 = 돌아와서 도트 편집기로(Esc 도)" }; fullBtn.AddToClassList("ae-btn"); pr.Add(fullBtn); var toGame = new Button(() => { SaveAll(); KitRoot.Main?.SetVisible(false); }) { text = "게임으로 F10", tooltip = "킷을 숨기고 실제 게임으로 돌아가요(그리던 그림은 저장 · 결투자 멈춤은 풀림). F10 을 다시 누르면 보던 그대로 작업실이 열려요" }; toGame.AddToClassList("ae-btn"); pr.Add(toGame);
            var sw = new Button(() => { if (realView) { RealFx.SwapSides?.Invoke(); return; } if (world == null) return; (world.Hero.X, world.Foe.X) = (world.Foe.X, world.Hero.X); Face(); }) { text = "자리 바꾸기" }; sw.AddToClassList("ae-btn"); pr.Add(sw);
            var rs = new Button(Reset) { text = "처음 위치로" }; rs.AddToClassList("ae-btn"); pr.Add(rs);
            foeBtn = new Button(() =>
            {
                if (realView)
                {
                    // 2026/11/30 : 실제 결투자 AI 멈춤 · 다시 움직임 (오버레이가 결투자 컨트롤러를 멈춘다)
                    bool frozen = RealFx.FoeFrozen?.Invoke() ?? false;
                    RealFx.SetFoeFrozen?.Invoke(!frozen);
                    foeBtn.EnableInClassList("ae-btn--on", RealFx.FoeFrozen?.Invoke() ?? false);
                    return;
                }
                foeActive = !foeActive; if (world != null) world.D.Dummy = !foeActive; foeBtn.EnableInClassList("ae-btn--on", foeActive); }) { text = "결투자 공격", tooltip = "끄면 허수아비(맞기만 함), 켜면 실제 결투처럼 공격" };
            foeBtn.AddToClassList("ae-btn"); pr.Add(foeBtn);
            // 저격수(동료) 실험 기능 켜기 · 끄기 — 전투 튜닝 ‘동료(기계) › 켬’ 과 같은 값(바로 저장)
            allyBtn = new Button(ToggleAlly) { text = "저격수(실험)", tooltip = "기계 공격을 맡는 동료 저격수 켜기 · 끄기 — 실험 기능이라 기본 끔. 끄면 예전처럼 기계 공격이 플레이어 판정 그대로(F2 › 동료(기계) › 켬과 같은 값)" };
            allyBtn.AddToClassList("ae-btn"); allyBtn.EnableInClassList("ae-btn--on", TuneStore.Current.AllyOn >= 0.5); pr.Add(allyBtn);
            freeBtn = new Button(() => { freeMode = !freeMode; freeBtn.EnableInClassList("ae-btn--on", freeMode); })
            { text = "쿨타임 없음", tooltip = "작업실은 테스트 환경 — 켜면(기본) 대쉬 · 카운터 충전 횟수 · 쿨타임 없이 계속 쓰고, 플레이어 체력도 바닥나지 않아요. 끄면 실제 게임 수치 그대로." };
            freeBtn.AddToClassList("ae-btn"); freeBtn.AddToClassList("ae-btn--on"); pr.Add(freeBtn);
            // 곡: 결투는 이 곡의 박자로(결투자 패턴 · 맵 패턴 · 예고음) — 오디오 시계 기준, 마디 단위로 되풀이
            var songRow = new VisualElement(); songRow.AddToClassList("ae-wrap"); right.Add(songRow);
            var sl = new Label("곡"); sl.AddToClassList("ae-k"); songRow.Add(sl);
            songDd = new DropdownField { tooltip = "결투 곡(차트) — 노트 에디터에서 저장한 차트가 여기 나와요" };
            songDd.AddToClassList("dd"); songDd.style.minWidth = 180;
            songDd.RegisterValueChangedCallback(e => { if (e.newValue != null && e.newValue != e.previousValue) LoadSong(e.newValue); });
            songRow.Add(songDd);
            musicBtn = new Button(() => { musicOn = !musicOn; PlayerPrefs.SetInt("mori.kit.music", musicOn ? 1 : 0); ApplyVol(); }) { tooltip = "곡 소리 켜기 · 끄기 — 꺼도 박자 시계는 그대로 흘러요(결투자 패턴 박자 유지)" };
            musicBtn.AddToClassList("ae-btn"); songRow.Add(musicBtn);
            var nb = new Button(OpenNotes) { text = "노트 에디터", tooltip = "곡을 넣고 BPM · 박자 · 노트를 편집 — ▶ 미리보기로 플레이 = 이 미리보기 결투를 그 곡으로 바로" };
            nb.AddToClassList("ae-btn"); songRow.Add(nb);
            // 배경 프리셋: 게임 배경 · 밝은 배경 · 흰색(그림 확인용)
            var bgRow = new VisualElement(); bgRow.AddToClassList("ae-wrap"); right.Add(bgRow);
            var bgl = new Label("배경"); bgl.AddToClassList("ae-k"); bgRow.Add(bgl);
            var bgBtns = new List<Button>();
            foreach (var (n, v) in new[] { ("게임", 0), ("밝은 배경", 1), ("흰색", 2) })
            {
                int vv = v;
                var b = new Button(() =>
                {
                    field.BgPreset = vv;
                    for (int i = 0; i < bgBtns.Count; i++) bgBtns[i].EnableInClassList("ae-btn--on", i == vv);
                }) { text = n };
                b.AddToClassList("ae-btn"); bgRow.Add(b); bgBtns.Add(b);
            }
            bgBtns[0].AddToClassList("ae-btn--on");
            // 맵: 기본 결투장(기둥 · 발판 · 천장) 또는 자유 평지(바닥만 · 천장 뚫림) — 바꾸면 처음부터
            var mapRow = new VisualElement(); mapRow.AddToClassList("ae-wrap"); right.Add(mapRow);
            var ml = new Label("맵"); ml.AddToClassList("ae-k"); mapRow.Add(ml);
            var mapBtns = new List<Button>();
            for (int i = 0; i < MAPS.Length; i++)
            {
                int ii = i;
                var b = new Button(() =>
                {
                    mapIdx = ii; PlayerPrefs.SetInt("mori.kit.map", ii);
                    for (int j = 0; j < mapBtns.Count; j++) mapBtns[j].EnableInClassList("ae-btn--on", j == ii);
                    Reset();
                }) { text = MAPS[i].name, tooltip = MAPS[i].tip };
                b.AddToClassList("ae-btn"); mapRow.Add(b); mapBtns.Add(b);
            }
            mapBtns[mapIdx].AddToClassList("ae-btn--on");
            // 표시: Mori 결투 화면의 정보 · 연출을 항목마다 켜고 끄기
            var showRow = new VisualElement(); showRow.AddToClassList("ae-wrap"); right.Add(showRow);
            var shl = new Label("표시"); shl.AddToClassList("ae-k"); showRow.Add(shl);
            var showBtns = new List<(string id, Button b)>();
            void SyncShow() { foreach (var (id, b) in showBtns) b.EnableInClassList("ae-btn--on", PreviewHud.On(id)); }
            foreach (var (id, name, tip, _) in PreviewHud.TOGGLES)
            {
                string iid = id;
                var b = new Button(() => { PreviewHud.Set(iid, !PreviewHud.On(iid)); SyncShow(); }) { text = name, tooltip = tip + " — 켜기 · 끄기" };
                b.AddToClassList("ae-btn");
                showRow.Add(b); showBtns.Add((id, b));
            }
            var allOn = new Button(() => { foreach (var t in PreviewHud.TOGGLES) PreviewHud.Set(t.id, true); SyncShow(); }) { text = "모두 켜기", tooltip = "표시 항목 전부 켜기(판정 상자 포함)" };
            allOn.AddToClassList("ae-btn"); showRow.Add(allOn);
            var allOff = new Button(() => { foreach (var t in PreviewHud.TOGGLES) PreviewHud.Set(t.id, false); SyncShow(); }) { text = "모두 끄기", tooltip = "그림만 보기 — 표시 항목 전부 끄기" };
            allOff.AddToClassList("ae-btn"); showRow.Add(allOff);
            SyncShow();

            ctl = new Label(""); ctl.AddToClassList("ws-ctl"); right.Add(ctl);
            previewHost = new VisualElement { focusable = true }; previewHost.AddToClassList("ws-preview"); right.Add(previewHost);
            field = new StageField();
            stageView = new StageView(field);
            previewHost.Add(stageView);   // 결투와 같은 후처리
            hud = new PreviewHud();                  // Mori 결투 화면 정보 · 연출(글자 · 이펙트 · 체력 · 콤보 …)
            previewHost.Add(hud.Root);
            //2026/11/30 : 실제 전투 화면을 칸 위에 깐다. 킷 결투장 그림 · 화면 정보는 숨긴다(지우지 않음 — 연출 · 프리팹 미리보기가 아직 쓴다)
            gameView = new RealGameView();
            previewHost.Add(gameView.Image);
            stageView.style.display = DisplayStyle.None;
            hud.Root.style.display = DisplayStyle.None;
            if (realView)
            {
                // 2026/11/30 정리 1단계: 숨겨 둔 킷 결투장에만 듣는 단추는 숨긴다(코드는 그대로 — 2단계에서 목록 보고 지움)
                foreach (var (_, zb) in zoomBtns) zb.style.display = DisplayStyle.None;
                foreach (var hideEl in new VisualElement[] { rs, allyBtn, freeBtn, songRow, bgRow, mapRow, showRow }) hideEl.style.display = DisplayStyle.None;
                sw.tooltip = "실제 플레이어와 결투자 자리를 맞바꿔요(서로 마주 보게)";
                foeBtn.text = "결투자 멈춤";
                foeBtn.tooltip = "켜면 실제 결투자가 패턴을 멈추고 서 있어요 · 끄면 다시 움직여요(킷을 숨기면 저절로 꺼져요)";
                foeBtn.RemoveFromClassList("ae-btn--on");
                editor.HideStageOnlyButtons();
            }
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
            var fxHost = new VisualElement(); sv.Add(fxHost);
            fx = new FxPanel(fxHost, () => world, () => field);
            var cardHost = new VisualElement(); sv.Add(cardHost);
            cards = new CardPanel(cardHost, () => world, () => field, () => play);
            RealFx.Install();                        // 2026/11/30 : 실제 게임 연출 재생기에도 빠른 조율 값을 입힌다
            Button tabSize = null, tabFx = null, tabCard = null;
            void Tab(int k)
            {
                tab = k;
                tb.style.display = k == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                fxHost.style.display = k == 2 ? DisplayStyle.Flex : DisplayStyle.None;
                cardHost.style.display = k == 3 ? DisplayStyle.Flex : DisplayStyle.None;
                sv.EnableInClassList("ws-tunesv--tall", k == 3);      // 연출 칸은 시간표 · 수치가 많아 더 높게
                tabSize.EnableInClassList("ae-btn--on", k == 0); tabFx.EnableInClassList("ae-btn--on", k == 2); tabCard.EnableInClassList("ae-btn--on", k == 3);
                if (k == 2) fx.Rebuild();
                if (k == 3) cards.Rebuild();
            }
            tabSize = new Button(() => Tab(0)) { text = "그림 크기", tooltip = "1U = px(PPU) · 내리기 · 보이는 크기 배율" }; tabSize.AddToClassList("ae-btn"); tabs.Add(tabSize);
            tabFx = new Button(() => Tab(2)) { text = "프리팹", tooltip = "다른 프로젝트에서 가져온 3D · 파티클 프리팹을 순간(대쉬 · 공격 · 카운터 …)마다 붙이기" }; tabFx.AddToClassList("ae-btn"); tabs.Add(tabFx);
            tabCard = new Button(() => Tab(3)) { text = "연출", tooltip = "연출 카드: 순간마다 이펙트 · 그림 · 히트스톱 · 흔들림 · 줌 · 섬광을 시간표로(프레임 단위)" }; tabCard.AddToClassList("ae-btn"); tabs.Add(tabCard);
            Tab(0);
            PpuRow(tb);
            ppuRowEl = tb[tb.childCount - 1];
            int stageOnlyFrom = tb.childCount;      // 이 아래(내리기 · 배율 · 방향)는 숨겨 둔 킷 결투장 그림에만 들음
            Tune(tb, "플레이어 아래로 내리기(U)", () => TuneStore.Current.HeroImgDown, v => TuneStore.Current.HeroImgDown = v, 0.01);
            Tune(tb, "결투자 아래로 내리기(U)", () => TuneStore.Current.FoeImgDown, v => TuneStore.Current.FoeImgDown = v, 0.01);
            Tune(tb, "넓이 배율 따라가기(0 ~ 1)", () => TuneStore.Current.ImgFollowZoom, v => TuneStore.Current.ImgFollowZoom = Math.Max(0, Math.Min(1, v)), 0.05);
            Tune(tb, "그림 크기 배율 · 전체(배)", () => TuneStore.Current.ImgScaleAll, v => TuneStore.Current.ImgScaleAll = Math.Max(0.1, v), 0.05);
            Tune(tb, "플레이어 그림 배율(배)", () => TuneStore.Current.ImgScaleHero, v => TuneStore.Current.ImgScaleHero = Math.Max(0.1, v), 0.05);
            Tune(tb, "결투자 그림 배율(배)", () => TuneStore.Current.ImgScaleFoe, v => TuneStore.Current.ImgScaleFoe = Math.Max(0.1, v), 0.05);
            Tune(tb, "그림이 보는 방향(1 오른쪽 · 0 왼쪽)", () => TuneStore.Current.ImgFaceRight, v => TuneStore.Current.ImgFaceRight = v >= 0.5 ? 1 : 0, 1);
            if (realView)
            {
                for (int i = stageOnlyFrom; i < tb.childCount; i++) tb[i].style.display = DisplayStyle.None;
                tbNote = new Label("1U = px(PPU) 는 메인 클립 내보내기 크기에 쓰여요. 실제 게임의 그림 크기 · 위치는 메인 클립이 정해요.");
                tbNote.AddToClassList("ae-note"); tbNote.style.whiteSpace = WhiteSpace.Normal; tb.Add(tbNote);
            }
            note = new Label(""); note.AddToClassList("ae-note"); right.Add(note);
            if (realView) LayoutRight(right, pr, pl, sw, toGame, uiRow, () => SyncUi(), tabs, sv, tb, tabSize, tabFx, tabCard);

            // F2 = 전투 튜닝 패널(Mori 결투 화면과 같은 것) — 작업실 위에 뜸
            tune = new TunePanel(el);
            // 제어권은 한 곳에만: 튜닝 패널을 누르면 패널(결투 · 곡 멈춤, 편집기 단축키 끔) · 미리보기를 누르면 미리보기 · 편집기를 누르면 편집기
            tune.OnFocus = () =>
            {
                if (tuneCtl) return;
                SetPlay(false);
                tuneCtl = true; tune.SetCtl(true);
                ctl.text = "튜닝 패널 조작 중 — 키보드는 패널로. 미리보기를 누르면 다시 조작(F4 도), 편집기를 누르면 편집으로.";
            };
            tune.OnHidden = () => { if (!tuneCtl) return; ReleaseTune(); if (IsOpen && !play) editor.Root.Focus(); };
            tune.OnVolume = ApplyVol;                // 소리 탭 음량 → 음악 켬/끔과 함께 다시 적용
            hud.OnStage = rage => audio.Play(Synth.SfxGate, 0.9f, rage ? 0.6f : 1f);      // 2단계 · 격노 전환음
            tune.OnForceMap = k => { var d = world?.D; if (d != null && d.CurMap == MapKind.None && !d.Over) d.ForceMap(k); };
            tune.CurrentDuel = () => world?.D;
        }

        // ───────── 오른쪽 칸 (2026/11/30 — 시안 ‘작업실 재구성’ 그대로) ─────────
        //  머리 줄: 미리보기 · 게임 UI ▾ · 결투자 ▾ · 전체화면 F4 · 게임으로 (F10)
        //  미리보기(16:9 액자, 안내 문장은 왼쪽 위에 얹음) → 바로 아래 붙은 탭 ‘이 그림 · 연출 · 프리팹’ → 탭 몸통(한 장의 면)
        void LayoutRight(VisualElement right, VisualElement pr, Label pl, Button sw, Button toGame, VisualElement uiRow, Action syncUi,
            VisualElement tabs, ScrollView sv, VisualElement tb, Button tabSize, Button tabFx, Button tabCard)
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
            tabs.Remove(tabFx); tabs.Add(tabFx);
            foreach (var b in new[] { tabSize, tabCard, tabFx }) b.AddToClassList("ws-tab");
            // 2026/11/30 : ‘프리팹’ 탭은 숨김 — 실제 게임은 연출 카드만 읽고, 프리팹 붙이기는 연출 탭 이펙트 칸이 다 함(역할 중복).
            //   예전 연결(prefabs.json: 검기 1타 · Attack)은 연출 카드 hero.slash1(Attack A, 다듬은 값)로 이미 옮겨져 있음. 코드 · 파일은 그대로(지우기는 목록 승인 뒤)
            tabFx.style.display = DisplayStyle.None;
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

        void Tune(VisualElement p, string name, Func<double> get, Action<double> set, double step)
        {
            var row = new VisualElement(); row.AddToClassList("ws-tune-row"); p.Add(row);
            var l = new Label(name); l.AddToClassList("ae-k"); row.Add(l);
            var v = new Label(get().ToString("0.##")); v.AddToClassList("ws-tune-v");
            void Do(double d) { set(Math.Round(get() + d, 3)); v.text = get().ToString("0.##"); TuneStore.Save(out _); }
            var m = new Button(() => Do(-step)) { text = "−" }; m.AddToClassList("ae-btn"); row.Add(m);
            row.Add(v);
            var pl = new Button(() => Do(step)) { text = "+" }; pl.AddToClassList("ae-btn"); row.Add(pl);
        }

        void ApplyScale()
        {
            // 미리보기 확대 = 카메라를 다가가게(그림이 흐려지거나 잘리지 않고, 카메라가 플레이어를 따라감)
            field.style.scale = new Scale(Vector3.one);
            if (world != null) world.ViewZoom = pvScale;
            foreach (var (s, b) in zoomBtns) b.EnableInClassList("ae-btn--on", Mathf.Approximately(s, pvScale));
        }

        void Face()
        {
            world.Hero.Facing = world.Foe.X > world.Hero.X ? 1 : -1;
            world.Foe.Facing = -world.Hero.Facing;
        }

        /// <summary>테스트 환경: 대쉬 · 카운터를 바로 다시 쓸 수 있게 채우고, 플레이어 체력이 바닥나지 않게.</summary>
        static void Refill(Duel d)
        {
            var tn = TuneStore.Current;
            d.P.DashStack = tn.DashCapI; d.P.DashRech = 0;
            d.P.CtrStack = tn.CtrCapI; d.P.CtrRech = 0; d.P.CtrCd = 0;
            if (d.P.UltT <= 0) d.P.Ult = tn.UltMax;                     // 쿨타임 없음: 궁극기 게이지도 늘 가득
            if (d.PlayerHp < d.MaxPlayerHp * 0.25) d.PlayerHp = d.MaxPlayerHp;
        }

        /// <summary>튜닝 패널이 제어권을 가지고 있음(키보드 → 패널).</summary>
        bool tuneCtl;

        void ReleaseTune()
        {
            if (!tuneCtl) return;
            tuneCtl = false; tune.SetCtl(false);
            if (!play) ctl.text = "미리보기를 누르면 실제 플레이처럼 조작할 수 있어요.";
        }

        void SetPlay(bool on)
        {
            if (on) ReleaseTune();                    // 미리보기로 제어권이 오면 패널은 놓음
            editor.KeysOff = on;
            if (on) previewHost.Focus();             // 미리보기를 누를 때마다 키는 미리보기로
            if (play == on) return;
            play = on;
            editor.KeysOff = on;                     // 미리보기 조작 중엔 편집기 단축키 끔
            // 곡 · 결투 시계는 조작하는 동안만 흐름 — 조작을 끝내면 멈췄다가 다음 조작 때 그 자리부터 이어서
            if (on && clip != null && !notes.IsOpen) StartAt(t);
            else if (!on) StopClock();
            previewHost.EnableInClassList("ws-preview--on", on);
            if (on) { previewHost.Focus(); ActInput.Clear(); }
            ctl.text = realView
                ? (on ? "▶ 게임 진행 중 · 편집기 누르면(Esc) 멈춤"
                      : "칸을 누르면 게임 진행 · 편집 중엔 멈춤")
                : (on ? "▶ 미리보기 조작 중 — 설정한 키로 움직이기 · 공격 · 카운터 · 대쉬 · 점프. 편집기를 누르면 편집으로 돌아가요(Esc 도)."
                      : "미리보기를 누르면 실제 플레이처럼 조작할 수 있어요.");
        }

        void Reset()
        {
            // 곡 없는 결투장: 결투자는 기본 허수아비(맞기만), ‘결투자 공격’ 을 켜면 실제처럼
            var m = MAPS[Mathf.Clamp(mapIdx, 0, MAPS.Length - 1)];
            var d = new Duel(chart, 1, m.halfW > 0 ? Arena.Flat(m.halfW) : null, TuneStore.Current) { Dummy = !foeActive };
            d.Script = BossScriptFiles.For(d);                 // 실행 방식이 0 이 아니면 메인(MFS) 보스 표대로
            d.P.X = -2.5 * FightUnit.S; d.E.X = 2.5 * FightUnit.S;
            world = new StageWorld(d) { ViewZoom = pvScale };
            Face();
            field.World = world;
            t = 0;
            overT = 0;
            lastCue = -1;
            hud?.Reset(world);
            if (play && clip != null && !notes.IsOpen) StartAt(0);      // 조작 중이면 곡도 처음부터
            else StopClock();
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
                if (tune.IsOpen) tune.Show();          // 튜닝 패널은 전체화면 위에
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
            if (tune.IsOpen) { tune.Hide(); return; }
            if (notes.IsOpen) { notes.Back(); return; }
            if (full) { ExitFull(); return; }
            if (play) { SetPlay(false); editor.Root.Focus(); return; }
            if (editor.BackHandled()) return;          // 단축키 바꾸는 중 · 단축키 창
            if (!TextFocus) Hide();
        }

        // ───────── 곡 · 박자 시계(오디오 시계 기준 — Mori 결투 화면과 같은 방식) ─────────
        AudioClip clip;
        string clipFor;
        double dspStart, loopStart, loopLen, nextSwap, smooth;
        bool audioClock, swapQueued;
        AudioSource curSrc, pendingSrc;

        void RefreshSongs()
        {
            var names = new List<string> { ChartStore.TEST };
            names.AddRange(ChartStore.List());
            songDd.choices = names;
            songDd.SetValueWithoutNotify(chartName != null && names.Contains(chartName) ? chartName : names[0]);
        }

        void LoadSong(string name)
        {
            try { UseChart(ChartStore.Load(name), name); }
            catch (Exception e) { note.text = "곡을 열지 못했어요: " + e.Message; }
        }

        /// <summary>이 차트로 결투를 처음부터(노트 에디터의 ▶ 미리보기로 플레이도 여기로).</summary>
        void UseChart(Mori.Core.Rhythm.RhythmChart c, string name)
        {
            if (c == null) return;
            c.Notes.RemoveAll(x => x.K == Mori.Core.Rhythm.Lane.FINISH);
            chart = c;
            chartName = name;
            if (name != null && KitRoot.Settings.RhythmChart != name) { KitRoot.Settings.RhythmChart = name; KitRoot.Settings.Save(); }     // 다음에 켜도 이 차트로
            if (name != null) songDd.SetValueWithoutNotify(name);
            else songDd.SetValueWithoutNotify((string.IsNullOrWhiteSpace(c.Title) ? "에디터 차트" : c.Title) + " (저장 전)");
            StopClock();
            Reset();
            LoadClip();
        }

        /// <summary>차트의 곡을 불러와 시계를 그 곡에 맞춤(같은 곡이면 다시 읽지 않음).</summary>
        void LoadClip()
        {
            if (chart == null) return;
            string want = chart.Audio;
            if (clip != null && clipFor == want) { SetLoop(); if (play && !notes.IsOpen) StartAt(t); return; }
            clip = null; clipFor = want;
            AudioHub.Load(want, (cl, err) =>
            {
                if (chart == null || chart.Audio != want) return;
                if (cl == null) { note.text = "곡을 불러오지 못했어요: " + err; return; }
                clip = cl;
                SetLoop();
                if (play && !notes.IsOpen) StartAt(t);
            });
        }

        void SetLoop()
        {
            double bar = chart.Bar, off = Math.Max(0, chart.OffsetMs / 1000.0);
            loopStart = off;
            loopLen = Math.Floor((clip.length - off - 0.05) / bar) * bar;
            if (loopLen < bar * 2) loopLen = 0;          // 너무 짧으면 그냥 끝까지(되풀이 없음)
        }

        /// <summary>결투 시각 tt → 곡 파일 안의 위치(마디 단위로 되풀이).</summary>
        double ClipPos(double tt)
        {
            if (loopLen <= 0 || tt < loopStart + loopLen) return tt;
            return loopStart + ((tt - loopStart) % loopLen);
        }

        /// <summary>결투 시각 tt 부터 곡을 틀고 시계를 오디오에 묶음.</summary>
        void StartAt(double tt, double lead = 0.05)
        {
            //실제 전투 화면일 때는 킷 곡을 틀지 않는다 (게임 소리를 쓴다)
            if (realView) { audioClock = false; return; }
            if (clip == null) { audioClock = false; return; }
            audio.StopMusic();
            audio.SetCutoff(22000);
            curSrc = audio.Music;
            curSrc.clip = clip;
            curSrc.loop = false;
            double pos = Math.Max(0, ClipPos(tt));
            curSrc.time = Mathf.Clamp((float)pos, 0, Mathf.Max(0, clip.length - 0.05f));
            double dsp = AudioSettings.dspTime;
            if (pos < clip.length) curSrc.PlayScheduled(dsp + lead + Math.Max(0, -tt));
            dspStart = dsp + lead - tt;
            if (loopLen > 0)
            {
                double k = Math.Floor((Math.Max(tt, loopStart) - loopStart) / loopLen) + 1;
                nextSwap = loopStart + k * loopLen;
            }
            swapQueued = false;
            smooth = tt;
            audioClock = true;
            ApplyVol();
        }

        void StopClock()
        {
            audio.StopMusic();
            audioClock = false;
        }

        /// <summary>곡 끝(마디 단위) 직전에 다른 소리 통로로 처음을 예약해 끊김 없이 되풀이.</summary>
        void LoopTick(double dspT)
        {
            if (loopLen <= 0 || curSrc == null) return;
            if (!swapQueued && dspT > nextSwap - 0.6)
            {
                var other = curSrc == audio.Music ? audio.Loop : audio.Music;
                other.Stop();
                other.clip = clip;
                other.time = (float)loopStart;
                double at = dspStart + nextSwap;
                other.PlayScheduled(at);
                curSrc.SetScheduledEndTime(at);
                swapQueued = true;
                pendingSrc = other;
                ApplyVol();
            }
            if (swapQueued && dspT >= nextSwap)
            {
                curSrc = pendingSrc;
                nextSwap += loopLen;
                swapQueued = false;
            }
        }

        /// <summary>음악 켬/끔 = 소리만(시계는 계속).</summary>
        void ApplyVol()
        {
            musicBtn.text = musicOn ? "음악 켬" : "음악 끔";
            musicBtn.EnableInClassList("ae-btn--on", musicOn);
            float v = musicOn ? audio.MusicVol : 0;
            if (audio.Music != null) audio.Music.volume = v;
            if (audio.Loop != null) audio.Loop.volume = v;
        }

        /// <summary>노트 에디터 열기: 미리보기 결투는 멈추고 곡은 에디터가 씀.</summary>
        void OpenNotes()
        {
            SetPlay(false);
            SetFull(false);
            StopClock();
            notes.Show();
        }

        /// <summary>예고음: 결투자 타격 1박 전마다 ‘딱’(카운터 가능한 근접은 낮게, 피해야 하는 공격은 높게). F2 ▸ 소리에서 끌 수 있다.</summary>
        double lastCue = -1;
        void Cues(double tt)
        {
            var d = world.D;
            if (!KitRoot.Settings.StageCue || !d.NextThreat(out double left, out HitKind kind, out bool stance)) return;
            double target = d.BeatOf(tt) + left;
            double lead = d.CueLeadOf(d.E.Cur);         // 패턴 탭에서 덮어썼으면 그 값
            if (left <= lead + 0.02 && left > lead - 0.6 && Math.Abs(target - lastCue) > 0.01)
            {
                lastCue = target;
                audio.Play(Synth.SfxTick, (float)d.T.CueVolume, stance ? 0.6f : kind == HitKind.Melee ? 0.85f : 1.35f);
            }
        }

        /// <summary>동작별 마지막으로 받아들인 입력의 박 판정(0 공격 · 1 카운터 · 2 대쉬 · 3 점프) — 버퍼된 동작이 나갈 때 소리에 씀.</summary>
        readonly bool[] pressBeat = new bool[5];

        /// <summary>마법 공격 소리: 박에 맞으면 또렷하게, 엇박이면 작게 + 먹먹한 ‘툭’(다른 동작 드럼과 같은 규칙).</summary>
        void AtkMagicSound(bool onBeat)
        {
            var c = SfxFiles.Get("atk-magic", Synth.DrumSnare);      // 기본 = 원래 공격 스네어
            float k = KitRoot.Settings.VolAtkMagic * 2f;
            if (onBeat) audio.Play(c, 0.85f * k);
            else { audio.Play(c, 0.3f * k, 0.92f); audio.Play(Synth.DrumMute, 0.5f); }
            // 공격 소리 한 덩어리: 스네어 → ‘마법 → 기계 지연’ 뒤 하이햇(마법 · 기계가 같이 쓰는 소리)
            // 동료가 켜져 있으면 하이햇은 동료가 실제로 쏘는 순간(AllyShot · AllyStrike)에 울림 — 그림과 소리가 딱 맞게
            if (TuneStore.Current.AllyOn < 0.5) hatAt.Add(Time.unscaledTime + Mathf.Max(0, (float)TuneStore.Current.MechDelay));
        }

        void AllyHat(float k = 1f) => audio.Play(SfxFiles.Get("atk-mech", Synth.DrumHat), 0.4f * k * KitRoot.Settings.VolAtkMech * 2f);

        /// <summary>공격 소리 덩어리의 뒤쪽 하이햇이 울릴 시각들(실제 시간).</summary>
        readonly List<float> hatAt = new List<float>();

        void TickHats()
        {
            if (hatAt.Count == 0) return;
            float now = Time.unscaledTime;
            for (int i = hatAt.Count - 1; i >= 0; i--)
            {
                if (now < hatAt[i]) continue;
                hatAt.RemoveAt(i);
                audio.Play(SfxFiles.Get("atk-mech", Synth.DrumHat), 0.4f * KitRoot.Settings.VolAtkMech * 2f);     // 기계 = 하이햇 ‘칫’
            }
        }

        void Drum(int act, bool onBeat)
        {
            var c = act == 0 ? Synth.DrumSnare : act == 1 ? Synth.DrumCrash : act == 2 ? Synth.DrumTom : Synth.DrumKick;
            if (onBeat) audio.Play(c, act == 3 ? 0.55f : 0.85f);
            else { audio.Play(c, 0.3f, 0.92f); audio.Play(Synth.DrumMute, 0.5f); }
        }

        /// <summary>결투와 같은 효과음(소리만 — 화면 연출은 결투 화면 쪽).</summary>
        void Sfx(DuelEvent e)
        {
            switch (e.Kind)
            {
                case DuelEv.PatternStart:
                    // 카운터 자세 패턴 예고: 낮은 경고음(때리지 말 것)
                    if (world.D.E.Cur != null && world.D.E.Cur.Counter && e.Act == 0) audio.Play(Synth.SfxD, 0.6f, 0.55f);
                    break;
                case DuelEv.Hit: if (e.Act < 0) audio.Play(Synth.DrumKick, 0.5f, 0.8f); else audio.Play(Synth.SfxHook, 0.25f, 0.8f); break;
                case DuelEv.CounterSuccess: audio.Play(Synth.SfxFinish, 0.6f, 1.5f); field.HeroReact("hero-counter-hit", 1); break;
                case DuelEv.WallBounce: audio.Play(Synth.SfxHook, 0.8f, 0.7f); break;
                case DuelEv.EnemyCounter: audio.Play(Synth.SfxMiss, 1f, 0.6f); break;
                case DuelEv.CounterCrash: audio.Play(Synth.SfxFinish, 0.7f, 1.2f); field.HeroReact("hero-counter-crash", 2); break;
                case DuelEv.EnemyDash: audio.Play(Synth.DrumTom, 0.35f, 0.8f); break;
                case DuelEv.EnemyJump: audio.Play(Synth.DrumKick, 0.3f, e.Value > 0 ? 1.3f : 1.1f); break;
                // 궁극기(궤도 폭격): 요청 → 조준 → 박마다 레이저 → 끝
                case DuelEv.UltStart: { float uk = (float)TuneStore.Current.UltSfx; audio.Play(Synth.SfxGate, 0.8f * uk, 0.7f); audio.Play(Synth.DrumCrash, 0.6f * uk, 0.6f); break; }
                case DuelEv.UltStrike: { float uk = (float)TuneStore.Current.UltSfx; audio.Play(Synth.DrumKick, 0.9f * uk, 0.7f); audio.Play(Synth.DrumCrash, (e.Value > 0 ? 0.55f : 0.3f) * uk, 0.75f); break; }
                case DuelEv.UltEnd: audio.Play(Synth.SfxFinish, 0.6f * (float)TuneStore.Current.UltSfx, 0.8f); break;
                case DuelEv.CounterBounce: audio.Play(Synth.SfxD, 0.6f, 1.5f); if (e.Act == 1) field.HeroReact("hero-counter-crash", 2); break;
                case DuelEv.PlayerHurt: audio.Play(Synth.SfxMiss, 0.9f, 0.85f); break;
                // 동료: 사격 = 하이햇(공격 소리 덩어리의 뒤쪽), 돌진 한 방 = 하이햇 + 묵직한 금속음
                case DuelEv.AllyShot: AllyHat(); world.Swings.Add(AllyBeam(e, false)); break;
                case DuelEv.AllyStrike: AllyHat(1.2f); audio.Play(Synth.DrumKick, 0.55f, 1.1f); audio.Play(Synth.SfxHook, 0.4f, 0.65f); world.Swings.Add(AllyBeam(e, true)); break;
                case DuelEv.AllyFly: audio.Play(Synth.SfxGate, 0.35f, 1.7f); audio.Play(Synth.DrumHat, 0.25f, 0.6f); break;     // 드론 붕 —
                case DuelEv.AllyCutIn: field.AllyCutIn((float)e.Value); break;
                case DuelEv.Shot: audio.Play(Synth.SfxTick, 0.4f, e.Act == 1 ? 1.1f : 1.6f); break;      // 반박 탄 = 낮은 소리
                case DuelEv.EnemyCounterStart: audio.Play(Synth.SfxD, 0.5f, 0.6f); break;
                case DuelEv.CounterTell: audio.Play(Synth.DrumCrash, 0.7f, 1.5f); audio.Play(Synth.SfxD, 0.9f, 1.8f); break;
                case DuelEv.SpamReact: audio.Play(Synth.SfxD, 0.7f, 0.5f); break;
                case DuelEv.MapStart: audio.Play(Synth.SfxGate, 0.8f, 0.7f); break;
                case DuelEv.MapStrike:
                    var mk = (MapKind)(int)e.Value;
                    if (mk == MapKind.Columns && e.Act == 1) { audio.Play(Synth.DrumTom, 0.7f, 1.1f); audio.Play(Synth.DrumHat, 0.3f, 1.4f); }     // 반박 폭격 = 다른 소리
                    else if (mk == MapKind.Columns) { audio.Play(Synth.DrumKick, 0.7f, 0.9f); audio.Play(Synth.DrumCrash, 0.25f, 1.3f); }
                    else if (mk == MapKind.Lasers) audio.Play(Synth.DrumSnare, 0.6f, 0.7f);
                    else if (mk == MapKind.Walls) audio.Play(Synth.DrumTom, 0.7f, 0.7f);
                    else audio.Play(Synth.DrumHat, 0.5f, 0.8f);
                    break;
                case DuelEv.PlayerWallBounce: audio.Play(Synth.SfxHook, 0.6f, 0.6f); break;
                case DuelEv.PhaseBreak: audio.Play(Synth.SfxFinish, 0.8f, 0.8f); break;
                case DuelEv.PhaseStart: audio.Play(Synth.SfxGate, 0.8f, 1.2f); break;
                case DuelEv.KO: audio.Play(Synth.SfxFinish, 1f); break;
            }
        }

        /// <summary>동료 사격 광선 잔상(동료 → 쏜 곳).</summary>
        StageWorld.Swing AllyBeam(DuelEvent e, bool strike)
        {
            var a = world.D.A;
            return new StageWorld.Swing { kind = 3, combo = strike ? 3 : 1, x = a.MuzzleX, y = a.MuzzleY, x2 = e.X, y2 = e.Y, dur = strike ? 0.28f : 0.16f, hit = a.AimHit };
        }

        VisualElement stageView;

        public void Show()
        {
            IsOpen = true;
            el.style.display = DisplayStyle.Flex;
            el.BringToFront();
            if (chart == null)
            {
                // 마지막에 쓴 차트(없거나 못 열면 내장 테스트 차트)
                string last = KitRoot.Settings.RhythmChart;
                if (string.IsNullOrEmpty(last) || !ChartStore.List().Contains(last)) last = ChartStore.TEST;
                try { chart = ChartStore.Load(last); chartName = last; }
                catch (Exception) { try { chart = ChartStore.Load(ChartStore.TEST); chartName = ChartStore.TEST; } catch (Exception e) { note.text = "테스트 곡을 열지 못했어요: " + e.Message; } }
                chart?.Notes.RemoveAll(x => x.K == Mori.Core.Rhythm.Lane.FINISH);
            }
            RefreshSongs();
            ApplyVol();
            Reset();
            LoadClip();
            ApplyScale();
            play = true; SetPlay(false);
            ActInput.Hook();
            editor.Show();
            if (realView) editor.HideStageOnlyButtons();
            note.text = ArtLib.LastError != null ? "읽기 오류: " + ArtLib.LastError : $"그림 폴더: {ArtLib.Dir}";
        }

        public void Hide()
        {
            if (!IsOpen) return;
            gameView?.Release();
            SetPlay(false);
            SetFull(false);
            tune.Hide();
            editor.Hide();
            notes.Hide();
            StopClock();
            if (audio.Music != null) audio.Music.loop = false;
            IsOpen = false;
            el.style.display = DisplayStyle.None;
            cards.Close();
            RealFx.Enabled = false;
            field.Fx.Dir.StopAll();
            field.Fx.Update(null, 0, 0, 1, 1, Vector2.zero, 0);
            field.World = null;
            world = null;
        }

        /// <summary>킷을 닫을 때: 편집 중인 그림이 바뀌었으면 저장.</summary>
        public void SaveAll() { try { editor?.SaveIfDirty(); } catch (System.Exception e) { Debug.LogWarning("[Mori 킷] 닫을 때 저장 실패: " + e.Message); } }

        public void OnUpdate(float dt)
        {
            TickHats();
            if (allyBtn != null) allyBtn.EnableInClassList("ae-btn--on", TuneStore.Current.AllyOn >= 0.5);     // F2 에서 바꿔도 버튼이 따라감
            if (!IsOpen) return;
            if (notes.IsOpen)
            {
                // 노트 에디터가 열린 동안: 에디터만(미리보기 결투 · 도트 편집기는 멈춤)
                editor.KeysOff = true;
                notes.OnUpdate(dt);
                return;
            }
            // F2 = 튜닝 패널 · F4 = 전체화면 조작 켜고 끄기(값 입력 중엔 무시)
            bool typing = tune.Typing || editor.TextFocus || ExternalTyping;
            if (!typing && !realView && Keys.Down(Keys.K.F2)) tune.Toggle();      // 실제 전투 화면에선 킷 결투 튜닝을 열지 않음(수치는 작업 오버레이 ‘수치 조절’)
            if (!typing && Keys.Down(Keys.K.F4)) ToggleF4();
            if (!typing && !realView && Keys.Down(Keys.K.F5)) { Reset(); note.text = "F5 — 처음부터 다시"; }      // 결투 · 곡 처음부터
            tune.Tick();
            editor.KeysOff = play || tune.Typing || tuneCtl || ExternalTyping;      // 미리보기 조작 · 튜닝 패널 조작 · 오버레이 글 입력 중엔 편집기 단축키 끔
            ArtLib.Tick(Time.unscaledDeltaTime);   // 2026/11/30 : 그림 폴더 읽기 — 킷 결투장을 숨겨도(실제 전투 화면) 계속(파일 열기 미리 그림 · 결투자 그림)
            editor.Tick(dt);
            fx.Tick();
            RealFx.Enabled = realView;               // 2026/11/30 : 연출 카드 미리보기를 실제 게임 재생기 · 실제 캐릭터로
            cards.Tick(tab == 3, dt);
            if (realView) { TickPin(); TickSweepRow(); TickCtl(); }
            //실제 전투 화면: 메인 카메라를 칸에 그리고, 킷 결투 계산은 하지 않는다
            if (realView) { gameView.Tick(previewHost); return; }
            if (world == null) return;
            if (!play) { }                       // 조작하지 않는 동안 결투 시계는 멈춤(그림 애니메이션은 따로 계속)
            else if (audioClock)
            {
                // 오디오 시계: 프레임 시간으로 부드럽게 흐르다가 많이 어긋나면 오디오 시각으로 맞춤
                double dspT = AudioSettings.dspTime - dspStart;
                smooth += dt;
                double err = dspT - smooth;
                if (Math.Abs(err) > 0.08) smooth = dspT; else smooth += err * 0.1;
                LoopTick(dspT);
                t = Math.Max(0, smooth - KitRoot.Settings.RhythmOffsetMs / 1000.0);
            }
            else t += dt;
            if (play && !tune.Typing)
            {
                // 실제 결투처럼: 방향키 이동 · 동작 키(키 설정 그대로)
                int dir = (ActInput.Right ? 1 : 0) - (ActInput.Left ? 1 : 0);
                int vdir = (ActInput.Up ? 1 : 0) - (ActInput.Down ? 1 : 0);
                ActInput.Take(presses);
                var d = world.D;
                if (freeMode) Refill(d);
                foreach (var pr in presses)
                {
                    double pt = t - Math.Min(pr.Age, 0.25);
                    bool ok;
                    switch (pr.Act)
                    {
                        case 0: ok = d.PressAttack(pt); break;
                        case 1: ok = d.PressCounter(pt); break;
                        case 2: ok = d.PressDash(pt, dir, vdir); break;
                        case 4: ok = d.PressUlt(pt); break;
                        default: ok = d.PressJump(pt, dir, vdir < 0); break;
                    }
                    // 박 판정 · 박 표시 = 누른 순간. 동작 소리는 실제로 나가는 순간(아래 이벤트) — 버퍼 · 재사용 대기로 늦게 나가도 어긋나지 않게
                    if (ok)
                    {
                        pressBeat[Mathf.Clamp(pr.Act, 0, 4)] = d.LastOnBeat;
                        if (d.LastOnBeat) hud.OnBeat();
                        if (pr.Act == 0 && KitRoot.Settings.AtkSoundOnPress) AtkMagicSound(d.LastOnBeat);    // 예전 연타 소리: 누를 때마다 스네어
                    }
                    else hud.Refused(pr.Act);
                }
                StageField.ForceHero = StageField.ForceFoe = null;       // 조작 중엔 실제 상태대로
                world.Tick(dt, t, dir, true);
                if (freeMode) Refill(world.D);
                var p = d.P;
                foreach (var (ev, combo) in p.Events)
                {
                    int act = ev == FsmEv.Slash ? 0 : ev == FsmEv.CounterStart ? 1 : ev == FsmEv.Dash || ev == FsmEv.BackDash ? 2 : ev == FsmEv.Jump || ev == FsmEv.DoubleJump ? 3 : -1;
                    if (act == 0) { if (!KitRoot.Settings.AtkSoundOnPress) AtkMagicSound(pressBeat[0]); }     // 마법 공격(검기) = 스네어(‘나갈 때’ 설정이면 여기서)
                    else if (act >= 0) Drum(act, pressBeat[act]);         // 동작 소리 = 실제로 나간 횟수만큼
                    // 기계 공격 소리는 따로 내지 않음 — 공격 소리 한 덩어리(스네어 → 지연 뒤 하이햇)에 들어 있음
                    if (ev == FsmEv.Mech && d.AllyOn) { }                 // 동료가 쏨 — 잔상은 AllyShot 에서 동료 자리에
                    else if (ev == FsmEv.Slash || ev == FsmEv.Mech)
                        world.Swings.Add(new StageWorld.Swing { kind = ev == FsmEv.Slash ? 0 : 1, combo = combo, x = p.X + p.AtkDir * 0.9 * FightUnit.S, y = p.Cy, dx = p.AtkDir, dy = 0, box = p.AttackBox(combo), hasBox = ev == FsmEv.Slash });
                    else if (ev == FsmEv.CounterAtk)
                        world.Swings.Add(new StageWorld.Swing { kind = 2, x = p.X, y = p.Cy, dur = 0.3f, box = p.CounterBox(), hasBox = true });
                }
                foreach (var e in d.Events) Sfx(e);
                hud.OnEvents(p.Events, d.Events);                  // 글자 알림 · 코드 이펙트 · 섬광 · 멈칫
                Cues(t);                                           // 예고음(결투자 타격 1박 전)
                // 그루브 음악 필터: 그루브가 낮으면 음악이 살짝 먹먹하고, 박에 맞춰 칠수록 열린다
                var T = d.T;
                if (T.GrooveFilter >= 0.5) audio.SetCutoff(Mathf.Lerp(Mathf.Clamp((float)T.GrooveFilterLow, 10f, 22000f), 22000f, Mathf.Clamp01((float)(d.Groove / FightTune.Pos(T.GrooveFilterFull)))));
                else audio.SetCutoff(22000);
                field.Fx.OnEvents(world, p.Events, d.Events);      // 순간마다 연결한 프리팹
                d.ClearFrame();
            }
            else
            {
                ActInput.Take(presses);        // 편집 중 눌린 키는 버림
                world.Tick(dt, t, 0, false);       // 결투는 멈춤(연출만 흐름) — 편집 중엔 시계도 멈춰 있음
            }
            field.Guide = PreviewHud.On("range");
            StageField.ShowBoxes = PreviewHud.On("boxes");
            StageField.ShowAtkRange = PreviewHud.On("atkrange");
            StageField.ShowSwing = PreviewHud.On("swing");
            field.Repaint();
            hud.Tick(dt, t, chart);
            if (world.D.Over) { overT += dt; if (overT > 3) Reset(); }
            if (ArtLib.LastError != null) note.text = "읽기 오류: " + ArtLib.LastError;
        }
    }
}
