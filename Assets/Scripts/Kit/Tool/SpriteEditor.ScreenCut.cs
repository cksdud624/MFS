#if UNITY_EDITOR
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    //SpriteEditor의 화면 연출(cut-) 그림. 캔버스 규칙과 화면 비율 가이드를 둔다
    public sealed partial class SpriteEditor
    {
        #region Fields
        //화면 연출 그림 이름 앞말
        private const string CutPrefix = "cut-";
        //화면 연출 캔버스 크기. 110F(16:9 화면 1920×1080 + 둘레 10%)다
        private const int CutW = 2112, CutH = 1188;
        //화면 연출 새 그림의 초당 프레임
        private const int CutFps = 12;
        //캔버스(110F)와 화면(100F)의 비율
        private const float CutCanvasOverFrame = 1.1f;
        //가이드 센터 마크 반 길이(px)
        private const float CutCenterMark = 14f;
        //가이드에 그리는 화면 비율 (높이 ÷ 폭, 폭 ÷ 높이)
        private const float CutGuideFrameHeightOverWidth = 9f / 16f;
        private const float CutGuideFrameWidthOverHeight = 16f / 9f;
        private const float CutGuide1610WidthOverHeight = 16f / 10f;
        private const float CutGuide219HeightOverWidth = 9f / 21f;
        //화면 가이드를 켰는지 기억하는 PlayerPrefs 키
        private const string PrefCutGuide = "mori.editor.cutGuide";

        //화면 비율 가이드를 그릴지 (기억함)
        private bool _cutGuide = PlayerPrefs.GetInt(PrefCutGuide, 1) == 1;
        //보기 메뉴의 ‘화면 가이드’
        private Button _cutGuideBtn;

        /// <summary>컷마다 몇 장(코마) 동안 보일지. 화면 연출 미리보기가 쓴다.</summary>
        public int[] FrameHolds => _frames.Select(f => Mathf.Max(1, f.Dur)).ToArray();
        #endregion

        #region Private
        //화면 연출 그림 이름인지
        private static bool IsCutKey(string k) => k != null && k.StartsWith(CutPrefix);

        //화면 가이드를 켜고 끄고, 고른 것을 기억한다
        private void ToggleCutGuide()
        {
            _cutGuide = !_cutGuide;
            PlayerPrefs.SetInt(PrefCutGuide, _cutGuide ? 1 : 0);
            _overlay?.MarkDirtyRepaint();
            Refresh();
        }

        /// <summary>
        /// 캔버스(110F) 안에 100F 16:9 화면(흰), 16:10에서 좌우가 잘리는 선(하늘), 21:9에서 위아래가 잘리는 선(주황), 센터 마크를 그린다.
        /// 100F는 캔버스 ÷ 1.1을 가운데에 둔 것이고, 캔버스 크기를 바꿔도 같은 비율로 그린다.
        /// 안전 영역은 칠하면 그리는 데 방해돼서 칠하지 않는다. 16:10과 21:9 선이 겹치는 안쪽이 안전 영역이다.
        /// </summary>
        private void DrawCutGuide(Painter2D p, float cw, float ch)
        {
            float fw = cw / CutCanvasOverFrame, fh = fw * CutGuideFrameHeightOverWidth;
            if (fh > ch / CutCanvasOverFrame + 0.5f) { fh = ch / CutCanvasOverFrame; fw = fh * CutGuideFrameWidthOverHeight; }
            float cx = cw / 2, cy = ch / 2;
            void Box(float w, float h, Color c, float lw)
            {
                p.strokeColor = c; p.lineWidth = lw;
                p.BeginPath(); RectPath(p, cx - w / 2, cy - h / 2, w, h); p.Stroke();
            }
            //16:10
            Box(fh * CutGuide1610WidthOverHeight, fh, new Color(0.45f, 0.82f, 1f, 0.8f), 1.5f);
            //21:9
            Box(fw, fw * CutGuide219HeightOverWidth, new Color(1f, 0.62f, 0.25f, 0.8f), 1.5f);
            //100F 16:9
            Box(fw, fh, new Color(1f, 1f, 1f, 0.9f), 2.5f);
            p.strokeColor = new Color(1f, 1f, 1f, 0.85f); p.lineWidth = 1.5f;
            p.BeginPath(); p.MoveTo(new Vector2(cx - CutCenterMark, cy)); p.LineTo(new Vector2(cx + CutCenterMark, cy)); p.Stroke();
            p.BeginPath(); p.MoveTo(new Vector2(cx, cy - CutCenterMark)); p.LineTo(new Vector2(cx, cy + CutCenterMark)); p.Stroke();
        }
        #endregion
    }
}
#endif
