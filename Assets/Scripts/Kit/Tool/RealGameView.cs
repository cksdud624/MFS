#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    /// <summary>
    /// 작업실 미리보기 칸에 실제 전투 화면을 그린다.
    ///  · 메인 카메라(Camera.main) → 화면 크기 렌더 텍스처 (칸에는 비율을 지켜 줄여 넣는다)
    ///  · 게임 화면 정보(체력, 결투자 바, 배너, 콤보, 대쉬 행 = BattleStageView)와 IMGUI 표시(박 점, 궁극기, 신호, 번쩍임)도
    ///    각자 텍스처(PanelTarget, GuiTarget)에 받아 카메라 그림 위에 겹친다. 둘 다 따로 켜고 끈다.
    ///    텍스처를 메인 통로(InGame.Battle.BattleToolLink)에 넣는 일은 작업 오버레이(Kit.Overlay.DevOverlay)가 맡는다
    /// 칸이 보이는 동안만 카메라와 통로를 빌리고, 킷을 숨기거나 닫으면 Release()로 게임 화면에 돌려준다.
    /// 킷 카메라에는 MainCamera 태그를 붙이지 않으므로 Camera.main은 늘 게임 카메라다
    /// </summary>
    public sealed class RealGameView
    {
        #region Fields
        private const string PrefPanel = "mori.kit.realview.panel";
        private const string PrefGui = "mori.kit.realview.gui";
        //렌더 텍스처 한 변의 최소, 최대 픽셀
        private const int MinTextureSize = 16;
        private const int MaxTextureSize = 8192;
        //화면을 대신 지우는 빈 카메라의 깊이. 다른 카메라보다 먼저 그려서 게임 카메라를 가리지 않는다
        private const float BackdropDepth = -100f;
        //게임 창 크기를 모를 때 쓰는 비율 (폭 ÷ 높이)
        private const float FallbackAspect = 16f / 9f;
        //칸과 화면의 남는 곳에 까는 바탕색
        private static readonly Color Back = new(0.02f, 0.024f, 0.04f, 1f);

        /// <summary>칸에 까는 바탕 (카메라 그림, 화면 정보, 표시 그림이 겹쳐 들어 있다)</summary>
        public readonly VisualElement Image;
        //카메라 그림을 까는 겹
        private readonly VisualElement _camLayer;
        //게임 화면 정보를 까는 겹
        private readonly VisualElement _panelLayer;
        //IMGUI 표시를 까는 겹
        private readonly VisualElement _guiLayer;
        //메인 카메라가 그리는 텍스처
        private RenderTexture _camRt;
        //게임 화면 정보가 그리는 텍스처
        private RenderTexture _panelRt;
        //IMGUI 표시가 그리는 텍스처
        private RenderTexture _guiRt;
        //빌려 쓰는 메인 카메라
        private Camera _cam;
        //카메라를 빌린 동안 화면(Display 1)을 대신 지우는 빈 카메라. 없으면 게임 창에 "No cameras rendering"이 뜬다
        private Camera _backdrop;
        //카메라와 통로를 빌리고 있는지
        private bool _borrowed;
        //실제 전투 화면이 그려진 자리 (화면 픽셀, 왼쪽 위 기준)
        private Rect _shownRect;

        /// <summary>게임 화면 판(BattleStageView)이 그릴 텍스처. 빌리지 않았으면 null</summary>
        public RenderTexture PanelTarget => _borrowed ? _panelRt : null;
        /// <summary>게임 IMGUI 표시가 그릴 텍스처. 빌리지 않았으면 null</summary>
        public RenderTexture GuiTarget => _borrowed ? _guiRt : null;
        /// <summary>실제 전투 화면이 그려진 자리 (화면 픽셀, 왼쪽 위 기준). 작업 오버레이가 판정 그림을 이 자리로 옮긴다. 빌리지 않았으면 빈 칸</summary>
        public Rect ShownRect => _borrowed ? _shownRect : default;

        /// <summary>게임 화면 정보(체력, 결투자 바, 배너, 콤보, 대쉬 행) 보이기</summary>
        public bool ShowPanel { get; private set; }
        /// <summary>게임 IMGUI 표시(박 점, 궁극기, 신호 원, 글자, 번쩍임) 보이기</summary>
        public bool ShowGui { get; private set; }
        /// <summary>
        /// 화면 비율 시험에 쓰는 비율(폭 ÷ 높이)이다. 0이면 실제 게임 창 비율로 그린다. 미리보기 칸과 F4에서만 바뀌고 게임 창은 그대로다.
        /// 카메라 비율도 같이 바뀌어서 그 비율의 모니터에서처럼 보인다.
        /// </summary>
        public static float TestAspect { get; set; }
        /// <summary>지금 칸에 그리는 비율 (폭 ÷ 높이)</summary>
        public static float ShownAspect => TestAspect > 0f ? TestAspect : Screen.height > 0 ? (float)Screen.width / Screen.height : FallbackAspect;
        #endregion

        #region Init
        public RealGameView()
        {
            Image = Fill(new VisualElement { name = "real-game-view" });
            Image.style.backgroundColor = Back;
            _camLayer = Fill(new VisualElement()); Image.Add(_camLayer);
            _panelLayer = Fill(new VisualElement()); Image.Add(_panelLayer);
            _guiLayer = Fill(new VisualElement()); Image.Add(_guiLayer);
            ShowPanel = PlayerPrefs.GetInt(PrefPanel, 1) == 1;
            ShowGui = PlayerPrefs.GetInt(PrefGui, 1) == 1;
            ApplyShow();
        }
        #endregion

        #region Public
        public void SetShowPanel(bool on) { ShowPanel = on; PlayerPrefs.SetInt(PrefPanel, on ? 1 : 0); ApplyShow(); }
        public void SetShowGui(bool on) { ShowGui = on; PlayerPrefs.SetInt(PrefGui, on ? 1 : 0); ApplyShow(); }

        /// <summary>매 프레임: 화면 크기 텍스처로 메인 카메라와 게임 화면 정보를 받는다</summary>
        public void Tick(VisualElement host)
        {
            var current = Camera.main;
            if (current != _cam)
            {
                Release();
                _cam = current;
            }
            if (_cam == null || host == null || host.panel == null) return;
            int width = Mathf.Clamp(Screen.width, MinTextureSize, MaxTextureSize);
            int height = TestAspect > 0f ? Mathf.Clamp(Mathf.RoundToInt(width / TestAspect), MinTextureSize, MaxTextureSize) : Mathf.Clamp(Screen.height, MinTextureSize, MaxTextureSize);
            if (_camRt == null || _camRt.width != width || _camRt.height != height)
            {
                if (_cam.targetTexture == _camRt) _cam.targetTexture = null;
                DestroyTextures();
                _camRt = Make(width, height, 24, "Kit Real Game View");
                _panelRt = Make(width, height, 24, "Kit Real Game UI");
                _guiRt = Make(width, height, 0, "Kit Real Game GUI");
                _camLayer.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(_camRt));
                _panelLayer.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(_panelRt));
                _guiLayer.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(_guiRt));
            }
            if (_cam.targetTexture != _camRt) _cam.targetTexture = _camRt;
            //게임 화면 정보는 늘 텍스처로 받아 두고(오버레이가 통로에 넣는다), 켜고 끄기는 칸의 겹 보이기로 한다
            _borrowed = true;
            //칸 안에서 화면 비율대로 줄여 넣은 자리 (배경 Contain과 같은 계산)
            var bound = host.worldBound;
            float panelWidth = host.panel.visualTree.layout.width;
            float toScreen = panelWidth > 1f ? Screen.width / panelWidth : 1f;
            var box = new Rect(bound.x * toScreen, bound.y * toScreen, bound.width * toScreen, bound.height * toScreen);
            float fit = Mathf.Min(box.width / width, box.height / height);
            float w = width * fit, h = height * fit;
            _shownRect = new Rect(box.x + (box.width - w) * 0.5f, box.y + (box.height - h) * 0.5f, w, h);
            ShowBackdrop(true);
        }

        /// <summary>메인 카메라와 게임 화면 정보를 게임 화면으로 돌려준다</summary>
        public void Release()
        {
            if (_cam != null && _camRt != null && _cam.targetTexture == _camRt)
            {
                _cam.targetTexture = null;
                _cam.ResetAspect();
            }
            _cam = null;
            _borrowed = false;
            ShowBackdrop(false);
        }
        #endregion

        #region Private
        private static VisualElement Fill(VisualElement e)
        {
            e.pickingMode = PickingMode.Ignore;
            e.style.position = Position.Absolute;
            e.style.left = 0; e.style.top = 0; e.style.right = 0; e.style.bottom = 0;
            //화면 비율 그대로 칸에 맞춰 줄인다 (남는 곳은 바탕색)
            e.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            return e;
        }

        private void ApplyShow()
        {
            _panelLayer.style.display = ShowPanel ? DisplayStyle.Flex : DisplayStyle.None;
            _guiLayer.style.display = ShowGui ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private static RenderTexture Make(int width, int height, int depth, string name)
        {
            var rt = new RenderTexture(width, height, depth, RenderTextureFormat.ARGB32) { name = name };
            rt.Create();
            return rt;
        }

        private void ShowBackdrop(bool on)
        {
            if (!on)
            {
                if (_backdrop != null) _backdrop.enabled = false;
                return;
            }
            if (_backdrop == null)
            {
                var go = new GameObject("Kit Screen Backdrop") { hideFlags = HideFlags.HideAndDontSave };
                Object.DontDestroyOnLoad(go);
                _backdrop = go.AddComponent<Camera>();
                _backdrop.cullingMask = 0;
                _backdrop.clearFlags = CameraClearFlags.SolidColor;
                _backdrop.backgroundColor = Back;
                _backdrop.depth = BackdropDepth;
                _backdrop.orthographic = true;
                _backdrop.useOcclusionCulling = false;
            }
            if (!_backdrop.enabled) _backdrop.enabled = true;
        }

        private void DestroyTextures()
        {
            Kill(ref _camRt); Kill(ref _panelRt); Kill(ref _guiRt);
        }

        private static void Kill(ref RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            Object.Destroy(rt);
            rt = null;
        }
        #endregion
    }
}
#endif
