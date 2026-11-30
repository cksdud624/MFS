#if UNITY_EDITOR || MFS_DEVTOOLS
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Mori.Overlay
{
    /// <summary>
    /// MFS 작업 오버레이 (2026/11/30, 킷 재정비 1단계). 메인 게임 화면 위에 창을 띄워 실시간으로 조절하고 패턴을 돌려 본다.
    ///  · ` + O 로 열고 닫는다(열림 상태는 저장되어 다음 플레이에도 이어진다). 플레이를 시작하면 저절로 생긴다
    ///  · 창은 OverlayPanel 을 상속한 클래스를 이 어셈블리에서 찾아 위 막대에 버튼으로 만든다
    ///  · 열려 있는 동안 마우스를 풀어 둔다(게임이 잠가도 매 프레임). 닫으면 원래대로 되돌린다
    ///  · 입력 칸에 글을 쓰는 동안은 게임 조작(InputAction)과 에디터 테스트 키를 멈춘다. 칸에서 나오면(Esc · 다른 곳 클릭) 되돌린다
    /// 의존: 킷(이 폴더) → 메인은 허용, 메인 → 킷은 금지. 이 폴더는 asmdef 가 없어 Assembly-CSharp 로 컴파일된다(A안).
    /// 에디터에서만 들어간다. 개발용 빌드에 넣으려면 Player 설정의 정의 기호에 MFS_DEVTOOLS 를 더한다
    /// </summary>
    public sealed class DevOverlay : MonoBehaviour
    {
        private const string PrefVisible = "MFS.Overlay.Visible";
        //킷 작업실(sortingOrder 1000)보다 위
        private const int SortingOrder = 1100;

        public static DevOverlay Instance { get; private set; }
        public bool Visible { get; private set; }
        /// <summary>게임 화면 위 · 창 아래에 그리는 칸 (판정 보기 등). 마우스는 통과한다</summary>
        public VisualElement WorldLayer => _world;

        private UIDocument _document;
        private PanelSettings _panelSettings;
        private VisualElement _root, _world, _layer, _dock;
        private readonly List<OverlayWindow> _windows = new();
        private readonly Dictionary<OverlayWindow, Button> _dockButtons = new();

        //마우스 상태 (열 때 기억했다가 닫을 때 되돌린다)
        private bool _cursorSaved;
        private CursorLockMode _savedLock;
        private bool _savedVisible;

        //글 입력 중 멈춰 둔 게임 InputAction
        private readonly List<InputAction> _pausedActions = new();
        private bool _typing;
        //킷 작업실이 화면을 덮고 있는지 (그동안 게임을 멈추고 전투 화면 정보를 숨긴다)
        private bool _kitCovering;
        //킷 작업실 때문에 게임을 멈춰 둔 상태인지
        private bool _kitFrozen;
        //판정 그림 칸을 미리보기 칸 자리로 옮겨 둔 상태인지
        private bool _worldFitted;
        //킷 ‘실제로 해 보기’ 때문에 게임을 돌리고 있는 상태인지
        private bool _kitRunning;
        //이 시각(실제 시간)까지는 작업실이 덮고 있어도 게임을 돌린다 (압축 그림 미리보기 등)
        private float _runUntil;

        /// <summary>작업실이 게임을 멈춰 두었어도 잠깐(초) 돌린다 — 미리보기가 게임 시간으로 움직일 때</summary>
        public void RunGameFor(float seconds) => _runUntil = Mathf.Max(_runUntil, Time.unscaledTime + Mathf.Max(0f, seconds));
#if UNITY_EDITOR
        private readonly OverlayRealRun _realRun = new();
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("MFS Dev Overlay (작업 오버레이)");
            DontDestroyOnLoad(go);
            go.AddComponent<DevOverlay>();
        }

        private void Awake()
        {
            Instance = this;
            _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            _panelSettings.name = "MFS Dev Overlay Panel";
            _panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("MoriTheme");
            _panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _panelSettings.referenceResolution = new Vector2Int(1600, 900);
            _panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            _panelSettings.match = 0.5f;
            _panelSettings.clearColor = false;
            _panelSettings.sortingOrder = SortingOrder;

            _document = gameObject.AddComponent<UIDocument>();
            _document.panelSettings = _panelSettings;
            _root = _document.rootVisualElement;
            _root.AddToClassList("mo-root");
            _root.pickingMode = PickingMode.Ignore;
            var sheet = Resources.Load<StyleSheet>("MfsOverlay");
            if (sheet != null) _root.styleSheets.Add(sheet);
            else Debug.LogWarning("[작업 오버레이] Resources/MfsOverlay.uss 를 찾지 못했어요.");
            //한글 글꼴 (기본 글꼴에는 한글이 없다)
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR", "NanumGothic", "Arial Unicode MS", "Arial" }, 16);
            if (font != null) _root.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromFont(font));
            //입력 칸에서 Esc = 칸에서 나오기
            _root.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Escape) return;
                if (OverlayUi.IsTyping(_root.panel?.focusController?.focusedElement as VisualElement))
                {
                    (_root.panel.focusController.focusedElement as Focusable)?.Blur();
                    e.StopPropagation();
                }
            }, TrickleDown.TrickleDown);

            _world = new VisualElement();
            _world.AddToClassList("mo-layer");
            _world.pickingMode = PickingMode.Ignore;
            _root.Add(_world);

            _layer = new VisualElement();
            _layer.AddToClassList("mo-layer");
            _layer.pickingMode = PickingMode.Ignore;
            _layer.RegisterCallback<GeometryChangedEvent>(_ => ClampAll());
            _root.Add(_layer);

            BuildDock();
            CreateWindows();
            SetVisible(PlayerPrefs.GetInt(PrefVisible, 0) == 1);
