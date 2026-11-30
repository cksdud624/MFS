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
    // 도트 편집기(SpriteEditor) 나눈 파일 — 실행 취소 · 합치기 · 프레임 · 셀 · 레이어 조작 · 캔버스 기준 · 발밑 선 · 그리기 · 톤 잇기 · 보기 (2026/11/30 정리: 한 파일 35만 자를 역할별로 나눔. 필드는 모두 SpriteEditor.cs 에)
    public sealed partial class SpriteEditor
    {
        void Push(Snap s) { undo.Add(s); if (undo.Count > UNDO_MAX) undo.RemoveAt(0); redo.Clear(); }
        void SnapStruct() { if (xf != null) CommitTransform(); Push(Capture()); }
        void SnapPixels(Cel c) { if (xf != null) CommitTransform(); Push(Capture(c)); }

        void Restore(Snap s)
        {
            rows = s.Rows.Select(r => r.Clone()).ToList();
            frames = s.Frames.Select(x => new Frame { Dur = x.dur, Cels = x.cels.ToList() }).ToList();
            fi = s.Fi; ri = s.Ri;
            if (s.PxCel != null) s.PxCel.Img.Restore(s.Tiles);
            if (s.Many != null) foreach (var (c, t) in s.Many) if (c.Img.Count == t.Length) c.Img.Restore(t);
        }

        void Undo()
        {
            if (xf != null) { CancelTransform(); return; }
            if (undo.Count == 0 || readOnly) return;
            var s = undo[undo.Count - 1]; undo.RemoveAt(undo.Count - 1);
            redo.Add(Capture(s.PxCel, s.Many?.Select(x => x.cel)));
            Restore(s);
            dirty = true;
            RecomposeAll();
        }

        void Redo()
        {
            if (redo.Count == 0 || readOnly) return;
            if (xf != null) CommitTransform();
            var s = redo[redo.Count - 1]; redo.RemoveAt(redo.Count - 1);
            undo.Add(Capture(s.PxCel, s.Many?.Select(x => x.cel)));
            Restore(s);
            dirty = true;
            RecomposeAll();
        }

        // ───────── 합치기 · 텍스처 ─────────
        //  · 그림은 128×128 조각(TileImage). 펜이 지나간 조각만 다시 합쳐, 그 조각만 그래픽 카드로 올린다(CopyTexture).
        //  · 한 화면 갱신에 한 번만(Tick → Flush). 임시 버퍼는 재사용(끊김 없음).
        //  · 전체 다시 합치기는 조각을 여러 코어로 나눠(Parallel). 큰 그림이면 지금 프레임만 바로, 나머지는 조금씩.
        static bool canCopy => SystemInfo.copyTextureSupport != UnityEngine.Rendering.CopyTextureSupport.None;
        readonly Dictionary<int, List<(Texture2D tex, byte[] buf)>> stagePool = new Dictionary<int, List<(Texture2D, byte[])>>();

        int TilesX => (W + TileImage.T - 1) / TileImage.T;
        int TilesY => (H + TileImage.T - 1) / TileImage.T;

        void TileRect(int i, out int x0, out int y0, out int tw, out int th)
        {
            int tx = i % TilesX, ty = i / TilesX;
            x0 = tx * TileImage.T; y0 = ty * TileImage.T;
            tw = Math.Min(TileImage.T, W - x0); th = Math.Min(TileImage.T, H - y0);
        }

        void FillLayers(Frame fr, int tile, TileComp.Layer[] L)
        {
            for (int r = 0; r < rows.Count; r++)
            {
                var c = r < fr.Cels.Count ? fr.Cels[r] : null;
                var row = rows[r];
                L[r] = new TileComp.Layer
                {
                    Px = c != null && c.Img != null && tile < c.Img.Count ? c.Img.Tiles[tile] : null,
                    Visible = row.Visible, Clip = row.Clip, Opacity = (float)row.Opacity, Mode = TileComp.ModeOf(row.Blend),
                };
            }
        }

        TileComp.Layer[] MainLayers() { if (mainLayers.Length != rows.Count) mainLayers = new TileComp.Layer[rows.Count]; return mainLayers; }

        /// <summary>프레임 f 전체 → fullBuf(아래 → 위 줄, 텍스처용). 조각마다 다른 코어에서.</summary>
        void ComposeFull(int f)
        {
            if (fullBuf.Length != W * H * 4) fullBuf = new byte[W * H * 4];
            var fr = frames[f];
            int n = TilesX * TilesY, nr = rows.Count;
            var dst = fullBuf;
            if (n <= 2)
            {
                var L = MainLayers();
                for (int i = 0; i < n; i++) { TileRect(i, out int x0, out int y0, out int tw, out int th); FillLayers(fr, i, L); TileComp.Compose(L, tw, th, mainScratch, dst, x0, y0, W, H, true); }
                return;
            }
            System.Threading.Tasks.Parallel.For(0, n,
                () => (new TileComp.Scratch(), new TileComp.Layer[nr]),
                (i, st, loc) =>
                {
                    TileRect(i, out int x0, out int y0, out int tw, out int th);
                    FillLayers(fr, i, loc.Item2);
                    TileComp.Compose(loc.Item2, tw, th, loc.Item1, dst, x0, y0, W, H, true);
                    return loc;
                },
                _ => { });
        }

        Texture2D TexFor(int i)
        {
            while (frameTex.Count <= i) frameTex.Add(null);
            var t = frameTex[i];
            if (t == null || t.width != W || t.height != H)
            {
                if (t != null) TexGrave.Kill(t);
                t = frameTex[i] = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Mori edit " + key + " " + i };
            }
            return t;
        }

        /// <summary>프레임 f 를 통째로 다시 합쳐 텍스처에.</summary>
        void ComposeFrame(int f)
        {
            ComposeFull(f);
            var t = TexFor(f);
            t.SetPixelData(fullBuf, 0);
            t.Apply(false, false);
            while (stale.Count <= f) stale.Add(false);
            stale[f] = false;
            while (silStale.Count <= f) silStale.Add(true);
            if (onion && onionStyle != 3) MakeSil(f); else silStale[f] = true;
        }

        /// <summary>
        /// fullBuf(방금 합친 프레임) → 어니언 그림. 윤곽선 = 흰 테두리, 실루엣 = 흰 덩어리,
        /// 단색 명암 = 원래 색을 버리고 밝기만 회색(어두운 곳도 보이게 70 ~ 255) + 테두리는 흰색 — 칠할 때 빨강 · 파랑 한 색으로 입혀짐.
        /// </summary>
        void MakeSil(int f)
        {
            int n = W * H;
            if (silBuf.Length != n * 4) silBuf = new byte[n * 4];
            var src = fullBuf; var d = silBuf;
            bool outline = onionStyle == 0, mono = onionStyle == 2, shade = onionStyle == 4;
            for (int y = 0; y < H; y++)
            {
                int row = y * W;
                for (int x = 0; x < W; x++)
                {
                    int i = row + x, k = i * 4;
                    byte a = src[k + 3];
                    bool on = a > 24;
                    // 테두리 = 옆(4방향)에 빈 칸이 있는 픽셀
                    bool edge = on && (x == 0 || x == W - 1 || y == 0 || y == H - 1
                        || src[k - 4 + 3] <= 24 || src[k + 4 + 3] <= 24 || src[k - W * 4 + 3] <= 24 || src[k + W * 4 + 3] <= 24);
                    byte g = 255;
                    if (shade && on && !edge)
                    {
                        // 명암 경계선 = 옆(4방향) 픽셀보다 SHADE_STEP 넘게 밝은 쪽 픽셀(1px 선 — 밝은 면 가장자리에)
                        float me = Lum(src, k);
                        bool line = me - Lum(src, k - 4) > SHADE_STEP || me - Lum(src, k + 4) > SHADE_STEP
                            || me - Lum(src, k - W * 4) > SHADE_STEP || me - Lum(src, k + W * 4) > SHADE_STEP;
                        on = line;
                        g = 210;                                     // 바깥 윤곽선보다 살짝 어둡게 — 둘이 구분되게
                    }
                    if (outline) on = edge;
                    if (mono && on && !edge)
                    {
                        float lum = (0.299f * src[k] + 0.587f * src[k + 1] + 0.114f * src[k + 2]) / 255f;
                        g = (byte)(70 + 185 * lum);
                    }
                    d[k] = d[k + 1] = d[k + 2] = g;
                    d[k + 3] = on ? (byte)255 : (byte)0;
                }
            }
            while (silTex.Count <= f) silTex.Add(null);
            var t = silTex[f];
            if (t == null || t.width != W || t.height != H)
            {
                if (t != null) TexGrave.Kill(t);
                t = silTex[f] = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Mori onion " + f };
            }
            t.SetPixelData(silBuf, 0);
            t.Apply(false, false);
            silStale[f] = false;
        }

        /// <summary>
        /// 어니언 보기 키. want 0 = 전부 · 1 = 이전만 · 2 = 다음만.
        /// 누르고 보기: 누르는 동안만(키 반복은 무시) — 떼면 누르기 전 상태(켬 · 끔 · 한쪽만)로.
        /// 계속 보기: 이미 그 모습이면 끄고, 아니면 그 모습으로 켬.
        /// </summary>
        void OnionViewKey(int want, KeyCode key)
        {
            if (onionHold)
            {
                if (onionHoldKey == key) return;                       // 누르고 있는 중(키 반복)
                if (onionHoldKey == KeyCode.None) { holdSavedOn = onion; holdSavedSolo = onionSolo; }
                onionHoldKey = key;
                onion = true; onionSolo = want;
            }
            else if (onion && onionSolo == want) onion = false;
            else { onion = true; onionSolo = want; }
            OnionChanged();
        }

        void EndOnionHold()
        {
            onionHoldKey = KeyCode.None;
            onion = holdSavedOn; onionSolo = holdSavedSolo;
            OnionChanged();
        }

        void ToggleOnionHold()
        {
            if (onionHoldKey != KeyCode.None) EndOnionHold();
            onionHold = !onionHold;
            PlayerPrefs.SetInt("mori.editor.onionHold", onionHold ? 1 : 0);
            Say("어니언 보기 키: " + (onionHold ? "누르고 보기(누르는 동안만)" : "계속 보기(누를 때마다 켜고 끔)"));
            Refresh();
        }

        /// <summary>어니언 색 견본 — 이 색이 어느 쪽인지. 누르면 그 쪽 색 고르기 줄이 열림(다시 누르면 닫힘).</summary>
        VisualElement Swatch(VisualElement p, int side)
        {
            var sw = new VisualElement(); sw.AddToClassList("ae-onion-sw");
            sw.tooltip = (side == 1 ? "이전" : "다음") + " 프레임 색 — 눌러서 바꾸기";
            sw.RegisterCallback<ClickEvent>(_ => { onionPickSide = onionPickSide == side ? 0 : side; BuildOnionPick(); });
            p.Add(sw);
            return sw;
        }

        void BuildOnionPick()
        {
            onionPrevSw.style.backgroundColor = onionPrevCol;
            onionNextSw.style.backgroundColor = onionNextCol;
            onionPrevSw.EnableInClassList("ae-onion-sw--on", onionPickSide == 1);
            onionNextSw.EnableInClassList("ae-onion-sw--on", onionPickSide == 2);
            onionPick.Clear();
            onionPick.style.display = onionPickSide == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            if (onionPickSide == 0) return;
            int side = onionPickSide;
            Lbl(onionPick, side == 1 ? "이전 색" : "다음 색", "ae-k");
            foreach (var (name, c) in ONION_COLORS)
            {
                var cc = c;
                var b = new VisualElement(); b.AddToClassList("ae-onion-pc");
                b.style.backgroundColor = c;
                b.tooltip = name;
                b.EnableInClassList("ae-onion-pc--on", Same(c, side == 1 ? onionPrevCol : onionNextCol));
                b.RegisterCallback<ClickEvent>(_ => SetOnionCol(side, cc));
                onionPick.Add(b);
            }
            Btn(onionPick, "지금 색으로", () => { var m = (Color)colors.Main; m.a = 1; SetOnionCol(side, m); }, "편집기에서 고른 메인 색을 이 쪽 색으로");
            Btn(onionPick, "기본", () => SetOnionCol(side, side == 1 ? ONION_PREV : ONION_NEXT), "기본 색으로(이전 = 빨강 · 다음 = 파랑)");
            Btn(onionPick, "닫기", () => { onionPickSide = 0; BuildOnionPick(); }, "색 고르기 닫기");
            static bool Same(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.02f;
        }

        void SetOnionCol(int side, Color c)
        {
            if (side == 1) { onionPrevCol = c; PlayerPrefs.SetString("mori.editor.onionPrevCol", ColorUtility.ToHtmlStringRGB(c)); }
            else { onionNextCol = c; PlayerPrefs.SetString("mori.editor.onionNextCol", ColorUtility.ToHtmlStringRGB(c)); }
            if (!onion) onion = true;
            BuildOnionPick();
            OnionChanged();
        }

        static float Lum(byte[] p, int k) => (0.299f * p[k] + 0.587f * p[k + 1] + 0.114f * p[k + 2]) / 255f;

        void MarkSilAll() { for (int i = 0; i < silStale.Count; i++) silStale[i] = true; }

        void OnionChanged()
        {
            PlayerPrefs.SetInt("mori.editor.onionPrev", onionPrev); PlayerPrefs.SetInt("mori.editor.onionNext", onionNext);
            PlayerPrefs.SetInt("mori.editor.onionStyle", onionStyle); PlayerPrefs.SetInt("mori.editor.onionAlpha", onionAlpha);
            PlayerPrefs.SetInt("mori.editor.onionOver", onionOver ? 1 : 0);
            ApplyOnionOrder();
            Refresh();
        }

        /// <summary>보기 방식 다음으로. 예전 합성으로 넘어가면 예전처럼 ‘아래에’ 로(다시 ‘위에’ 로 바꿀 수 있음).</summary>
        void NextOnionStyle()
        {
            onionStyle = ONION_STYLE_ORDER[(Array.IndexOf(ONION_STYLE_ORDER, onionStyle) + 1) % ONION_STYLE_ORDER.Length];
            if (onionStyle == 3) onionOver = false;
            MarkSilAll();
            OnionChanged();
        }

        /// <summary>
        /// 위에 = 지금 그림 위, 아래에 = 밑. 어니언끼리는 이전 프레임(빨강)이 다음 프레임보다 항상 위,
        /// 같은 쪽에서는 가까운 프레임이 위. 아래 → 위: 뒤 3 · 2 · 1 → 앞 3 · 2 · 1.
        /// </summary>
        void ApplyOnionOrder()
        {
            if (rigFrontEl == null || rigBackEl == null || onionEls.Count < 6) return;
            var order = new[] { onionEls[5], onionEls[3], onionEls[1], onionEls[4], onionEls[2], onionEls[0] };   // [k*2] = 앞, [k*2+1] = 뒤
            if (onionOver)
            {
                var at = rigFrontEl;
                foreach (var el in order) { el.PlaceInFront(at); at = el; }
            }
            else
            {
                var at = rigBackEl;
                for (int i = order.Length - 1; i >= 0; i--) { order[i].PlaceBehind(at); at = order[i]; }
            }
        }

        /// <summary>어니언으로 보일 프레임의 윤곽선 · 실루엣이 낡았으면 새로(그 프레임을 다시 합침).</summary>
        void TickOnion()
        {
            if (!onion || play || onionStyle == 3 || frames.Count < 2) return;
            bool changed = false;
            foreach (int f in OnionFrames())
            {
                bool need = f >= silStale.Count || silStale[f] || f >= silTex.Count || silTex[f] == null || silTex[f].width != W || silTex[f].height != H;
                if (!need) continue;
                ComposeFull(f);
                MakeSil(f);
                changed = true;
            }
            if (changed) Layout();
        }

        IEnumerable<int> OnionFrames()
        {
            for (int k = 0; k < 3; k++)
            {
                int pf = fi - 1 - k, nf = fi + 1 + k;
                if (loop && frames.Count > 2) { pf = (pf + frames.Count) % frames.Count; nf %= frames.Count; }
                if (k < onionPrev && pf >= 0 && pf < frames.Count && pf != fi) yield return pf;
                if (k < onionNext && nf >= 0 && nf < frames.Count && nf != fi) yield return nf;
            }
        }

        /// <summary>구조가 바뀐 뒤(프레임 · 레이어 · 속성 · 되돌리기). 큰 그림이면 지금 프레임만 바로, 나머지는 Tick 에서.</summary>
        void RecomposeAll()
        {
            foreach (var fr in frames) { while (fr.Cels.Count < rows.Count) fr.Cels.Add(null); while (fr.Cels.Count > rows.Count) fr.Cels.RemoveAt(fr.Cels.Count - 1); }
            fi = Mathf.Clamp(fi, 0, Math.Max(0, frames.Count - 1));
            ri = Mathf.Clamp(ri, 0, Math.Max(0, rows.Count - 1));
            PruneSel();
            dirtyTiles.Clear(); dirtyCel = null;
            for (int i = frameTex.Count - 1; i >= frames.Count; i--) { if (frameTex[i] != null) TexGrave.Kill(frameTex[i]); frameTex.RemoveAt(i); }
            for (int i = silTex.Count - 1; i >= frames.Count; i--) { if (silTex[i] != null) TexGrave.Kill(silTex[i]); silTex.RemoveAt(i); }
            while (silStale.Count > frames.Count) silStale.RemoveAt(silStale.Count - 1);
            MarkSilAll();
            while (stale.Count < frames.Count) stale.Add(true);
            while (stale.Count > frames.Count) stale.RemoveAt(stale.Count - 1);
            bool lazy = (long)W * H * frames.Count > BIG;
            for (int i = 0; i < frames.Count; i++)
            {
                bool hasTex = i < frameTex.Count && frameTex[i] != null && frameTex[i].width == W && frameTex[i].height == H;
                if (!lazy || i == fi || !hasTex) ComposeFrame(i);
                else stale[i] = true;
            }
            PushLive();
            Refresh();
        }

        /// <summary>미뤄 둔 프레임을 조금씩(한 번에 약 백만 픽셀).</summary>
        void CatchUp()
        {
            long budget = BIG;
            for (int i = 0; i < frames.Count && budget > 0; i++)
            {
                int k = (fi + i) % frames.Count;          // 지금 프레임 가까이부터
                if (k >= stale.Count || !stale[k]) continue;
                ComposeFrame(k);
                budget -= (long)W * H;
            }
        }

        /// <summary>점 하나를 셀에 — 바뀐 조각을 기억(화면 갱신 때 그 조각만 다시 합침).</summary>
        void Touch(Cel cel, int tile)
        {
            if (tile < 0) return;
            if (dirtyCel != null && dirtyCel != cel) Flush();
            dirtyCel = cel;
            dirtyTiles.Add(tile);
            if (cel == strokeCel) strokeTiles.Add(tile);
        }

        (Texture2D tex, byte[] buf) Stage(int tw, int th)
        {
            int k = (tw << 16) | th;
            if (!stagePool.TryGetValue(k, out var list)) stagePool[k] = list = new List<(Texture2D, byte[])>();
            stageUsed.TryGetValue(k, out int used);
            stageUsed[k] = used + 1;
            if (used < list.Count) return list[used];
            var s = (new Texture2D(tw, th, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Mori edit stage" }, new byte[tw * th * 4]);
            list.Add(s);
            return s;
        }

        /// <summary>기억해 둔 조각만 다시 합쳐 올린다(그 셀을 쓰는 모든 프레임).</summary>
        void Flush()
        {
            if (dirtyCel == null || dirtyTiles.Count == 0) { dirtyTiles.Clear(); return; }
            var c = dirtyCel;
            int n = TilesX * TilesY;
            stageUsed.Clear();
            for (int f = 0; f < frames.Count; f++)
            {
                if (!frames[f].Cels.Contains(c)) continue;
                bool hasTex = f < frameTex.Count && frameTex[f] != null && frameTex[f].width == W && frameTex[f].height == H;
                while (silStale.Count <= f) silStale.Add(true);
                silStale[f] = true;                                  // 어니언 윤곽선은 나중에(보일 때) 다시
                if (!hasTex || !canCopy || dirtyTiles.Count * 2 > n || (f < stale.Count && stale[f])) { ComposeFrame(f); continue; }
                var L = MainLayers();
                foreach (int i in dirtyTiles)
                {
                    if (i < 0 || i >= n) continue;
                    TileRect(i, out int x0, out int y0, out int tw, out int th);
                    FillLayers(frames[f], i, L);
                    var (st, buf) = Stage(tw, th);
                    TileComp.Compose(L, tw, th, mainScratch, buf, 0, 0, tw, th, true);
                    st.SetPixelData(buf, 0);
                    st.Apply(false, false);
                    UnityEngine.Graphics.CopyTexture(st, 0, 0, 0, 0, tw, th, frameTex[f], 0, 0, x0, H - y0 - th);
                }
            }
            dirtyTiles.Clear();
        }

        /// <summary>지금 프레임의 (x, y) 에 보이는 색(합친 결과).</summary>
        Color32 ComposedAt(int x, int y)
        {
            int ts = TileImage.T, i = (y / ts) * TilesX + x / ts;
            TileRect(i, out int x0, out int y0, out int tw, out int th);
            if (pickBuf.Length < tw * th * 4) pickBuf = new byte[TileImage.T * TileImage.T * 4];
            var buf = pickBuf;
            var L = MainLayers();
            FillLayers(F, i, L);
            TileComp.Compose(L, tw, th, mainScratch, buf, 0, 0, tw, th, false);
            int k = ((y - y0) * tw + (x - x0)) * 4;
            return new Color32(buf[k], buf[k + 1], buf[k + 2], buf[k + 3]);
        }

        void PushLive()
        {
            if (key == null || frameTex.Count == 0) return;
            ArtLib.SetLive(key, frameTex.ToArray(), frames.Select((f, i) => MsOf(i)).ToArray(), once, foot, centerPivot);
        }

        // ───────── 프레임 · 셀 · 레이어 조작 ─────────
        bool Edit() { if (readOnly) { Say("보기 전용 파일이에요."); return false; } return true; }

        List<int> SelFrames()
        {
            var l = new List<int>();
            for (int i = 0; i < frames.Count; i++) if (i == fi || fSel.Contains(frames[i])) l.Add(i);
            return l;
        }

        List<int> SelRows()
        {
            var l = new List<int>();
            for (int i = 0; i < rows.Count; i++) if (i == ri || rSel.Contains(rows[i])) l.Add(i);
            return l;
        }

        void PruneSel()
        {
            fSel.RemoveWhere(x => !frames.Contains(x));
            rSel.RemoveWhere(x => !rows.Contains(x));
        }

        void FrameClick(int f, bool ctrl, bool shift)
        {
            if (f < 0 || f >= frames.Count) return;
            if (xf != null) CommitTransform();
            if (shift)
            {
                int a = fAnchor >= 0 && fAnchor < frames.Count ? fAnchor : fi;
                fSel.Clear();
                for (int i = Math.Min(a, f); i <= Math.Max(a, f); i++) fSel.Add(frames[i]);
                fi = f;
            }
            else if (ctrl)
            {
                if (fi < frames.Count) fSel.Add(frames[fi]);
                if (fSel.Contains(frames[f]) && fSel.Count > 1)
                {
                    fSel.Remove(frames[f]);
                    if (f == fi) fi = frames.IndexOf(fSel.First(x => frames.Contains(x)));
                }
                else { fSel.Add(frames[f]); fi = f; }
                fAnchor = f;
            }
            else { fSel.Clear(); fAnchor = f; fi = f; }
            play = false;
            Refresh();
        }

        void RowClick(int r, bool ctrl, bool shift)
        {
            if (r < 0 || r >= rows.Count) return;
            if (xf != null) CommitTransform();
            if (shift)
            {
                int a = rAnchor >= 0 && rAnchor < rows.Count ? rAnchor : ri;
                rSel.Clear();
                for (int i = Math.Min(a, r); i <= Math.Max(a, r); i++) rSel.Add(rows[i]);
                ri = r;
            }
            else if (ctrl)
            {
                if (ri < rows.Count) rSel.Add(rows[ri]);
                if (rSel.Contains(rows[r]) && rSel.Count > 1)
                {
                    rSel.Remove(rows[r]);
                    if (r == ri) ri = rows.IndexOf(rSel.First(x => rows.Contains(x)));
                }
                else { rSel.Add(rows[r]); ri = r; }
                rAnchor = r;
            }
            else { rSel.Clear(); rAnchor = r; ri = r; }
            Refresh();
        }

        void SelAllFrames() { fSel.Clear(); foreach (var f in frames) fSel.Add(f); Refresh(); Say($"프레임 {frames.Count}개 모두 고름"); }
        void SelAllRows() { rSel.Clear(); foreach (var r in rows) rSel.Add(r); Refresh(); Say($"레이어 {rows.Count}개 모두 고름"); }
        void ClearTlSel() { fSel.Clear(); rSel.Clear(); Refresh(); }

        string SelText()
        {
            int nf = SelFrames().Count, nr = SelRows().Count;
            if (nf <= 1 && nr <= 1) return "";
            return $"   ·   고름: 프레임 {nf}개 · 레이어 {nr}개";
        }

        void SetDur(Func<int, int> f)
        {
            if (frames.Count == 0 || readOnly) return;
            SnapStruct();
            foreach (int i in SelFrames()) frames[i].Dur = Mathf.Clamp(f(frames[i].Dur), 1, 999);
            dirty = true; PushLive(); Refresh();
        }

        void Go(int f)
        {
            if (frames.Count == 0) return;
            fi = Mathf.Clamp(f, 0, frames.Count - 1);
            fSel.Clear(); fAnchor = fi;
            play = false;
            Refresh();
        }

        void AddFrame(int after, bool copy)
        {
            if (!Edit()) return;
            SnapStruct();
            var src = frames[Mathf.Clamp(after, 0, frames.Count - 1)];
            var fr = new Frame { Dur = src.Dur };
            var map = new Dictionary<Cel, Cel>();
            foreach (var c in src.Cels)
            {
                if (!copy || c == null) { fr.Cels.Add(null); continue; }
                if (!map.TryGetValue(c, out var cc)) map[c] = cc = new Cel { Img = c.Img.Clone() };
                fr.Cels.Add(cc);
            }
            frames.Insert(Mathf.Clamp(after + 1, 0, frames.Count), fr);
            fi = Mathf.Clamp(after + 1, 0, frames.Count - 1);
            fSel.Clear();
            dirty = true;
            RecomposeAll();
        }

        /// <summary>고른 프레임들을 복사해 마지막 고른 프레임 뒤에(순서대로). 하나면 AddFrame 과 같음.</summary>
        void DupFrames()
        {
            var idx = SelFrames();
            if (idx.Count <= 1) { AddFrame(fi, true); return; }
            if (!Edit()) return;
            SnapStruct();
            var map = new Dictionary<Cel, Cel>();
            var copies = new List<Frame>();
            foreach (int i in idx)
            {
                var src = frames[i];
                var fr = new Frame { Dur = src.Dur };
                foreach (var c in src.Cels)
                {
                    if (c == null) { fr.Cels.Add(null); continue; }
                    if (!map.TryGetValue(c, out var cc)) map[c] = cc = new Cel { Img = c.Img.Clone() };     // 이어 쓰던 칸은 사본끼리도 이어짐
                    fr.Cels.Add(cc);
                }
                copies.Add(fr);
            }
            int at = idx[idx.Count - 1] + 1;
            frames.InsertRange(at, copies);
            fSel.Clear(); foreach (var c in copies) fSel.Add(c);
            fi = at;
            dirty = true;
            RecomposeAll();
            Say($"프레임 {copies.Count}개 복제");
        }

        void DelFrame()
        {
            if (!Edit()) return;
            var idx = SelFrames();
            if (idx.Count >= frames.Count) { Say("프레임은 하나 이상 있어야 해요 — 전부 고르면 지울 수 없어요."); return; }
            SnapStruct();
            for (int k = idx.Count - 1; k >= 0; k--) frames.RemoveAt(idx[k]);
            fi = Mathf.Clamp(idx[0] - 1, 0, frames.Count - 1);
            fSel.Clear();
            dirty = true;
            RecomposeAll();
            if (idx.Count > 1) Say($"프레임 {idx.Count}개 지움");
        }

        void MoveFrame(int d)
        {
            var idx = SelFrames();
            if (!Edit() || idx.Count == 0 || (d < 0 && idx[0] == 0) || (d > 0 && idx[idx.Count - 1] == frames.Count - 1)) return;
            SnapStruct();
            var cur = frames[fi];
            var keep = idx.Select(i => frames[i]).ToList();
            if (d < 0) foreach (int i in idx) (frames[i], frames[i - 1]) = (frames[i - 1], frames[i]);
            else for (int k = idx.Count - 1; k >= 0; k--) { int i = idx[k]; (frames[i], frames[i + 1]) = (frames[i + 1], frames[i]); }
            fi = frames.IndexOf(cur);
            fSel.Clear(); foreach (var f in keep) fSel.Add(f);
            dirty = true;
            RecomposeAll();
        }

        /// <summary>고른 프레임 × 고른 레이어 칸마다(프레임 순서대로).</summary>
        void ForSelCels(Action<int, int> a)
        {
            var rs = SelRows();
            foreach (int f in SelFrames()) foreach (int r in rs) if (!rows[r].Locked) a(f, r);
        }

        void CelNew()
        {
            if (!Edit()) return;
            SnapStruct();
            ForSelCels((f, r) => frames[f].Cels[r] = NewCel());
            dirty = true;
            RecomposeAll();
        }

        void CelHold()
        {
            if (!Edit()) return;
            if (SelFrames().All(f => f == 0)) { Say("첫 프레임은 이어 쓸 앞 그림이 없어요."); return; }
            SnapStruct();
            ForSelCels((f, r) => { if (f > 0) frames[f].Cels[r] = frames[f - 1].Cels[r]; });
            dirty = true;
            RecomposeAll();
        }

        void CelUnlink()
        {
            if (!Edit()) return;
            SnapStruct();
            ForSelCels((f, r) => { var c = frames[f].Cels[r]; if (c != null) frames[f].Cels[r] = new Cel { Img = c.Img.Clone() }; });
            dirty = true;
            RecomposeAll();
        }

        void CelClear()
        {
            if (!Edit()) return;
            SnapStruct();
            ForSelCels((f, r) => frames[f].Cels[r] = null);
            dirty = true;
            RecomposeAll();
        }

        void CelShareAll()
        {
            if (!Edit() || CurCel == null) { Say("지금 칸에 그림이 있어야 해요."); return; }
            SnapStruct();
            var c = CurCel;
            foreach (var fr in frames) fr.Cels[ri] = c;
            dirty = true;
            RecomposeAll();
        }

        /// <summary>겹치지 않는 레이어 이름(있으면 뒤에 2 · 3 …).</summary>
        string UniqueRowName(string want, Row except = null)
        {
            want = string.IsNullOrWhiteSpace(want) ? "레이어" : want.Trim();
            bool Taken(string n) => rows.Any(r => r != except && r.Name == n);
            if (!Taken(want)) return want;
            for (int i = 2; i < 1000; i++) { string n = $"{want} {i}"; if (!Taken(n)) return n; }
            return want + " " + DateTime.Now.ToString("HHmmss");
        }

        /// <summary>겹치는 레이어 이름을 고침(뒤쪽 것에 번호) — 고친 개수.</summary>
        int FixDupNames()
        {
            int n = 0;
            for (int i = 0; i < rows.Count; i++)
                for (int j = 0; j < i; j++)
                    if (rows[j].Name == rows[i].Name) { rows[i].Name = UniqueRowName(rows[i].Name, rows[i]); n++; break; }
            if (n > 0) Say($"같은 이름 레이어 {n}개의 이름을 나눴어요(다시 열 때 하나로 합쳐지지 않게).");
            return n;
        }

        void AddRow()
        {
            if (!Edit()) return;
            SnapStruct();
            int at = rows.Count == 0 ? 0 : ri + 1;
            rows.Insert(at, new Row { Name = UniqueRowName("레이어 " + (rows.Count + 1)) });
            foreach (var fr in frames) fr.Cels.Insert(at, null);
            ri = at;
            dirty = true;
            RecomposeAll();
        }

        void DelRow()
        {
            if (!Edit()) return;
            var idx = SelRows();
            if (idx.Count >= rows.Count) { Say("레이어는 하나 이상 있어야 해요 — 전부 고르면 지울 수 없어요."); return; }
            SnapStruct();
            for (int k = idx.Count - 1; k >= 0; k--)
            {
                rows.RemoveAt(idx[k]);
                foreach (var fr in frames) fr.Cels.RemoveAt(idx[k]);
            }
            ri = Mathf.Clamp(idx[0] - 1, 0, rows.Count - 1);
            rSel.Clear();
            dirty = true;
            RecomposeAll();
            if (idx.Count > 1) Say($"레이어 {idx.Count}개 지움");
        }

        void MoveRow(int d)
        {
            var idx = SelRows();
            if (!Edit() || idx.Count == 0 || (d < 0 && idx[0] == 0) || (d > 0 && idx[idx.Count - 1] == rows.Count - 1)) return;
            SnapStruct();
            var cur = rows[ri];
            var keep = idx.Select(i => rows[i]).ToList();
            void Swap(int i, int j)
            {
                (rows[i], rows[j]) = (rows[j], rows[i]);
                foreach (var fr in frames) (fr.Cels[i], fr.Cels[j]) = (fr.Cels[j], fr.Cels[i]);
            }
            if (d < 0) foreach (int i in idx) Swap(i, i - 1);
            else for (int k = idx.Count - 1; k >= 0; k--) Swap(idx[k], idx[k] + 1);
            ri = rows.IndexOf(cur);
            rSel.Clear(); foreach (var r in keep) rSel.Add(r);
            dirty = true;
            RecomposeAll();
        }

        /// <summary>고른 레이어 전부에.</summary>
        void RowProp(Action<Row> a)
        {
            if (!Edit() || R == null) return;
            SnapStruct();
            foreach (int r in SelRows()) a(rows[r]);
            dirty = true;
            RecomposeAll();
        }

        /// <summary>레이어 하나에만(타임라인의 보 · 잠 버튼).</summary>
        void RowPropOne(int r, Action<Row> a)
        {
            if (!Edit() || r < 0 || r >= rows.Count) return;
            SnapStruct();
            a(rows[r]);
            dirty = true;
            RecomposeAll();
        }

        /// <summary>프레임이 하나이고 레이어가 여럿일 때: 레이어 하나 = 프레임 하나(아래 레이어부터).</summary>
        void SplitLayersToFrames()
        {
            if (!Edit()) return;
            if (frames.Count != 1 || rows.Count < 2) { Say("프레임이 하나이고 레이어가 둘 이상일 때 쓸 수 있어요."); return; }
            SnapStruct();
            var src = frames[0];
            var nf = new List<Frame>();
            for (int r = 0; r < rows.Count; r++)
            {
                if (src.Cels[r] == null) continue;
                nf.Add(new Frame { Dur = src.Dur, Cels = new List<Cel> { src.Cels[r] } });
            }
            if (nf.Count == 0) { undo.RemoveAt(undo.Count - 1); Say("나눌 그림이 없어요."); return; }
            rows = new List<Row> { new Row { Name = "그림" } };
            frames = nf;
            fi = 0; ri = 0;
            dirty = true;
            RecomposeAll();
            Say($"레이어 {nf.Count}장을 프레임 {nf.Count}개로 나눴어요 — ▶ 재생으로 확인(되돌리기 Ctrl+Z).");
        }

        /// <summary>되돌릴 수 없는 캔버스 작업: 한 번 묻고, 하기 직전 지금 파일을 백업(프로젝트 밖)에 남김.</summary>
        void AskCanvas(string what, Action go)
        {
            Dialog.Confirm("캔버스 크기 바꾸기", what + "\n되돌리기(Ctrl+Z)가 안 되는 작업이에요. 하기 직전에 지금 저장된 파일을 백업 폴더에 남겨 둘게요.", "바꾸기", true, () =>
            {
                if (dirty) Save();                      // 지금 그린 것까지 저장한 뒤
                KitBackup.Before(path, true);           // 그 파일을 백업
                go();
            });
        }

        bool CanvasLocked()
        {
            if (!canvasLock) return false;
            Say("캔버스 크기가 잠겨 있어요 — ‘잠금’ 을 끄고 바꿔 주세요.");
            return true;
        }

        /// <summary>그림째 크기 바꾸기: 모든 프레임 · 레이어를 새 크기로 늘이거나 줄임(가장 가까운 점 — 도트가 번지지 않음).</summary>
        void ScaleCanvas(int nw, int nh)
        {
            if (!Edit()) return;
            nw = Mathf.Clamp(nw, 1, MAX); nh = Mathf.Clamp(nh, 1, MAX);
            if (nw == W && nh == H) return;
            var done = new HashSet<Cel>();
            foreach (var fr in frames)
                foreach (var c in fr.Cels)
                {
                    if (c == null || !done.Add(c)) continue;
                    var src = c.Img.ToRgba();
                    var dst = new byte[nw * nh * 4];
                    for (int y = 0; y < nh; y++)
                    {
                        int sy = Math.Min(H - 1, (int)((y + 0.5) * H / nh));
                        for (int x = 0; x < nw; x++)
                        {
                            int sx = Math.Min(W - 1, (int)((x + 0.5) * W / nw));
                            Buffer.BlockCopy(src, (sy * W + sx) * 4, dst, (y * nw + x) * 4, 4);
                        }
                    }
                    c.Img = TileImage.FromRgba(dst, nw, nh);
                }
            if (xf != null) CommitTransform();
            int ow = W, oh = H;
            foot = Mathf.Clamp(Mathf.RoundToInt(foot * nh / (float)Mathf.Max(1, H)), 0, nh - 1);
            footField?.SetValueWithoutNotify(foot);
            W = nw; H = nh;
            rwField.SetValueWithoutNotify(W); rhField.SetValueWithoutNotify(H);
            poly = null; SetSel(null);
            undo.Clear(); redo.Clear();
            dirty = true;
            FitZoom();
            RecomposeAll();
            Say($"그림째 {ow}×{oh} → {W}×{H} — 되돌릴 수 없어요(저장 전이면 파일을 다시 열면 원래대로).");
        }

        // ───────── 캔버스 기준(발밑 · 가운데) ─────────
        void TogglePivot()
        {
            if (readOnly) { Say("시트식 파일은 보기만 해요."); return; }
            centerPivot = !centerPivot;
            dirty = true;
            PaintPivot();
            overlay.MarkDirtyRepaint();
            PushLive();
            Say(centerPivot ? "캔버스 기준 = 가운데(이펙트용) — 캔버스 정가운데가 기준점이에요(십자선)." : "캔버스 기준 = 발밑(캐릭터) — 캔버스 아래 가운데 · 발밑 선이 기준점이에요.");
        }

        void PaintPivot()
        {
            if (pivotBtn == null) return;
            pivotBtn.text = centerPivot ? "기준: 가운데(이펙트용)" : "기준: 발밑(캐릭터)";
            pivotBtn.EnableInClassList("ae-btn--on", centerPivot);
        }

        // ───────── 발밑 선 ─────────
        void SetFoot(int v)
        {
            v = Mathf.Clamp(v, 0, Math.Max(0, H - 1));
            footField.SetValueWithoutNotify(v);
            if (v == foot) return;
            if (readOnly) { footField.SetValueWithoutNotify(foot); Say("시트식 파일은 보기만 해요."); return; }
            foot = v;
            dirty = true;
            overlay.MarkDirtyRepaint();
            PushLive();
            Say($"발밑 선 = 아래에서 {foot}px" + (foot > 0 ? " — 그 아래는 바닥을 뚫는 자리" : " (캔버스 맨 아래)"));
        }

        /// <summary>같은 캐릭터의 다른 그림 파일에 쓰인 발밑 선(가장 많이 쓰인 값, 없으면 0).</summary>
        int SharedFoot(string k)
        {
            int dash = k.IndexOf('-');
            if (dash <= 0) return 0;
            string pre = k.Substring(0, dash + 1);
            var vals = ArtLib.Files().Where(f => f.key.StartsWith(pre) && f.key != k).Select(f => ArtLib.FootOf(Path.GetFileNameWithoutExtension(f.path))).ToList();
            return vals.Count == 0 ? 0 : vals.GroupBy(x => x).OrderByDescending(g => g.Count()).First().Key;
        }

        void ExtendDownAsk(int n)
        {
            if (CanvasLocked()) return;
            AskCanvas($"캔버스를 아래로 {n}px 늘림({W}×{H} → {W}×{H + n}) · 발밑 선 {foot} → {foot + n}", () => ExtendDown(n));
        }

        /// <summary>캔버스를 아래로만 늘림: 그림은 제자리(위 기준), 아래에 빈 줄 · 발밑 선도 그만큼 올림 → 결투에서 캐릭터 위치 그대로.</summary>
        void ExtendDown(int n)
        {
            if (!Edit()) return;
            int nh = Mathf.Clamp(H + n, 4, MAX);
            if (nh == H) return;
            int add = nh - H;
            var done = new HashSet<Cel>();
            foreach (var fr in frames)
                foreach (var c in fr.Cels)
                {
                    if (c == null || !done.Add(c)) continue;
                    var old = c.Img;
                    var ni = new TileImage(W, nh);
                    for (int i = 0; i < old.Count; i++)
                    {
                        if (old.Tiles[i] == null) continue;
                        old.TileRect(i, out int x0, out int y0, out int tw, out int th);
                        ni.Blit(old.Tiles[i], tw, th, x0, y0);
                    }
                    c.Img = ni;
                }
            if (xf != null) CommitTransform();
            H = nh;
            foot = Mathf.Clamp(foot + add, 0, H - 1);
            footField.SetValueWithoutNotify(foot);
            rwField.SetValueWithoutNotify(W); rhField.SetValueWithoutNotify(H);
            poly = null; SetSel(null);
            undo.Clear(); redo.Clear();
            dirty = true;
            FitZoom();
            RecomposeAll();
            Say($"캔버스 아래로 +{add}px → {W}×{H} · 발밑 선 {foot}px — 캐릭터는 제자리예요(되돌릴 수 없음).");
        }

        /// <summary>같은 캐릭터 그림 파일 모두 이 발밑 선으로(파일 이름의 ‘발밑N’ 만 바꿈 — 그림 내용은 그대로).</summary>
        void ApplyFootAll()
        {
            if (key == null) return;
            int dash = key.IndexOf('-');
            if (dash <= 0) { Say("캐릭터 그림(hero- · foe-)에서만 쓸 수 있어요."); return; }
            string pre = key.Substring(0, dash + 1);
            Dialog.Confirm("발밑 선 맞추기", $"‘{pre}’ 로 시작하는 모든 그림 파일의 발밑 선을 {foot}px 로 맞출까요?\n파일 이름만 바뀌고 그림은 그대로예요. 캔버스 높이가 다른 그림도 아래에서 {foot}px 가 바닥이 돼요.", "맞추기", false, () =>
            {
                if (dirty) Save();
                int n = 0;
                foreach (var f in ArtLib.Files().Where(x => x.key.StartsWith(pre)).ToList())
                {
                    try
                    {
                        string nm = Path.GetFileNameWithoutExtension(f.path);
                        var toks = ArtLib.Tokens(nm).ToList();
                        if (toks.Count == 0) continue;
                        var rest = toks.Skip(1).Where(t => !ArtLib.IsFootToken(t)).ToList();
                        if (foot > 0) rest.Add("발밑" + foot);
                        string nn = toks[0] + string.Concat(rest.Select(t => " · " + t)) + Path.GetExtension(f.path);
                        string target = Path.Combine(Path.GetDirectoryName(f.path) ?? ArtLib.Dir, nn);
                        if (string.Equals(Path.GetFullPath(target), Path.GetFullPath(f.path), StringComparison.OrdinalIgnoreCase)) continue;
                        if (File.Exists(target)) continue;
                        KitBackup.Before(f.path, true);
                        File.Move(f.path, target);
                        if (string.Equals(Path.GetFullPath(f.path), Path.GetFullPath(path ?? ""), StringComparison.OrdinalIgnoreCase)) path = target;
                        n++;
                    }
                    catch (Exception e) { Debug.LogWarning("[Mori 킷] 발밑 선 맞추기 실패: " + e.Message); }
                }
                BuildFiles();
                Say(n > 0 ? $"‘{pre}’ 그림 {n}개의 발밑 선을 {foot}px 로 맞췄어요." : "바꿀 파일이 없었어요(이미 같은 값).");
            });
        }

        void Resize(int nw, int nh)
        {
            if (!Edit()) return;
            nw = Mathf.Clamp(nw, 4, MAX); nh = Mathf.Clamp(nh, 4, MAX);
            if (nw == W && nh == H) return;
            int dx = (nw - W) / 2, dy = nh - H;           // 아래 가운데 기준(발 위치 유지)
            var done = new HashSet<Cel>();
            foreach (var fr in frames)
                foreach (var c in fr.Cels)
                {
                    if (c == null || !done.Add(c)) continue;
                    var old = c.Img;
                    var ni = new TileImage(nw, nh);
                    for (int i = 0; i < old.Count; i++)
                    {
                        if (old.Tiles[i] == null) continue;
                        old.TileRect(i, out int x0, out int y0, out int tw, out int th);
                        ni.Blit(old.Tiles[i], tw, th, x0 + dx, y0 + dy);
                    }
                    c.Img = ni;
                }
            if (xf != null) CommitTransform();
            W = nw; H = nh;
            foot = Mathf.Clamp(foot, 0, H - 1); footField?.SetValueWithoutNotify(foot);
            poly = null; SetSel(null);
            undo.Clear(); redo.Clear();          // 크기가 바뀐 그림은 되돌릴 수 없음
            dirty = true;
            FitZoom();
            RecomposeAll();
            Say($"캔버스 {W}×{H} — 크기 바꾸기는 되돌릴 수 없어요(저장 전이면 파일을 다시 열면 원래대로).");
        }

        Vector2Int PxAt(Vector2 viewLocal)
        {
            var o = Origin();
            return new Vector2Int(Mathf.FloorToInt((viewLocal.x - o.x) / zoom), Mathf.FloorToInt((viewLocal.y - o.y) / zoom));
        }

        void OnDown(PointerDownEvent e)
        {
            Root.Focus();
            if (e.button == 1 || e.button == 2 || tool == Tool.Hand || spaceHeld)
            {
                panning = true; spaceUsed = true; panStart = pan; panMouse = (Vector2)e.position;
                view.CapturePointer(e.pointerId); e.StopPropagation(); return;
            }
            if (e.button != 0 || frames.Count == 0 || rows.Count == 0) return;
            var vl = VL(e.position);
            var p = PxAt(vl);
            var pf = PxAtF(vl);
            // 옮기는 중이면 어느 도구든 끌어서 옮김
            if (xf != null) { XfDown(e, pf); e.StopPropagation(); return; }
            if (IsSelTool(tool)) { SelDown(e, pf, p); e.StopPropagation(); return; }
            bool Mod(string m) => m == "Alt" ? e.altKey : m == "Ctrl" ? (e.ctrlKey || e.commandKey) : e.shiftKey;
            if (Mod(selMod)) { SelectLayerAt(p); e.StopPropagation(); return; }
            if (tool == Tool.Picker || Mod(pickMod)) { picking = true; view.CapturePointer(e.pointerId); Pick(p); e.StopPropagation(); return; }
            if (!Edit()) return;
            if (R.Locked) { Say("잠긴 레이어예요 — 레이어 속성에서 잠금을 풀어 주세요."); return; }
            if (play) { play = false; Refresh(); }
            if (tool == Tool.LassoFill || tool == Tool.LassoErase)
            {
                if (tool == Tool.LassoErase && CurCel == null) { Say("지울 그림이 없는 칸이에요."); return; }
                if (CurCel == null) { SnapStruct(); F.Cels[ri] = NewCel(); RebuildTimeline(); }
                else SnapPixels(CurCel);
                strokeCel = CurCel;
                strokeTiles.Clear();
                lassoDraw = true;
                lasso.Clear(); lasso.Add(pf);
                view.CapturePointer(e.pointerId);
                overlay.MarkDirtyRepaint();
                e.StopPropagation(); return;
            }
            downPx = lastPx = p;
            // 빈 칸이면 새 그림을 만들고 그린다
            if (CurCel == null) { SnapStruct(); F.Cels[ri] = NewCel(); RebuildTimeline(); }
            else SnapPixels(CurCel);
            strokeCel = CurCel;
            strokeTiles.Clear();
            drawing = true;
            view.CapturePointer(e.pointerId);
            if (tool == Tool.Pen || tool == Tool.Eraser) { Stamp(p); Flush(); }
            else if (tool == Tool.Blend) { BlendAt(p); Flush(); }
            else if (tool == Tool.Fill) { Fill(p); drawing = false; view.ReleasePointer(e.pointerId); EndStroke(); }
            dirty = true;
            RefreshTitle();
            e.StopPropagation();
        }

        void OnMove(PointerMoveEvent e)
        {
            if (panning) { pan = panStart + ((Vector2)e.position - panMouse); Layout(); return; }
            var vl = VL(e.position);
            var p = PxAt(vl);
            hoverPx = p;
            if (picking) Pick(p);
            hoverF = PxAtF(vl);
            if (moving && xf != null) XfDrag(hoverF, e.shiftKey, e.altKey);
            if (selecting) SelMove(hoverF, p);
            if (lassoDraw && (lasso.Count == 0 || (hoverF - lasso[lasso.Count - 1]).magnitude >= 0.5f)) lasso.Add(hoverF);
            if (poly != null) overlay.MarkDirtyRepaint();
            if (drawing && (tool == Tool.Pen || tool == Tool.Eraser))
            {
                foreach (var q in LinePts(lastPx, p)) Stamp(q);
                lastPx = p;            // 다시 합치기는 Tick 에서 한 화면에 한 번
            }
            else if (drawing && tool == Tool.Blend)
            {
                if (p != lastPx) foreach (var q in LinePts(lastPx, p)) BlendAt(q);
                lastPx = p;
            }
            else if (drawing) lastPx = p;
            overlay.MarkDirtyRepaint();
            info.text = $"{p.x}, {p.y}  ·  {W}×{H}  ·  확대 {ZoomText}  ·  굵기 {brush}  ·  {(R != null ? R.Name : "")}{(xf != null ? "  ·  변형 중" : sel != null ? $"  ·  선택 {selR - selL}×{selB - selT}" : "")}";
        }

        void OnUp(PointerUpEvent e)
        {
            if (panning) { panning = false; view.ReleasePointer(e.pointerId); return; }
            if (picking) { picking = false; view.ReleasePointer(e.pointerId); return; }
            if (moving) { XfUp(); view.ReleasePointer(e.pointerId); return; }
            if (selecting) { SelUp(e); return; }
            if (lassoDraw) { lassoDraw = false; view.ReleasePointer(e.pointerId); LassoPaint(); return; }
            if (!drawing) return;
            drawing = false;
            view.ReleasePointer(e.pointerId);
            var p = PxAt(VL(e.position));
            if (tool == Tool.Line) foreach (var q in LinePts(downPx, p)) Stamp(q);
            else if (tool == Tool.Rect) RectPx(downPx, p, e.shiftKey);
            EndStroke();
            overlay.MarkDirtyRepaint();
        }

        /// <summary>올가미 칠하기 · 지우기: 끌어서 그린 모양 안을 지금 색(지우기면 투명)으로. 선택이 있으면 그 안에만, 좌우 대칭도 따름.</summary>
        void LassoPaint()
        {
            if (lasso.Count >= 3 && strokeCel != null)
            {
                var m = PolyMask(lasso);
                var c = tool == Tool.LassoErase ? new Color32(0, 0, 0, 0) : colors.Current;
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        if (!m[y * W + x]) continue;
                        Put(x, y, c);
                        if (mirror) Put(W - 1 - x, y, c);
                    }
                dirty = true;
                RefreshTitle();
            }
            lasso.Clear();
            EndStroke();
            overlay.MarkDirtyRepaint();
        }

        /// <summary>획 끝: 바로 올리고, 다 지워진 조각은 버림.</summary>
        void EndStroke()
        {
            Flush();
            strokeCel?.Img.Trim(strokeTiles);
            strokeTiles.Clear();
        }

        void Put(int x, int y, Color32 c)
        {
            var cel = strokeCel;
            if (cel == null || x < 0 || y < 0 || x >= W || y >= H) return;
            if (sel != null && !sel[y * W + x]) return;          // 선택이 있으면 그 안에만
            Touch(cel, cel.Img.Set(x, y, c.r, c.g, c.b, c.a));
        }

        void Stamp(Vector2Int p)
        {
            var c = tool == Tool.Eraser ? new Color32(0, 0, 0, 0) : colors.Current;
            int r0 = -(brush - 1) / 2, r1 = brush / 2;
            for (int dy = r0; dy <= r1; dy++)
                for (int dx = r0; dx <= r1; dx++)
                {
                    Put(p.x + dx, p.y + dy, c);
                    if (mirror) Put(W - 1 - (p.x + dx), p.y + dy, c);
                }
        }

        // ───────── 톤 잇기 ─────────
        void ToneUi()
        {
            if (toneModeBtn == null) return;
            int md = ToneMix.Mode;
            toneModeBtn.text = md == 0 ? "방식: 중간색" : md == 1 ? "방식: 디더" : "방식: 명도";
            toneAmtBtn.text = md == 0 ? $"단계 {ToneMix.Steps}" : md == 1 ? $"농도 {ToneMix.Dither}%" : $"명도 {ToneMix.LumLevels}단계";
            toneHueBtn.text = md == 2 ? (ToneMix.LumDither ? "단계 디더 켬" : "단계 디더 끔") : ToneMix.HueShift > 0 ? "색조 이동 켬" : "색조 이동 끔";
            toneSnapBtn.text = md == 2 ? (ToneMix.LumChroma ? "채도 살리기 켬" : "채도 살리기 끔") : ToneMix.Snap ? "팔레트 맞춤 켬" : "팔레트 맞춤 끔";
            colors?.SetRampHue(ToneMix.HueShift);
        }

        /// <summary>
        /// 톤 잇기 한 번: 브러시 둘레에서 가장 많은 두 색(A · B)을 찾아, 브러시 안의 A · B 픽셀 중 상대 색과 맞닿은 줄만 바꿈.
        ///  · 중간색: A 쪽 ⌈n/2⌉ 줄 · B 쪽 ⌊n/2⌋ 줄에 A → B 중간색 n 개를 계단으로(가까울수록 상대 색에 가깝게)
        ///  · 디더: 맞닿은 첫 줄을 체커 · 바이어 무늬로 상대 색과 섞음
        /// 안쪽(한 색만 있는 곳)은 그대로라 번지지 않는다. 투명은 셈에서 뺌.
        /// </summary>
        void BlendAt(Vector2Int p)
        {
            var cel = strokeCel;
            if (cel == null) return;
            var im = cel.Img;
            int bs = Math.Max(1, brush), n = ToneMix.Steps;
            bool lum = ToneMix.Mode == 2;
            int lumHalf = Math.Max(1, (bs + 1) / 2);                  // 명도 잇기: 경계 양쪽으로 이만큼
            int r0 = -(bs - 1) / 2, r1 = bs / 2;
            int look = Math.Max(bs, 3) + Math.Max(n, lumHalf) + 1;    // 색 고르기 · 거리 재기는 브러시보다 넓게
            int lx0 = Math.Max(0, p.x - look), lx1 = Math.Min(W - 1, p.x + look), ly0 = Math.Max(0, p.y - look), ly1 = Math.Min(H - 1, p.y + look);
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
                    // 브러시 가까운 곳만 셈(먼 색이 끼어들지 않게)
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
            // 상대 색까지 거리(체비셰프, 최대 n+1) — 안쪽은 바꾸지 않음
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
                if (ToneMix.Snap) for (int i = 0; i < ramp.Count; i++) ramp[i] = ToneMix.Nearest(ramp[i], colors.Palette);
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
                        // 명도 잇기: 경계에서 lumHalf 줄까지 밝기만 S자로 이어 단계로 끊음 — 색조 · 채도는 제 색 그대로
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
                        int idx = isA ? nA - d + 1 : nA + d;               // 1 ~ n (A 쪽 → B 쪽)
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
                if (mirror) Put(W - 1 - x, y, c);
            }
        }

        static uint ToneKey(Color32 c) => ((uint)c.r << 24) | ((uint)c.g << 16) | ((uint)c.b << 8) | c.a;
        static Color32 ToneCol(uint k) => new Color32((byte)(k >> 24), (byte)(k >> 16), (byte)(k >> 8), (byte)k);

        void RectPx(Vector2Int a, Vector2Int b, bool fill)
        {
            int x0 = Math.Min(a.x, b.x), x1 = Math.Max(a.x, b.x), y0 = Math.Min(a.y, b.y), y1 = Math.Max(a.y, b.y);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (fill || x == x0 || x == x1 || y == y0 || y == y1) Stamp(new Vector2Int(x, y));
        }

        static IEnumerable<Vector2Int> LinePts(Vector2Int a, Vector2Int b)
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

        void Fill(Vector2Int p)
        {
            var cel = strokeCel;
            if (cel == null || p.x < 0 || p.y < 0 || p.x >= W || p.y >= H) return;
            var im = cel.Img;
            im.Get(p.x, p.y, out byte fr, out byte fg, out byte fb, out byte fa);
            var to = colors.Current;
            if (fr == to.r && fg == to.g && fb == to.b && fa == to.a) return;
            var st = new Stack<int>();
            st.Push(p.y * W + p.x);
            var seen = new bool[W * H];
            while (st.Count > 0)
            {
                int k = st.Pop();
                if (seen[k]) continue;
                seen[k] = true;
                int x = k % W, y = k / W;
                if (!Sel(x, y)) continue;
                im.Get(x, y, out byte cr, out byte cg, out byte cb, out byte ca);
                if (cr != fr || cg != fg || cb != fb || ca != fa) continue;
                Put(x, y, to);
                if (x > 0) st.Push(k - 1); if (x < W - 1) st.Push(k + 1); if (y > 0) st.Push(k - W); if (y < H - 1) st.Push(k + W);
            }
        }

        /// <summary>Ctrl+클릭: 그 자리에 보이는 픽셀이 있는 맨 위 레이어(지금 프레임)로 이동.</summary>
        void SelectLayerAt(Vector2Int p)
        {
            if (p.x < 0 || p.y < 0 || p.x >= W || p.y >= H || frames.Count == 0) return;
            for (int r = rows.Count - 1; r >= 0; r--)
            {
                var c = F.Cels[r];
                if (!rows[r].Visible || rows[r].Opacity <= 0 || c == null || c.Img.Alpha(p.x, p.y) == 0) continue;
                ri = r;
                Refresh();
                Say($"레이어 ‘{rows[r].Name}’ 로 이동");
                return;
            }
            Say("여기에는 그려진 레이어가 없어요.");
        }

        void Pick(Vector2Int p)
        {
            if (p.x < 0 || p.y < 0 || p.x >= W || p.y >= H || frames.Count == 0) return;
            var c = ComposedAt(p.x, p.y);
            if (c.a == 0) { Say("투명한 곳이에요 — 지우려면 지우개(E)나 색 패널의 ‘투명’ 칩."); return; }
            colors.SetMain(c);
        }
        string ZoomText => zoom >= 1 ? $"{zoom:0}×" : $"{zoom * 100:0}%";
        void FitZoom()
        {
            float vw = view.resolvedStyle.width, vh = view.resolvedStyle.height;
            if (float.IsNaN(vw) || vw < 50) vw = 600;
            if (float.IsNaN(vh) || vh < 50) vh = 400;
            float fit = Mathf.Min(vw / W, vh / H) * 0.96f;
            // 1배보다 작으면 1/2 · 1/4 … (큰 캔버스 · 배경)
            if (fit >= 1) zoom = Mathf.Clamp(Mathf.Floor(fit), 1, 64);
            else { zoom = 1; while (zoom > fit && zoom > ZMIN) zoom *= 0.5f; }
            pan = Vector2.zero;
        }

        void Zoom(int d, Vector2? at)
        {
            float old = zoom;
            var o0 = Origin();
            if (zoom < 1 || (zoom == 1 && d < 0)) zoom = Mathf.Clamp(d > 0 ? zoom * 2 : zoom * 0.5f, ZMIN, 1);
            else zoom = Mathf.Clamp(zoom + d * Mathf.Max(1, Mathf.Floor(zoom / 6)), 1, 64);
            if (at.HasValue && old != zoom)
            {
                var rel = (at.Value - o0) / old;
                pan = (at.Value - rel * zoom) - Origin(false);
            }
            Layout();
        }

        Vector2 Origin(bool withPan = true)
        {
            float vw = view.resolvedStyle.width, vh = view.resolvedStyle.height;
            if (float.IsNaN(vw)) vw = 600;
            if (float.IsNaN(vh)) vh = 400;
            return new Vector2(Mathf.Round((vw - W * zoom) / 2), Mathf.Round((vh - H * zoom) / 2)) + (withPan ? pan : Vector2.zero);
        }

        void Layout()
        {
            var o = Origin();
            canvasHost.style.left = o.x; canvasHost.style.top = o.y;
            canvasHost.style.width = W * zoom; canvasHost.style.height = H * zoom;
            if (!play) Tex(img, fi < frameTex.Count ? frameTex[fi] : null, 1, Color.white);
            // 어니언: 이전(빨강) · 다음(파랑), 멀수록 옅게 — 윤곽선 · 실루엣 · 단색 명암은 흰 · 회색 그림에 색을 입힘(색이 섞이지 않음)
            for (int k = 0; k < 3; k++)
            {
                int pf = fi - 1 - k, nf = fi + 1 + k;
                if (loop && frames.Count > 2) { pf = (pf + frames.Count) % frames.Count; nf %= frames.Count; }
                // 예전 합성 = stage22c 까지의 모습(원래 색에 빨강 · 초록을 곱하고 0.35 / (k+1)) — 진하기 70% 일 때 똑같음
                bool old = onionStyle == 3;
                float a = old ? 0.35f / (k + 1) * onionAlpha / 70f : onionAlpha / 100f * (1f - 0.3f * k);
                Texture2D OnionTex(int f, bool want)
                {
                    if (!onion || play || !want || f < 0 || f == fi || f >= frames.Count) return null;
                    if (onionStyle == 3) return f < frameTex.Count ? frameTex[f] : null;
                    return f < silTex.Count && silTex[f] != null && silTex[f].width == W && silTex[f].height == H ? silTex[f] : null;
                }
                Color Tint(Color c) => c;
                Tex(onionEls[k * 2], OnionTex(pf, k < onionPrev && onionSolo != 2), Mathf.Min(1f, a), old ? ONION_OLD_PREV : Tint(onionPrevCol));
                Tex(onionEls[k * 2 + 1], OnionTex(nf, k < onionNext && onionSolo != 1), Mathf.Min(1f, a), old ? ONION_OLD_NEXT : Tint(onionNextCol));
            }
            // 체크무늬 = 반복 텍스처 한 장(보이는 부분만) — 다시 그릴 일이 없다
            float vw = view.resolvedStyle.width, vh = view.resolvedStyle.height;
            if (float.IsNaN(vw)) vw = 600;
            if (float.IsNaN(vh)) vh = 400;
            float cl = Mathf.Max(0, -o.x), ct = Mathf.Max(0, -o.y), cr = Mathf.Min(W * zoom, vw - o.x), cb = Mathf.Min(H * zoom, vh - o.y);
            checker.style.display = cr > cl && cb > ct ? DisplayStyle.Flex : DisplayStyle.None;
            checker.style.left = cl; checker.style.top = ct; checker.style.right = StyleKeyword.Auto; checker.style.bottom = StyleKeyword.Auto;
            checker.style.width = Mathf.Max(0, cr - cl); checker.style.height = Mathf.Max(0, cb - ct);
            gridEl.MarkDirtyRepaint();
            selEl.MarkDirtyRepaint();
            overlay.MarkDirtyRepaint();
        }
        static Texture2D CheckerTex(bool light)
        {
            ref Texture2D t = ref light ? ref checkerLightTex : ref checkerTex;
            if (t != null) return t;
            const int N = 128, S = 8;
            var a = light ? new Color32(255, 255, 255, 255) : new Color32(51, 54, 64, 255);
            var b = light ? new Color32(204, 204, 204, 255) : new Color32(66, 69, 82, 255);
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) px[y * N + x] = ((x / S + y / S) & 1) == 0 ? a : b;
            t = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, name = light ? "Mori checker light" : "Mori checker" };
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        /// <summary>밝은 배경(밝은 체크 · 흰색)이면 격자 · 테두리를 어두운 선으로.</summary>
        bool LightBg => bgMode == 1 || bgMode == 2;

        void ApplyBg()
        {
            if (bgMode <= 1)
            {
                checker.style.backgroundImage = new StyleBackground(CheckerTex(bgMode == 1));
                checker.style.backgroundColor = StyleKeyword.Null;
            }
            else
            {
                checker.style.backgroundImage = StyleKeyword.None;
                checker.style.backgroundColor = bgMode == 2 ? Color.white : Color.black;
            }
        }

        void CycleBg()
        {
            bgMode = (bgMode + 1) % BG.Length;
            PlayerPrefs.SetInt("mori.editor.bg", bgMode);
            ApplyBg();
            Refresh();
            gridEl.MarkDirtyRepaint(); overlay.MarkDirtyRepaint();
        }

        void ToggleGrid()
        {
            grid = !grid;
            PlayerPrefs.SetInt("mori.editor.grid", grid ? 1 : 0);
            Refresh();
            gridEl.MarkDirtyRepaint();
        }

        static void Tex(VisualElement v, Texture2D t, float a, Color tint)
        {
            v.style.display = t != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (t == null) return;
            v.style.backgroundImage = new StyleBackground(t);
            v.style.opacity = a;
            v.style.unityBackgroundImageTintColor = tint;
        }

        /// <summary>픽셀 격자 — 보이는 부분의 선만(확대 6배 이상). 펜이 움직일 때는 다시 그리지 않음.</summary>
        void DrawGrid(MeshGenerationContext ctx)
        {
            if (!grid || zoom < 6) return;
            var p = ctx.painter2D;
            var o = Origin();
            float vw = view.resolvedStyle.width, vh = view.resolvedStyle.height;
            if (float.IsNaN(vw)) vw = 600;
            if (float.IsNaN(vh)) vh = 400;
            int x0 = Mathf.Max(1, Mathf.FloorToInt(-o.x / zoom)), x1 = Mathf.Min(W - 1, Mathf.CeilToInt((vw - o.x) / zoom));
            int y0 = Mathf.Max(1, Mathf.FloorToInt(-o.y / zoom)), y1 = Mathf.Min(H - 1, Mathf.CeilToInt((vh - o.y) / zoom));
            float top = Mathf.Max(0, -o.y), bot = Mathf.Min(H * zoom, vh - o.y), lft = Mathf.Max(0, -o.x), rgt = Mathf.Min(W * zoom, vw - o.x);
            p.strokeColor = LightBg ? new Color(0, 0, 0, 0.12f) : new Color(1, 1, 1, 0.08f); p.lineWidth = 1;
            p.BeginPath();
            for (int x = x0; x <= x1; x++) { p.MoveTo(new Vector2(x * zoom, top)); p.LineTo(new Vector2(x * zoom, bot)); }
            for (int y = y0; y <= y1; y++) { p.MoveTo(new Vector2(lft, y * zoom)); p.LineTo(new Vector2(rgt, y * zoom)); }
            p.Stroke();
        }

        void DrawOverlay(MeshGenerationContext ctx)
        {
            var p = ctx.painter2D;
            float cw = W * zoom, ch = H * zoom;
            // 발밑 선(바닥) — 그 아래는 바닥을 뚫는 자리(흙빛으로 살짝)
            float fy = (H - foot) * zoom;
            if (foot > 0 && !centerPivot)
            {
                p.fillColor = new Color(0.55f, 0.32f, 0.12f, 0.22f);
                p.BeginPath(); Rc(p, 0, fy, cw, ch - fy); p.Fill();
            }
            if (!centerPivot)
            {
                p.strokeColor = new Color(1f, 0.83f, 0.2f, 0.9f); p.lineWidth = 2;
                p.BeginPath(); p.MoveTo(new Vector2(0, Mathf.Min(fy, ch - 1))); p.LineTo(new Vector2(cw, Mathf.Min(fy, ch - 1))); p.Stroke();
            }
            else
            {
                // 가운데 기준(이펙트용): 캔버스 정가운데 십자선 + 작은 원
                float cx = cw / 2, cy = ch / 2, r = Mathf.Max(6, Mathf.Min(cw, ch) * 0.04f);
                p.strokeColor = new Color(1f, 0.35f, 0.85f, 0.85f); p.lineWidth = 1.5f;
                p.BeginPath(); p.MoveTo(new Vector2(cx, 0)); p.LineTo(new Vector2(cx, ch)); p.Stroke();
                p.BeginPath(); p.MoveTo(new Vector2(0, cy)); p.LineTo(new Vector2(cw, cy)); p.Stroke();
                p.lineWidth = 2;
                p.BeginPath(); p.Arc(new Vector2(cx, cy), r, new Angle(0, AngleUnit.Degree), new Angle(360, AngleUnit.Degree)); p.Stroke();
            }
            if (mirror) { p.strokeColor = new Color(0.4f, 0.9f, 1f, 0.6f); p.BeginPath(); p.MoveTo(new Vector2(cw / 2, 0)); p.LineTo(new Vector2(cw / 2, ch)); p.Stroke(); }
            p.strokeColor = LightBg ? new Color(0, 0, 0, 0.45f) : new Color(1, 1, 1, 0.35f); p.lineWidth = 1;
            p.BeginPath(); Rc(p, 0, 0, cw, ch); p.Stroke();
            if (drawing && (tool == Tool.Line || tool == Tool.Rect))
            {
                var c = (Color)colors.Current; c.a = Mathf.Max(0.35f, c.a * 0.6f);
                p.fillColor = c;
                p.BeginPath();
                if (tool == Tool.Line) foreach (var q in LinePts(downPx, lastPx)) Rc(p, q.x * zoom, q.y * zoom, zoom, zoom);
                else
                {
                    int x0 = Math.Min(downPx.x, lastPx.x), x1 = Math.Max(downPx.x, lastPx.x), y0 = Math.Min(downPx.y, lastPx.y), y1 = Math.Max(downPx.y, lastPx.y);
                    Rc(p, x0 * zoom, y0 * zoom, (x1 - x0 + 1) * zoom, (y1 - y0 + 1) * zoom);
                }
                p.Fill();
            }
            // 선택 미리보기
            if (selecting && tool == Tool.SelRect)
            {
                int x0 = Math.Min(selA.x, selB2.x), x1 = Math.Max(selA.x, selB2.x) + 1, y0 = Math.Min(selA.y, selB2.y), y1 = Math.Max(selA.y, selB2.y) + 1;
                for (int pass = 0; pass < 2; pass++)
                {
                    p.strokeColor = pass == 0 ? new Color(0, 0, 0, 0.9f) : new Color(0.55f, 0.85f, 1f, 1f); p.lineWidth = pass == 0 ? 3 : 1;
                    p.BeginPath(); Rc(p, x0 * zoom, y0 * zoom, (x1 - x0) * zoom, (y1 - y0) * zoom); p.Stroke();
                }
            }
            var path = (selecting && tool == Tool.Lasso) || lassoDraw ? lasso : poly;
            if (path != null && path.Count > 0)
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    p.strokeColor = pass == 0 ? new Color(0, 0, 0, 0.9f) : new Color(0.55f, 0.85f, 1f, 1f); p.lineWidth = pass == 0 ? 3 : 1;
                    p.BeginPath();
                    p.MoveTo(path[0] * zoom);
                    for (int i = 1; i < path.Count; i++) p.LineTo(path[i] * zoom);
                    if (path == poly) p.LineTo(hoverF * zoom);
                    p.Stroke();
                }
                if (path == poly)
                {
                    p.fillColor = new Color(1f, 0.83f, 0.2f, 1f);
                    foreach (var q in poly) { p.BeginPath(); Rc(p, q.x * zoom - 3, q.y * zoom - 3, 6, 6); p.Fill(); }
                }
            }
            // 변형 상자
            if (xf != null) DrawXfBox(p);
            if (hoverPx.x >= 0 && hoverPx.y >= 0 && hoverPx.x < W && hoverPx.y < H && tool != Tool.Hand && tool != Tool.LassoFill && tool != Tool.LassoErase && !IsSelTool(tool) && xf == null)
            {
                int r0 = -(brush - 1) / 2;
                p.strokeColor = new Color(1, 1, 1, 0.9f); p.lineWidth = 1.5f;
                p.BeginPath(); Rc(p, (hoverPx.x + r0) * zoom, (hoverPx.y + r0) * zoom, brush * zoom, brush * zoom); p.Stroke();
            }
        }

        static void Rc(Painter2D p, float x, float y, float w, float h)
        {
            p.MoveTo(new Vector2(x, y)); p.LineTo(new Vector2(x + w, y)); p.LineTo(new Vector2(x + w, y + h)); p.LineTo(new Vector2(x, y + h)); p.ClosePath();
        }
    }
}
