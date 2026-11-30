using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Mori.Core.Art;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Client
{
    // 도트 편집기(SpriteEditor) 나눈 파일 — 선택 영역 · 복사 · 붙여넣기 · 레이어 통째 복사 · 자유 변형 · 레이어 이름 바꾸기 (2026/11/30 정리: 한 파일 35만 자를 역할별로 나눔. 필드는 모두 SpriteEditor.cs 에)
    public sealed partial class SpriteEditor
    {
        readonly List<(Vector2 a, Vector2 b)> selSegs = new List<(Vector2, Vector2)>();

        static bool IsSelTool(Tool t) => t == Tool.SelRect || t == Tool.Lasso || t == Tool.Poly;

        /// <summary>화면 좌표 → 캔버스 칸(view) 기준 좌표. e.localPosition 은 누른 자식 요소 · 잡은 요소 기준일 수 있어 언제나 이걸로.</summary>
        Vector2 VL(Vector3 worldPos) => view.WorldToLocal((Vector2)worldPos);

        Vector2 PxAtF(Vector2 viewLocal) { var o = Origin(); return new Vector2((viewLocal.x - o.x) / zoom, (viewLocal.y - o.y) / zoom); }

        void SelDown(PointerDownEvent e, Vector2 pf, Vector2Int p)
        {
            int mode = e.shiftKey ? 1 : e.altKey ? 2 : 0;
            if (tool == Tool.Poly)
            {
                if (poly == null) { poly = new List<Vector2> { pf }; selMode = mode; }
                else if (poly.Count >= 3 && ((pf - poly[0]).magnitude * zoom < 10 || e.clickCount >= 2)) ClosePoly();
                else poly.Add(pf);
                overlay.MarkDirtyRepaint();
                return;
            }
            selMode = mode;
            selecting = true;
            view.CapturePointer(e.pointerId);
            if (tool == Tool.SelRect) { selA = selB2 = p; }
            else { lasso.Clear(); lasso.Add(pf); }
            overlay.MarkDirtyRepaint();
        }

        void SelMove(Vector2 pf, Vector2Int p)
        {
            if (tool == Tool.SelRect) selB2 = p;
            else if (lasso.Count == 0 || (pf - lasso[lasso.Count - 1]).magnitude >= 0.5f) lasso.Add(pf);
            overlay.MarkDirtyRepaint();
        }

        void SelUp(PointerUpEvent e)
        {
            selecting = false;
            view.ReleasePointer(e.pointerId);
            if (tool == Tool.SelRect)
            {
                if (selA == selB2 && selMode == 0) { SetSel(null); return; }        // 그냥 누르면 해제(포토샵처럼)
                int x0 = Mathf.Clamp(Math.Min(selA.x, selB2.x), 0, W), x1 = Mathf.Clamp(Math.Max(selA.x, selB2.x) + 1, 0, W);
                int y0 = Mathf.Clamp(Math.Min(selA.y, selB2.y), 0, H), y1 = Mathf.Clamp(Math.Max(selA.y, selB2.y) + 1, 0, H);
                var m = new bool[W * H];
                for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) m[y * W + x] = true;
                Combine(m);
            }
            else
            {
                if (lasso.Count < 3) { if (selMode == 0) SetSel(null); lasso.Clear(); overlay.MarkDirtyRepaint(); return; }
                Combine(PolyMask(lasso));
                lasso.Clear();
            }
            overlay.MarkDirtyRepaint();
        }

        void ClosePoly()
        {
            if (poly == null) return;
            if (poly.Count >= 3) Combine(PolyMask(poly));
            poly = null;
            overlay.MarkDirtyRepaint();
        }

        /// <summary>다각형(캔버스 픽셀 좌표) 안의 픽셀 — 픽셀 가운데 기준, 짝홀 규칙.</summary>
        bool[] PolyMask(List<Vector2> pts)
        {
            var m = new bool[W * H];
            float minY = pts.Min(q => q.y), maxY = pts.Max(q => q.y);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(minY), 0, H), y1 = Mathf.Clamp(Mathf.CeilToInt(maxY) + 1, 0, H);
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
                    int xa = Mathf.Clamp(Mathf.CeilToInt(xs[k] - 0.5f), 0, W), xb = Mathf.Clamp(Mathf.CeilToInt(xs[k + 1] - 0.5f), 0, W);
                    for (int x = xa; x < xb; x++) m[y * W + x] = true;
                }
            }
            return m;
        }

        void Combine(bool[] m)
        {
            if (selMode == 0 || sel == null)
            {
                if (selMode == 2) return;                // 선택 없음에서 빼기 = 그대로
                SetSel(m); return;
            }
            var n = (bool[])sel.Clone();
            for (int i = 0; i < n.Length; i++) n[i] = selMode == 1 ? n[i] || m[i] : n[i] && !m[i];
            SetSel(n);
        }

        /// <summary>선택 바꾸기(빈 선택 = 없음) — 상자 · 테두리 선 다시 계산.</summary>
        void SetSel(bool[] m)
        {
            sel = null; selSegs.Clear();
            if (m != null && m.Length == W * H)
            {
                int l = W, t = H, r = 0, b = 0;
                for (int y = 0; y < H; y++)
                {
                    int row = y * W;
                    for (int x = 0; x < W; x++) if (m[row + x]) { if (x < l) l = x; if (x + 1 > r) r = x + 1; if (y < t) t = y; b = y + 1; }
                }
                if (r > l) { sel = m; selL = l; selT = t; selR = r; selB = b; BuildSelSegs(); }
            }
            selEl?.MarkDirtyRepaint();
        }

        bool Sel(int x, int y) => sel == null || (x >= 0 && y >= 0 && x < W && y < H && sel[y * W + x]);

        /// <summary>선택 테두리: 선택 · 비선택 사이 경계를 이어진 선분으로.</summary>
        void BuildSelSegs()
        {
            selSegs.Clear();
            bool At(int x, int y) => x >= 0 && y >= 0 && x < W && y < H && sel[y * W + x];
            for (int y = selT; y <= selB; y++)                     // 가로 경계(y 줄 위쪽)
            {
                int run = -1;
                for (int x = selL; x <= selR; x++)
                {
                    bool edge = x < selR && At(x, y) != At(x, y - 1);
                    if (edge && run < 0) run = x;
                    if (!edge && run >= 0) { selSegs.Add((new Vector2(run, y), new Vector2(x, y))); run = -1; }
                }
            }
            for (int x = selL; x <= selR; x++)                     // 세로 경계(x 칸 왼쪽)
            {
                int run = -1;
                for (int y = selT; y <= selB; y++)
                {
                    bool edge = y < selB && At(x, y) != At(x - 1, y);
                    if (edge && run < 0) run = y;
                    if (!edge && run >= 0) { selSegs.Add((new Vector2(x, run), new Vector2(x, y))); run = -1; }
                }
            }
        }

        void DrawSel(MeshGenerationContext ctx)
        {
            if (sel == null || selSegs.Count == 0) return;
            var p = ctx.painter2D;

            for (int pass = 0; pass < 2; pass++)
            {
                p.strokeColor = pass == 0 ? new Color(0, 0, 0, 0.9f) : new Color(1, 1, 1, 1);
                p.lineWidth = pass == 0 ? 3 : 1;
                p.BeginPath();
                foreach (var (a, b) in selSegs)
                {
                    var a2 = xf != null && xf.Sel != null ? XfMap(a) : a; var b2 = xf != null && xf.Sel != null ? XfMap(b) : b;
                    p.MoveTo(a2 * zoom); p.LineTo(b2 * zoom);
                }
                p.Stroke();
            }
        }

        void SelectAll() { var m = new bool[W * H]; for (int i = 0; i < m.Length; i++) m[i] = true; SetSel(m); Say("전체 선택 — Ctrl+T 로 옮기기 · Ctrl+D 해제"); }
        void Deselect() { poly = null; SetSel(null); overlay.MarkDirtyRepaint(); }
        void InvertSel()
        {
            var m = new bool[W * H];
            for (int i = 0; i < m.Length; i++) m[i] = sel == null ? false : !sel[i];
            SetSel(m);
        }

        void Copy(bool cut)
        {
            if (xf != null) CommitTransform();
            var c = CurCel;
            if (c == null || c.Img.Empty || R == null) { Say("이 칸에 그림이 없어요."); return; }
            int l, t, r, b;
            if (sel != null) { l = selL; t = selT; r = selR; b = selB; }
            else if (!c.Img.Bounds(out l, out t, out r, out b)) { Say("이 칸에 그림이 없어요."); return; }
            int w = r - l, h = b - t;
            var px = new byte[w * h * 4];
            c.Img.CopyTo(px, l, t, w, h);
            bool any = false;
            if (sel != null)
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int k = (y * w + x) * 4;
                        if (!sel[(t + y) * W + l + x]) { px[k] = px[k + 1] = px[k + 2] = px[k + 3] = 0; continue; }
                        if (px[k + 3] != 0) any = true;
                    }
            else any = true;
            if (!any) { Say("고른 영역에 그림이 없어요."); return; }
            clipPx = px; clipL = l; clipT = t; clipW = w; clipH = h; clipCanvasW = W; clipCanvasH = H;
            clipFrom = $"{key} · {R.Name} · 프레임 {fi + 1}";
            if (cut) { DeleteSel(); Say($"잘라냄 {w}×{h} — Ctrl+V 로 붙여넣기"); }
            else Say($"복사 {w}×{h}{(sel != null ? "(고른 영역)" : "")} — 다른 레이어 · 프레임을 골라 Ctrl+V(새 레이어로 = Ctrl+Shift+V)");
        }

        void Paste(bool newLayer)
        {
            if (clipPx == null) { Say("복사한 그림이 없어요 — 먼저 Ctrl+C."); return; }
            if (!Edit() || frames.Count == 0) return;
            if (xf != null) CommitTransform();
            poly = null;
            if (newLayer || rows.Count == 0)
            {
                SnapStruct();
                int at = rows.Count == 0 ? 0 : ri + 1;
                rows.Insert(at, new Row { Name = UniqueRowName("붙여넣기 " + (rows.Count + 1)) });
                foreach (var fr in frames) fr.Cels.Insert(at, null);
                ri = at;
                RecomposeAll();
            }
            if (R.Locked) { Say("잠긴 레이어예요."); return; }
            if (play) { play = false; }
            // 원래 자리 그대로 — 캔버스 크기가 달라서 밖으로 나가면 가운데로
            int dx = clipL, dy = clipT;
            if (dx + clipW > W || dy + clipH > H || clipCanvasW != W || clipCanvasH != H)
            {
                if (dx + clipW > W || dy + clipH > H) { dx = Math.Max(0, (W - clipW) / 2); dy = Math.Max(0, (H - clipH) / 2); }
            }
            if (CurCel == null) { SnapStruct(); F.Cels[ri] = NewCel(); }
            var c = CurCel;
            var flt = new TileImage(W, H);
            flt.Blit(clipPx, clipW, clipH, dx, dy);
            if (!flt.Bounds(out int l, out int t, out int r, out int b)) { Say("붙일 그림이 캔버스 밖이에요."); return; }
            SetSel(null);
            var it = new XfItem { Cel = c, Orig = c.Img.Clone(), Base = c.Img.Clone(), Flt = flt, Stale = true };
            var x = new Xf { Fi = fi, Ri = ri, Sel = null, L = l, T = t, R = r, B = b, Pasted = true };
            x.Items.Add(it);
            it.Px = new byte[x.Sw * x.Sh * 4]; flt.CopyTo(it.Px, l, t, x.Sw, x.Sh);
            x.X0 = pX0 = l; x.Y0 = pY0 = t; x.X1 = pX1 = r; x.Y1 = pY1 = b;
            x.Snap = Capture(null, new[] { c });
            Push(x.Snap);
            xf = x;
            moveDirty = true;
            RefreshXfBar();
            Refresh();
            Say($"붙여넣음({clipFrom}) — 끌기 · 방향키로 맞추고 Enter(또는 Ctrl+T)로 확정 · Esc 취소");
        }

        // ───────── 레이어 통째 복사 · 붙여넣기(모든 프레임 포함, 다른 동작으로 옮기기) ─────────
        //  Ctrl+Alt+C = 고른 레이어들(타임라인에서 Ctrl · Shift+누르기로 여럿) 을 모든 프레임 그림까지 복사
        //  Ctrl+Alt+V = 지금 레이어 위에 그대로 끼워 넣기 — 프레임이 모자라면 원본 길이로 프레임을 보탬, 이어 쓰던 칸(앞 그림 유지)도 그대로.
        //  캔버스 크기가 다르면 아래 · 가운데를 맞춰서(발밑 기준).
        sealed class LayerClip
        {
            public string From;
            public int W, H;
            public readonly List<int> Durs = new List<int>();
            public readonly List<(Row row, List<(int l, int t, int w, int h, byte[] px)> imgs, int[] map)> Layers = new List<(Row, List<(int, int, int, int, byte[])>, int[])>();
        }

        void CopyLayers()
        {
            if (xf != null) CommitTransform();
            if (rows.Count == 0 || frames.Count == 0) { Say("복사할 레이어가 없어요."); return; }
            var idx = SelRows();
            var clip = new LayerClip { W = W, H = H, From = key };
            foreach (var f in frames) clip.Durs.Add(f.Dur);
            int pics = 0;
            foreach (int r in idx)
            {
                var imgs = new List<(int, int, int, int, byte[])>();
                var map = new int[frames.Count];
                var seen = new Dictionary<Cel, int>();
                for (int f = 0; f < frames.Count; f++)
                {
                    var c = frames[f].Cels[r];
                    if (c == null || !c.Img.Bounds(out int l, out int t, out int rr, out int b)) { map[f] = -1; continue; }
                    if (!seen.TryGetValue(c, out int k))
                    {
                        var px = new byte[(rr - l) * (b - t) * 4];
                        c.Img.CopyTo(px, l, t, rr - l, b - t);
                        k = imgs.Count; imgs.Add((l, t, rr - l, b - t, px)); seen[c] = k;       // 같은 칸(이어 쓰는 그림)은 한 번만
                    }
                    map[f] = k;
                }
                pics += imgs.Count;
                clip.Layers.Add((rows[r].Clone(), imgs, map));
            }
            layerClip = clip;
            string names = string.Join(", ", idx.Select(i => rows[i].Name).Take(4)) + (idx.Count > 4 ? " …" : "");
            Say($"레이어 {idx.Count}개 복사({names}) — 프레임 {frames.Count}개 · 그림 {pics}장. 다른 동작을 열고 Ctrl+Alt+V 로 끼워 넣기");
        }

        void PasteLayers()
        {
            var lc = layerClip;
            if (lc == null || lc.Layers.Count == 0) { Say("복사한 레이어가 없어요 — 타임라인에서 레이어를 고르고 Ctrl+Alt+C."); return; }
            if (!Edit()) return;
            if (xf != null) CommitTransform();
            poly = null; play = false;
            SnapStruct();
            int added = 0;
            while (frames.Count < lc.Durs.Count)                               // 프레임이 모자라면 원본 길이로 보탬
            {
                var fr = new Frame { Dur = lc.Durs[frames.Count] };
                for (int i = 0; i < rows.Count; i++) fr.Cels.Add(null);
                frames.Add(fr); added++;
            }
            bool same = lc.W == W && lc.H == H;
            int dx = same ? 0 : (W - lc.W) / 2, dy = same ? 0 : H - lc.H;      // 크기가 다르면 아래 · 가운데 맞춤
            int at = rows.Count == 0 ? 0 : ri + 1;
            rSel.Clear();
            int lost = 0;
            for (int li = 0; li < lc.Layers.Count; li++)
            {
                var (row, imgs, map) = lc.Layers[li];
                var nr = row.Clone();
                nr.Name = UniqueRowName(row.Name);
                rows.Insert(at + li, nr);
                var cels = new List<Cel>();
                foreach (var im in imgs)
                {
                    var c = NewCel();
                    c.Img.Blit(im.px, im.w, im.h, im.l + dx, im.t + dy);
                    if (im.l + dx < 0 || im.t + dy < 0 || im.l + dx + im.w > W || im.t + dy + im.h > H) lost++;
                    cels.Add(c);
                }
                for (int f = 0; f < frames.Count; f++)
                    frames[f].Cels.Insert(at + li, f < map.Length && map[f] >= 0 ? cels[map[f]] : null);
                rSel.Add(nr);
            }
            ri = at + lc.Layers.Count - 1;
            rAnchor = at;
            dirty = true;
            RecomposeAll();
            Say($"레이어 {lc.Layers.Count}개 끼워 넣음({lc.From})"
                + (added > 0 ? $" · 프레임 {added}개 보탬" : "")
                + (lc.Durs.Count < frames.Count ? $" · 원본은 프레임 {lc.Durs.Count}개라 뒤쪽은 비어 있음" : "")
                + (!same ? $" · 캔버스 크기가 달라 아래 · 가운데 맞춤" : "")
                + (lost > 0 ? $" · 그림 {lost}장은 캔버스 밖으로 일부 잘림" : ""));
        }

        void DeleteSel()
        {
            if (!Edit() || CurCel == null || R.Locked) return;
            SnapPixels(CurCel);
            strokeCel = CurCel; strokeTiles.Clear();
            int x0 = sel != null ? selL : 0, x1 = sel != null ? selR : W, y0 = sel != null ? selT : 0, y1 = sel != null ? selB : H;
            for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) if (Sel(x, y)) Touch(strokeCel, strokeCel.Img.Set(x, y, 0, 0, 0, 0));
            EndStroke();
            dirty = true; RefreshTitle();
            Say(sel != null ? "선택 영역을 지웠어요" : "이 칸을 지웠어요");
        }

        // ───────── 자유 변형(Ctrl+T) — 포토샵 · 클립 스튜디오처럼 ─────────
        //  대상: 고른 프레임 × 고른 레이어의 칸(하나만 골랐으면 지금 칸). 선택 영역이 있으면 그 안의 그림만.
        //  상자 안 끌기 = 옮기기 · 모서리 = 크기(비율 유지, Shift = 자유) · 변 = 한쪽만 · Alt = 가운데 기준 · 반대편 너머로 끌면 뒤집기.
        //  방향키 1px · Shift 10px · 아래 칸에 가로 · 세로 % · Enter / Ctrl+T 확정 · Esc / Ctrl+Z 취소.
        //  여러 칸은 같은 상자로 함께 변형(서로 위치 관계 그대로). 끄는 동안은 지금 프레임만 그리고, 놓으면 나머지.
        sealed class XfItem { public Cel Cel; public TileImage Orig, Base, Flt; public byte[] Px; public bool Stale; }
        sealed class Xf
        {
            public List<XfItem> Items = new List<XfItem>();
            public bool[] Sel;
            public int L, T, R, B;                 // 원래 상자(끝 다음)
            public float X0, Y0, X1, Y1;           // 그려진 상자(X0 = 원래 왼쪽 변이 간 곳 — X1 보다 크면 좌우 뒤집힘)
            public int Fi, Ri;
            public Snap Snap;
            public bool Pasted;                    // 붙여넣기로 시작(안 옮겨도 기록 남김)
            public int Sw => R - L;
            public int Sh => B - T;
        }

        void BuildXfBar(VisualElement main)
        {
            xfBar = El(main, "ae-xf");
            xfBar.style.display = DisplayStyle.None;
            Lbl(xfBar, "변형", "ae-k");
            Lbl(xfBar, "가로 %", "ae-k"); xfWp = Int(xfBar, 100);
            Lbl(xfBar, "세로 %", "ae-k"); xfHp = Int(xfBar, 100);
            xfLockBtn = Btn(xfBar, "비율 고정", () => { xfLock = !xfLock; RefreshXfBar(); }, "숫자로 바꿀 때 가로 · 세로를 같이(마우스는 모서리 = 비율 유지, Shift = 자유)");
            xfSmoothBtn = Btn(xfBar, "또렷하게", () => { xfSmooth = !xfSmooth; MarkXfAll(); RefreshXfBar(); }, "또렷하게 = 픽셀 그대로(도트) · 부드럽게 = 섞어서(고해상도 그림)");
            Btn(xfBar, "1:1", () => { if (xf == null) return; float cx = (pX0 + pX1) / 2, cy = (pY0 + pY1) / 2; pX0 = Mathf.Round(cx - xf.Sw / 2f); pX1 = pX0 + xf.Sw; pY0 = Mathf.Round(cy - xf.Sh / 2f); pY1 = pY0 + xf.Sh; }, "원래 크기로(위치는 그대로)");
            Btn(xfBar, "확정", CommitTransform, "Enter · Ctrl+T", "ae-btn--main");
            Btn(xfBar, "취소", CancelTransform, "Esc");
            xfInfo = Lbl(xfBar, "", "ae-k");
            xfWp.RegisterValueChangedCallback(e => SetPercent(e.newValue, xfLock ? e.newValue : (int?)null));
            xfHp.RegisterValueChangedCallback(e => SetPercent(xfLock ? e.newValue : (int?)null, e.newValue));
        }

        void SetPercent(int? wp, int? hp)
        {
            if (xf == null) return;
            float cx = (pX0 + pX1) / 2, cy = (pY0 + pY1) / 2;
            if (wp.HasValue)
            {
                float w = Mathf.Max(1, Mathf.Round(xf.Sw * Mathf.Clamp(wp.Value, 1, 2000) / 100f)) * Mathf.Sign(pX1 - pX0 == 0 ? 1 : pX1 - pX0);
                pX0 = Mathf.Round(cx - w / 2); pX1 = pX0 + w;
            }
            if (hp.HasValue)
            {
                float h = Mathf.Max(1, Mathf.Round(xf.Sh * Mathf.Clamp(hp.Value, 1, 2000) / 100f)) * Mathf.Sign(pY1 - pY0 == 0 ? 1 : pY1 - pY0);
                pY0 = Mathf.Round(cy - h / 2); pY1 = pY0 + h;
            }
        }

        void RefreshXfBar()
        {
            if (xfBar == null) return;
            xfBar.style.display = xf != null ? DisplayStyle.Flex : DisplayStyle.None;
            xfLockBtn.EnableInClassList("ae-btn--on", xfLock);
            xfSmoothBtn.text = xfSmooth ? "부드럽게" : "또렷하게";
            xfSmoothBtn.EnableInClassList("ae-btn--on", xfSmooth);
            if (xf == null) return;
            float w = xf.X1 - xf.X0, h = xf.Y1 - xf.Y0;
            xfWp.SetValueWithoutNotify(Mathf.RoundToInt(Mathf.Abs(w) / xf.Sw * 100));
            xfHp.SetValueWithoutNotify(Mathf.RoundToInt(Mathf.Abs(h) / xf.Sh * 100));
            xfInfo.text = $"{Mathf.Abs(w):0}×{Mathf.Abs(h):0}px{(w < 0 ? " · 좌우 뒤집힘" : "")}{(h < 0 ? " · 위아래 뒤집힘" : "")} · {xf.Items.Count}칸";
        }

        void BeginTransform()
        {
            if (xf != null) { CommitTransform(); return; }
            if (!Edit() || frames.Count == 0 || rows.Count == 0) return;
            poly = null;
            var cels = new List<Cel>();
            foreach (int f in SelFrames())
                foreach (int r in SelRows())
                {
                    if (rows[r].Locked) continue;
                    var c = frames[f].Cels[r];
                    if (c != null && !c.Img.Empty && !cels.Contains(c)) cels.Add(c);
                }
            if (cels.Count == 0) { Say(R != null && R.Locked ? "잠긴 레이어예요." : "고른 칸에 그림이 없어요."); return; }
            var t = new Xf { Fi = fi, Ri = ri, Sel = sel };
            int L = W, T = H, Rr = 0, Bb = 0;
            foreach (var c in cels)
            {
                var it = new XfItem { Cel = c, Orig = c.Img.Clone() };
                if (sel != null)
                {
                    it.Base = c.Img.Clone(); it.Flt = new TileImage(W, H);
                    for (int y = selT; y < selB; y++)
                        for (int x = selL; x < selR; x++)
                        {
                            if (!sel[y * W + x]) continue;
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
            t.X0 = pX0 = L; t.Y0 = pY0 = T; t.X1 = pX1 = Rr; t.Y1 = pY1 = Bb;
            if (play) { play = false; Refresh(); }
            t.Snap = Capture(null, t.Items.Select(i => i.Cel));
            Push(t.Snap);
            xf = t;
            RefreshXfBar();
            Say((sel != null ? "선택한 그림" : t.Items.Count > 1 ? $"고른 칸 {t.Items.Count}개" : $"‘{R.Name}’ 전체") + " 변형 — 안 = 옮기기 · 모서리 = 크기(Shift = 자유) · 변 = 한쪽 · Alt = 가운데 기준 · Enter 확정 · Esc 취소");
            overlay.MarkDirtyRepaint();
        }

        void TickXf()
        {
            if (xf == null) return;
            if (xf.Fi != fi || xf.Ri != ri || frames.Count == 0) { CommitTransform(); return; }
            ApplyXf(!moving);
        }

        void MarkXfAll() { if (xf == null) return; foreach (var it in xf.Items) it.Stale = true; moveDirty = true; }

        /// <summary>바라는 상자를 그림에 반영. all = 지금 프레임 밖의 칸도(끄는 중이 아닐 때).</summary>
        void ApplyXf(bool all)
        {
            if (xf == null) return;
            if (pX0 != xf.X0 || pX1 != xf.X1 || pY0 != xf.Y0 || pY1 != xf.Y1)
            {
                xf.X0 = pX0; xf.X1 = pX1; xf.Y0 = pY0; xf.Y1 = pY1;
                foreach (var it in xf.Items) it.Stale = true;
                dirty = true;
                RefreshTitle(); RefreshXfBar();
                selEl.MarkDirtyRepaint(); overlay.MarkDirtyRepaint();
            }
            var done = new List<Cel>();
            var cur = frames.Count > 0 ? F : null;
            foreach (var it in xf.Items)
            {
                if (!it.Stale) continue;
                if (!all && (cur == null || !cur.Cels.Contains(it.Cel))) continue;
                it.Cel.Img = RenderXf(it);
                it.Stale = false; done.Add(it.Cel);
            }
            if (done.Count == 0 && !moveDirty) return;
            if (moveDirty && done.Count == 0) done.AddRange(xf.Items.Select(i => i.Cel));
            moveDirty = false;
            bool lazy = (long)W * H * frames.Count > BIG;
            for (int f = 0; f < frames.Count; f++)
            {
                if (!done.Any(c => frames[f].Cels.Contains(c))) continue;
                if (lazy && f != fi) { while (stale.Count <= f) stale.Add(true); stale[f] = true; }
                else ComposeFrame(f);
            }
        }

        /// <summary>뜬 그림을 지금 상자에 맞춰 그린 칸 그림.</summary>
        TileImage RenderXf(XfItem it)
        {
            var t = xf;
            float w = t.X1 - t.X0, h = t.Y1 - t.Y0;
            // 크기 그대로 · 정수 위치 = 빠른 길
            if (w == t.Sw && h == t.Sh && t.X0 == Mathf.Round(t.X0) && t.Y0 == Mathf.Round(t.Y0))
            {
                int dx = (int)t.X0 - t.L, dy = (int)t.Y0 - t.T;
                if (it.Base == null) return Shifted(it.Flt, dx, dy);
                var im = it.Base.Clone(); Paste(im, it.Flt, dx, dy); return im;
            }
            int x0 = Mathf.FloorToInt(Mathf.Min(t.X0, t.X1)), x1 = Mathf.CeilToInt(Mathf.Max(t.X0, t.X1));
            int y0 = Mathf.FloorToInt(Mathf.Min(t.Y0, t.Y1)), y1 = Mathf.CeilToInt(Mathf.Max(t.Y0, t.Y1));
            x0 = Math.Max(x0, 0); y0 = Math.Max(y0, 0); x1 = Math.Min(x1, W); y1 = Math.Min(y1, H);
            var res = it.Base != null ? it.Base.Clone() : new TileImage(W, H);
            if (x1 <= x0 || y1 <= y0) return res;
            int dw = x1 - x0, dh = y1 - y0, sw = t.Sw, sh = t.Sh;
            var buf = new byte[dw * dh * 4];
            var src = it.Px;
            for (int y = 0; y < dh; y++)
            {
                float v = (y0 + y + 0.5f - t.Y0) / h;              // 0~1(뒤집혀도 맞음)
                if (v < 0 || v >= 1) continue;
                float syf = v * sh;
                for (int x = 0; x < dw; x++)
                {
                    float u = (x0 + x + 0.5f - t.X0) / w;
                    if (u < 0 || u >= 1) continue;
                    float sxf = u * sw;
                    int o = (y * dw + x) * 4;
                    if (!xfSmooth)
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

        static void Bilinear(byte[] s, int w, int h, float fx, float fy, byte[] d, int o)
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
        void Paste(TileImage dst, TileImage src, int dx, int dy)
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
        Vector2 XfMap(Vector2 p)
        {
            var t = xf;
            return new Vector2(t.X0 + (p.x - t.L) / t.Sw * (t.X1 - t.X0), t.Y0 + (p.y - t.T) / t.Sh * (t.Y1 - t.Y0));
        }

        // ── 마우스로 잡기
        void XfDown(PointerDownEvent e, Vector2 pf)
        {
            // 크기 점: 지금 보이는 상자(pX · pY) 기준 · 화면에서 12px 안이면 잡힘(상자 안쪽이어도 점이 먼저)
            float tol = 12f / Mathf.Max(0.01f, zoom);
            float[] xs = { pX0, (pX0 + pX1) / 2, pX1 }, ys = { pY0, (pY0 + pY1) / 2, pY1 };
            dragHx = dragHy = 0;
            float best = float.MaxValue;
            for (int j = 0; j < 3; j++)
                for (int i = 0; i < 3; i++)
                {
                    if (i == 1 && j == 1) continue;
                    float d = Mathf.Max(Mathf.Abs(pf.x - xs[i]), Mathf.Abs(pf.y - ys[j]));
                    if (d <= tol && d < best) { best = d; dragHx = i - 1; dragHy = j - 1; }
                }
            dragStart = pf;
            sX0 = pX0; sY0 = pY0; sX1 = pX1; sY1 = pY1;
            moving = true;
            view.CapturePointer(e.pointerId);
        }

        void XfDrag(Vector2 pf, bool shift, bool alt)
        {
            var d = pf - dragStart;
            if (dragHx == 0 && dragHy == 0)
            {
                float dx = Mathf.Round(d.x), dy = Mathf.Round(d.y);
                pX0 = sX0 + dx; pX1 = sX1 + dx; pY0 = sY0 + dy; pY1 = sY1 + dy;
                return;
            }
            float cx = (sX0 + sX1) / 2, cy = (sY0 + sY1) / 2;
            // 잡은 변의 처음 위치와 기준점(반대편 또는 가운데)
            float gx = dragHx < 0 ? sX0 : sX1, gy = dragHy < 0 ? sY0 : sY1;
            float ax = alt ? cx : dragHx < 0 ? sX1 : sX0, ay = alt ? cy : dragHy < 0 ? sY1 : sY0;
            float nx = gx + d.x, ny = gy + d.y;
            bool corner = dragHx != 0 && dragHy != 0;
            if (corner && !shift)
            {
                float w0 = gx - ax, h0 = gy - ay;
                float kx = w0 != 0 ? (nx - ax) / w0 : 1, ky = h0 != 0 ? (ny - ay) / h0 : 1;
                float k = Mathf.Abs(kx) >= Mathf.Abs(ky) ? kx : ky;
                nx = ax + w0 * k; ny = ay + h0 * k;
            }
            float X0 = sX0, X1 = sX1, Y0 = sY0, Y1 = sY1;
            if (dragHx != 0)
            {
                float v = Mathf.Round(nx), opp = alt ? Mathf.Round(2 * cx - nx) : (dragHx < 0 ? sX1 : sX0);
                if (dragHx < 0) { X0 = v; X1 = opp; } else { X1 = v; X0 = opp; }
                if (Mathf.Abs(X1 - X0) < 1) X1 = X0 + (X1 >= X0 ? 1 : -1);
            }
            if (dragHy != 0)
            {
                float v = Mathf.Round(ny), opp = alt ? Mathf.Round(2 * cy - ny) : (dragHy < 0 ? sY1 : sY0);
                if (dragHy < 0) { Y0 = v; Y1 = opp; } else { Y1 = v; Y0 = opp; }
                if (Mathf.Abs(Y1 - Y0) < 1) Y1 = Y0 + (Y1 >= Y0 ? 1 : -1);
            }
            pX0 = X0; pX1 = X1; pY0 = Y0; pY1 = Y1;
        }

        void XfUp() { moving = false; MarkXfAll(); }

        void DrawXfBox(Painter2D p)
        {
            var t = xf;
            float x0 = Mathf.Min(t.X0, t.X1) * zoom, x1 = Mathf.Max(t.X0, t.X1) * zoom, y0 = Mathf.Min(t.Y0, t.Y1) * zoom, y1 = Mathf.Max(t.Y0, t.Y1) * zoom;
            p.strokeColor = new Color(0, 0, 0, 0.9f); p.lineWidth = 3; p.BeginPath(); Rc(p, x0, y0, x1 - x0, y1 - y0); p.Stroke();
            p.strokeColor = new Color(1f, 0.83f, 0.2f, 1f); p.lineWidth = 1.5f; p.BeginPath(); Rc(p, x0, y0, x1 - x0, y1 - y0); p.Stroke();
            float mx = (x0 + x1) / 2, my = (y0 + y1) / 2;
            foreach (var (qx, qy) in new[] { (x0, y0), (mx, y0), (x1, y0), (x0, my), (x1, my), (x0, y1), (mx, y1), (x1, y1) })
            {
                p.fillColor = new Color(0, 0, 0, 0.9f); p.BeginPath(); Rc(p, qx - 5, qy - 5, 10, 10); p.Fill();
                p.fillColor = new Color(1f, 0.83f, 0.2f, 1f); p.BeginPath(); Rc(p, qx - 4, qy - 4, 8, 8); p.Fill();
            }
        }

        void CommitTransform()
        {
            if (xf == null) return;
            var t = xf;
            ApplyXf(true);
            xf = null;
            moving = false;
            bool changed = t.X0 != t.L || t.Y0 != t.T || t.X1 != t.R || t.Y1 != t.B;
            if (t.Sel != null && changed)
            {
                // 선택 영역도 같이 변형(가장 가까운 픽셀)
                var m = new bool[W * H];
                float w = t.X1 - t.X0, h = t.Y1 - t.Y0;
                for (int y = 0; y < H; y++)
                {
                    float v = (y + 0.5f - t.Y0) / h; if (v < 0 || v >= 1) continue;
                    int sy = t.T + Math.Min(t.Sh - 1, (int)(v * t.Sh));
                    for (int x = 0; x < W; x++)
                    {
                        float u = (x + 0.5f - t.X0) / w; if (u < 0 || u >= 1) continue;
                        int sx = t.L + Math.Min(t.Sw - 1, (int)(u * t.Sw));
                        if (t.Sel[sy * W + sx]) m[y * W + x] = true;
                    }
                }
                SetSel(m);
            }
            foreach (var it in t.Items) it.Cel.Img.Trim();
            if (!changed && !t.Pasted && undo.Count > 0 && undo[undo.Count - 1] == t.Snap) undo.RemoveAt(undo.Count - 1);   // 안 바꿨으면 기록 안 남김
            RefreshXfBar();
            selEl.MarkDirtyRepaint(); overlay.MarkDirtyRepaint();
            if (changed) Say($"변형 확정 — {Mathf.Abs(t.X1 - t.X0):0}×{Mathf.Abs(t.Y1 - t.Y0):0}px ({Mathf.Abs(t.X1 - t.X0) / t.Sw * 100:0}% × {Mathf.Abs(t.Y1 - t.Y0) / t.Sh * 100:0}%)");
        }

        void CancelTransform()
        {
            if (xf == null) return;
            var t = xf;
            xf = null; moving = false;
            foreach (var it in t.Items) it.Cel.Img = it.Orig;
            if (undo.Count > 0 && undo[undo.Count - 1] == t.Snap) undo.RemoveAt(undo.Count - 1);
            for (int f = 0; f < frames.Count; f++) if (t.Items.Any(i => frames[f].Cels.Contains(i.Cel))) ComposeFrame(f);
            RefreshXfBar();
            selEl.MarkDirtyRepaint(); overlay.MarkDirtyRepaint();
            Say("변형 취소");
        }

        void Nudge(Vector2Int d) { if (xf != null) { pX0 += d.x; pX1 += d.x; pY0 += d.y; pY1 += d.y; } }

        void SetTool(Tool t)
        {
            if (xf != null) CommitTransform();
            if (!IsSelTool(t)) poly = null;
            tool = t;
            Refresh();
        }

        void StartRename(VisualElement host, Button nb, int r)
        {
            if (readOnly || r < 0 || r >= rows.Count) return;
            ri = r;
            var tf = new TextField { value = rows[r].Name };
            tf.AddToClassList("ae-text"); tf.AddToClassList("ae-tl-rename");
            int at = host.IndexOf(nb);
            host.Remove(nb);
            host.Insert(Math.Max(0, at), tf);
            renameTf = tf;
            bool done = false;
            void Finish(bool ok)
            {
                if (done) return;
                done = true;
                renameTf = null; cancelRename = null;
                var v = (tf.value ?? "").Trim();
                if (ok && v.Length > 0 && r < rows.Count && v != rows[r].Name) { SnapStruct(); rows[r].Name = v; dirty = true; Say($"레이어 이름 → ‘{v}’"); }
                Refresh();
                Root.Focus();
            }
            cancelRename = () => Finish(false);
            tf.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { Finish(true); e.StopPropagation(); }
                else if (e.keyCode == KeyCode.Escape) { Finish(false); e.StopPropagation(); }
            }, TrickleDown.TrickleDown);
            tf.RegisterCallback<FocusOutEvent>(_ => Finish(true));
            tf.schedule.Execute(() => { tf.Focus(); tf.SelectAll(); });
        }
    }
}
