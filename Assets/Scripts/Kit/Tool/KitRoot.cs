#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using UnityEngine.InputSystem;

namespace Kit.Tool
{
    /// <summary>
    /// 킷 진입점. 두 경우에만 생긴다:
    ///  · 메뉴 Kit ▸ 킷 켜고 플레이(체크)가 켜져 있을 때. 어느 장면에서 Play 하든 생기고, 게임이 장면을 바꿔도(MFS는 늘 Main으로 간다) 지워지지 않고 그 위에 남는다.
    ///  · 'Kit'이라는 이름의 장면에서 Play 할 때.
    /// 킷이 떠 있는 동안 게임의 Input System 동작(InputAction)을 잠시 꺼서, 킷에서 누른 키에 게임 캐릭터가 반응하지 않게 할 수 있다 (킷을 닫으면 되돌린다).
    /// 이 파일은 #if UNITY_EDITOR로 감싸져 있어 에디터에서만 컴파일되고 게임 빌드에 들어가지 않는다.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class KitRoot : MonoBehaviour
    {
        #region Fields
        //이 이름의 장면에서 Play 하면 메뉴 체크와 상관없이 킷이 뜬다
        public const string Scene = "Kit";
        //떠 있는 킷. 없으면 null이다
        public static KitRoot Main { get; private set; }

        private UIDocument _doc;
        //킷 화면의 패널 설정. Resources의 KitPanel을 복사한 것이다 (없으면 새로 만든다)
        private PanelSettings _panel;
        //킷 화면 전체의 루트
        private VisualElement _root;
        public WorkshopScreen Workshop { get; private set; }
        //마지막으로 Esc를 처리한 시각(초). 처음 누른 Esc가 걸리지 않게 먼 과거로 둔다
        private float _escTime = -10;

        //메뉴 '킷 켜고 플레이'의 체크를 남기는 EditorPrefs 키
        public const string PrefPlay = "Kit.PlayWithKit";
        //메뉴 '킷: 게임 입력 막기'의 체크를 남기는 EditorPrefs 키
        public const string PrefBlock = "Kit.BlockGameInput";

        /// <summary>메뉴 '킷 켜고 플레이'가 켜져 있는지 (에디터 설정에 저장한다).</summary>
        public static bool PlayWithKit
        {
            get => UnityEditor.EditorPrefs.GetBool(PrefPlay, false);
            set => UnityEditor.EditorPrefs.SetBool(PrefPlay, value);
        }

        /// <summary>
        /// 킷이 떠 있는 동안 게임 입력을 막을지 (기본은 끈다).
        /// 게임의 InputAction을 직접 껐다 켜는 방식이라 게임 쪽 입력 흐름과 어긋날 수 있다
        /// (MFS 최신 빌드: 켜 두면 타이틀 → 게임 로딩이 끝나지 않는다). 킷은 게임 상태를 건드리지 않는 것이 원칙이라 기본은 끈다.
        /// </summary>
        public static bool BlockGameInput
        {
            get => UnityEditor.EditorPrefs.GetBool(PrefBlock, false);
            set => UnityEditor.EditorPrefs.SetBool(PrefBlock, value);
        }

        //───────── 게임 입력 막기 ─────────
        //킷이 꺼 둔 게임의 InputAction. 킷을 숨기거나 닫을 때 다시 켠다
        private readonly List<InputAction> _paused = new();
        //끄지 않고 남겨 둘 UI 입력. 매 프레임 다시 모은다
        private readonly HashSet<InputAction> _uiActions = new();

        //───────── 마우스 · 숨기기 ─────────
        /// <summary>킷이 보이는 중인지. F10으로 숨기면 게임을 그대로 플레이한다 (마우스와 입력도 게임에게 간다).</summary>
        public bool Visible { get; private set; } = true;

        //숨긴 동안 킷의 칸들이 마우스를 가로채지 않게 한다. 원래 설정을 기억했다가 되돌린다
        private readonly Dictionary<VisualElement, PickingMode> _pickSaved = new();

        //게임이 정해 둔 커서 상태를 기억해 뒀는지
        private bool _cursorSaved;
        //기억해 둔 커서 잠금 상태
        private CursorLockMode _savedLock;
        //기억해 둔 커서 보이기 상태
        private bool _savedVisible;

        //Esc를 한 번 처리한 뒤 다시 받기까지의 시간(초). Esc가 UI 이벤트와 Update의 키 확인 두 길로 들어와서 한 번 누른 것이 두 번 처리되지 않게 한다
        private const float EscRepeatGuard = 0.25f;
        //킷 패널의 정렬 순서. 게임 UI보다 위에 그린다
        private const int PanelSortingOrder = 1000;
        //킷 화면의 기본 글자 크기
        private const int FontSize = 16;
        //킷 화면을 맞추는 기준 해상도(가로). 화면 크기가 달라도 이 크기로 보고 늘리거나 줄인다
        //킷 화면의 스타일과 패널 설정. 에디터 전용이라 Resources(빌드에 들어간다)가 아니라 AssetDatabase로 읽는다
        public const string KitStylePath = "Assets/Scripts/Kit/Tool/Styles/";
        private const int ReferenceWidth = 1600;
        //킷 화면을 맞추는 기준 해상도(세로)
        private const int ReferenceHeight = 900;
        #endregion

        #region Init
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!PlayWithKit && SceneManager.GetActiveScene().name != Scene) return;
            if (FindAnyObjectByType<KitRoot>() != null) return;
            var go = new GameObject("Kit");
            //게임이 장면을 바꿔도 남는다
            DontDestroyOnLoad(go);
            go.AddComponent<KitRoot>().Init();
        }

        private void Init()
        {
            Main = this;
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(KitStylePath + "KitPanel.asset");
            _panel = asset != null ? Instantiate(asset) : ScriptableObject.CreateInstance<PanelSettings>();
            _panel.name = "Kit Panel";
            _panel.themeStyleSheet = UnityEditor.AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(KitStylePath + "KitTheme.tss");
            _panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _panel.referenceResolution = new Vector2Int(ReferenceWidth, ReferenceHeight);
            _panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            _panel.match = 0.5f;
            //게임 화면을 지우지 않는다 (킷은 그 위에 얹힌다)
            _panel.clearColor = false;
            _panel.sortingOrder = PanelSortingOrder;
            //킷 설정(수직 동기화 · 프레임 상한 · 창 모드 · 음량)은 지웠다. 킷이 게임의 프레임 설정을 바꾸지 않게 한다

            _doc = gameObject.AddComponent<UIDocument>();
            _doc.panelSettings = _panel;
            _root = _doc.rootVisualElement;

            foreach (var name in new[] { "KitMeta", "KitStage", "KitScroll" })
            {
                var sh = UnityEditor.AssetDatabase.LoadAssetAtPath<StyleSheet>(KitStylePath + name + ".uss");
                if (sh != null) _root.styleSheets.Add(sh);
                else Debug.LogWarning($"[킷] {KitStylePath}{name}.uss 를 찾지 못했습니다.");
            }
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR", "NanumGothic", "Arial Unicode MS", "Arial" }, FontSize);
            if (font != null) _root.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromFont(font));
            Dialog.Init(_root);
            Workshop = new WorkshopScreen(_root);

            _root.RegisterCallback<KeyDownEvent>(HandleKeyDown, TrickleDown.TrickleDown);
            LayoutGuard.Watch(_root);
            Workshop.Show();
            //플레이를 시작하면 킷은 늘 숨긴 채로 시작한다. F10을 눌러야 작업실이 나온다
            SetVisible(false);
        }
        #endregion

        #region LifeCycle
        private void LateUpdate()
        {
            if (Visible) FreeCursor();
        }

        private void Update()
        {
            //다 쓴 텍스처는 몇 프레임 뒤에 지운다
            TexGrave.Tick();
            //작업 오버레이 칸에 글을 쓰는 중이면 킷 키는 쉰다
            bool overlayTyping = Workshop != null && Workshop.ExternalTyping;
            //F10 = 킷 숨기기 / 보이기
            if (!overlayTyping && IsF10Pressed()) SetVisible(!Visible);
            if (!Visible) return;
            BlockInput();
            if (!overlayTyping && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Back();
            //'나가기'를 눌러도 다시 작업실로 돌아온다
            if (Workshop != null && !Workshop.IsOpen) Workshop.Show();
            Workshop?.OnUpdate(Time.unscaledDeltaTime);
        }

        private void OnApplicationQuit() => Workshop?.SaveAll();

        private void OnDestroy()
        {
            //플레이를 멈추거나 킷을 닫을 때 편집 중인 그림을 저장한다
            Workshop?.SaveAll();
            Workshop?.ReleaseGameView();
            //실제 게임 연출 재생기와의 연결을 푼다
            RealFx.Uninstall();
            TexGrave.Flush();
            RestoreInput();
            RestoreCursor();
            if (Main == this) Main = null;
        }
        #endregion

        #region Public
        /// <summary>킷을 보이거나 숨긴다. 숨기면 꺼 둔 게임 입력과 커서를 게임에게 돌려준다.</summary>
        public void SetVisible(bool on)
        {
            //화면이 아직 없으면 아무것도 하지 않는다
            if (_root == null) return;
            Visible = on;
            //display:none은 크기가 0이 되어 칸 배치 보정(LayoutGuard)이 망가뜨린다. 크기는 그대로 두고 안 보이게, 안 눌리게만 한다
            _root.style.visibility = on ? Visibility.Visible : Visibility.Hidden;
            SetPicking(_root, on);
            if (on) return;

            _root.focusController?.focusedElement?.Blur();
            RestoreInput();
            RestoreCursor();
            //메인 카메라를 게임 화면으로 돌려준다
            Workshop?.ReleaseGameView();
        }
        #endregion

        #region Event Handlers
        private void HandleKeyDown(KeyDownEvent e)
        {
            if (e.keyCode != KeyCode.Escape) return;
            Back();
            e.StopPropagation();
        }
        #endregion

        #region Private
        /// <summary>Esc: 가장 위의 창부터 하나씩 닫는다. 작업실은 닫혀도 바로 다시 연다.</summary>
        private void Back()
        {
            if (Time.realtimeSinceStartup - _escTime < EscRepeatGuard) return;
            _escTime = Time.realtimeSinceStartup;
            if (Dialog.CloseTop()) return;
            Workshop.Back();
            //킷은 작업실이 곧 전부라서 닫히지 않는다
            if (!Workshop.IsOpen) Workshop.Show();
        }

        /// <summary>켜져 있는 게임의 InputAction을 모두 꺼 둔다 (게임이 나중에 켠 것도 매 프레임 다시 끈다).</summary>
        private void BlockInput()
        {
            if (!BlockGameInput) { RestoreInput(); return; }
            //UI 입력(EventSystem의 UI 모듈, 'UI' 동작 묶음)은 그대로 둔다. 끄면 킷 화면도 눌리지 않는다
            _uiActions.Clear();
            foreach (var m in FindObjectsByType<UnityEngine.InputSystem.UI.InputSystemUIInputModule>())
                if (m != null && m.actionsAsset != null) foreach (var ua in m.actionsAsset) _uiActions.Add(ua);
            var on = InputSystem.ListEnabledActions();
            foreach (var a in on)
            {
                if (a == null || _uiActions.Contains(a) || (a.actionMap != null && a.actionMap.name == "UI")) continue;
                a.Disable();
                if (!_paused.Contains(a)) _paused.Add(a);
            }
        }

        private void RestoreInput()
        {
            foreach (var a in _paused) if (a != null) { try { a.Enable(); } catch { } }
            _paused.Clear();
        }

        private void SetPicking(VisualElement e, bool on)
        {
            if (!on)
            {
                _pickSaved.Clear();
                e.Query<VisualElement>().ForEach(v => { _pickSaved[v] = v.pickingMode; v.pickingMode = PickingMode.Ignore; });
            }
            else
            {
                foreach (var kv in _pickSaved) if (kv.Key != null) kv.Key.pickingMode = kv.Value;
                _pickSaved.Clear();
            }
        }

        /// <summary>게임이 마우스를 잠그거나 숨겨도 킷이 보이는 동안은 풀어 둔다 (게임이 다시 잠가도 풀리게 매 프레임 부른다).</summary>
        private void FreeCursor()
        {
            if (!_cursorSaved) { _cursorSaved = true; _savedLock = UnityEngine.Cursor.lockState; _savedVisible = UnityEngine.Cursor.visible; }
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

        private static bool IsF10Pressed() => Keyboard.current != null && Keyboard.current.f10Key.wasPressedThisFrame;
        #endregion
    }
}
#endif
