#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using ScreenCutArt = InGame.Fx.ScreenCutArt;
using ScreenCutRule = InGame.Fx.ScreenCutRule;

namespace Kit.Tool
{
    /// <summary>
    /// 작업실: 왼쪽 = 도트 편집기, 오른쪽 = 실제 전투 화면 미리보기(메인 카메라) + ‘이 그림’, ‘연출’ 탭.
    /// 킷 자체 결투장(시뮬레이션, 곡, 소리, 조작 키)은 두지 않는다. 미리보기는 늘 실제 게임이다(RealGameView, RealFx).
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
        //화면 연출 그림 이름 앞말 (SpriteEditor와 같다)
        private const string CutKeyPrefix = "cut-";
        //화면 연출 규칙의 흐르기(화면 폭 비율)를 한 번에 바꾸는 양과 최대값. 최대는 110F 캔버스의 여유 10%다
        private const float CutDriftStep = 0.01f;
        private const float CutDriftMax = 0.1f;
        //화면 연출 규칙의 초당 프레임 범위
        private const float CutFpsMin = 1f;
        private const float CutFpsMax = 60f;
        //화면 연출 규칙의 들어옴 여유(칸)를 한 번에 바꾸는 양
        private const float CutTriggerMarginStep = 0.5f;
        //화면 연출 미리보기에서 물체가 지나가는 시간(초)을 한 번에 바꾸는 양
        private const float CutTravelStep = 0.2f;
        //화면 연출 규칙의 그릴 곳 단추 이름 (ScreenCutRule.Depth 순서). 앞의 CutDepthBackCount개가 캐릭터 뒤다
        private static readonly string[] CutDepthNames = { "뒤", "뒤_1", "뒤_2", "앞", "앞_1", "앞_2" };
        private const int CutDepthBackCount = 3;
        //화면 연출 미리보기 진행 상황 글의 색
        private static readonly Color CutStatusColor = new(0.99f, 0.84f, 0.21f);
        //고른 화면 연출 규칙을 기억하는 PlayerPrefs 키
        private const string PrefCutRule = "mori.cut.rule";
        //화면 비율 시험: 이름, 비율(폭 ÷ 높이, 0이면 실제 게임 창), 설명
        private static readonly (string label, float aspect, string tip)[] Aspects =
        {
            ("실제 화면", 0f, "게임 창 비율 그대로"),
            ("16:9", 16f / 9f, "기본 모니터"),
            ("16:10", 16f / 10f, "맥북 · 일부 노트북 — 위아래가 조금 더 보여요"),
            ("21:9", 21f / 9f, "울트라와이드 — 좌우가 더 보여요"),
        };
        //머리 줄의 ‘비율 ▾’ 단추
        private Button _aspectDropdown;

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
        //화면 연출 그림(cut-)을 열었을 때 ‘이 그림’ 탭의 규칙과 미리보기 줄
        private VisualElement _cutRow;
        //화면 연출 줄을 만든 그림 이름
        private string _cutBuiltFor;
        //고른 규칙 (미리보기용, 그림에 붙지 않는다)
        private ScreenCutRule _cutRule;
        //미리보기 진행 상황 글
        private Label _cutStatus;
        //미리보기를 못 할 때의 이유
        private string _cutWhy;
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

        //미리보기 전체화면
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

            //위쪽에 ‘작업실’ 제목과 설명 줄을 두지 않는다(칸만 차지한다). ‘게임으로 (F10)’은 미리보기 머리 줄에 있다
            var body = new VisualElement(); body.AddToClassList("ws-body"); _el.Add(body);
            var left = new VisualElement(); left.AddToClassList("ws-left"); body.Add(left);
            _editor = new SpriteEditor(left, true);
            _editor.OnFocus = () => SetPlay(false);
            //게임이 쓰는 화면 연출도 편집기에 열린 그림이면 그리는 중인 그림으로 보여준다
            ScreenCutPreview.HoldsOf = k => _editor.Open && _editor.Key == k ? _editor.FrameHolds : null;

