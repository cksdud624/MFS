#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    /// <summary>
    /// 작업실: 왼쪽 = 도트 편집기, 오른쪽 = 실제 전투 화면 미리보기(메인 카메라) + ‘이 그림’, ‘연출’ 탭.
    /// 2026/11/30 정리: 킷 자체 결투장(시뮬레이션, 곡, 소리, 조작 키)은 지웠다. 미리보기는 늘 실제 게임이다(RealGameView, RealFx).
    /// 실제 게임을 멈추고 돌리는 일은 작업 오버레이(Kit.Overlay.DevOverlay)가 PlayingGame을 읽어서 한다
    /// </summary>
    public sealed class WorkshopScreen
    {
        #region Fields
        //미리보기 위 안내 글이 다 보이는 시간(초)과 흐려지며 사라지는 시간(초)
        private const float CtlShowSeconds = 3f;
        private const float CtlFadeSeconds = 0.6f;
        //탭 번호. 예전 탭(프리팹 등)을 지우면서 번호는 그대로 두었다
        private const int TabArt = 0;
        private const int TabCard = 3;
        //그림 크기(1U = px) 범위와 MFS 기본값
        private const float PpuMin = 1f;
        private const float PpuMax = 2000f;
        private const float PpuDefault = 100f;
        //압축 패턴 지나가는 시간을 한 번에 바꾸는 박 수
        private const float SweepBeatStep = 0.5f;
        //오버레이가 값을 주지 않을 때 쓰는 지나가는 시간(박)과 초당 프레임
        private const float SweepBeatsFallback = 4f;
        private const float SweepFpsFallback = 12f;
        //화면 크기를 모를 때 쓰는 미리보기 칸 비율 (세로 ÷ 가로)
        private const float FallbackAspect = 9f / 16f;
        //‘이 그림’ 탭의 빠르기 변화 프리셋 (RealFx.SetSweepEase 번호 순)
        private static readonly string[] EaseNames = { "일정", "빠르게", "느리게", "부드럽게", "가운데 느리게" };
        private static readonly string[] EaseTips = { "같은 빠르기로", "점점 빠르게", "점점 느리게", "부드럽게 시작 · 끝", "가운데에서 느리게" };

        //작업실 전체 (킷 화면 위에 뜬다)
        private readonly VisualElement _el;
        //실제 전투 화면을 그리는 미리보기 칸
        private readonly VisualElement _previewHost;
        private readonly SpriteEditor _editor;
        //‘이 그림’ 탭 아래 도움말 (그림 폴더, 읽기 오류)
        private readonly Label _note;
        //미리보기 위에 잠깐 떴다 사라지는 안내 글
        private readonly Label _ctl;
        //미리보기가 조작을 가지고 있는지(실제 플레이처럼 움직이기). 편집기를 누르면 편집기로 돌아간다
        private bool _play;
        private readonly CardPanel _cards;
        //지금 연 탭 (TabArt, TabCard)
        private int _tab;
        //미리보기 칸 = 실제 전투 화면 (메인 카메라를 칸에 그린다)
        private readonly RealGameView _gameView;

        //‘이 그림’ 탭의 압축 패턴 줄과 그 줄을 만든 그림 이름 (그림이 바뀌면 다시 만든다)
        private VisualElement _sweepRow;
        private string _sweepBuiltFor;
        //‘이 그림’ 탭: 지금 연 그림 종류 안내, 캐릭터 동작 도움말, 그림 크기 도움말, 그림 크기 줄
        private Label _kindLabel, _charHint, _sizeNote;
        private VisualElement _ppuRow;
        //_kindLabel을 맞춰 둔 그림 이름. 처음에 한 번은 꼭 맞추도록 그림 이름에 없는 값으로 시작한다
        private string _kindFor = "\u0001";
        //‘캐릭터가 이 동작 고정’으로 실제 플레이어에 그림을 입혀 두었는지
        private bool _pinApplied;
        //머리 줄 펼침 목록 (열려 있지 않으면 null)
        private VisualElement _popup;

        //안내 글이 마지막으로 바뀐 글과 남은 표시 시간(초)
        private string _ctlShown;
        private float _ctlTimer;

        //───────── 미리보기 전체화면 ─────────
        private bool _full;
        private Button _fullBtn, _fullExit;
        //전체화면에 들어가기 전 미리보기 칸의 부모와 자리
        private VisualElement _fullParent;
        private int _fullIndex;

        public bool IsOpen { get; private set; }
        /// <summary>작업 오버레이(MFS) 칸에 글을 쓰는 중. 그동안 작업실 단축키를 하나도 받지 않는다. 오버레이가 매 프레임 넣는다</summary>
        public bool ExternalTyping { get; set; }
        /// <summary>미리보기(실제 게임)를 조작 중인지. 작업 오버레이가 읽어서 이때만 게임을 진행시키고, 아니면 게임을 멈춰 둔다</summary>
        public bool PlayingGame => IsOpen && _play;
        /// <summary>실제 전투 화면 칸 (작업실이 열려 있을 때만). 작업 오버레이가 게임 화면 정보 텍스처를 메인에 넘길 때 쓴다</summary>
        public RealGameView GameView => IsOpen ? _gameView : null;
        public bool TextFocus => _editor.TextFocus;
        #endregion

        #region Init
        public WorkshopScreen(VisualElement root)
        {
            _el = new VisualElement();
            _el.AddToClassList("ws");
            root.Add(_el);
            _el.style.display = DisplayStyle.None;

            //2026/11/30 : 위쪽 ‘작업실’ 제목과 설명 줄은 없앴다(칸만 차지). ‘게임으로 (F10)’은 미리보기 머리 줄로 옮겼다
            var body = new VisualElement(); body.AddToClassList("ws-body"); _el.Add(body);
            var left = new VisualElement(); left.AddToClassList("ws-left"); body.Add(left);
            _editor = new SpriteEditor(left, true);
            _editor.OnFocus = () => SetPlay(false);

            //───────── 오른쪽 칸 (2026/11/30 시안 ‘작업실 재구성’) ─────────
            //머리 줄: 미리보기, 게임 UI ▾, 결투자 ▾, 전체화면 F4, 게임으로 F10
            //미리보기(16:9 액자, 안내 글은 왼쪽 위에 얹음) → 바로 아래 붙은 탭 ‘이 그림’, ‘연출’ → 탭 몸통(한 장의 면)
            var right = new VisualElement(); right.AddToClassList("ws-right"); right.AddToClassList("ws-right--panel"); body.Add(right);
            BuildHeader(right);

            _previewHost = new VisualElement { focusable = true }; _previewHost.AddToClassList("ws-preview"); right.Add(_previewHost);
            _gameView = new RealGameView();
            _previewHost.Add(_gameView.Image);
            //안내 글은 미리보기 왼쪽 위에 얹는다(줄 하나 차지하지 않게)
            _ctl = new Label(""); _ctl.AddToClassList("ws-ctl"); _ctl.AddToClassList("ws-ctl--over");
            _ctl.pickingMode = PickingMode.Ignore;
            _previewHost.Add(_ctl);
            //미리보기를 누르면 조작이 이쪽으로(키보드로 플레이어 움직이기). 키가 화면 단추로 새지 않게 막는다
            _previewHost.RegisterCallback<PointerDownEvent>(e => { SetPlay(true); e.StopPropagation(); });
            //전체화면에서 돌아가기(미리보기 위 오른쪽 위에 뜸)
            _fullExit = new Button(ExitFull) { text = "돌아가기 (F4 · Esc)", tooltip = "전체화면 끝내고 도트 편집기로" };
            _fullExit.AddToClassList("ae-btn"); _fullExit.AddToClassList("ws-full-exit");
            _fullExit.style.display = DisplayStyle.None;
            _el.Add(_fullExit);
            _previewHost.RegisterCallback<KeyDownEvent>(e => { if (_play) e.StopPropagation(); });
            _el.RegisterCallback<NavigationMoveEvent>(e => { if (_play) e.StopImmediatePropagation(); }, TrickleDown.TrickleDown);
            _el.RegisterCallback<NavigationSubmitEvent>(e => { if (_play) e.StopImmediatePropagation(); }, TrickleDown.TrickleDown);
            _el.RegisterCallback<NavigationCancelEvent>(e => { if (_play) e.StopImmediatePropagation(); }, TrickleDown.TrickleDown);

            //아래 칸: ‘이 그림’, ‘연출’ 탭
            var tabs = new VisualElement(); tabs.AddToClassList("ws-tabs"); right.Add(tabs);
            var sv = new ScrollView(ScrollViewMode.Vertical); sv.AddToClassList("ws-tunesv"); sv.AddToClassList("ws-tabbody"); right.Add(sv);
            //미리보기 칸은 게임 화면 비율로 고정하고, 아래 탭 칸이 남는 높이를 다 쓰고 넘치면 스크롤한다(탭마다 칸 크기가 바뀌지 않게)
            sv.style.flexGrow = 1;
            sv.style.flexShrink = 1;
            sv.style.maxHeight = new StyleLength(StyleKeyword.None);
            _previewHost.style.flexGrow = 0;
            _previewHost.style.flexShrink = 0;
            _previewHost.RegisterCallback<GeometryChangedEvent>(_ => ApplyPreviewAspect());
            //컬러 창을 작업실 위에 띄운다. 처음 자리는 오른쪽 칸 아래(탭 칸 자리, 폭 = 오른쪽 칸)이고, 끌어서 옮기면 이번 플레이 동안 그 자리다
            _editor.FloatColorsIn(_el, () =>
            {
                var hostB = _el.worldBound; var rb = right.worldBound; var sb = sv.worldBound;
                if (float.IsNaN(rb.width) || rb.width < 10f) return default;
                return new Rect(rb.x - hostB.x, sb.y - hostB.y, rb.width, 0f);
            });
            var tb = new VisualElement(); tb.AddToClassList("ws-tune"); sv.Add(tb);
            var cardHost = new VisualElement(); sv.Add(cardHost);
            _cards = new CardPanel(cardHost, () => _play);
            //실제 게임 연출 재생기에도 빠른 조율 값을 입힌다
            RealFx.Install();
            Button tabArt = null, tabCard = null;
            void Tab(int k)
            {
                _tab = k;
                tb.style.display = k == TabArt ? DisplayStyle.Flex : DisplayStyle.None;
                cardHost.style.display = k == TabCard ? DisplayStyle.Flex : DisplayStyle.None;
                //연출 칸은 시간표와 수치가 많아 더 높게
                sv.EnableInClassList("ws-tunesv--tall", k == TabCard);
                tabArt.EnableInClassList("ae-btn--on", k == TabArt); tabCard.EnableInClassList("ae-btn--on", k == TabCard);
                if (k == TabCard) _cards.Rebuild();
            }
            tabArt = new Button(() => Tab(TabArt))
            { text = "이 그림", tooltip = "지금 연 그림 종류에 맞는 설정만 — 압축 패턴이면 지나가기 · 시간 · 빠르기 · 초당 프레임, 캐릭터 동작이면 그림 크기(PPU)" };
            tabCard = new Button(() => Tab(TabCard))
            { text = "연출", tooltip = "연출 카드: 순간마다 이펙트 · 그림 · 히트스톱 · 흔들림 · 줌 · 섬광을 시간표로(프레임 단위)" };
            foreach (var b in new[] { tabArt, tabCard }) { b.AddToClassList("ae-btn"); b.AddToClassList("ws-tab"); tabs.Add(b); }
            Tab(TabArt);

            //이 그림: 종류 안내 → 압축 패턴 설정 → 그림 크기 → 도움말
            _kindLabel = new Label(); _kindLabel.AddToClassList("ws-kind"); tb.Add(_kindLabel);
            //압축 패턴 결투자 그림(boss-compress-front / back)을 열고 있으면 그 그림이 실제로 지나가는 모습과 속도
            _sweepRow = new VisualElement(); _sweepRow.AddToClassList("ws-sweep"); _sweepRow.style.display = DisplayStyle.None; tb.Add(_sweepRow);
            _ppuRow = BuildPpuRow(tb);
            _sizeNote = new Label("1U = px(PPU) 는 메인 클립 내보내기 크기에 쓰여요. 실제 게임의 그림 크기 · 위치는 메인 클립이 정해요.");
            _sizeNote.AddToClassList("ae-note"); _sizeNote.style.whiteSpace = WhiteSpace.Normal; tb.Add(_sizeNote);
            _charHint = new Label("캐릭터 동작: ‘캐릭터가 이 동작 고정’ 은 타임라인 오른쪽 위 · 발밑 선 · 기준점은 캔버스 ▸ 그림 설정");
            _charHint.AddToClassList("ws-hint"); tb.Add(_charHint);
            _note = new Label(""); _note.AddToClassList("ae-note"); _note.AddToClassList("ws-hint"); tb.Add(_note);

            //바깥을 누르면 펼침 목록을 닫는다
            _el.RegisterCallback<PointerDownEvent>(HandlePointerDownOutsidePopup, TrickleDown.TrickleDown);
        }
        #endregion

        #region LifeCycle
        public void OnUpdate(float dt)
        {
            if (!IsOpen) return;
            //F4 = 전체화면 조작 켜고 끄기(값 입력 중엔 무시)
            bool typing = _editor.TextFocus || ExternalTyping;
            if (!typing && Keys.Down(Keys.K.F4)) ToggleF4();
            //미리보기 조작과 오버레이 글 입력 중엔 편집기 단축키를 끈다
            _editor.KeysOff = _play || ExternalTyping;
            //그림 폴더 읽기. 킷 결투장이 없어도 계속 읽는다(파일 열기 미리 그림, 결투자 그림)
            ArtLib.Tick(Time.unscaledDeltaTime);
            _editor.Tick(dt);
            //연출 카드 미리보기를 실제 게임 재생기와 실제 캐릭터로
            RealFx.Enabled = true;
            _cards.Tick(_tab == TabCard, dt);
            TickPin(); TickSweepRow(); TickCtl();
            //실제 전투 화면: 메인 카메라를 칸에 그린다
            _gameView.Tick(_previewHost);
        }
        #endregion

        #region Public
        /// <summary>킷을 숨기거나 닫을 때: 메인 카메라와 게임 화면 정보를 돌려주고, 실제 게임 위에 띄워 둔 연출 카드 미리보기도 지운다</summary>
        public void ReleaseGameView()
        {
            _gameView?.Release();
            _cards?.Close();
            RealFx.Enabled = false;
            _pinApplied = false;
            //킷을 숨기면 결투자 멈춤도 푼다(게임이 멈춘 채로 남지 않게)
            if (RealFx.FoeFrozen?.Invoke() ?? false) RealFx.SetFoeFrozen?.Invoke(false);
        }

        /// <summary>Esc: 전체화면이면 돌아오기, 조작 중이면 편집으로 돌아가기, 아니면 작업실 나가기</summary>
        public void Back()
        {
            if (_full) { ExitFull(); return; }
            if (_play) { SetPlay(false); _editor.Root.Focus(); return; }
            //단축키 바꾸는 중, 단축키 창
            if (_editor.BackHandled()) return;
            if (!TextFocus) Hide();
        }

        public void Show()
        {
            IsOpen = true;
            _el.style.display = DisplayStyle.Flex;
            _el.BringToFront();
            //SetPlay는 같은 값이면 바로 돌아가므로 반대 값을 넣어 두고 끈다 (안내 글까지 새로 맞추게)
            _play = true; SetPlay(false);
            _editor.Show();
            _note.text = ArtLib.LastError != null ? "읽기 오류: " + ArtLib.LastError : $"그림 폴더: {ArtLib.Dir}";
        }

        public void Hide()
        {
            if (!IsOpen) return;
            _gameView?.Release();
            SetPlay(false);
            SetFull(false);
            _editor.Hide();
            IsOpen = false;
            _el.style.display = DisplayStyle.None;
            _cards.Close();
            RealFx.Enabled = false;
        }

        /// <summary>킷을 닫을 때: 편집 중인 그림이 바뀌었으면 저장한다</summary>
        public void SaveAll() { try { _editor?.SaveIfDirty(); } catch (Exception e) { Debug.LogWarning("[킷] 닫을 때 저장 실패: " + e.Message); } }
        #endregion

        #region Event Handlers
        private void HandlePointerDownOutsidePopup(PointerDownEvent e)
        {
            if (_popup == null) return;
            if (e.target is VisualElement t && (t == _popup || _popup.Contains(t))) return;
            if (e.target is VisualElement t2 && _popup.userData is VisualElement anchor && (t2 == anchor || anchor.Contains(t2))) return;
            ClosePopup();
        }
        #endregion

        #region Private - Layout
        //머리 줄: 미리보기 제목, 게임 UI ▾, 결투자 ▾, 전체화면 F4, 게임으로 F10
        private void BuildHeader(VisualElement right)
        {
            var header = new VisualElement(); header.AddToClassList("ws-hd"); header.AddToClassList("wb-bar"); right.Add(header);
            var title = new Label("미리보기"); title.AddToClassList("ae-sec"); title.AddToClassList("ws-hd-t"); header.Add(title);
            var gap = new VisualElement(); gap.style.flexGrow = 1; header.Add(gap);

            var uiDropdown = new Button { text = "게임 UI ▾", tooltip = "실제 전투 화면 위에 게임 화면 정보 · 표시 그림 겹치기 — 켜기 · 끄기" };
            var foeDropdown = new Button { text = "결투자 ▾", tooltip = "결투자 멈춤 · 자리 바꾸기" };
            foreach (var b in new[] { uiDropdown, foeDropdown }) { b.AddToClassList("ae-btn"); header.Add(b); }
            //게임 UI: 실제 전투 화면 위에 게임 화면 정보, 표시 그림을 겹칠지
            uiDropdown.clicked += () => OpenPopup(uiDropdown, new List<(string, Func<bool>, Action, string)>
            {
                ("화면 정보", () => _gameView.ShowPanel, () => _gameView.SetShowPanel(!_gameView.ShowPanel), "체력 카드 · 결투자 체력바 · 배너 · 콤보 · 대쉬 · 카운터 · 궁극기 행"),
                ("표시 그림", () => _gameView.ShowGui, () => _gameView.SetShowGui(!_gameView.ShowGui), "박 점 · 궁극기 게이지 · 신호 원 · 알림 글자 · 화면 번쩍임"),
                ("모두 켜기", null, () => { _gameView.SetShowPanel(true); _gameView.SetShowGui(true); }, "게임 UI 전부 켜기"),
                ("모두 끄기", null, () => { _gameView.SetShowPanel(false); _gameView.SetShowGui(false); }, "게임 UI 전부 끄기 — 전투 그림만 보기"),
            });
            //결투자: 실제 결투자 AI 멈춤과 자리 바꾸기 (오버레이가 결투자 컨트롤러를 멈춘다)
            foeDropdown.clicked += () => OpenPopup(foeDropdown, new List<(string, Func<bool>, Action, string)>
            {
                ("결투자 멈춤", () => RealFx.FoeFrozen?.Invoke() ?? false, () => RealFx.SetFoeFrozen?.Invoke(!(RealFx.FoeFrozen?.Invoke() ?? false)), "켜면 실제 결투자가 패턴을 멈추고 서 있어요(킷을 숨기면 저절로 꺼져요)"),
                ("자리 바꾸기", null, () => RealFx.SwapSides?.Invoke(), "실제 플레이어와 결투자 자리를 맞바꿔요(서로 마주 보게)"),
            });

            _fullBtn = new Button(() => SetFull(!_full)) { text = "전체화면 F4", tooltip = "F4 = 전체화면 + 바로 조작 · 다시 F4 = 돌아와서 도트 편집기로(Esc 도)" };
            _fullBtn.AddToClassList("ae-btn"); header.Add(_fullBtn);
            var toGame = new Button(() => { SaveAll(); KitRoot.Main?.SetVisible(false); })
            { text = "게임으로 F10", tooltip = "킷을 숨기고 실제 게임으로 돌아가요(그리던 그림은 저장 · 결투자 멈춤은 풀림). F10 을 다시 누르면 보던 그대로 작업실이 열려요" };
            toGame.AddToClassList("ae-btn"); header.Add(toGame);
        }

        /// <summary>그림 크기 = 1U에 몇 px(MFS 스프라이트 Pixels Per Unit). 모든 캔버스와 연출 그림에 같이 적용한다</summary>
        private static VisualElement BuildPpuRow(VisualElement p)
        {
            var row = new VisualElement(); row.AddToClassList("ws-tune-row"); p.Add(row);
            row.tooltip = "1U 에 몇 px — MFS 캐릭터 스프라이트의 Pixels Per Unit 과 같게(기본 100). 캔버스를 키워도 캐릭터 · 이펙트 픽셀 크기는 그대로";
            var l = new Label("1U = px(PPU)"); l.AddToClassList("ae-k"); row.Add(l);
            var v = new Label(KitSpriteSettings.Ppu.ToString("0")); v.AddToClassList("ws-tune-v");
            void Do(float d) { KitSpriteSettings.Ppu = Mathf.Clamp(Mathf.Round(KitSpriteSettings.Ppu + d), PpuMin, PpuMax); v.text = KitSpriteSettings.Ppu.ToString("0"); }
            var m = new Button(() => Do(-1)) { text = "−" }; m.AddToClassList("ae-btn"); row.Add(m);
            row.Add(v);
            var pl = new Button(() => Do(1)) { text = "+" }; pl.AddToClassList("ae-btn"); row.Add(pl);
            var r = new Button(() => Do(PpuDefault - KitSpriteSettings.Ppu)) { text = "100", tooltip = "MFS 기본값(100)으로" }; r.AddToClassList("ae-btn"); row.Add(r);
            return row;
        }

        /// <summary>
        /// ‘이 그림’ 탭의 압축 패턴 설정(2026/11/30 시안): 지나가기 미리보기, 지나가는 시간(박), 빠르기 변화, 초당 프레임.
        /// 값은 메인 압축 그림 설정이고 작업 오버레이가 잇는다(RealFx.Sweep*)
        /// </summary>
        private void BuildSweepRow()
        {
            _sweepRow.Clear();
            string k = _editor.Key;
            _sweepBuiltFor = k;
            if (!BossArtExport.IsSweepKey(k)) return;
            bool front = k == BossArtExport.SweepKeys[0];
            var dir = SweepLine(_sweepRow); dir.AddToClassList("ws-sw-dir");
            SweepButton(dir, "→ 지나가기", () => RealFx.SweepPreview?.Invoke(front, 1f), "지금 그리는 그림이 오른쪽으로 한 번 지나가요(저장 안 한 것도) — 그동안만 게임이 움직여요").AddToClassList("ae-btn--main");
            SweepButton(dir, "← 지나가기", () => RealFx.SweepPreview?.Invoke(front, -1f), "왼쪽으로 한 번 지나가요");

            float beats = RealFx.GetSweepBeats?.Invoke(front) ?? 0f;
            var r1 = SweepLine(_sweepRow);
            SweepLabel(r1, "지나가는 시간");
            SweepButton(r1, "−", () => { RealFx.SetSweepBeats?.Invoke(front, (RealFx.GetSweepBeats?.Invoke(front) ?? SweepBeatsFallback) - SweepBeatStep); BuildSweepRow(); }, "0.5박 짧게(빨리)");
            SweepLabel(r1, $"{beats:0.#}박", "ws-sw-v");
            SweepButton(r1, "+", () => { RealFx.SetSweepBeats?.Invoke(front, (RealFx.GetSweepBeats?.Invoke(front) ?? SweepBeatsFallback) + SweepBeatStep); BuildSweepRow(); }, "0.5박 길게(천천히)");

            int ease = RealFx.GetSweepEase?.Invoke(front) ?? 0;
            var r2 = SweepLine(_sweepRow);
            SweepLabel(r2, "빠르기 변화");
            for (int i = 0; i < EaseNames.Length; i++)
            {
                int ii = i;
                SweepButton(r2, EaseNames[i], () => { RealFx.SetSweepEase?.Invoke(front, ii); BuildSweepRow(); }, EaseTips[i] + " — 지나가는 빠르기 변화(세밀한 커브는 작업 오버레이 ‘압축 그림’)", ease == i);
            }

            float fps = RealFx.GetSweepFps?.Invoke() ?? SweepFpsFallback;
            var r3 = SweepLine(_sweepRow);
            SweepLabel(r3, "초당 프레임");
            SweepButton(r3, "−", () => { RealFx.SetSweepFps?.Invoke((RealFx.GetSweepFps?.Invoke() ?? SweepFpsFallback) - 1f); BuildSweepRow(); }, "초당 한 장 적게 — 컷 1칸이 길어져요");
            SweepLabel(r3, $"{fps:0}장", "ws-sw-v");
            SweepButton(r3, "+", () => { RealFx.SetSweepFps?.Invoke((RealFx.GetSweepFps?.Invoke() ?? SweepFpsFallback) + 1f); BuildSweepRow(); }, "초당 한 장 많게 — 컷 1칸이 짧아져요");
        }

        private static Button SweepButton(VisualElement p, string text, Action a, string tip, bool on = false)
        {
            var b = new Button(a) { text = text, tooltip = tip };
            b.AddToClassList("ae-btn");
            if (on) b.AddToClassList("ae-btn--on");
            p.Add(b);
            return b;
        }

        private static Label SweepLabel(VisualElement p, string text, string cls = "ws-sw-k")
        {
            var l = new Label(text);
            l.AddToClassList(cls);
            p.Add(l);
            return l;
        }

        private static VisualElement SweepLine(VisualElement p)
        {
            var r = new VisualElement();
            r.AddToClassList("ws-sw-row");
            p.Add(r);
            return r;
        }

        /// <summary>머리 줄 펼침 목록. 켜고 끄는 항목(on이 있음)은 눌러도 목록이 열린 채로 둔다(여러 개를 연달아 바꾸기 쉽게)</summary>
        private void OpenPopup(Button anchor, List<(string label, Func<bool> on, Action act, string tip)> items)
        {
            //같은 단추를 다시 누르면 닫기만 한다
            bool same = _popup != null && _popup.userData == anchor;
            ClosePopup();
            if (same) return;
            var p = new VisualElement { userData = anchor };
            p.AddToClassList("fd-pop");
            var buttons = new List<(Button b, Func<bool> on)>();
            void Sync() { foreach (var (b, on) in buttons) if (on != null) b.EnableInClassList("ae-btn--on", on()); }
            foreach (var (label, on, act, tip) in items)
            {
                var a = act; var o = on;
                var b = new Button(() => { a(); if (o == null) ClosePopup(); else Sync(); }) { text = label, tooltip = tip };
                b.AddToClassList("ae-btn");
                p.Add(b);
                buttons.Add((b, o));
            }
            Sync();
            _el.Add(p);
            var ab = anchor.worldBound; var eb = _el.worldBound;
            p.style.top = ab.yMax - eb.y + 4;
            p.style.right = eb.xMax - ab.xMax;
            _popup = p;
        }

        private void ClosePopup()
        {
            _popup?.RemoveFromHierarchy();
            _popup = null;
        }
        #endregion

        #region Private - Tick
        private static string KindName(string k)
        {
            if (string.IsNullOrEmpty(k)) return "—";
            if (BossArtExport.IsSweepKey(k)) return k == BossArtExport.SweepKeys[0] ? "압축 패턴 근경" : "압축 패턴 원경";
            if (k.StartsWith("hero-")) return "플레이어 동작";
            if (k.StartsWith("foe-")) return "결투자 동작";
            if (k.StartsWith("boss-")) return "보스 연출";
            if (k.StartsWith("ally-")) return "동료 동작";
            return "이펙트 그림";
        }

        //‘이 그림’ 탭: 지금 연 그림 종류에 맞는 것만 보인다
        private void TickSweepRow()
        {
            string k = _editor.Key;
            bool sweepKey = BossArtExport.IsSweepKey(k);
            bool show = _editor.Open && sweepKey && RealFx.SweepPreview != null;
            _sweepRow.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show && k != _sweepBuiltFor) BuildSweepRow();
            if (k == _kindFor) return;
            _kindFor = k;
            _kindLabel.text = "그림 종류에 맞는 것만 나와요 — 지금: " + KindName(k);
            var d = sweepKey ? DisplayStyle.None : DisplayStyle.Flex;
            _ppuRow.style.display = d;
            _sizeNote.style.display = d;
            _charHint.style.display = k != null && (k.StartsWith("hero-") || k.StartsWith("foe-") || k.StartsWith("ally-")) ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>‘캐릭터가 이 동작 고정’: 편집 중인 플레이어 그림을 실제 플레이어에 입혀 본다 (연출 탭 순간 미리보기 중엔 그쪽이 우선)</summary>
        private void TickPin()
        {
            string k = _editor.Key;
            bool want = _editor.Open && _editor.Pin && !_play && !RealFx.MomentOn && k != null && k.StartsWith("hero-");
            if (want)
            {
                RealFx.HeroArt = k;
                RealFx.HeroMs = _editor.FrameStartMs + 0.5f;
                _pinApplied = true;
            }
            else if (_pinApplied)
            {
                if (!RealFx.MomentOn) RealFx.HeroArt = null;
                _pinApplied = false;
            }
        }

        //미리보기 위 안내 글: 글이 바뀔 때마다 몇 초 보였다가 흐려지며 사라진다
        private void TickCtl()
        {
            if (_ctl.text != _ctlShown)
            {
                _ctlShown = _ctl.text;
                _ctlTimer = string.IsNullOrEmpty(_ctlShown) ? 0f : CtlShowSeconds + CtlFadeSeconds;
                _ctl.style.display = _ctlTimer > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                _ctl.style.opacity = 1f;
                return;
            }
            if (_ctlTimer <= 0f) return;
            _ctlTimer -= Time.unscaledDeltaTime;
            if (_ctlTimer <= 0f) { _ctl.style.display = DisplayStyle.None; return; }
            _ctl.style.opacity = Mathf.Clamp01(_ctlTimer / CtlFadeSeconds);
        }
        #endregion

        #region Private - Preview
        private void SetPlay(bool on)
        {
            //미리보기 조작 중엔 편집기 단축키를 끈다. 미리보기를 누를 때마다 키는 미리보기로
            _editor.KeysOff = on;
            if (on) _previewHost.Focus();
            if (_play == on) return;
            _play = on;
            _previewHost.EnableInClassList("ws-preview--on", on);
            _ctl.text = on ? "▶ 게임 진행 중 · 편집기 누르면(Esc) 멈춤" : "칸을 누르면 게임 진행 · 편집 중엔 멈춤";
        }

        /// <summary>F4: 전체화면 + 미리보기 조작 ↔ 원래 화면 + 도트 편집기</summary>
        private void ToggleF4()
        {
            if (_full) { ExitFull(); return; }
            SetFull(true);
            SetPlay(true);
        }

        private void ExitFull()
        {
            SetFull(false);
            SetPlay(false);
            _editor.Root.Focus();
        }

        /// <summary>미리보기 칸 높이 = 칸 폭 × 게임 화면 비율 (실제 전투 화면이 칸에 꽉 차고, 탭과 상관없이 같은 크기)</summary>
        private void ApplyPreviewAspect()
        {
            if (_full)
            {
                if (_previewHost.style.height.keyword != StyleKeyword.Null) _previewHost.style.height = StyleKeyword.Null;
                return;
            }
            float w = _previewHost.resolvedStyle.width;
            if (float.IsNaN(w) || w < 10f) return;
            float aspect = Screen.width > 0 ? (float)Screen.height / Screen.width : FallbackAspect;
            float h = Mathf.Round(w * aspect);
            var cur = _previewHost.style.height;
            if (cur.keyword == StyleKeyword.Undefined && Mathf.Abs(cur.value.value - h) < 1f) return;
            _previewHost.style.height = h;
        }

        /// <summary>미리보기를 작업실 화면 가득(편집기와 탭을 가림). 끄면 원래 자리로 돌린다</summary>
        private void SetFull(bool on)
        {
            if (on == _full) return;
            _full = on;
            if (on)
            {
                _fullParent = _previewHost.parent;
                _fullIndex = _fullParent != null ? _fullParent.IndexOf(_previewHost) : 0;
                _el.Add(_previewHost);
                _previewHost.AddToClassList("ws-preview--full");
                _fullExit.style.display = DisplayStyle.Flex;
                _fullExit.BringToFront();
            }
            else
            {
                _previewHost.RemoveFromClassList("ws-preview--full");
                if (_fullParent != null) _fullParent.Insert(Mathf.Clamp(_fullIndex, 0, _fullParent.childCount), _previewHost);
                _fullExit.style.display = DisplayStyle.None;
            }
            ApplyPreviewAspect();
            _fullBtn.EnableInClassList("ae-btn--on", _full);
        }
        #endregion
    }
}
#endif
