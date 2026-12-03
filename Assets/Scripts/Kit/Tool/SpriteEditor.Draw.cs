#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Kit.Core.Art;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    //SpriteEditor의 그리기: 캔버스의 마우스 입력과 그림 도구
    public sealed partial class SpriteEditor
    {
        #region Event Handlers
        private void HandlePointerDown(PointerDownEvent e)
        {
            Root.Focus();
            //Ctrl + Space를 누른 채 끌면 확대하고 축소한다
            if (e.button == 0 && _spaceHeld && (e.ctrlKey || e.commandKey))
            {
                _zoomDragging = true; _spaceUsed = true;
                _zoomDragAt = ViewLocal(e.position); _zoomDragX = e.position.x; _zoomDragStart = _zoom;
                _view.CapturePointer(e.pointerId); e.StopPropagation(); return;
            }
            if (e.button == 1 || e.button == 2 || _tool == Tool.Hand || _spaceHeld)
            {
                _panning = true; _spaceUsed = true; _panStart = _pan; _panMouse = (Vector2)e.position;
                _view.CapturePointer(e.pointerId); e.StopPropagation(); return;
            }
            if (e.button != 0 || _frames.Count == 0 || _rows.Count == 0) return;
            var vl = ViewLocal(e.position);
            var p = PxAt(vl);
            var pf = PxAtF(vl);
            //옮기는 중이면 어느 도구든 끌어서 옮김
            if (_transform != null) { TransformDown(e, pf); e.StopPropagation(); return; }
            if (IsSelTool(_tool)) { SelDown(e, pf, p); e.StopPropagation(); return; }
            bool Mod(string m) => m == "Alt" ? e.altKey : m == "Ctrl" ? (e.ctrlKey || e.commandKey) : e.shiftKey;
            if (Mod(_selMod)) { SelectLayerAt(p); e.StopPropagation(); return; }
            if (_tool == Tool.Picker || Mod(_pickMod)) { _picking = true; _view.CapturePointer(e.pointerId); Pick(p); e.StopPropagation(); return; }
            if (!CanEdit()) return;
            if (CurRow.Locked) { Say("잠긴 레이어예요 — 레이어 속성에서 잠금을 풀어 주세요."); return; }
            if (_play) { _play = false; Refresh(); }
            if (_tool == Tool.LassoFill || _tool == Tool.LassoErase)
            {
                if (_tool == Tool.LassoErase && CurCel == null) { Say("지울 그림이 없는 칸이에요."); return; }
                if (CurCel == null) { SnapStruct(); CurFrame.Cels[_rowIndex] = NewCel(); RebuildTimeline(); }
                else SnapPixels(CurCel);
                _strokeCel = CurCel;
                _strokeTiles.Clear();
                _lassoDraw = true;
                _lasso.Clear(); _lasso.Add(pf);
                _view.CapturePointer(e.pointerId);
                _overlay.MarkDirtyRepaint();
                e.StopPropagation(); return;
            }
            _downPx = _lastPx = p;
            //빈 칸이면 새 그림을 만들고 그린다
            if (CurCel == null) { SnapStruct(); CurFrame.Cels[_rowIndex] = NewCel(); RebuildTimeline(); }
            else SnapPixels(CurCel);
            _strokeCel = CurCel;
            _strokeTiles.Clear();
            _drawing = true;
            _view.CapturePointer(e.pointerId);
            //펜과 지우개는 이때부터 펜 위치를 촘촘히 받는다
            if (_tool == Tool.Pen || _tool == Tool.Eraser) { Stamp(p); Flush(); PenBegin(pf); }
            else if (_tool == Tool.Blend) { BlendAt(p); Flush(); }
            else if (_tool == Tool.Fill) { Fill(p); _drawing = false; _view.ReleasePointer(e.pointerId); EndStroke(); }
            _dirty = true;
            RefreshTitle();
            e.StopPropagation();
        }

        private void HandlePointerMove(PointerMoveEvent e)
        {
            if (_zoomDragging) { ZoomDragTo(e.position.x); return; }
            if (_panning) { _pan = _panStart + ((Vector2)e.position - _panMouse); Layout(); return; }
            var vl = ViewLocal(e.position);
            var p = PxAt(vl);
            _hoverPx = p;
            if (_picking) Pick(p);
            _hoverF = PxAtF(vl);
            if (_moving && _transform != null) TransformDrag(_hoverF, e.shiftKey, e.altKey);
            if (_selecting) SelMove(_hoverF, p);
            if (_lassoDraw && (_lasso.Count == 0 || (_hoverF - _lasso[_lasso.Count - 1]).magnitude >= 0.5f)) _lasso.Add(_hoverF);
            if (_poly != null) _overlay.MarkDirtyRepaint();
            if (_drawing && (_tool == Tool.Pen || _tool == Tool.Eraser))
            {
                //마지막 위치와 곧은 줄로 이으면 빠른 획이 꺾이므로, 이 화면 사이에 펜이 지난 위치를 모두 잇는다
                PenStrokeTo(_hoverF);
                _lastPx = p;            //다시 합치기는 Tick 에서 한 화면에 한 번
            }
            else if (_drawing && _tool == Tool.Blend)
            {
                if (p != _lastPx) foreach (var q in LinePts(_lastPx, p)) BlendAt(q);
                _lastPx = p;
            }
            else if (_drawing) _lastPx = p;
            _overlay.MarkDirtyRepaint();
            _info.text = $"{p.x}, {p.y}  ·  {_canvasW}×{_canvasH}  ·  확대 {ZoomText}  ·  굵기 {_brush}  ·  {(CurRow != null ? CurRow.Name : "")}{(_transform != null ? "  ·  변형 중" : _sel != null ? $"  ·  선택 {_selR - _selL}×{_selB - _selT}" : "")}";
        }

        private void HandlePointerUp(PointerUpEvent e)
        {
            if (_zoomDragging) { _zoomDragging = false; _view.ReleasePointer(e.pointerId); return; }
            if (_panning) { _panning = false; _view.ReleasePointer(e.pointerId); return; }
            if (_picking) { _picking = false; _view.ReleasePointer(e.pointerId); return; }
            if (_moving) { TransformUp(); _view.ReleasePointer(e.pointerId); return; }
            if (_selecting) { SelUp(e); return; }
            if (_lassoDraw) { _lassoDraw = false; _view.ReleasePointer(e.pointerId); LassoPaint(); return; }
            if (!_drawing) return;
            _drawing = false;
            _view.ReleasePointer(e.pointerId);
            var p = PxAt(ViewLocal(e.position));
            if (_tool == Tool.Pen || _tool == Tool.Eraser) { PenStrokeTo(PxAtF(ViewLocal(e.position))); PenEnd(); }
            if (_tool == Tool.Line) foreach (var q in LinePts(_downPx, p)) Stamp(q);
            else if (_tool == Tool.Rect) RectPx(_downPx, p, e.shiftKey);
            EndStroke();
            _overlay.MarkDirtyRepaint();
        }
        #endregion

        #region Private - Tool
        private void SetTool(Tool t)
        {
            if (_transform != null) CommitTransform();
            if (!IsSelTool(t)) _poly = null;
            _tool = t;
            Refresh();
        }

        /// <summary>도구 줄에서 위 · 아래로 옮겨 고르기(S 아래 · D 위).</summary>
        private void StepTool(int d)
        {
            int i = Array.IndexOf(ToolOrder, _tool);
            SetTool(ToolOrder[(i + d + ToolOrder.Length) % ToolOrder.Length]);
        }

        /// <summary>화면 좌표 → 캔버스 칸(view) 기준 좌표. e.localPosition 은 누른 자식 요소 · 잡은 요소 기준일 수 있어 언제나 이걸로.</summary>
        private Vector2 ViewLocal(Vector3 worldPos) => _view.WorldToLocal((Vector2)worldPos);

        private Vector2Int PxAt(Vector2 viewLocal)
        {
            var o = Origin();
            return new Vector2Int(Mathf.FloorToInt((viewLocal.x - o.x) / _zoom), Mathf.FloorToInt((viewLocal.y - o.y) / _zoom));
        }

        private Vector2 PxAtF(Vector2 viewLocal) { var o = Origin(); return new Vector2((viewLocal.x - o.x) / _zoom, (viewLocal.y - o.y) / _zoom); }
        #endregion

        #region Private - Stroke
        /// <summary>올가미 칠하기 · 지우기: 끌어서 그린 모양 안을 지금 색(지우기면 투명)으로. 선택이 있으면 그 안에만, 좌우 대칭도 따름.</summary>
        private void LassoPaint()
        {
            if (_lasso.Count >= 3 && _strokeCel != null)
            {
                var m = PolyMask(_lasso);
                var c = _tool == Tool.LassoErase ? new Color32(0, 0, 0, 0) : _colors.Current;
                for (int y = 0; y < _canvasH; y++)
                    for (int x = 0; x < _canvasW; x++)
                    {
                        if (!m[y * _canvasW + x]) continue;
                        Put(x, y, c);
                        if (_mirror) Put(_canvasW - 1 - x, y, c);
                    }
                _dirty = true;
                RefreshTitle();
            }
            _lasso.Clear();
            EndStroke();
            _overlay.MarkDirtyRepaint();
        }

        /// <summary>획 끝: 바로 올리고, 다 지워진 조각은 버림.</summary>
        private void EndStroke()
        {
            Flush();
            _strokeCel?.Img.Trim(_strokeTiles);
            _strokeTiles.Clear();
        }

        private void Put(int x, int y, Color32 c)
        {
            var cel = _strokeCel;
            if (cel == null || x < 0 || y < 0 || x >= _canvasW || y >= _canvasH) return;
            if (_sel != null && !_sel[y * _canvasW + x]) return;          //선택이 있으면 그 안에만
            Touch(cel, cel.Img.Set(x, y, c.r, c.g, c.b, c.a));
        }

        private void Stamp(Vector2Int p)
        {
            var c = _tool == Tool.Eraser ? new Color32(0, 0, 0, 0) : _colors.Current;
            int r0 = -(_brush - 1) / 2, r1 = _brush / 2;
            for (int dy = r0; dy <= r1; dy++)
                for (int dx = r0; dx <= r1; dx++)
                {
                    Put(p.x + dx, p.y + dy, c);
                    if (_mirror) Put(_canvasW - 1 - (p.x + dx), p.y + dy, c);
                }
        }

        private void RectPx(Vector2Int a, Vector2Int b, bool fill)
        {
            int x0 = Math.Min(a.x, b.x), x1 = Math.Max(a.x, b.x), y0 = Math.Min(a.y, b.y), y1 = Math.Max(a.y, b.y);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (fill || x == x0 || x == x1 || y == y0 || y == y1) Stamp(new Vector2Int(x, y));
        }

        private static IEnumerable<Vector2Int> LinePts(Vector2Int a, Vector2Int b)
        {
            int x = a.x, y = a.y, dx = Math.Abs(b.x - a.x), dy = -Math.Abs(b.y - a.y), sx = a.x < b.x ? 1 : -1, sy = a.y < b.y ? 1 : -1, err = dx + dy;
            for (int guard = 0; guard < 8192; guard++)
            {
                yield return new Vector2Int(x, y);
                if (x == b.x && y == b.y) yield break;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x += sx; }
                if (e2 <= dx) { err += dx; y += sy; }
            }
        }

        private void Fill(Vector2Int p)
        {
            var cel = _strokeCel;
            if (cel == null || p.x < 0 || p.y < 0 || p.x >= _canvasW || p.y >= _canvasH) return;
            var im = cel.Img;
            im.Get(p.x, p.y, out byte fr, out byte fg, out byte fb, out byte fa);
            var to = _colors.Current;
            if (fr == to.r && fg == to.g && fb == to.b && fa == to.a) return;
            var st = new Stack<int>();
            st.Push(p.y * _canvasW + p.x);
            var seen = new bool[_canvasW * _canvasH];
            while (st.Count > 0)
            {
                int k = st.Pop();
                if (seen[k]) continue;
                seen[k] = true;
                int x = k % _canvasW, y = k / _canvasW;
                if (!InSel(x, y)) continue;
                im.Get(x, y, out byte cr, out byte cg, out byte cb, out byte ca);
                if (cr != fr || cg != fg || cb != fb || ca != fa) continue;
                Put(x, y, to);
                if (x > 0) st.Push(k - 1); if (x < _canvasW - 1) st.Push(k + 1); if (y > 0) st.Push(k - _canvasW); if (y < _canvasH - 1) st.Push(k + _canvasW);
            }
        }

        /// <summary>Ctrl+클릭: 그 자리에 보이는 픽셀이 있는 맨 위 레이어(지금 프레임)로 이동.</summary>
        private void SelectLayerAt(Vector2Int p)
        {
            if (p.x < 0 || p.y < 0 || p.x >= _canvasW || p.y >= _canvasH || _frames.Count == 0) return;
            for (int r = _rows.Count - 1; r >= 0; r--)
            {
                var c = CurFrame.Cels[r];
                if (!_rows[r].Visible || _rows[r].Opacity <= 0 || c == null || c.Img.Alpha(p.x, p.y) == 0) continue;
                _rowIndex = r;
                Refresh();
                Say($"레이어 ‘{_rows[r].Name}’ 로 이동");
                return;
            }
            Say("여기에는 그려진 레이어가 없어요.");
        }

        private void Pick(Vector2Int p)
        {
            if (p.x < 0 || p.y < 0 || p.x >= _canvasW || p.y >= _canvasH || _frames.Count == 0) return;
            var c = ComposedAt(p.x, p.y);
            if (c.a == 0) { Say("투명한 곳이에요 — 지우려면 지우개(E)나 색 패널의 ‘투명’ 칩."); return; }
            _colors.SetMain(c);
        }
        #endregion

        #region Private - Tone
        private void ToneUi()
        {
            if (_toneModeBtn == null) return;
            int md = ToneMix.Mode;
            _toneModeBtn.text = md == 0 ? "방식: 중간색" : md == 1 ? "방식: 디더" : "방식: 명도";
            _toneAmtBtn.text = md == 0 ? $"단계 {ToneMix.Steps}" : md == 1 ? $"농도 {ToneMix.Dither}%" : $"명도 {ToneMix.LumLevels}단계";
            _toneHueBtn.text = md == 2 ? (ToneMix.LumDither ? "단계 디더 켬" : "단계 디더 끔") : ToneMix.HueShift > 0 ? "색조 이동 켬" : "색조 이동 끔";
            _toneSnapBtn.text = md == 2 ? (ToneMix.LumChroma ? "채도 살리기 켬" : "채도 살리기 끔") : ToneMix.Snap ? "팔레트 맞춤 켬" : "팔레트 맞춤 끔";
            _colors?.SetRampHue(ToneMix.HueShift);
        }

        /// <summary>
        /// 톤 잇기 한 번: 브러시 둘레에서 가장 많은 두 색(A · B)을 찾아, 브러시 안의 A · B 픽셀 중 상대 색과 맞닿은 줄만 바꿈.
        ///  · 중간색: A 쪽 ⌈n/2⌉ 줄 · B 쪽 ⌊n/2⌋ 줄에 A → B 중간색 n 개를 계단으로(가까울수록 상대 색에 가깝게)
        ///  · 디더: 맞닿은 첫 줄을 체커 · 바이어 무늬로 상대 색과 섞음
        /// 안쪽(한 색만 있는 곳)은 그대로라 번지지 않는다. 투명은 셈에서 뺌.
        /// </summary>
        private void BlendAt(Vector2Int p)
        {
            var cel = _strokeCel;
            if (cel == null) return;
            var im = cel.Img;
            int bs = Math.Max(1, _brush), n = ToneMix.Steps;
            bool lum = ToneMix.Mode == 2;
            int lumHalf = Math.Max(1, (bs + 1) / 2);                  //명도 잇기: 경계 양쪽으로 이만큼
            int r0 = -(bs - 1) / 2, r1 = bs / 2;
            int look = Math.Max(bs, 3) + Math.Max(n, lumHalf) + 1;    //색 고르기 · 거리 재기는 브러시보다 넓게
            int lx0 = Math.Max(0, p.x - look), lx1 = Math.Min(_canvasW - 1, p.x + look), ly0 = Math.Max(0, p.y - look), ly1 = Math.Min(_canvasH - 1, p.y + look);
            if (lx0 > lx1 || ly0 > ly1) return;
            int ww = lx1 - lx0 + 1, hh = ly1 - ly0 + 1;
            var px = new Color32[ww * hh];
            var count = new Dictionary<uint, int>();
            for (int y = ly0; y <= ly1; y++)
                for (int x = lx0; x <= lx1; x++)
                {
                    im.Get(x, y, out byte cr, out byte cg, out byte cb, out byte ca);
                    var c = new Color32(cr, cg, cb, ca);
                    px[(y - ly0) * ww + (x - lx0)] = c;
                    if (ca < 8) continue;
                    //브러시 가까운 곳만 셈(먼 색이 끼어들지 않게)
                    if (Math.Abs(x - p.x) > Math.Max(bs, 3) || Math.Abs(y - p.y) > Math.Max(bs, 3)) continue;
                    uint k = ToneKey(c);
                    count[k] = count.TryGetValue(k, out var v) ? v + 1 : 1;
                }
            if (count.Count < 2) return;
            uint ka = 0, kb = 0; int na = -1, nb = -1;
            foreach (var kv in count)
            {
                if (kv.Value > na) { kb = ka; nb = na; ka = kv.Key; na = kv.Value; }
                else if (kv.Value > nb) { kb = kv.Key; nb = kv.Value; }
            }
            Color32 A = ToneCol(ka), B = ToneCol(kb);
            //상대 색까지 거리(체비셰프, 최대 n+1) — 안쪽은 바꾸지 않음
            int Dist(int x, int y, uint other, int max)
            {
                for (int d = 1; d <= max; d++)
                    for (int yy = y - d; yy <= y + d; yy++)
                        for (int xx = x - d; xx <= x + d; xx++)
                        {
                            if (Math.Max(Math.Abs(xx - x), Math.Abs(yy - y)) != d) continue;
                            if (xx < lx0 || xx > lx1 || yy < ly0 || yy > ly1) continue;
                            if (ToneKey(px[(yy - ly0) * ww + (xx - lx0)]) == other) return d;
                        }
                return int.MaxValue;
            }
            int nA = (n + 1) / 2, nB = n / 2;
            List<Color32> ramp = null;
            Vector3 labA = ToneMix.ToLab(A), labB = ToneMix.ToLab(B);
            int lv = ToneMix.LumLevels;
            if (ToneMix.Mode == 0)
            {
                ramp = ToneMix.Ramp(A, B, n, ToneMix.HueShift);
                if (ToneMix.Snap) for (int i = 0; i < ramp.Count; i++) ramp[i] = ToneMix.Nearest(ramp[i], _colors.Palette);
            }
            int q = ToneMix.Dither;
            bool Pat(int x, int y) => q == 50 ? ((x + y) & 1) == 0 : q == 25 ? (x % 2 == 0 && y % 2 == 0) : !(x % 2 == 1 && y % 2 == 1);
            var changes = new List<(int x, int y, Color32 c)>();
            for (int dy = r0; dy <= r1; dy++)
                for (int dx = r0; dx <= r1; dx++)
                {
                    int x = p.x + dx, y = p.y + dy;
                    if (x < lx0 || x > lx1 || y < ly0 || y > ly1) continue;
                    uint k = ToneKey(px[(y - ly0) * ww + (x - lx0)]);
                    bool isA = k == ka, isB = k == kb;
                    if (!isA && !isB) continue;
                    if (lum)
                    {
                        //명도 잇기: 경계에서 lumHalf 줄까지 밝기만 S자로 이어 단계로 끊음 — 색조 · 채도는 제 색 그대로
                        int d = Dist(x, y, isA ? kb : ka, lumHalf);
                        if (d == int.MaxValue) continue;
                        float tt = isA ? 0.5f - (d - 0.5f) / (2f * lumHalf) : 0.5f + (d - 0.5f) / (2f * lumHalf);
                        float s = tt * tt * (3 - 2 * tt);
                        float u = s * (lv - 1);
                        int kq = ToneMix.LumDither ? Mathf.FloorToInt(u) + ((u - Mathf.Floor(u)) > ToneMix.Bayer(x, y) ? 1 : 0) : Mathf.RoundToInt(u);
                        kq = Mathf.Clamp(kq, 0, lv - 1);
                        float L = Mathf.Lerp(labA.x, labB.x, kq / (float)(lv - 1));
                        var own = isA ? labA : labB;
                        float cm = ToneMix.LumChroma ? 1f + 0.35f * 4f * s * (1 - s) : 1f;
                        var nc = ToneMix.FromLab(new Vector3(L, own.y * cm, own.z * cm), (isA ? A : B).a);
                        if (ToneKey(nc) != k) changes.Add((x, y, nc));
                    }
                    else if (ramp != null)
                    {
                        int d = Dist(x, y, isA ? kb : ka, isA ? nA : nB);
                        if (d == int.MaxValue) continue;
                        int idx = isA ? nA - d + 1 : nA + d;               //1 ~ n (A 쪽 → B 쪽)
                        if (idx < 1 || idx > n) continue;
                        changes.Add((x, y, ramp[idx - 1]));
                    }
                    else
                    {
                        if (Dist(x, y, isA ? kb : ka, 1) != 1) continue;
                        if (Pat(x, y)) changes.Add((x, y, isA ? B : A));
                    }
                }
            foreach (var (x, y, c) in changes)
            {
                Put(x, y, c);
                if (_mirror) Put(_canvasW - 1 - x, y, c);
            }
        }

        private static uint ToneKey(Color32 c) => ((uint)c.r << 24) | ((uint)c.g << 16) | ((uint)c.b << 8) | c.a;
        private static Color32 ToneCol(uint k) => new Color32((byte)(k >> 24), (byte)(k >> 16), (byte)(k >> 8), (byte)k);
        #endregion
    }
}
#endif
