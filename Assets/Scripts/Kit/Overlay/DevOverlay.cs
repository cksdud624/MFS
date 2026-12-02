#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Common.Test;
using InGame.Battle;
using Kit.Tool;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Kit.Overlay
{
    /// <summary>
    /// MFS 작업 오버레이 (2026/11/30). 메인 게임 화면 위에 창을 띄워 실시간으로 조절하고 패턴을 돌려 본다.
    ///  · ` + O로 열고 닫는다(열림 상태는 저장되어 다음 플레이에도 이어진다). 플레이를 시작하면 저절로 생긴다
    ///  · 창은 OverlayPanel을 상속한 클래스를 이 어셈블리에서 찾아 위 막대에 버튼으로 만든다
    ///  · 열려 있는 동안 마우스를 풀어 둔다(게임이 잠가도 매 프레임). 닫으면 원래대로 되돌린다
    ///  · 입력 칸에 글을 쓰는 동안은 게임 조작(InputAction)과 에디터 테스트 키를 멈춘다. 칸에서 나오면(Esc, 다른 곳 클릭) 되돌린다
    ///  · 킷 작업실(Kit.Tool)과 실제 전투 사이를 잇는다: 작업실이 덮는 동안 게임을 멈추고, 미리보기 칸으로 전투 화면 정보를 돌린다(BattleToolLink)
    /// 의존은 킷(Kit 폴더) → 메인만 허용하고 메인 → 킷은 금지한다. 에디터에서만 들어간다(파일 전체가 UNITY_EDITOR)
    /// </summary>
    public sealed class DevOverlay : MonoBehaviour
    {
        #region Fields
        private const string PrefVisible = "MFS.Overlay.Visible";
        //킷 작업실(sortingOrder 1000)보다 위
        //오버레이 스타일. 에디터 전용이라 Resources(빌드에 들어간다)가 아니라 AssetDatabase로 읽는다
        private const string OverlayStylePath = "Assets/Scripts/Kit/Overlay/Styles/MfsOverlay.uss";
        private const int SortingOrder = 1100;

        public static DevOverlay Instance { get; private set; }
        public bool Visible { get; private set; }
        /// <summary>게임 화면 위, 창 아래에 그리는 칸 (판정 보기 등). 마우스는 통과한다</summary>
        public VisualElement WorldLayer => _world;

        private UIDocument _document;
        //오버레이 전용으로 만든 패널 설정. 끝날 때 지운다
        private PanelSettings _panelSettings;
        //오버레이 바탕 (마우스는 통과한다)
        private VisualElement _root;
        //게임 화면 위에 그리는 칸 (판정 그림)
        private VisualElement _world;
        //창들이 놓이는 칸
        private VisualElement _layer;
        //위 막대
        private VisualElement _dock;
        private readonly List<OverlayWindow> _windows = new();
        //창마다 위 막대의 버튼
        private readonly Dictionary<OverlayWindow, Button> _dockButtons = new();

        //마우스 상태 (열 때 기억했다가 닫을 때 되돌린다)
        private bool _cursorSaved;
        private CursorLockMode _savedLock;
        private bool _savedVisible;

        //글 입력 중 멈춰 둔 게임 InputAction
        private readonly List<InputAction> _pausedActions = new();
        //지난 프레임에 오버레이 칸에 글을 쓰고 있었는지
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
        //킷 ‘실제로 해 보기’를 맡는다 (RealFx.Runner)
        private readonly OverlayRealRun _realRun = new();
        #endregion

        #region Init
        /// <summary>
        /// 플레이를 시작하면 스스로 생긴다. 에디터 전용 도구라서 씬이나 게임 코드(BootStrap, Global)가 오버레이를 알면 안 되므로(메인 → 킷 금지)
        /// 누가 만들어 주기를 기다리지 않고 RuntimeInitializeOnLoadMethod로 직접 뜬다. 씬을 넘어도 남는다
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("MFS Dev Overlay (작업 오버레이)");
            DontDestroyOnLoad(go);
            go.AddComponent<DevOverlay>().Init();
        }

        private void Init()
        {
            Instance = this;
            _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            _panelSettings.name = "MFS Dev Overlay Panel";
            _panelSettings.themeStyleSheet = UnityEditor.AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(Kit.Tool.KitRoot.KitStylePath + "KitTheme.tss");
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
            var sheet = UnityEditor.AssetDatabase.LoadAssetAtPath<StyleSheet>(OverlayStylePath);
            if (sheet != null) _root.styleSheets.Add(sheet);
            else Debug.LogWarning("[작업 오버레이] " + OverlayStylePath + " 를 찾지 못했어요.");
            //한글 글꼴 (기본 글꼴에는 한글이 없다)
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR", "NanumGothic", "Arial Unicode MS", "Arial" }, 16);
            if (font != null) _root.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromFont(font));

            _world = new VisualElement();
            _world.AddToClassList("mo-layer");
            _world.pickingMode = PickingMode.Ignore;
            _root.Add(_world);

            _layer = new VisualElement();
            _layer.AddToClassList("mo-layer");
            _layer.pickingMode = PickingMode.Ignore;
            _root.Add(_layer);

            BuildDock();
            CreateWindows();
            SetVisible(PlayerPrefs.GetInt(PrefVisible, 0) == 1);

            //입력 칸에서 Esc = 칸에서 나오기
            _root.RegisterCallback<KeyDownEvent>(HandleKeyDown, TrickleDown.TrickleDown);
            _layer.RegisterCallback<GeometryChangedEvent>(HandleLayerGeometryChanged);
            //` + C (메인 테스트 키) = 압축 그림 창 열기 / 닫기
            EditorTestKeys.OnToggleCompressPanel += ToggleCompressPanel;
            //킷 작업실 연출 카드 미리보기 ↔ 실제 캐릭터
            OverlayRealFxLink.Install();
            RealFx.Runner = _realRun;
            OverlayKitActions.Install();
            //압축 패턴 결투자 그림: 작업실이 보이는 동안 킷 그림으로, 작업실 압축 패턴 줄 ↔ 메인 설정
            KitSweepLink.Install();
            //레이어 프리팹: 작업실이 그리는 중인 그림의 프리팹 레이어를 게임이 먼저 보게 잇는다 (2026/12/02 레이어 프리팹 이식)
            KitLayerLink.Install();
        }
        #endregion

        #region LifeCycle
        private void OnDestroy()
        {
            if (_kitCovering || _kitFrozen || _kitRunning)
            {
                BattleToolLink.HideBattleUi = false;
                BattleToolLink.TimeScale = 1f;
            }
            BattleToolLink.Panel = null;
            BattleToolLink.Gui = null;
            EditorTestKeys.OnToggleCompressPanel -= ToggleCompressPanel;
            OverlayRealFxLink.Uninstall();
            OverlayMoment.Shutdown();
            OverlayKitActions.Uninstall();
            KitSweepLink.Uninstall();
            KitLayerLink.Uninstall();
            _realRun.Stop();
            if (RealFx.Runner == _realRun) RealFx.Runner = null;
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
            _realRun.Tick();
            var keyboard = Keyboard.current;
            bool typing = Visible && OverlayUi.IsTyping(_root.panel?.focusController?.focusedElement as VisualElement);
            //` + O = 열기 / 닫기 (글을 쓰는 중에는 `가 글자로 들어가므로 무시)
            if (!typing && keyboard != null && keyboard.backquoteKey.isPressed && keyboard.oKey.wasPressedThisFrame)
                SetVisible(!Visible);
            //오버레이 칸에 글을 쓰는 동안은 킷 작업실 단축키(도트 편집기, F4, F10, Esc)도 멈춘다
            var kitForKeys = KitRoot.Main;
            if (kitForKeys != null && kitForKeys.Workshop != null) kitForKeys.Workshop.ExternalTyping = typing;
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
            //연출 카드 미리보기의 그림 띠를 실제 플레이어에 입힌다 (애니메이션이 쓴 뒤)
            OverlayRealFxLink.LateTick(_kitCovering);
            //순간 전체 미리보기: 메인 애니메이션, 메인 이펙트, 판정, 전진을 카드 시간에 맞춰 실제 플레이어 위에
            OverlayMoment.LateTick(_kitCovering);
        }
        #endregion

        #region Public
        /// <summary>작업실이 게임을 멈춰 두었어도 잠깐(초) 돌린다. 미리보기가 게임 시간으로 움직일 때 쓴다</summary>
        public void RunGameFor(float seconds) => _runUntil = Mathf.Max(_runUntil, Time.unscaledTime + Mathf.Max(0f, seconds));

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
        #endregion

        #region Event Handlers
        private void ToggleCompressPanel() => TogglePanel(OverlayCompressPanel.PanelId);

        private void HandleKeyDown(KeyDownEvent e)
        {
            if (e.keyCode != KeyCode.Escape) return;
            if (!OverlayUi.IsTyping(_root.panel?.focusController?.focusedElement as VisualElement)) return;
            (_root.panel.focusController.focusedElement as Focusable)?.Blur();
            e.StopPropagation();
        }

        private void HandleLayerGeometryChanged(GeometryChangedEvent _) => ClampAll();
        #endregion

        #region Private - Kit
        private void NotifyHidden()
        {
            foreach (var window in _windows)
            {
                try { window.Panel.OnOverlayHidden(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        //킷 작업실이 보이는 동안: 전투 화면 정보(체력바, 배너, 알림)와 판정 그림은 미리보기 칸으로 돌리고(칸이 없으면 숨기고), 미리보기(실제 게임)를 조작하지 않는 동안은
        //게임을 멈추고 게임 입력과 테스트 키를 막는다(그리는 동안 보스가 움직이거나 단축키에 캐릭터가 반응하지 않게). 숨기면 되돌린다
        private void WatchKit()
        {
            var kit = KitRoot.Main;
            bool covering = kit != null && kit.Visible;
            bool playing = covering && kit.Workshop != null && kit.Workshop.PlayingGame;
            //‘실제로 해 보기’ 진행 중: 정한 속도로 게임을 돌린다(키 입력은 계속 막아 둔다. 동작은 입력 통로로 넣는다)
            if (!covering && _realRun.Active) _realRun.Stop();
            bool running = covering && !playing && (_realRun.WantsRun || Time.unscaledTime < _runUntil);
            float runSpeed = _realRun.WantsRun ? _realRun.Speed : 1f;
            //작업실 미리보기 칸이 실제 전투 화면이면, 게임 화면 정보를 화면 대신 칸의 텍스처로 그리게 메인 통로에 넣는다
            RealGameView view = covering && kit.Workshop != null ? kit.Workshop.GameView : null;
            RenderTexture panelTarget = view?.PanelTarget;
            RenderTexture guiTarget = view?.GuiTarget;
            if (BattleToolLink.Panel != panelTarget) BattleToolLink.Panel = panelTarget;
            if (BattleToolLink.Gui != guiTarget) BattleToolLink.Gui = guiTarget;
            //작업실이 덮고 있는데 칸으로 받을 곳이 없으면 숨긴다 (작업실 위에 겹쳐 그리지 않게)
            BattleToolLink.HideBattleUi = covering && (panelTarget == null || guiTarget == null);
            bool freeze = covering && !playing && !running;
            if (freeze)
            {
                BattleToolLink.TimeScale = 0f;
                PauseGameInput();
            }
            else if (running)
            {
                BattleToolLink.TimeScale = runSpeed;
                PauseGameInput();
            }
            else if (_kitFrozen || _kitRunning)
            {
                BattleToolLink.TimeScale = 1f;
                ResumeGameInput();
            }
            _kitFrozen = freeze;
            _kitRunning = running;
            _kitCovering = covering;
            //작업실이 덮는 동안에도 오버레이(위 막대, 창)는 작업실 위에 그대로 쓴다.
            //판정 그림(게임 화면 위 칸)은 실제 전투 화면이 그려진 미리보기 칸 자리로 줄여 옮기고, 칸이 없으면 숨긴다
            FitWorldLayer(covering, view != null ? view.ShownRect : default);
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
        #endregion

        #region Private - Dock
        private void BuildDock()
        {
            _dock = new VisualElement();
            _dock.AddToClassList("mo-dock");
            _dock.Add(OverlayUi.Label("MFS 작업 오버레이", "mo-dock__title"));
            _root.Add(_dock);
        }

        //OverlayPanel을 상속한 클래스를 모두 찾아 창과 위 막대 버튼을 만든다. 새 창은 클래스만 만들면 저절로 생긴다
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

        #region Private - Input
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

        //글을 쓰는 동안: 켜져 있는 게임 InputAction을 꺼 둔다(UI 묶음은 그대로). 게임이 그사이 다시 켜도 매 프레임 다시 끈다
        private void PauseGameInput()
        {
            EditorTestKeys.Suspended = true;
            foreach (var action in InputSystem.ListEnabledActions())
            {
                if (action == null || (action.actionMap != null && action.actionMap.name == "UI")) continue;
                action.Disable();
                if (!_pausedActions.Contains(action)) _pausedActions.Add(action);
            }
        }

        private void ResumeGameInput()
        {
            EditorTestKeys.Suspended = false;
            foreach (var action in _pausedActions)
            {
                try { action?.Enable(); }
                //그사이 게임이 지운 동작은 건너뛴다
                catch (Exception) { }
            }
            _pausedActions.Clear();
        }
        #endregion
    }
}
#endif
