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
    //SpriteEditor의 선택 영역과 복사 · 붙여넣기
    public sealed partial class SpriteEditor
    {
        #region Event Handlers
        private void DrawSel(MeshGenerationContext ctx)
        {
            if (_sel == null || _selSegs.Count == 0) return;
            var p = ctx.painter2D;

            for (int pass = 0; pass < 2; pass++)
            {
                p.strokeColor = pass == 0 ? new Color(0, 0, 0, 0.9f) : new Color(1, 1, 1, 1);
                p.lineWidth = pass == 0 ? 3 : 1;
                p.BeginPath();
                foreach (var (a, b) in _selSegs)
                {
                    var a2 = _transform != null && _transform.Sel != null ? MapTransform(a) : a; var b2 = _transform != null && _transform.Sel != null ? MapTransform(b) : b;
                    p.MoveTo(a2 * _zoom); p.LineTo(b2 * _zoom);
                }
                p.Stroke();
            }
        }
        #endregion

        #region Private - Select
        private static bool IsSelTool(Tool t) => t == Tool.SelRect || t == Tool.Lasso || t == Tool.Poly;

        private void SelDown(PointerDownEvent e, Vector2 pf, Vector2Int p)
        {
            //기본은 더하기(겹쳐 선택)이고 Alt는 빼기다. 꾸밈키 없이 끌지 않고 그냥 누르면 해제한다
            int mode = e.altKey ? 2 : 1;
            _selPlain = !e.altKey && !e.shiftKey;
            if (_tool == Tool.Poly)
            {
                if (_poly == null) { _poly = new List<Vector2> { pf }; _selMode = mode; _selPlain = false; }
                else if (_poly.Count >= 3 && ((pf - _poly[0]).magnitude * _zoom < 10 || e.clickCount >= 2)) ClosePoly();
                else _poly.Add(pf);
                _overlay.MarkDirtyRepaint();
                return;
            }
            _selMode = mode;
            _selecting = true;
            _view.CapturePointer(e.pointerId);
            if (_tool == Tool.SelRect) { _selDragFrom = _selDragTo = p; }
            else { _lasso.Clear(); _lasso.Add(pf); }
            _overlay.MarkDirtyRepaint();
        }

        private void SelMove(Vector2 pf, Vector2Int p)
        {
            if (_tool == Tool.SelRect) _selDragTo = p;
            else if (_lasso.Count == 0 || (pf - _lasso[_lasso.Count - 1]).magnitude >= 0.5f) _lasso.Add(pf);
            _overlay.MarkDirtyRepaint();
        }

        private void SelUp(PointerUpEvent e)
        {
            _selecting = false;
            _view.ReleasePointer(e.pointerId);
            if (_tool == Tool.SelRect)
            {
                //꾸밈키 없이 그냥 누르면 포토샵처럼 해제한다
                if (_selDragFrom == _selDragTo) { if (_selPlain) SetSel(null); _overlay.MarkDirtyRepaint(); return; }
                int x0 = Mathf.Clamp(Math.Min(_selDragFrom.x, _selDragTo.x), 0, _canvasW), x1 = Mathf.Clamp(Math.Max(_selDragFrom.x, _selDragTo.x) + 1, 0, _canvasW);
                int y0 = Mathf.Clamp(Math.Min(_selDragFrom.y, _selDragTo.y), 0, _canvasH), y1 = Mathf.Clamp(Math.Max(_selDragFrom.y, _selDragTo.y) + 1, 0, _canvasH);
                var m = new bool[_canvasW * _canvasH];
                for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) m[y * _canvasW + x] = true;
                Combine(m);
            }
            else
            {
                if (_lasso.Count < 3) { if (_selPlain) SetSel(null); _lasso.Clear(); _overlay.MarkDirtyRepaint(); return; }
                Combine(PolyMask(_lasso));
                _lasso.Clear();
            }
            _overlay.MarkDirtyRepaint();
        }

        private void ClosePoly()
        {
            if (_poly == null) return;
            if (_poly.Count >= 3) Combine(PolyMask(_poly));
            _poly = null;
            _overlay.MarkDirtyRepaint();
        }

        /// <summary>다각형(캔버스 픽셀 좌표) 안의 픽셀 — 픽셀 가운데 기준, 짝홀 규칙.</summary>
        private bool[] PolyMask(List<Vector2> pts)
        {
            var m = new bool[_canvasW * _canvasH];
            float minY = pts.Min(q => q.y), maxY = pts.Max(q => q.y);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(minY), 0, _canvasH), y1 = Mathf.Clamp(Mathf.CeilToInt(maxY) + 1, 0, _canvasH);
            var xs = new List<float>();
            for (int y = y0; y < y1; y++)
            {
                float yc = y + 0.5f;
                xs.Clear();
                for (int i = 0; i < pts.Count; i++)
                {
                    var a = pts[i]; var b = pts[(i + 1) % pts.Count];
                    if ((a.y <= yc && b.y > yc) || (b.y <= yc && a.y > yc)) xs.Add(a.x + (yc - a.y) / (b.y - a.y) * (b.x - a.x));
                }
                xs.Sort();
                for (int k = 0; k + 1 < xs.Count; k += 2)
                {
                    int xa = Mathf.Clamp(Mathf.CeilToInt(xs[k] - 0.5f), 0, _canvasW), xb = Mathf.Clamp(Mathf.CeilToInt(xs[k + 1] - 0.5f), 0, _canvasW);
                    for (int x = xa; x < xb; x++) m[y * _canvasW + x] = true;
                }
            }
            return m;
        }

        private void Combine(bool[] m)
        {
            if (_selMode == 0 || _sel == null)
            {
                if (_selMode == 2) return;                //선택 없음에서 빼기 = 그대로
                SetSel(m); return;
            }
            var n = (bool[])_sel.Clone();
            for (int i = 0; i < n.Length; i++) n[i] = _selMode == 1 ? n[i] || m[i] : n[i] && !m[i];
            SetSel(n);
        }

        /// <summary>선택 바꾸기(빈 선택 = 없음) — 상자 · 테두리 선 다시 계산.</summary>
        private void SetSel(bool[] m)
        {
            _sel = null; _selSegs.Clear();
            if (m != null && m.Length == _canvasW * _canvasH)
            {
                int l = _canvasW, t = _canvasH, r = 0, b = 0;
                for (int y = 0; y < _canvasH; y++)
                {
                    int row = y * _canvasW;
                    for (int x = 0; x < _canvasW; x++) if (m[row + x]) { if (x < l) l = x; if (x + 1 > r) r = x + 1; if (y < t) t = y; b = y + 1; }
                }
                if (r > l) { _sel = m; _selL = l; _selT = t; _selR = r; _selB = b; BuildSelSegs(); }
            }
            _selEl?.MarkDirtyRepaint();
        }

        private bool InSel(int x, int y) => _sel == null || (x >= 0 && y >= 0 && x < _canvasW && y < _canvasH && _sel[y * _canvasW + x]);

        /// <summary>선택 테두리: 선택 · 비선택 사이 경계를 이어진 선분으로.</summary>
        private void BuildSelSegs()
        {
            _selSegs.Clear();
            bool At(int x, int y) => x >= 0 && y >= 0 && x < _canvasW && y < _canvasH && _sel[y * _canvasW + x];
            for (int y = _selT; y <= _selB; y++)                     //가로 경계(y 줄 위쪽)
            {
                int run = -1;
                for (int x = _selL; x <= _selR; x++)
                {
                    bool edge = x < _selR && At(x, y) != At(x, y - 1);
                    if (edge && run < 0) run = x;
                    if (!edge && run >= 0) { _selSegs.Add((new Vector2(run, y), new Vector2(x, y))); run = -1; }
                }
            }
            for (int x = _selL; x <= _selR; x++)                     //세로 경계(x 칸 왼쪽)
            {
                int run = -1;
                for (int y = _selT; y <= _selB; y++)
                {
                    bool edge = y < _selB && At(x, y) != At(x - 1, y);
                    if (edge && run < 0) run = y;
                    if (!edge && run >= 0) { _selSegs.Add((new Vector2(x, run), new Vector2(x, y))); run = -1; }
                }
            }
        }

        private void SelectAll() { var m = new bool[_canvasW * _canvasH]; for (int i = 0; i < m.Length; i++) m[i] = true; SetSel(m); Say("전체 선택 — Ctrl+T 로 옮기기 · Ctrl+D 해제"); }
        private void Deselect() { _poly = null; SetSel(null); _overlay.MarkDirtyRepaint(); }

        private void InvertSel()
        {
            var m = new bool[_canvasW * _canvasH];
            for (int i = 0; i < m.Length; i++) m[i] = _sel == null ? false : !_sel[i];
            SetSel(m);
        }

        private void DeleteSel()
        {
            if (!CanEdit() || CurCel == null || CurRow.Locked) return;
            SnapPixels(CurCel);
            _strokeCel = CurCel; _strokeTiles.Clear();
            int x0 = _sel != null ? _selL : 0, x1 = _sel != null ? _selR : _canvasW, y0 = _sel != null ? _selT : 0, y1 = _sel != null ? _selB : _canvasH;
            for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) if (InSel(x, y)) Touch(_strokeCel, _strokeCel.Img.Set(x, y, 0, 0, 0, 0));
            EndStroke();
            _dirty = true; RefreshTitle();
            Say(_sel != null ? "선택 영역을 지웠어요" : "이 칸을 지웠어요");
        }
        #endregion

        #region Private - Clipboard
        private void Copy(bool cut)
        {
            if (_transform != null) CommitTransform();
            var c = CurCel;
            if (c == null || c.Img.Empty || CurRow == null) { Say("이 칸에 그림이 없어요."); return; }
            int l, t, r, b;
            if (_sel != null) { l = _selL; t = _selT; r = _selR; b = _selB; }
            else if (!c.Img.Bounds(out l, out t, out r, out b)) { Say("이 칸에 그림이 없어요."); return; }
            int w = r - l, h = b - t;
            var px = new byte[w * h * 4];
            c.Img.CopyTo(px, l, t, w, h);
            bool any = false;
            if (_sel != null)
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int k = (y * w + x) * 4;
                        if (!_sel[(t + y) * _canvasW + l + x]) { px[k] = px[k + 1] = px[k + 2] = px[k + 3] = 0; continue; }
                        if (px[k + 3] != 0) any = true;
                    }
            else any = true;
            if (!any) { Say("고른 영역에 그림이 없어요."); return; }
            _clipPx = px; _clipL = l; _clipT = t; _clipW = w; _clipH = h; _clipCanvasW = _canvasW; _clipCanvasH = _canvasH;
            _clipFrom = $"{_key} · {CurRow.Name} · 프레임 {_frameIndex + 1}";
            if (cut) { DeleteSel(); Say($"잘라냄 {w}×{h} — Ctrl+V 로 붙여넣기"); }
            else Say($"복사 {w}×{h}{(_sel != null ? "(고른 영역)" : "")} — 다른 레이어 · 프레임을 골라 Ctrl+V(새 레이어로 = Ctrl+Shift+V)");
        }

        private void Paste(bool newLayer)
        {
            if (_clipPx == null) { Say("복사한 그림이 없어요 — 먼저 Ctrl+C."); return; }
            if (!CanEdit() || _frames.Count == 0) return;
            if (_transform != null) CommitTransform();
            _poly = null;
            if (newLayer || _rows.Count == 0)
            {
                SnapStruct();
                int at = _rows.Count == 0 ? 0 : _rowIndex + 1;
                _rows.Insert(at, new Row { Name = UniqueRowName("붙여넣기 " + (_rows.Count + 1)) });
                foreach (var fr in _frames) fr.Cels.Insert(at, null);
                _rowIndex = at;
                RecomposeAll();
            }
            if (CurRow.Locked) { Say("잠긴 레이어예요."); return; }
            if (_play) { _play = false; }
            //원래 자리 그대로 — 캔버스 크기가 달라서 밖으로 나가면 가운데로
            int dx = _clipL, dy = _clipT;
            if (dx + _clipW > _canvasW || dy + _clipH > _canvasH || _clipCanvasW != _canvasW || _clipCanvasH != _canvasH)
            {
                if (dx + _clipW > _canvasW || dy + _clipH > _canvasH) { dx = Math.Max(0, (_canvasW - _clipW) / 2); dy = Math.Max(0, (_canvasH - _clipH) / 2); }
            }
            if (CurCel == null) { SnapStruct(); CurFrame.Cels[_rowIndex] = NewCel(); }
            var c = CurCel;
            var flt = new TileImage(_canvasW, _canvasH);
            flt.Blit(_clipPx, _clipW, _clipH, dx, dy);
            if (!flt.Bounds(out int l, out int t, out int r, out int b)) { Say("붙일 그림이 캔버스 밖이에요."); return; }
            SetSel(null);
            var it = new FreeTransformItem { Cel = c, Orig = c.Img.Clone(), Base = c.Img.Clone(), Flt = flt, Stale = true };
            var x = new FreeTransform { Fi = _frameIndex, Ri = _rowIndex, Sel = null, L = l, T = t, R = r, B = b, Pasted = true };
            x.Items.Add(it);
            it.Px = new byte[x.Sw * x.Sh * 4]; flt.CopyTo(it.Px, l, t, x.Sw, x.Sh);
            x.X0 = _wantX0 = l; x.Y0 = _wantY0 = t; x.X1 = _wantX1 = r; x.Y1 = _wantY1 = b;
            x.Snap = Capture(null, new[] { c });
            PushUndo(x.Snap);
            _transform = x;
            _moveDirty = true;
            RefreshTransformBar();
            Refresh();
            Say($"붙여넣음({_clipFrom}) — 끌기 · 방향키로 맞추고 Enter(또는 Ctrl+T)로 확정 · Esc 취소");
        }

        private void CopyLayers()
        {
            if (_transform != null) CommitTransform();
            if (_rows.Count == 0 || _frames.Count == 0) { Say("복사할 레이어가 없어요."); return; }
            var idx = SelRows();
            var clip = new LayerClip { W = _canvasW, H = _canvasH, From = _key };
            foreach (var f in _frames) clip.Durs.Add(f.Dur);
            int pics = 0;
            foreach (int r in idx)
            {
                var imgs = new List<(int, int, int, int, byte[])>();
                var map = new int[_frames.Count];
                var seen = new Dictionary<Cel, int>();
                for (int f = 0; f < _frames.Count; f++)
                {
                    var c = _frames[f].Cels[r];
                    if (c == null || !c.Img.Bounds(out int l, out int t, out int rr, out int b)) { map[f] = -1; continue; }
                    if (!seen.TryGetValue(c, out int k))
                    {
                        var px = new byte[(rr - l) * (b - t) * 4];
                        c.Img.CopyTo(px, l, t, rr - l, b - t);
                        k = imgs.Count; imgs.Add((l, t, rr - l, b - t, px)); seen[c] = k;       //같은 칸(이어 쓰는 그림)은 한 번만
                    }
                    map[f] = k;
                }
                pics += imgs.Count;
                clip.Layers.Add((_rows[r].Clone(), imgs, map));
            }
            _layerClip = clip;
            string names = string.Join(", ", idx.Select(i => _rows[i].Name).Take(4)) + (idx.Count > 4 ? " …" : "");
            Say($"레이어 {idx.Count}개 복사({names}) — 프레임 {_frames.Count}개 · 그림 {pics}장. 다른 동작을 열고 Ctrl+Alt+V 로 끼워 넣기");
        }

        private void PasteLayers()
        {
            var lc = _layerClip;
            if (lc == null || lc.Layers.Count == 0) { Say("복사한 레이어가 없어요 — 타임라인에서 레이어를 고르고 Ctrl+Alt+C."); return; }
            if (!CanEdit()) return;
            if (_transform != null) CommitTransform();
            _poly = null; _play = false;
            SnapStruct();
            int added = 0;
            while (_frames.Count < lc.Durs.Count)                               //프레임이 모자라면 원본 길이로 보탬
            {
                var fr = new Frame { Dur = lc.Durs[_frames.Count] };
                for (int i = 0; i < _rows.Count; i++) fr.Cels.Add(null);
                _frames.Add(fr); added++;
            }
            bool same = lc.W == _canvasW && lc.H == _canvasH;
            int dx = same ? 0 : (_canvasW - lc.W) / 2, dy = same ? 0 : _canvasH - lc.H;      //크기가 다르면 아래 · 가운데 맞춤
            int at = _rows.Count == 0 ? 0 : _rowIndex + 1;
            _rowSel.Clear();
            int lost = 0;
            for (int li = 0; li < lc.Layers.Count; li++)
            {
                var (row, imgs, map) = lc.Layers[li];
                var nr = row.Clone();
                nr.Name = UniqueRowName(row.Name);
                _rows.Insert(at + li, nr);
                var cels = new List<Cel>();
                foreach (var im in imgs)
                {
                    var c = NewCel();
                    c.Img.Blit(im.px, im.w, im.h, im.l + dx, im.t + dy);
                    if (im.l + dx < 0 || im.t + dy < 0 || im.l + dx + im.w > _canvasW || im.t + dy + im.h > _canvasH) lost++;
                    cels.Add(c);
                }
                for (int f = 0; f < _frames.Count; f++)
                    _frames[f].Cels.Insert(at + li, f < map.Length && map[f] >= 0 ? cels[map[f]] : null);
                _rowSel.Add(nr);
            }
            _rowIndex = at + lc.Layers.Count - 1;
            _rowAnchor = at;
            _dirty = true;
            RecomposeAll();
            Say($"레이어 {lc.Layers.Count}개 끼워 넣음({lc.From})"
                + (added > 0 ? $" · 프레임 {added}개 보탬" : "")
                + (lc.Durs.Count < _frames.Count ? $" · 원본은 프레임 {lc.Durs.Count}개라 뒤쪽은 비어 있음" : "")
                + (!same ? $" · 캔버스 크기가 달라 아래 · 가운데 맞춤" : "")
                + (lost > 0 ? $" · 그림 {lost}장은 캔버스 밖으로 일부 잘림" : ""));
        }
        #endregion
    }
}
#endif