            //오른쪽 칸
            //머리 줄: 미리보기, 비율 ▾, 게임 UI ▾, 결투자 ▾, 전체화면 F4, 게임으로 F10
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
            //화면 연출 그림(cut-)을 열고 있으면 연출 규칙, 미리보기, 압축 패턴에 쓰기를 보인다
            _cutRow = new VisualElement(); _cutRow.AddToClassList("ws-sweep"); _cutRow.style.display = DisplayStyle.None; tb.Add(_cutRow);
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
        //머리 줄: 미리보기 제목, 비율 ▾, 게임 UI ▾, 결투자 ▾, 전체화면 F4, 게임으로 F10
        private void BuildHeader(VisualElement right)
        {
            var header = new VisualElement(); header.AddToClassList("ws-hd"); header.AddToClassList("wb-bar"); right.Add(header);
            var title = new Label("미리보기"); title.AddToClassList("ae-sec"); title.AddToClassList("ws-hd-t"); header.Add(title);
            var gap = new VisualElement(); gap.style.flexGrow = 1; header.Add(gap);

            //비율: 미리보기 칸과 F4만 다른 모니터 비율로 보인다 (게임 창은 그대로)
            _aspectDropdown = new Button { text = "비율 ▾", tooltip = "화면 비율 시험 — 미리보기 칸 · F4 를 다른 모니터 비율로(게임 창은 그대로). 표시 그림(박 점 · 궁극기 게이지 등)은 실제 창 기준으로 그려져 실제 화면이 아니면 늘어나 보여요" };
            _aspectDropdown.AddToClassList("ae-btn"); header.Add(_aspectDropdown);
            _aspectDropdown.clicked += () =>
            {
                var items = new List<(string, Func<bool>, Action, string)>();
                foreach (var (label, aspect, tip) in Aspects)
                {
                    float a = aspect;
                    items.Add((label, () => Mathf.Approximately(RealGameView.TestAspect, a), () => SetAspect(a), tip));
                }
                OpenPopup(_aspectDropdown, items);
            };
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
        /// ‘이 그림’ 탭의 압축 패턴 설정: 지나가기 미리보기, 지나가는 시간(박), 빠르기 변화, 초당 프레임.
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

        #region Private - Screen Cut
        //고른 규칙이다. 없으면 지난번에 고른 것, 그것도 없으면 첫 번째다
        private ScreenCutRule PickedRule(List<ScreenCutRule> all)
        {
            if (_cutRule != null && all.Contains(_cutRule)) return _cutRule;
            string want = PlayerPrefs.GetString(PrefCutRule, "");
            _cutRule = all.FirstOrDefault(r => r.name == want) ?? all.FirstOrDefault();
            return _cutRule;
        }

        //고른 규칙을 고쳐 바로 저장하고 줄을 다시 만든다
        private void EditRule(Action<ScreenCutRule> change)
        {
            if (_cutRule == null) return;
            change(_cutRule);
            ScreenCutRules.Save(_cutRule);
            BuildCutRow();
        }

        /// <summary>
        /// 화면 연출 줄(연출 규칙, 미리보기, 압축 패턴에 쓰기)을 만든다. 연출 규칙은 그림과 따로 쓰는 재생 방식이다.
        /// 여기서 고른 규칙은 미리보기용이라 그림에 붙지 않는다. 고치면 규칙 파일에 바로 저장되어 같은 규칙을 쓰는 모든 연출이 함께 바뀐다.
        /// </summary>
        private void BuildCutRow()
        {
            _cutRow.Clear();
            _cutBuiltFor = _editor.Key;
            var all = ScreenCutRules.All();
            var r = PickedRule(all);
            SweepLabel(_cutRow, "연출 규칙 — 그림과 따로 쓰는 재생 방식이에요. 같은 규칙에 여러 그림을 끼워 써요(다른 보스전에서도). 고치면 이 규칙을 쓰는 연출이 모두 바뀌어요.", "ws-hint");

            var r0 = SweepLine(_cutRow);
            SweepLabel(r0, "규칙");
            foreach (var x in all)
            {
                var picked = x;
                SweepButton(r0, string.IsNullOrEmpty(x.Title) ? x.name : x.Title, () => { _cutRule = picked; PlayerPrefs.SetString(PrefCutRule, picked.name); BuildCutRow(); }, $"규칙 파일: {x.name}", x == r);
            }
            SweepButton(r0, "+ 새 규칙", () => { _cutRule = ScreenCutRules.Duplicate(r); PlayerPrefs.SetString(PrefCutRule, _cutRule.name); BuildCutRow(); }, "지금 규칙을 본떠 새 규칙 만들기");
            if (r == null) return;
            SweepButton(r0, "파일 보기", () => { UnityEditor.EditorGUIUtility.PingObject(r); UnityEditor.Selection.activeObject = r; }, "프로젝트 창에서 규칙 파일 보기(인스펙터에서도 고칠 수 있어요)");

            var rn = SweepLine(_cutRow);
            SweepLabel(rn, "이름");
            var tf = new TextField { value = r.Title };
            tf.AddToClassList("ae-text");
            tf.style.width = 180; tf.style.flexShrink = 1;
            tf.RegisterCallback<FocusOutEvent>(_ => { var v = (tf.value ?? "").Trim(); if (v.Length > 0 && v != r.Title) EditRule(x => x.Title = v); });
            tf.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { tf.Blur(); e.StopPropagation(); } });
            rn.Add(tf);

