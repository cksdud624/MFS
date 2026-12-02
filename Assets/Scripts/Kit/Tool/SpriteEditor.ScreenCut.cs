#if UNITY_EDITOR
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    //SpriteEditor의 화면 연출(cut-) 그림: 캔버스 규칙과 화면 비율 가이드 (2026/12/02 이식)
    public sealed partial class SpriteEditor
    {
        #region Fields
        //화면 연출 그림 이름 앞말. 캔버스 = 110F(16:9 화면 1920×1080 + 둘레 10%)
        private const string CutPrefix = "cut-";
        private const int CutW = 2112, CutH = 1188;
        //화면 연출 새 그림의 초당 프레임
        private const int CutFps = 12;
        //캔버스(110F)와 화면(100F)의 비율
        private const float CutCanvasOverFrame = 1.1f;
        //가이드 센터 마크 반 길이(px)
        private const float CutCenterMark = 14f;
        private const string PrefCutGuide = "mori.editor.cutGuide";

        //화면 비율 가이드를 그릴지 (기억함)
        private bool _cutGuide = PlayerPrefs.GetInt(PrefCutGuide, 1) == 1;
        //보기 메뉴의 ‘화면 가이드’
        private Button _cutGuideBtn;

        /// <summary>컷마다 몇 장(코마) 동안 보일지 — 화면 연출 미리보기가 쓴다</summary>
        public int[] FrameHolds => _frames.Select(f => Mathf.Max(1, f.Dur)).ToArray();
        #endregion

        #region Private
        private static bool IsCutKey(string k) => k != null && k.StartsWith(CutPrefix);

        private void ToggleCutGuide()
        {
            _cutGuide = !_cutGuide;
            PlayerPrefs.SetInt(PrefCutGuide, _cutGuide ? 1 : 0);
            _overlay?.MarkDirtyRepaint();
            Refresh();
        }

        /// <summary>
        /// 캔버스(110F) 안에: 100F 16:9 화면(흰) · 16:10 좌우 잘림(하늘) · 21:9 위아래 잘림(주황) · 센터 마크.
        /// 100F = 캔버스 ÷ 1.1 (가운데). 캔버스 크기를 바꿔도 같은 비율로 그린다. 안전 영역 칠은 그리는 데 방해돼서 그리지 않는다 — 16:10 · 21:9 선이 겹치는 안쪽이 안전 영역이다
        /// </summary>
        private void DrawCutGuide(Painter2D p, float cw, float ch)
        {
            float fw = cw / CutCanvasOverFrame, fh = fw * 9f / 16f;
            if (fh > ch / CutCanvasOverFrame + 0.5f) { fh = ch / CutCanvasOverFrame; fw = fh * 16f / 9f; }
            float cx = cw / 2, cy = ch / 2;
            void Box(float w, float h, Color c, float lw)
            {
                p.strokeColor = c; p.lineWidth = lw;
                p.BeginPath(); RectPath(p, cx - w / 2, cy - h / 2, w, h); p.Stroke();
            }
            Box(fh * 16f / 10f, fh, new Color(0.45f, 0.82f, 1f, 0.8f), 1.5f);        //16:10
            Box(fw, fw * 9f / 21f, new Color(1f, 0.62f, 0.25f, 0.8f), 1.5f);         //21:9
            Box(fw, fh, new Color(1f, 1f, 1f, 0.9f), 2.5f);                          //100F 16:9
            p.strokeColor = new Color(1f, 1f, 1f, 0.85f); p.lineWidth = 1.5f;
            p.BeginPath(); p.MoveTo(new Vector2(cx - CutCenterMark, cy)); p.LineTo(new Vector2(cx + CutCenterMark, cy)); p.Stroke();
            p.BeginPath(); p.MoveTo(new Vector2(cx, cy - CutCenterMark)); p.LineTo(new Vector2(cx, cy + CutCenterMark)); p.Stroke();
        }
        #endregion
    }
}
#endif
