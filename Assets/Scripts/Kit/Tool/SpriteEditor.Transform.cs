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
    //SpriteEditor의 자유 변형(Ctrl+T)
    public sealed partial class SpriteEditor
    {
        #region Private - Bar
        private void BuildTransformBar(VisualElement main)
        {
            _transformBar = El(main, "ae-xf");
            _transformBar.style.display = DisplayStyle.None;
            Lbl(_transformBar, "변형", "ae-k");
            Lbl(_transformBar, "가로 %", "ae-k"); _transformWidthPct = Int(_transformBar, 100);
            Lbl(_transformBar, "세로 %", "ae-k"); _transformHeightPct = Int(_transformBar, 100);
            _transformLockBtn = Btn(_transformBar, "비율 고정", () => { _transformLock = !_transformLock; RefreshTransformBar(); }, "숫자로 바꿀 때 가로 · 세로를 같이(마우스는 모서리 = 비율 유지, Shift = 자유)");
            _transformSmoothBtn = Btn(_transformBar, "또렷하게", () => { _transformSmooth = !_transformSmooth; MarkTransformAll(); RefreshTransformBar(); }, "또렷하게 = 픽셀 그대로(도트) · 부드럽게 = 섞어서(고해상도 그림)");
            Btn(_transformBar, "1:1", () => { if (_transform == null) return; float cx = (_wantX0 + _wantX1) / 2, cy = (_wantY0 + _wantY1) / 2; _wantX0 = Mathf.Round(cx - _transform.Sw / 2f); _wantX1 = _wantX0 + _transform.Sw; _wantY0 = Mathf.Round(cy - _transform.Sh / 2f); _wantY1 = _wantY0 + _transform.Sh; }, "원래 크기로(위치는 그대로)");
            Btn(_transformBar, "확정", CommitTransform, "Enter · Ctrl+T", "ae-btn--main");
            Btn(_transformBar, "취소", CancelTransform, "Esc");
            _transformInfo = Lbl(_transformBar, "", "ae-k");
            _transformWidthPct.RegisterValueChangedCallback(e => SetPercent(e.newValue, _transformLock ? e.newValue : (int?)null));
            _transformHeightPct.RegisterValueChangedCallback(e => SetPercent(_transformLock ? e.newValue : (int?)null, e.newValue));
        }

        private void SetPercent(int? wp, int? hp)
        {
            if (_transform == null) return;
            float cx = (_wantX0 + _wantX1) / 2, cy = (_wantY0 + _wantY1) / 2;
            if (wp.HasValue)
            {
                float w = Mathf.Max(1, Mathf.Round(_transform.Sw * Mathf.Clamp(wp.Value, 1, 2000) / 100f)) * Mathf.Sign(_wantX1 - _wantX0 == 0 ? 1 : _wantX1 - _wantX0);
                _wantX0 = Mathf.Round(cx - w / 2); _wantX1 = _wantX0 + w;
            }
            if (hp.HasValue)
            {
                float h = Mathf.Max(1, Mathf.Round(_transform.Sh * Mathf.Clamp(hp.Value, 1, 2000) / 100f)) * Mathf.Sign(_wantY1 - _wantY0 == 0 ? 1 : _wantY1 - _wantY0);
                _wantY0 = Mathf.Round(cy - h / 2); _wantY1 = _wantY0 + h;
            }
        }

        private void RefreshTransformBar()
        {
            if (_transformBar == null) return;
            _transformBar.style.display = _transform != null ? DisplayStyle.Flex : DisplayStyle.None;
            _transformLockBtn.EnableInClassList("ae-btn--on", _transformLock);
            _transformSmoothBtn.text = _transformSmooth ? "부드럽게" : "또렷하게";
            _transformSmoothBtn.EnableInClassList("ae-btn--on", _transformSmooth);
            if (_transform == null) return;
            float w = _transform.X1 - _transform.X0, h = _transform.Y1 - _transform.Y0;
            _transformWidthPct.SetValueWithoutNotify(Mathf.RoundToInt(Mathf.Abs(w) / _transform.Sw * 100));
            _transformHeightPct.SetValueWithoutNotify(Mathf.RoundToInt(Mathf.Abs(h) / _transform.Sh * 100));
            _transformInfo.text = $"{Mathf.Abs(w):0}×{Mathf.Abs(h):0}px{(w < 0 ? " · 좌우 뒤집힘" : "")}{(h < 0 ? " · 위아래 뒤집힘" : "")} · {_transform.Items.Count}칸";
        }
        #endregion

        #region Private - Begin End
        private void BeginTransform()
        {
            if (_transform != null) { CommitTransform(); return; }
            if (!CanEdit() || _frames.Count == 0 || _rows.Count == 0) return;
            _poly = null;
            var cels = new List<Cel>();
            foreach (int f in SelFrames())
                foreach (int r in SelRows())
                {
                    if (_rows[r].Locked) continue;
                    var c = _frames[f].Cels[r];
                    if (c != null && !c.Img.Empty && !cels.Contains(c)) cels.Add(c);
                }
            if (cels.Count == 0) { Say(CurRow != null && CurRow.Locked ? "잠긴 레이어예요." : "고른 칸에 그림이 없어요."); return; }
            var t = new FreeTransform { Fi = _frameIndex, Ri = _rowIndex, Sel = _sel };
            int L = _canvasW, T = _canvasH, Rr = 0, Bb = 0;
            foreach (var c in cels)
            {
                var it = new FreeTransformItem { Cel = c, Orig = c.Img.Clone() };
                if (_sel != null)
                {
                    it.Base = c.Img.Clone(); it.Flt = new TileImage(_canvasW, _canvasH);
                    for (int y = _selT; y < _selB; y++)
                        for (int x = _selL; x < _selR; x++)
                        {
                            if (!_sel[y * _canvasW + x]) continue;
                            it.Orig.Get(x, y, out var r0, out var g0, out var b0, out var a0);
                            if (a0 == 0) continue;
                            it.Flt.Set(x, y, r0, g0, b0, a0);
                            it.Base.Set(x, y, 0, 0, 0, 0);
                        }
                }
                else it.Flt = it.Orig;
                if (!it.Flt.Bounds(out int l, out int tt, out int rr, out int bb)) continue;
                L = Math.Min(L, l); T = Math.Min(T, tt); Rr = Math.Max(Rr, rr); Bb = Math.Max(Bb, bb);
                t.Items.Add(it);
            }
            if (t.Items.Count == 0) { Say("선택 영역에 그림이 없어요."); return; }
            t.L = L; t.T = T; t.R = Rr; t.B = Bb;
            foreach (var it in t.Items) { it.Px = new byte[t.Sw * t.Sh * 4]; it.Flt.CopyTo(it.Px, L, T, t.Sw, t.Sh); }
            t.X0 = _wantX0 = L; t.Y0 = _wantY0 = T; t.X1 = _wantX1 = Rr; t.Y1 = _wantY1 = Bb;
            if (_play) { _play = false; Refresh(); }
            t.Snap = Capture(null, t.Items.Select(i => i.Cel));
            PushUndo(t.Snap);
            _transform = t;
            RefreshTransformBar();
            Say((_sel != null ? "선택한 그림" : t.Items.Count > 1 ? $"고른 칸 {t.Items.Count}개" : $"‘{CurRow.Name}’ 전체") + " 변형 — 안 = 옮기기 · 모서리 = 크기(Shift = 자유) · 변 = 한쪽 · Alt = 가운데 기준 · Enter 확정 · Esc 취소");
            _overlay.MarkDirtyRepaint();
        }

        private void CommitTransform()
        {
            if (_transform == null) return;
            var t = _transform;
            ApplyTransform(true);
            _transform = null;
            _moving = false;
            bool changed = t.X0 != t.L || t.Y0 != t.T || t.X1 != t.R || t.Y1 != t.B;
            if (t.Sel != null && changed)
            {
                //선택 영역도 같이 변형(가장 가까운 픽셀)
                var m = new bool[_canvasW * _canvasH];
                float w = t.X1 - t.X0, h = t.Y1 - t.Y0;
                for (int y = 0; y < _canvasH; y++)
                {
                    float v = (y + 0.5f - t.Y0) / h; if (v < 0 || v >= 1) continue;
                    int sy = t.T + Math.Min(t.Sh - 1, (int)(v * t.Sh));
                    for (int x = 0; x < _canvasW; x++)
                    {
                        float u = (x + 0.5f - t.X0) / w; if (u < 0 || u >= 1) continue;
                        int sx = t.L + Math.Min(t.Sw - 1, (int)(u * t.Sw));
                        if (t.Sel[sy * _canvasW + sx]) m[y * _canvasW + x] = true;
                    }
                }
                SetSel(m);
            }
            foreach (var it in t.Items) it.Cel.Img.Trim();
            if (!changed && !t.Pasted && _undo.Count > 0 && _undo[_undo.Count - 1] == t.Snap) _undo.RemoveAt(_undo.Count - 1);   //안 바꿨으면 기록 안 남김
            RefreshTransformBar();
            _selEl.MarkDirtyRepaint(); _overlay.MarkDirtyRepaint();
            if (changed) Say($"변형 확정 — {Mathf.Abs(t.X1 - t.X0):0}×{Mathf.Abs(t.Y1 - t.Y0):0}px ({Mathf.Abs(t.X1 - t.X0) / t.Sw * 100:0}% × {Mathf.Abs(t.Y1 - t.Y0) / t.Sh * 100:0}%)");
        }

        private void CancelTransform()
        {
            if (_transform == null) return;
            var t = _transform;
            _transform = null; _moving = false;
            foreach (var it in t.Items) it.Cel.Img = it.Orig;
            if (_undo.Count > 0 && _undo[_undo.Count - 1] == t.Snap) _undo.RemoveAt(_undo.Count - 1);
            for (int f = 0; f < _frames.Count; f++) if (t.Items.Any(i => _frames[f].Cels.Contains(i.Cel))) ComposeFrame(f);
            RefreshTransformBar();
            _selEl.MarkDirtyRepaint(); _overlay.MarkDirtyRepaint();
            Say("변형 취소");
        }
        #endregion

        #region Private - Apply
        private void TickTransform()
        {
            if (_transform == null) return;
            if (_transform.Fi != _frameIndex || _transform.Ri != _rowIndex || _frames.Count == 0) { CommitTransform(); return; }
            ApplyTransform(!_moving);
        }

        private void MarkTransformAll() { if (_transform == null) return; foreach (var it in _transform.Items) it.Stale = true; _moveDirty = true; }

        /// <summary>바라는 상자를 그림에 반영. all = 지금 프레임 밖의 칸도(끄는 중이 아닐 때).</summary>
        private void ApplyTransform(bool all)
        {
            if (_transform == null) return;
            if (_wantX0 != _transform.X0 || _wantX1 != _transform.X1 || _wantY0 != _transform.Y0 || _wantY1 != _transform.Y1)
            {
                _transform.X0 = _wantX0; _transform.X1 = _wantX1; _transform.Y0 = _wantY0; _transform.Y1 = _wantY1;
                foreach (var it in _transform.Items) it.Stale = true;
                _dirty = true;
                RefreshTitle(); RefreshTransformBar();
                _selEl.MarkDirtyRepaint(); _overlay.MarkDirtyRepaint();
            }
            var done = new List<Cel>();
            var cur = _frames.Count > 0 ? CurFrame : null;
            foreach (var it in _transform.Items)
            {
                if (!it.Stale) continue;
                if (!all && (cur == null || !cur.Cels.Contains(it.Cel))) continue;
                it.Cel.Img = RenderTransform(it);
                it.Stale = false; done.Add(it.Cel);
            }
            if (done.Count == 0 && !_moveDirty) return;
            if (_moveDirty && done.Count == 0) done.AddRange(_transform.Items.Select(i => i.Cel));
            _moveDirty = false;
            bool lazy = (long)_canvasW * _canvasH * _frames.Count > BigPixelCount;
            for (int f = 0; f < _frames.Count; f++)
            {
                if (!done.Any(c => _frames[f].Cels.Contains(c))) continue;
                if (lazy && f != _frameIndex) { while (_stale.Count <= f) _stale.Add(true); _stale[f] = true; }
                else ComposeFrame(f);
            }
        }

        /// <summary>뜬 그림을 지금 상자에 맞춰 그린 칸 그림.</summary>
        private TileImage RenderTransform(FreeTransformItem it)
        {
            var t = _transform;
            float w = t.X1 - t.X0, h = t.Y1 - t.Y0;
            //크기 그대로 · 정수 위치 = 빠른 길
            if (w == t.Sw && h == t.Sh && t.X0 == Mathf.Round(t.X0) && t.Y0 == Mathf.Round(t.Y0))
            {
                int dx = (int)t.X0 - t.L, dy = (int)t.Y0 - t.T;
                if (it.Base == null) return Shifted(it.Flt, dx, dy);
                var im = it.Base.Clone(); PasteOver(im, it.Flt, dx, dy); return im;
            }
            int x0 = Mathf.FloorToInt(Mathf.Min(t.X0, t.X1)), x1 = Mathf.CeilToInt(Mathf.Max(t.X0, t.X1));
            int y0 = Mathf.FloorToInt(Mathf.Min(t.Y0, t.Y1)), y1 = Mathf.CeilToInt(Mathf.Max(t.Y0, t.Y1));
            x0 = Math.Max(x0, 0); y0 = Math.Max(y0, 0); x1 = Math.Min(x1, _canvasW); y1 = Math.Min(y1, _canvasH);
            var res = it.Base != null ? it.Base.Clone() : new TileImage(_canvasW, _canvasH);
            if (x1 <= x0 || y1 <= y0) return res;
            int dw = x1 - x0, dh = y1 - y0, sw = t.Sw, sh = t.Sh;
            var buf = new byte[dw * dh * 4];
            var src = it.Px;
            for (int y = 0; y < dh; y++)
            {
                float v = (y0 + y + 0.5f - t.Y0) / h;              //0~1(뒤집혀도 맞음)
                if (v < 0 || v >= 1) continue;
                float syf = v * sh;
                for (int x = 0; x < dw; x++)
                {
                    float u = (x0 + x + 0.5f - t.X0) / w;
                    if (u < 0 || u >= 1) continue;
                    float sxf = u * sw;
                    int o = (y * dw + x) * 4;
                    if (!_transformSmooth)
                    {
                        int sx = Math.Min(sw - 1, (int)sxf), sy = Math.Min(sh - 1, (int)syf);
                        int k = (sy * sw + sx) * 4;
                        buf[o] = src[k]; buf[o + 1] = src[k + 1]; buf[o + 2] = src[k + 2]; buf[o + 3] = src[k + 3];
                    }
                    else Bilinear(src, sw, sh, sxf - 0.5f, syf - 0.5f, buf, o);
                }
            }
            if (it.Base == null) { res.Blit(buf, dw, dh, x0, y0); return res; }
            for (int y = 0; y < dh; y++)
                for (int x = 0; x < dw; x++)
                {
                    int o = (y * dw + x) * 4;
                    if (buf[o + 3] != 0) res.Set(x0 + x, y0 + y, buf[o], buf[o + 1], buf[o + 2], buf[o + 3]);
                }
            return res;
        }

        private static void Bilinear(byte[] s, int w, int h, float fx, float fy, byte[] d, int o)
        {
            int ix = Mathf.FloorToInt(fx), iy = Mathf.FloorToInt(fy);
            float ax = fx - ix, ay = fy - iy;
            float r = 0, g = 0, b = 0, a = 0;
            for (int j = 0; j < 2; j++)
                for (int i = 0; i < 2; i++)
                {
                    int x = ix + i, y = iy + j;
                    if (x < 0 || y < 0 || x >= w || y >= h) continue;
                    float wt = (i == 0 ? 1 - ax : ax) * (j == 0 ? 1 - ay : ay);
                    int k = (y * w + x) * 4;
                    float al = s[k + 3] * wt;
                    r += s[k] * al; g += s[k + 1] * al; b += s[k + 2] * al; a += al;
                }
            if (a <= 0.5f) { d[o] = d[o + 1] = d[o + 2] = d[o + 3] = 0; return; }
            d[o] = (byte)Mathf.Clamp(Mathf.RoundToInt(r / a), 0, 255);
            d[o + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(g / a), 0, 255);
            d[o + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(b / a), 0, 255);
            d[o + 3] = (byte)Mathf.Clamp(Mathf.RoundToInt(a), 0, 255);
        }

        /// <summary>src 의 그림(알파 &gt; 0)을 (dx, dy) 옮겨 dst 위에 덮어 씀.</summary>
        private void PasteOver(TileImage dst, TileImage src, int dx, int dy)
        {
            for (int i = 0; i < src.Count; i++)
            {
                var t = src.Tiles[i];
                if (t == null) continue;
                src.TileRect(i, out int x0, out int y0, out int tw, out int th);
                for (int y = 0; y < th; y++)
                    for (int x = 0; x < tw; x++)
                    {
                        int k = (y * tw + x) * 4;
                        if (t[k + 3] == 0) continue;
                        dst.Set(x0 + x + dx, y0 + y + dy, t[k], t[k + 1], t[k + 2], t[k + 3]);
                    }
            }
        }

        /// <summary>원래 상자 좌표 → 지금 상자 좌표.</summary>
        private Vector2 MapTransform(Vector2 p)
        {
            var t = _transform;
            return new Vector2(t.X0 + (p.x - t.L) / t.Sw * (t.X1 - t.X0), t.Y0 + (p.y - t.T) / t.Sh * (t.Y1 - t.Y0));
        }
        #endregion

        #region Private - Drag
        private void TransformDown(PointerDownEvent e, Vector2 pf)
        {
            //크기 점: 지금 보이는 상자(pX · pY) 기준 · 화면에서 12px 안이면 잡힘(상자 안쪽이어도 점이 먼저)
            float tol = 12f / Mathf.Max(0.01f, _zoom);
            float[] xs = { _wantX0, (_wantX0 + _wantX1) / 2, _wantX1 }, ys = { _wantY0, (_wantY0 + _wantY1) / 2, _wantY1 };
            _dragHx = _dragHy = 0;
            float best = float.MaxValue;
            for (int j = 0; j < 3; j++)
                for (int i = 0; i < 3; i++)
                {
                    if (i == 1 && j == 1) continue;
                    float d = Mathf.Max(Mathf.Abs(pf.x - xs[i]), Mathf.Abs(pf.y - ys[j]));
                    if (d <= tol && d < best) { best = d; _dragHx = i - 1; _dragHy = j - 1; }
                }
            _dragStart = pf;
            _startX0 = _wantX0; _startY0 = _wantY0; _startX1 = _wantX1; _startY1 = _wantY1;
            _moving = true;
            _view.CapturePointer(e.pointerId);
        }

        private void TransformDrag(Vector2 pf, bool shift, bool alt)
        {
            var d = pf - _dragStart;
            if (_dragHx == 0 && _dragHy == 0)
            {
                float dx = Mathf.Round(d.x), dy = Mathf.Round(d.y);
                _wantX0 = _startX0 + dx; _wantX1 = _startX1 + dx; _wantY0 = _startY0 + dy; _wantY1 = _startY1 + dy;
                return;
            }
            float cx = (_startX0 + _startX1) / 2, cy = (_startY0 + _startY1) / 2;
            //잡은 변의 처음 위치와 기준점(반대편 또는 가운데)
            float gx = _dragHx < 0 ? _startX0 : _startX1, gy = _dragHy < 0 ? _startY0 : _startY1;
            float ax = alt ? cx : _dragHx < 0 ? _startX1 : _startX0, ay = alt ? cy : _dragHy < 0 ? _startY1 : _startY0;
            float nx = gx + d.x, ny = gy + d.y;
            bool corner = _dragHx != 0 && _dragHy != 0;
            if (corner && !shift)
            {
                float w0 = gx - ax, h0 = gy - ay;
                float kx = w0 != 0 ? (nx - ax) / w0 : 1, ky = h0 != 0 ? (ny - ay) / h0 : 1;
                float k = Mathf.Abs(kx) >= Mathf.Abs(ky) ? kx : ky;
                nx = ax + w0 * k; ny = ay + h0 * k;
            }
            float X0 = _startX0, X1 = _startX1, Y0 = _startY0, Y1 = _startY1;
            if (_dragHx != 0)
            {
                float v = Mathf.Round(nx), opp = alt ? Mathf.Round(2 * cx - nx) : (_dragHx < 0 ? _startX1 : _startX0);
                if (_dragHx < 0) { X0 = v; X1 = opp; } else { X1 = v; X0 = opp; }
                if (Mathf.Abs(X1 - X0) < 1) X1 = X0 + (X1 >= X0 ? 1 : -1);
            }
            if (_dragHy != 0)
            {
                float v = Mathf.Round(ny), opp = alt ? Mathf.Round(2 * cy - ny) : (_dragHy < 0 ? _startY1 : _startY0);
                if (_dragHy < 0) { Y0 = v; Y1 = opp; } else { Y1 = v; Y0 = opp; }
                if (Mathf.Abs(Y1 - Y0) < 1) Y1 = Y0 + (Y1 >= Y0 ? 1 : -1);
            }
            _wantX0 = X0; _wantX1 = X1; _wantY0 = Y0; _wantY1 = Y1;
        }

        private void TransformUp() { _moving = false; MarkTransformAll(); }

        private void DrawTransformBox(Painter2D p)
        {
            var t = _transform;
            float x0 = Mathf.Min(t.X0, t.X1) * _zoom, x1 = Mathf.Max(t.X0, t.X1) * _zoom, y0 = Mathf.Min(t.Y0, t.Y1) * _zoom, y1 = Mathf.Max(t.Y0, t.Y1) * _zoom;
            p.strokeColor = new Color(0, 0, 0, 0.9f); p.lineWidth = 3; p.BeginPath(); RectPath(p, x0, y0, x1 - x0, y1 - y0); p.Stroke();
            p.strokeColor = new Color(1f, 0.83f, 0.2f, 1f); p.lineWidth = 1.5f; p.BeginPath(); RectPath(p, x0, y0, x1 - x0, y1 - y0); p.Stroke();
            float mx = (x0 + x1) / 2, my = (y0 + y1) / 2;
            foreach (var (qx, qy) in new[] { (x0, y0), (mx, y0), (x1, y0), (x0, my), (x1, my), (x0, y1), (mx, y1), (x1, y1) })
            {
                p.fillColor = new Color(0, 0, 0, 0.9f); p.BeginPath(); RectPath(p, qx - 5, qy - 5, 10, 10); p.Fill();
                p.fillColor = new Color(1f, 0.83f, 0.2f, 1f); p.BeginPath(); RectPath(p, qx - 4, qy - 4, 8, 8); p.Fill();
            }
        }

        private void Nudge(Vector2Int d) { if (_transform != null) { _wantX0 += d.x; _wantX1 += d.x; _wantY0 += d.y; _wantY1 += d.y; } }
        #endregion
    }
}
#endif