            var r1 = SweepLine(_cutRow);
            SweepLabel(r1, "못 봤을 때");
            SweepButton(r1, "생략", () => EditRule(x => x.WhenMissed = ScreenCutRule.Missed.Skip), "끝내 카메라에 안 들어오면 재생하지 않아요", r.WhenMissed == ScreenCutRule.Missed.Skip);
            SweepButton(r1, "끝에서 재생", () => EditRule(x => x.WhenMissed = ScreenCutRule.Missed.PlayAtEnd), "물체가 다 지나간 뒤 화면에 강제로 재생해요", r.WhenMissed == ScreenCutRule.Missed.PlayAtEnd);

            var r2 = SweepLine(_cutRow);
            SweepLabel(r2, "방향 뒤집기");
            SweepButton(r2, "켬", () => EditRule(x => x.FlipByDirection = true), "오른쪽에서 들어오면 좌우를 뒤집어요 — 그림은 왼쪽에서 들어오는 쪽으로 한 벌만", r.FlipByDirection);
            SweepButton(r2, "끔", () => EditRule(x => x.FlipByDirection = false), "방향과 상관없이 그린 그대로", !r.FlipByDirection);

            var r3 = SweepLine(_cutRow);
            SweepLabel(r3, "흐르기");
            SweepButton(r3, "−", () => EditRule(x => x.Drift = Mathf.Clamp(Mathf.Round((x.Drift - CutDriftStep) * 100f) / 100f, 0f, CutDriftMax)), "덜 흐르게(0 = 화면에 고정)");
            SweepLabel(r3, $"{r.Drift * 100f:0}%", "ws-sw-v");
            SweepButton(r3, "+", () => EditRule(x => x.Drift = Mathf.Clamp(Mathf.Round((x.Drift + CutDriftStep) * 100f) / 100f, 0f, CutDriftMax)), "더 흐르게 — 화면 폭의 %, 110F 여유 안에서 10% 까지");

            var r4 = SweepLine(_cutRow);
            SweepLabel(r4, "그릴 곳");
            for (int i = 0; i < CutDepthNames.Length; i++)
            {
                var depth = (ScreenCutRule.Depth)i;
                string layerName = Common.GameDefine.SortingLayerEffects[i];
                //공격 이펙트와 같이 쓰는 레이어는 씬 조명을 그대로 받는다
                string light = layerName == Common.GameDefine.SortingLayerEffectShared ? "씬 조명(공격 이펙트와 같은 레이어)" : "씬 조명 대신 자체 조명";
                SweepButton(r4, CutDepthNames[i], () => EditRule(x => x.DrawOn = depth), $"{layerName} 정렬 레이어 — {(i < CutDepthBackCount ? "캐릭터 뒤(Foreground 뒤)" : "맨 앞")}, {light}", r.DrawOn == depth);
            }