#if UNITY_EDITOR
            //` + C (메인 테스트 키) = 압축 그림 창 열기 / 닫기
            global::Common.Test.EditorTestKeys.OnToggleCompressPanel += ToggleCompressPanel;
            //킷 작업실 연출 카드 미리보기 ↔ 실제 캐릭터
            OverlayRealFxLink.Install();
            Mori.Client.RealFx.Runner = _realRun;
            OverlayKitActions.Install();
            //압축 패턴 결투자 그림: 작업실이 보이는 동안 킷 그림으로 · 작업실 압축 패턴 줄 ↔ 메인 설정
            KitSweepLink.Install();
#endif
        }

        private void OnDestroy()
        {
            if (_kitCovering || _kitFrozen || _kitRunning)
            {
                InGame.Battle.BattleStageView.HiddenForTools = false;
                InGame.Battle.BattleFeel.ToolTimeScale = 1f;
            }
            InGame.Battle.ToolScreenTarget.Panel = null;
            InGame.Battle.ToolScreenTarget.Gui = null;
#if UNITY_EDITOR
            global::Common.Test.EditorTestKeys.OnToggleCompressPanel -= ToggleCompressPanel;
            OverlayRealFxLink.Uninstall();
            OverlayMoment.Shutdown();
            OverlayKitActions.Uninstall();
            KitSweepLink.Uninstall();
            _realRun.Stop();
            if (Mori.Client.RealFx.Runner == _realRun) Mori.Client.RealFx.Runner = null;
#endif
            NotifyHidden();
            ResumeGameInput();
            RestoreCursor();
            PlayerPrefs.Save();
            if (_panelSettings != null) Destroy(_panelSettings);
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            WatchKit();
#if UNITY_EDITOR
            _realRun.Tick();
#endif
            var keyboard = Keyboard.current;
            bool typing = Visible && OverlayUi.IsTyping(_root.panel?.focusController?.focusedElement as VisualElement);
            //` + O = 열기 / 닫기 (글을 쓰는 중에는 `가 글자로 들어가므로 무시)
            if (!typing && keyboard != null && keyboard.backquoteKey.isPressed && keyboard.oKey.wasPressedThisFrame)
                SetVisible(!Visible);
#if UNITY_EDITOR
            //오버레이 칸에 글을 쓰는 동안은 킷 작업실 단축키(도트 편집기 · F2 · F4 · F5 · F10 · Esc)도 멈춘다
            var kitForKeys = Mori.Client.KitRoot.Main;
            if (kitForKeys != null && kitForKeys.Workshop != null) kitForKeys.Workshop.ExternalTyping = typing;
#endif
            if (!Visible) return;

            FreeCursor();
            if (typing) PauseGameInput();
            else if (_typing && !_kitFrozen) ResumeGameInput();
            _typing = typing;

            float dt = Time.unscaledDeltaTime;
            foreach (var window in _windows)
            {
                if (!window.IsOpen) continue;
                try { window.Panel.Tick(dt); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        private void LateUpdate()
        {
            //게임이 이번 프레임에 다시 잠가도 열려 있는 동안은 풀어 둔다
            if (Visible) FreeCursor();
#if UNITY_EDITOR
            //연출 카드 미리보기의 그림 띠를 실제 플레이어에 입힌다 (애니메이션이 쓴 뒤)
            OverlayRealFxLink.LateTick(_kitCovering);
            //순간 전체 미리보기: 메인 애니메이션 · 메인 이펙트 · 판정 · 전진을 카드 시간에 맞춰 실제 플레이어 위에
            OverlayMoment.LateTick(_kitCovering);
#endif
        }

        /// <summary>오버레이 열기 / 닫기</summary>
        public void SetVisible(bool visible)
        {
            Visible = visible;
            ApplyDisplay();
            PlayerPrefs.SetInt(PrefVisible, visible ? 1 : 0);
            if (visible) return;
            NotifyHidden();
            (_root.panel?.focusController?.focusedElement as Focusable)?.Blur();
            ResumeGameInput();
            _typing = false;
            RestoreCursor();
        }

        /// <summary>그 창을 열고 닫는다 (오버레이가 닫혀 있으면 먼저 연다)</summary>
        public void TogglePanel(string id)
        {
            var window = _windows.Find(w => w.Panel.Id == id);
            if (window == null) return;
            if (!Visible)
            {
                SetVisible(true);
                if (!window.IsOpen) window.Open();
            }
            else window.Toggle();
            if (window.IsOpen) BringToFront(window);
            RefreshDock();
        }

        private void ToggleCompressPanel() => TogglePanel(OverlayCompressPanel.PanelId);

        private void NotifyHidden()
        {
            foreach (var window in _windows)
            {
                try { window.Panel.OnOverlayHidden(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        //킷 작업실이 보이는 동안: 전투 화면 정보(체력바 · 배너 · 알림) · 판정 그림은 미리보기 칸으로 돌리고(칸이 없으면 숨기고), 미리보기(실제 게임)를 조작하지 않는 동안은
        //게임을 멈추고 게임 입력 · 테스트 키를 막는다(그리는 동안 보스가 움직이거나 단축키에 캐릭터가 반응하지 않게). 숨기면 되돌린다
        private void WatchKit()
        {
            bool covering = false, playing = false, running = false;
            float runSpeed = 1f;
            RenderTexture panelTarget = null, guiTarget = null;
#if UNITY_EDITOR
            var kit = Mori.Client.KitRoot.Main;
            covering = kit != null && kit.Visible;
            playing = covering && kit.Workshop != null && kit.Workshop.PlayingGame;
            //‘실제로 해 보기’ 진행 중: 정한 속도로 게임을 돌린다(키 입력은 계속 막아 둠 — 동작은 입력 통로로 넣는다)
            if (!covering && _realRun.Active) _realRun.Stop();
            running = covering && !playing && (_realRun.WantsRun || Time.unscaledTime < _runUntil);
            runSpeed = _realRun.WantsRun ? _realRun.Speed : 1f;
            //작업실 미리보기 칸이 실제 전투 화면이면, 게임 화면 정보를 화면 대신 칸의 텍스처로 그리게 메인 통로에 넣는다
            Mori.Client.RealGameView view = covering && kit.Workshop != null ? kit.Workshop.GameView : null;
            if (view != null)
            {
                panelTarget = view.PanelTarget;
                guiTarget = view.GuiTarget;
            }
#endif
            if (InGame.Battle.ToolScreenTarget.Panel != panelTarget) InGame.Battle.ToolScreenTarget.Panel = panelTarget;
            if (InGame.Battle.ToolScreenTarget.Gui != guiTarget) InGame.Battle.ToolScreenTarget.Gui = guiTarget;
            //작업실이 덮고 있는데 칸으로 받을 곳이 없으면 숨긴다 (작업실 위에 겹쳐 그리지 않게)
            InGame.Battle.BattleStageView.HiddenForTools = covering && (panelTarget == null || guiTarget == null);
            bool freeze = covering && !playing && !running;
            if (freeze)
            {
                InGame.Battle.BattleFeel.ToolTimeScale = 0f;
                PauseGameInput();
            }
            else if (running)
            {
                InGame.Battle.BattleFeel.ToolTimeScale = runSpeed;
                PauseGameInput();
            }
            else if (_kitFrozen || _kitRunning)
            {
                InGame.Battle.BattleFeel.ToolTimeScale = 1f;
                ResumeGameInput();
            }
            _kitFrozen = freeze;
            _kitRunning = running;
            _kitCovering = covering;
            //작업실이 덮는 동안에도 오버레이(위 막대 · 창)는 작업실 위에 그대로 쓴다.
            //판정 그림(게임 화면 위 칸)은 실제 전투 화면이 그려진 미리보기 칸 자리로 줄여 옮기고, 칸이 없으면 숨긴다
            Rect shown = default;
#if UNITY_EDITOR
            if (view != null) shown = view.ShownRect;
#endif
            FitWorldLayer(covering, shown);
        }

        //판정 그림 칸을 화면 전체 ↔ 미리보기 칸(화면 픽셀, 왼쪽 위 기준) 자리로 맞춘다
        private void FitWorldLayer(bool covering, Rect shown)
        {
            if (!covering)
            {
                if (_worldFitted)
                {
                    _worldFitted = false;
                    _world.style.translate = StyleKeyword.Null;
                    _world.style.scale = StyleKeyword.Null;
                    _world.style.transformOrigin = StyleKeyword.Null;
                }
                _world.style.display = DisplayStyle.Flex;
                return;
            }
            float panelWidth = _root.layout.width;
            if (shown.width < 2f || shown.height < 2f || float.IsNaN(panelWidth) || panelWidth < 1f || Screen.width < 1)
            {
                _world.style.display = DisplayStyle.None;
                return;
            }
            float toPanel = panelWidth / Screen.width;
            float k = shown.width / Screen.width;
            _worldFitted = true;
            _world.style.display = DisplayStyle.Flex;
            _world.style.transformOrigin = new TransformOrigin(0, 0);
            _world.style.translate = new Translate(shown.x * toPanel, shown.y * toPanel);
            _world.style.scale = new Scale(new Vector2(k, k));
        }

        private void ApplyDisplay() =>
            _root.style.display = Visible ? DisplayStyle.Flex : DisplayStyle.None;

        #region 위 막대
        private void BuildDock()
        {
            _dock = new VisualElement();
            _dock.AddToClassList("mo-dock");
            _dock.Add(OverlayUi.Label("MFS 작업 오버레이", "mo-dock__title"));
            _root.Add(_dock);
        }

        private void CreateWindows()
        {
            var panels = typeof(OverlayPanel).Assembly.GetTypes()
                .Where(t => t.IsSubclassOf(typeof(OverlayPanel)) && !t.IsAbstract && t.GetConstructor(Type.EmptyTypes) != null)
                .Select(t => (OverlayPanel)Activator.CreateInstance(t))
                .OrderBy(p => p.Order).ThenBy(p => p.Title, StringComparer.Ordinal);
            var buttons = new VisualElement();
            buttons.AddToClassList("mo-dock__buttons");
            foreach (var panel in panels)
            {
                var window = new OverlayWindow(panel);
                window.Closed += _ => RefreshDock();
                window.Focused += BringToFront;
                _windows.Add(window);
                _layer.Add(window.Root);
                var button = OverlayUi.Button(panel.Title, () => { window.Toggle(); if (window.IsOpen) BringToFront(window); RefreshDock(); });
                _dockButtons[window] = button;
                buttons.Add(button);
            }
            _dock.Add(buttons);
            _dock.Add(OverlayUi.Button("창 배치 초기화", () => { foreach (var w in _windows) w.ResetRect(); ClampAll(); }));
            _dock.Add(OverlayUi.Button("닫기 (` + O)", () => SetVisible(false), "mo-btn--quiet"));
            RefreshDock();
        }

        private void RefreshDock()
        {
            foreach (var pair in _dockButtons) pair.Value.EnableInClassList("mo-btn--on", pair.Key.IsOpen);
        }

        private void BringToFront(OverlayWindow window) => window.Root.BringToFront();

        private void ClampAll()
        {
            var size = _layer.layout.size;
            if (float.IsNaN(size.x) || float.IsNaN(size.y)) return;
            foreach (var window in _windows) if (window.IsOpen) window.Clamp(size);
        }
        #endregion

        #region 마우스 · 입력
        private void FreeCursor()
        {
            if (!_cursorSaved)
            {
                _cursorSaved = true;
                _savedLock = UnityEngine.Cursor.lockState;
                _savedVisible = UnityEngine.Cursor.visible;
            }
            if (UnityEngine.Cursor.lockState != CursorLockMode.None) UnityEngine.Cursor.lockState = CursorLockMode.None;
            if (!UnityEngine.Cursor.visible) UnityEngine.Cursor.visible = true;
        }

        private void RestoreCursor()
        {
            if (!_cursorSaved) return;
            _cursorSaved = false;
            UnityEngine.Cursor.lockState = _savedLock;
            UnityEngine.Cursor.visible = _savedVisible;
        }

        //글을 쓰는 동안: 켜져 있는 게임 InputAction 을 꺼 둔다(UI 묶음은 그대로). 게임이 그사이 다시 켜도 매 프레임 다시 끈다
        private void PauseGameInput()
        {
#if UNITY_EDITOR
            global::Common.Test.EditorTestKeys.Suspended = true;
#endif
            foreach (var action in InputSystem.ListEnabledActions())
            {
                if (action == null || (action.actionMap != null && action.actionMap.name == "UI")) continue;
                action.Disable();
                if (!_pausedActions.Contains(action)) _pausedActions.Add(action);
            }
        }

        private void ResumeGameInput()
        {
#if UNITY_EDITOR
            global::Common.Test.EditorTestKeys.Suspended = false;
#endif
            foreach (var action in _pausedActions)
            {
                try { action?.Enable(); }
                catch (Exception) { /* 그사이 게임이 지운 동작 */ }
            }
            _pausedActions.Clear();
        }
        #endregion
    }
}
#endif
