using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Client
{
    /// <summary>
    /// 작업실 미리보기 칸에 실제 전투 화면을 그린다 (2026/11/30).
    ///  · 메인 카메라(Camera.main) → 화면 크기 렌더 텍스처 (칸에는 비율을 지켜 줄여 넣는다)
    ///  · 게임 화면 정보(체력 · 결투자 바 · 배너 · 콤보 · 대쉬 행 = BattleStageView)와 IMGUI 표시(박 점 · 궁극기 · 신호 · 번쩍임)도
    ///    각자 텍스처(PanelTarget · GuiTarget)에 받아 카메라 그림 위에 겹친다. 둘 다 따로 켜고 끈다.
    ///    이 어셈블리는 메인을 볼 수 없으므로, 텍스처를 메인 통로(InGame.Battle.ToolScreenTarget)에 넣는 일은 작업 오버레이(DevOverlay)가 한다
    /// 칸이 보이는 동안만 카메라 · 통로를 빌리고, 킷을 숨기거나 닫으면 Release() 로 게임 화면에 돌려준다.
    /// 킷 카메라에는 MainCamera 태그를 붙이지 않으므로 Camera.main 은 늘 게임 카메라다
    /// </summary>
    public sealed class RealGameView
    {
        const string PrefPanel = "mori.kit.realview.panel";
        const string PrefGui = "mori.kit.realview.gui";
        static readonly Color Back = new Color(0.02f, 0.024f, 0.04f, 1f);

        /// <summary>칸에 까는 바탕 (카메라 그림 · 화면 정보 · 표시 그림이 겹쳐 들어 있다)</summary>
        public readonly VisualElement Image;
        readonly VisualElement camLayer, panelLayer, guiLayer;
        RenderTexture camRt, panelRt, guiRt;
        Camera cam;
        //카메라를 빌린 동안 화면(Display 1)을 대신 지우는 빈 카메라. 없으면 게임 창에 "No cameras rendering" 이 뜬다
        Camera backdrop;
        bool borrowed;

        /// <summary>게임 화면 판(BattleStageView)이 그릴 텍스처. 빌리지 않았으면 null</summary>
        public RenderTexture PanelTarget => borrowed ? panelRt : null;
        /// <summary>게임 IMGUI 표시가 그릴 텍스처. 빌리지 않았으면 null</summary>
        public RenderTexture GuiTarget => borrowed ? guiRt : null;

        /// <summary>실제 전투 화면이 그려진 자리 (화면 픽셀, 왼쪽 위 기준). 작업 오버레이가 판정 그림을 이 자리로 옮긴다. 빌리지 않았으면 빈 칸</summary>
        public Rect ShownRect => borrowed ? shownRect : default;
        Rect shownRect;

        /// <summary>게임 화면 정보(체력 · 결투자 바 · 배너 · 콤보 · 대쉬 행) 보이기</summary>
        public bool ShowPanel { get; private set; }
        /// <summary>게임 IMGUI 표시(박 점 · 궁극기 · 신호 원 · 글자 · 번쩍임) 보이기</summary>
        public bool ShowGui { get; private set; }

        public RealGameView()
        {
            Image = Fill(new VisualElement { name = "real-game-view" });
            Image.style.backgroundColor = Back;
            camLayer = Fill(new VisualElement()); Image.Add(camLayer);
            panelLayer = Fill(new VisualElement()); Image.Add(panelLayer);
            guiLayer = Fill(new VisualElement()); Image.Add(guiLayer);
            ShowPanel = PlayerPrefs.GetInt(PrefPanel, 1) == 1;
            ShowGui = PlayerPrefs.GetInt(PrefGui, 1) == 1;
            ApplyShow();
        }

        static VisualElement Fill(VisualElement e)
        {
            e.pickingMode = PickingMode.Ignore;
            e.style.position = Position.Absolute;
            e.style.left = 0; e.style.top = 0; e.style.right = 0; e.style.bottom = 0;
            //화면 비율 그대로 칸에 맞춰 줄인다 (남는 곳은 바탕색)
            e.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Contain);
            return e;
        }

        public void SetShowPanel(bool on) { ShowPanel = on; PlayerPrefs.SetInt(PrefPanel, on ? 1 : 0); ApplyShow(); }
        public void SetShowGui(bool on) { ShowGui = on; PlayerPrefs.SetInt(PrefGui, on ? 1 : 0); ApplyShow(); }

        void ApplyShow()
        {
            panelLayer.style.display = ShowPanel ? DisplayStyle.Flex : DisplayStyle.None;
            guiLayer.style.display = ShowGui ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>매 프레임: 화면 크기 텍스처로 메인 카메라와 게임 화면 정보를 받는다</summary>
        public void Tick(VisualElement host)
        {
            var current = Camera.main;
            if (current != cam)
            {
                Release();
                cam = current;
            }
            if (cam == null || host == null || host.panel == null) return;
            int width = Mathf.Clamp(Screen.width, 16, 8192);
            int height = Mathf.Clamp(Screen.height, 16, 8192);
            if (camRt == null || camRt.width != width || camRt.height != height)
            {
                if (cam.targetTexture == camRt) cam.targetTexture = null;
                DestroyTextures();
                camRt = Make(width, height, 24, "Mori Kit Real Game View");
                panelRt = Make(width, height, 24, "Mori Kit Real Game UI");
                guiRt = Make(width, height, 0, "Mori Kit Real Game GUI");
                camLayer.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(camRt));
                panelLayer.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(panelRt));
                guiLayer.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(guiRt));
            }
            if (cam.targetTexture != camRt) cam.targetTexture = camRt;
            //게임 화면 정보는 늘 텍스처로 받아 두고(오버레이가 통로에 넣는다), 켜고 끄기는 칸의 겹 보이기로 한다
            borrowed = true;
            //칸 안에서 화면 비율대로 줄여 넣은 자리 (배경 Contain 과 같은 계산)
            var bound = host.worldBound;
            float panelWidth = host.panel.visualTree.layout.width;
            float toScreen = panelWidth > 1f ? Screen.width / panelWidth : 1f;
            var box = new Rect(bound.x * toScreen, bound.y * toScreen, bound.width * toScreen, bound.height * toScreen);
            float fit = Mathf.Min(box.width / width, box.height / height);
            float w = width * fit, h = height * fit;
            shownRect = new Rect(box.x + (box.width - w) * 0.5f, box.y + (box.height - h) * 0.5f, w, h);
            ShowBackdrop(true);
        }

        static RenderTexture Make(int width, int height, int depth, string name)
        {
            var rt = new RenderTexture(width, height, depth, RenderTextureFormat.ARGB32) { name = name };
            rt.Create();
            return rt;
        }

        void ShowBackdrop(bool on)
        {
            if (!on)
            {
                if (backdrop != null) backdrop.enabled = false;
                return;
            }
            if (backdrop == null)
            {
                var go = new GameObject("Mori Kit Screen Backdrop") { hideFlags = HideFlags.HideAndDontSave };
                Object.DontDestroyOnLoad(go);
                backdrop = go.AddComponent<Camera>();
                backdrop.cullingMask = 0;
                backdrop.clearFlags = CameraClearFlags.SolidColor;
                backdrop.backgroundColor = Back;
                backdrop.depth = -100f;
                backdrop.orthographic = true;
                backdrop.useOcclusionCulling = false;
            }
            if (!backdrop.enabled) backdrop.enabled = true;
        }

        /// <summary>메인 카메라 · 게임 화면 정보를 게임 화면으로 돌려준다</summary>
        public void Release()
        {
            if (cam != null && camRt != null && cam.targetTexture == camRt)
            {
                cam.targetTexture = null;
                cam.ResetAspect();
            }
            cam = null;
            borrowed = false;
            ShowBackdrop(false);
        }

        void DestroyTextures()
        {
            Kill(ref camRt); Kill(ref panelRt); Kill(ref guiRt);
        }

        static void Kill(ref RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            Object.Destroy(rt);
            rt = null;
        }
    }
}