            var r5 = SweepLine(_cutRow);
            SweepLabel(r5, "초당 프레임");
            SweepButton(r5, "−", () => EditRule(x => x.Fps = Mathf.Clamp(x.Fps - 1f, CutFpsMin, CutFpsMax)), "초당 한 장 적게");
            SweepLabel(r5, $"{r.Fps:0}장", "ws-sw-v");
            SweepButton(r5, "+", () => EditRule(x => x.Fps = Mathf.Clamp(x.Fps + 1f, CutFpsMin, CutFpsMax)), "초당 한 장 많게");

            var r6 = SweepLine(_cutRow);
            SweepLabel(r6, "들어옴 여유");
            SweepButton(r6, "−", () => EditRule(x => x.TriggerMargin = Mathf.Max(0f, x.TriggerMargin - CutTriggerMarginStep)), "화면 끝에 더 가까이 와야 재생");
            SweepLabel(r6, $"{r.TriggerMargin:0.#}칸", "ws-sw-v");
            SweepButton(r6, "+", () => EditRule(x => x.TriggerMargin = x.TriggerMargin + CutTriggerMarginStep), "화면 밖 이만큼 전부터 재생(미리 시작)");

            //미리보기: 이 그림과 이 규칙을 실제 게임 화면(미리보기 칸, F4)에 재생한다
            SweepLabel(_cutRow, "미리보기 — 지금 그리는 그림(저장 안 한 것도)을 이 규칙으로 실제 게임 화면에 재생해요. 재생하는 동안만 게임이 움직여요. 화면 비율은 미리보기 머리 줄 ‘비율 ▾’ 로 바꿔 봐요.", "ws-hint");
            var p0 = SweepLine(_cutRow); p0.AddToClassList("ws-sw-dir");
            SweepButton(p0, "→ 지나가며 재생", () => PlayCut(1f, false), "보이지 않는 물체가 왼쪽 밖에서 오른쪽 밖으로 지나가다 화면에 들어오면 재생해요(그린 그대로)").AddToClassList("ae-btn--main");
            SweepButton(p0, "← 지나가며 재생", () => PlayCut(-1f, false), "오른쪽 밖에서 왼쪽 밖으로 — ‘방향 뒤집기’ 가 켜져 있으면 좌우가 뒤집혀요");
            var p1 = SweepLine(_cutRow);
            SweepLabel(p1, "시험");
            SweepButton(p1, "화면 밖으로 지나가기", () => PlayCut(1f, true), "카메라가 못 보는 길(화면 위)로 지나가요 — ‘못 봤을 때’(생략 · 끝에서 재생)가 어떻게 되는지 확인");
            SweepButton(p1, "멈추기", () => { ScreenCutPreview.Stop(); _cutWhy = null; }, "재생 중인 미리보기를 지워요");
            var p2 = SweepLine(_cutRow);
            SweepLabel(p2, "지나는 시간");
            SweepButton(p2, "−", () => { ScreenCutPreview.Travel -= CutTravelStep; BuildCutRow(); }, "물체가 더 빨리 지나가요(미리보기용 — 실제 게임에서는 보스 패턴이 정해요)");
            SweepLabel(p2, $"{ScreenCutPreview.Travel:0.0}초", "ws-sw-v");
            SweepButton(p2, "+", () => { ScreenCutPreview.Travel += CutTravelStep; BuildCutRow(); }, "물체가 더 천천히 지나가요(미리보기용)");

            //압축 패턴(P2-02)의 근경과 원경을 이 그림과 이 규칙으로 정한다
            if (RealFx.GetCompressCut != null && RealFx.SetCompressCut != null)
            {
                string k = _editor.Key;
                var fc = RealFx.GetCompressCut(true);
                var bc = RealFx.GetCompressCut(false);
                bool fOn = fc.art == k, bOn = bc.art == k;
                var p4 = SweepLine(_cutRow);
                SweepLabel(p4, "압축 패턴");
                SweepButton(p4, "근경으로 쓰기", () => { RealFx.SetCompressCut(true, fOn ? null : k, fOn ? null : r.name); BuildCutRow(); },
                    fOn ? "다시 누르면 해제 — 근경은 고화질 그림으로 돌아가요" : "압축 패턴의 근경(앞으로 크게 지나가는 그림)을 이 그림 + 지금 규칙으로 재생해요", fOn);
                SweepButton(p4, "원경으로 쓰기", () => { RealFx.SetCompressCut(false, bOn ? null : k, bOn ? null : r.name); BuildCutRow(); },
                    bOn ? "다시 누르면 해제 — 원경은 고화질 그림으로 돌아가요" : "압축 패턴의 원경(뒤로 작게 지나가는 그림)을 이 그림 + 지금 규칙으로 재생해요", bOn);
                SweepLabel(_cutRow, $"지금 — 근경: {CutDesc(fc, all)} · 원경: {CutDesc(bc, all)}. 지나가는 시간 · 빠르기 커브 · 위치는 압축 패턴 설정을 그대로 써요. 빌드에는 ‘게임에 넣기’ 한 그림이 들어가요.", "ws-hint");
            }
            _cutStatus = SweepLabel(_cutRow, "", "ws-hint");
            _cutStatus.style.color = CutStatusColor;
        }

        //압축 패턴에 정한 화면 연출(그림, 규칙)을 알리는 글. 게임에 아직 넣지 않은 그림이면 그 사실을 붙인다
        private static string CutDesc((string art, string rule) c, List<ScreenCutRule> rules)
        {
            if (string.IsNullOrEmpty(c.art)) return "고화질 그림";
            var rule = rules.FirstOrDefault(x => x.name == c.rule);
            string ruleName = rule == null ? $"{c.rule}(규칙 파일 없음)" : string.IsNullOrEmpty(rule.Title) ? rule.name : rule.Title;
            bool exported = UnityEditor.AssetDatabase.LoadAssetAtPath<ScreenCutArt>(Common.GameDefine.AssetPathFxScreenCuts + KitLayerExport.SafeName(c.art) + Common.GameDefine.AssetExtensionAsset) != null;
            return $"{c.art} + {ruleName}{(exported ? "" : "(게임에 아직 안 넣음)")}";
        }

        //지금 그림과 고른 규칙으로 미리보기를 재생한다. 재생하지 못하면 그 이유를 줄에 띄운다
        private void PlayCut(float dir, bool offscreen)
        {
            var r = PickedRule(ScreenCutRules.All());
            _cutWhy = ScreenCutPreview.Play(r, _editor.Key, _editor.FrameHolds, dir, offscreen);
        }

        //화면 연출 그림을 열었을 때만 줄을 보이고, 미리보기 진행 상황을 고친다
        private void TickCutRow(string k)
        {
            bool cutKey = _editor.Open && k != null && k.StartsWith(CutKeyPrefix);
            _cutRow.style.display = cutKey ? DisplayStyle.Flex : DisplayStyle.None;
            if (!cutKey) return;
            if (k != _cutBuiltFor) BuildCutRow();
            if (_cutStatus == null) return;
            string s = _cutWhy ?? ScreenCutPreview.Status ?? "";
            if (_cutStatus.text != s) _cutStatus.text = s;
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
            if (k.StartsWith(CutKeyPrefix)) return "화면 연출";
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
            TickCutRow(k);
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
            //화면 비율 시험 중이면 그 비율을 쓴다
            float aspect = RealGameView.ShownAspect > 0.01f ? 1f / RealGameView.ShownAspect : FallbackAspect;
            float h = Mathf.Round(w * aspect);
            var cur = _previewHost.style.height;
            if (cur.keyword == StyleKeyword.Undefined && Mathf.Abs(cur.value.value - h) < 1f) return;
            _previewHost.style.height = h;
        }

        /// <summary>화면 비율 시험으로 미리보기 칸과 F4를 그 비율로 그린다(0이면 실제 게임 창). 단추 글자에 고른 비율을 짧게 보인다.</summary>
        private void SetAspect(float aspect)
        {
            RealGameView.TestAspect = aspect;
            ApplyPreviewAspect();
            if (_aspectDropdown == null) return;
            string name = null;
            foreach (var (label, a, _) in Aspects) if (Mathf.Approximately(a, aspect)) name = label;
            _aspectDropdown.text = aspect > 0f && name != null ? $"비율 {name} ▾" : "비율 ▾";
            _aspectDropdown.EnableInClassList("ae-btn--on", aspect > 0f);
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
