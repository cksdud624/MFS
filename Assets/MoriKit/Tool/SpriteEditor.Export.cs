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
    // 도트 편집기(SpriteEditor) 나눈 파일 — 저장 폴더 · 시트 내보내기 · 내보내기 창 · 저장 창 (2026/11/30 정리: 한 파일 35만 자를 역할별로 나눔. 필드는 모두 SpriteEditor.cs 에)
    public sealed partial class SpriteEditor
    {
        static int ScaleOk(int v) => v == 2 || v == 4 ? v : 1;

        public static string ExportDir => Path.Combine(KitPaths.Data, "sprite-export");

        void SaveExportPrefs()
        {
            PlayerPrefs.SetInt("mori.export.layout", expLayout); PlayerPrefs.SetInt("mori.export.cols", expCols);
            PlayerPrefs.SetInt("mori.export.pad", expPad); PlayerPrefs.SetInt("mori.export.scale", expScale);
            PlayerPrefs.SetInt("mori.export.frames", expFrames ? 1 : 0);
            PlayerPrefs.SetInt("mori.export.format", expFormat);
            ExpUpdate();
        }

        void BuildExportDialog()
        {
            expDlg = El(Root, "ae-dlg");
            expDlg.style.display = DisplayStyle.None;
            var card = El(expDlg, "ae-dlg-card");
            expTitle = Lbl(card, "", "ae-dlg-t");
            var pr = El(card, "ae-wrap");
            Lbl(pr, "빠른 설정", "ae-k");
            Btn(pr, "게임용으로 채우기", () => { expFormat = 0; expLayout = 1; expPad = 2; expScale = 1; expFrames = true; SaveExportPrefs(); },
                "아래 값을 게임(MFS)에 넣기 좋게 채워요: PNG · 가로 한 줄 · 여백 2px · ×1 · 프레임별 PNG");
            Btn(pr, "보여주기용으로 채우기", () => { expFormat = 0; expLayout = 0; expPad = 0; expScale = 4; expFrames = false; SaveExportPrefs(); },
                "발표 · SNS: PNG · 자동 배치 · 여백 없음 · 도트 ×4");
            expPrev = El(card, "ae-dlg-prev");
            expPrev.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
            expGrid = new VisualElement { pickingMode = PickingMode.Ignore };
            expGrid.style.position = Position.Absolute;
            expGrid.style.left = 0; expGrid.style.top = 0; expGrid.style.right = 0; expGrid.style.bottom = 0;
            expGrid.generateVisualContent += DrawExpGrid;
            expPrev.Add(expGrid);

            var r0 = El(card, "ae-wrap");
            Lbl(r0, "저장 방식", "ae-k");
            expFmtB.Add(Btn(r0, "PNG", () => { expFormat = 0; SaveExportPrefs(); }, "레이어를 합친 그림 한 장 + 설명(json) — 게임 · 공유용"));
            expFmtB.Add(Btn(r0, "PSD", () => { expFormat = 1; SaveExportPrefs(); }, "같은 배치로, 레이어를 살린 채 — 칸마다 폴더 하나(그 안에 레이어). 포토샵에서 시트째 고칠 때"));

            var r1 = El(card, "ae-wrap");
            Lbl(r1, "배치", "ae-k");
            string[] layTip = { "8프레임 이하면 가로 한 줄, 넘으면 한 줄 8칸 격자", "모든 프레임을 가로 한 줄로", "모든 프레임을 세로 한 줄로", "열 수를 정해 격자로" };
            for (int i = 0; i < EXP_LAYOUT.Length; i++) { int ii = i; expLayB.Add(Btn(r1, EXP_LAYOUT[i], () => { expLayout = ii; SaveExportPrefs(); }, layTip[i])); }
            expColsRow = El(r1, "ae-row");
            Lbl(expColsRow, "열", "ae-k");
            expColsF = Int(expColsRow, expCols);
            expColsF.tooltip = "격자 한 줄의 칸 수(1 ~ 64)";
            expColsF.RegisterValueChangedCallback(e => { expCols = Mathf.Clamp(e.newValue, 1, 64); SaveExportPrefs(); });

            var r2 = El(card, "ae-wrap");
            Lbl(r2, "여백", "ae-k");
            expPadB.Add(Btn(r2, "0px", () => { expPad = 0; SaveExportPrefs(); }, "칸 사이 간격 없음"));
            expPadB.Add(Btn(r2, "2px", () => { expPad = 2; SaveExportPrefs(); }, "유니티에서 옆 칸 색이 번질 때(게임용 추천)"));
            Lbl(r2, "직접", "ae-k");
            expPadF = Int(r2, expPad);
            expPadF.tooltip = "칸 사이 간격(0 ~ 64px)";
            expPadF.RegisterValueChangedCallback(e => { expPad = Mathf.Clamp(e.newValue, 0, 64); SaveExportPrefs(); });

            var r3 = El(card, "ae-wrap");
            Lbl(r3, "배율", "ae-k");
            foreach (var v in new[] { 1, 2, 4 }) { int vv = v; expScaleB.Add(Btn(r3, "×" + v, () => { expScale = vv; SaveExportPrefs(); }, v == 1 ? "도트 그대로(게임에 쓸 때)" : "도트를 깨짐 없이 확대 — 발표 · SNS 용")); }

            expFramesRow = El(card, "ae-wrap");
            Lbl(expFramesRow, "프레임별 낱장도 같이", "ae-k");
            expFrOn = Btn(expFramesRow, "켬", () => { expFrames = true; SaveExportPrefs(); }, "시트와 함께 프레임마다 한 장씩(이름_01.png …)");
            expFrOff = Btn(expFramesRow, "끔", () => { expFrames = false; SaveExportPrefs(); }, "시트 한 장만");

            expInfo = Lbl(card, "", "ae-dlg-info");
            var r5 = El(card, "ae-wrap");
            Btn(r5, "내보내기", ExportSheet, "위 설정대로 파일 만들기(저장 안 한 것도 화면 그대로)", "ae-btn--main");
            Btn(r5, "내보낸 폴더 열기", () => RevealPath(ExportDir, null), "킷 데이터/sprite-export");
            Btn(r5, "닫기 (Esc)", CloseExport, "내보내기 창 닫기");
        }

        void ToggleExport()
        {
            if (expDlg.style.display == DisplayStyle.Flex) { CloseExport(); return; }
            if (frames.Count == 0 || rows.Count == 0) { Say("내보낼 그림이 없어요."); return; }
            Flush();
            expDlg.style.display = DisplayStyle.Flex;
            expDlg.BringToFront();
            ExpUpdate();
        }

        void CloseExport()
        {
            if (expDlg != null) expDlg.style.display = DisplayStyle.None;
            if (expTex != null) { TexGrave.Kill(expTex); expTex = null; }
        }

        bool ExportOpen => expDlg != null && expDlg.style.display == DisplayStyle.Flex;

        /// <summary>배치 계산(칸 수 · 시트 크기).</summary>
        void ExpLayout(int s, int pad, out int cols, out int rowsN, out long sw, out long sh)
        {
            int n = Math.Max(1, frames.Count);
            cols = expLayout == 1 ? n : expLayout == 2 ? 1 : expLayout == 3 ? Math.Min(expCols, n) : (n <= 8 ? n : 8);
            rowsN = (n + cols - 1) / cols;
            sw = (long)cols * W * s + (cols - 1) * pad;
            sh = (long)rowsN * H * s + (rowsN - 1) * pad;
        }

        /// <summary>시트 픽셀(아래 → 위 줄 = 텍스처 순서). frameCb = 프레임마다 위 → 아래 RGBA(낱장 저장용).</summary>
        byte[] BuildSheet(int s, int pad, int cols, long sw, long sh, Action<int, byte[]> frameCb = null)
        {
            int n = frames.Count, cw = W * s, ch = H * s;
            var order = ExportOrder();
            var frameBuf = new byte[W * H * 4];
            var sheet = new byte[sw * sh * 4];
            for (int f = 0; f < n; f++)
            {
                ComposeExport(f, order, frameBuf);
                int cx = (f % cols) * (cw + pad), cy = (f / cols) * (ch + pad);
                for (int y = 0; y < ch; y++)
                {
                    int sy = y / s;
                    int ty = (int)sh - 1 - (cy + y);
                    long d = ((long)ty * sw + cx) * 4;
                    int srow = sy * W * 4;
                    for (int x = 0; x < cw; x++, d += 4)
                    {
                        int o = srow + (x / s) * 4;
                        sheet[d] = frameBuf[o]; sheet[d + 1] = frameBuf[o + 1]; sheet[d + 2] = frameBuf[o + 2]; sheet[d + 3] = frameBuf[o + 3];
                    }
                }
                frameCb?.Invoke(f, frameBuf);
            }
            return sheet;
        }

        /// <summary>창의 버튼 상태 · 미리보기(배율 ×1 로 만든 시트 — 크기 · 칸 모양은 같음) · 결과 한 줄.</summary>
        void ExpUpdate()
        {
            if (expDlg == null) return;
            for (int i = 0; i < expFmtB.Count; i++) expFmtB[i].EnableInClassList("ae-btn--on", i == expFormat);
            for (int i = 0; i < expLayB.Count; i++) expLayB[i].EnableInClassList("ae-btn--on", i == expLayout);
            expPadB[0].EnableInClassList("ae-btn--on", expPad == 0); expPadB[1].EnableInClassList("ae-btn--on", expPad == 2);
            expPadF.SetValueWithoutNotify(expPad);
            expColsF.SetValueWithoutNotify(expCols);
            expColsRow.style.display = expLayout == 3 ? DisplayStyle.Flex : DisplayStyle.None;
            int[] sv = { 1, 2, 4 };
            for (int i = 0; i < expScaleB.Count; i++) expScaleB[i].EnableInClassList("ae-btn--on", sv[i] == expScale);
            expFrOn.EnableInClassList("ae-btn--on", expFrames); expFrOff.EnableInClassList("ae-btn--on", !expFrames);
            expFramesRow.style.display = expFormat == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (!ExportOpen) return;
            string name = string.IsNullOrEmpty(key) ? "sprite" : key;
            expTitle.text = $"내보내기 — {name}  ({W}×{H} · 프레임 {frames.Count}개)";
            ExpLayout(expScale, expPad, out int cols, out int rowsN, out long sw, out long sh);
            bool big = sw > 16384 || sh > 16384;
            // 미리보기: ×1 시트(여백은 배율에 맞춰 줄여 모양을 같게)
            int ppad = Mathf.Max(0, Mathf.RoundToInt((float)expPad / expScale));
            ExpLayout(1, ppad, out int pc, out int pr, out long pw, out long ph);
            if (expTex != null) { TexGrave.Kill(expTex); expTex = null; }
            if (pw * ph <= 4096L * 4096L)
            {
                var px = BuildSheet(1, ppad, pc, pw, ph);
                expTex = new Texture2D((int)pw, (int)ph, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                expTex.SetPixelData(px, 0);
                expTex.Apply(false, false);
                expPrev.style.backgroundImage = new StyleBackground(expTex);
            }
            else expPrev.style.backgroundImage = StyleKeyword.None;
            expPrevK = Mathf.Min(440f / Mathf.Max(1, pw), 220f / Mathf.Max(1, ph), 8f);
            expPrev.style.width = pw * expPrevK; expPrev.style.height = ph * expPrevK;
            pvCols = pc; pvRows = pr; pvCw = W; pvCh = H; pvPad = ppad;
            expGrid.MarkDirtyRepaint();
            string unique = KitBackup.Unique(ExportDir, name, "_sheet.png", "_sheet.json", "_sheet.psd", "_01.png");
            string what = expFormat == 0
                ? $"{unique}_sheet.png + .json{(expFrames ? $" + 낱장 {frames.Count}장({unique}_01.png …)" : "")}"
                : $"{unique}_sheet.psd(칸마다 폴더 · 레이어 살림)";
            expInfo.text = $"시트 {sw}×{sh}px · {cols}열 × {rowsN}줄 · 칸 {W * expScale}×{H * expScale} · 여백 {expPad}px\n→ 킷 데이터/sprite-export/{what}" +
                (big ? "\n너무 커요(최대 16384) — 격자로 바꾸거나 배율을 낮춰 주세요." : "");
            expInfo.EnableInClassList("ae-dlg-info--bad", big);
        }

        void DrawExpGrid(MeshGenerationContext ctx)
        {
            if (pvCols <= 0 || pvRows <= 0 || !ExportOpen) return;
            var p = ctx.painter2D;
            p.strokeColor = new Color(1f, 0.83f, 0.2f, 0.85f);
            p.lineWidth = 1;
            int n = frames.Count;
            for (int f = 0; f < n; f++)
            {
                float x = (f % pvCols) * (pvCw + pvPad) * expPrevK, y = (f / pvCols) * (pvCh + pvPad) * expPrevK;
                float w = pvCw * expPrevK, h = pvCh * expPrevK;
                p.BeginPath();
                p.MoveTo(new Vector2(x, y)); p.LineTo(new Vector2(x + w, y)); p.LineTo(new Vector2(x + w, y + h)); p.LineTo(new Vector2(x, y + h)); p.ClosePath();
                p.Stroke();
            }
        }
        /// <summary>내보낼 레이어 순서(아래 → 위). 숨긴 레이어는 Compose 에서 빠짐.</summary>
        List<int> ExportOrder()
        {
            var order = new List<int>();
            for (int r = 0; r < rows.Count; r++) order.Add(r);
            return order;
        }

        /// <summary>프레임 f 를 위 → 아래 줄 순서 RGBA 로(PNG 용).</summary>
        void ComposeExport(int f, List<int> order, byte[] dst)
        {
            var fr = frames[f];
            var L = new TileComp.Layer[order.Count];
            var sc = new TileComp.Scratch();
            int n = TilesX * TilesY;
            for (int i = 0; i < n; i++)
            {
                TileRect(i, out int x0, out int y0, out int tw, out int th);
                for (int k = 0; k < order.Count; k++)
                {
                    int r = order[k];
                    var row = rows[r];
                    var c = r < fr.Cels.Count ? fr.Cels[r] : null;
                    L[k] = new TileComp.Layer
                    {
                        Px = c != null && c.Img != null && i < c.Img.Count ? c.Img.Tiles[i] : null,
                        Visible = row.Visible, Clip = row.Clip, Opacity = (float)row.Opacity, Mode = TileComp.ModeOf(row.Blend),
                    };
                }
                TileComp.Compose(L, tw, th, sc, dst, x0, y0, W, H, false);
            }
        }

        void ExportSheet()
        {
            if (frames.Count == 0 || rows.Count == 0) { Say("내보낼 그림이 없어요."); return; }
            Flush();
            int n = frames.Count, s = expScale, pad = expPad;
            ExpLayout(s, pad, out int cols, out int rowsN, out long sw, out long sh);
            int cw = W * s, ch = H * s;
            const int MAXT = 16384;
            if (sw > MAXT || sh > MAXT) { Say($"시트가 너무 커요({sw}×{sh}, 최대 {MAXT}) — 배치를 격자로 바꾸거나 배율을 낮춰 주세요."); return; }
            string name = string.IsNullOrEmpty(key) ? "sprite" : key;
            try
            {
                Directory.CreateDirectory(ExportDir);
                name = KitBackup.Unique(ExportDir, name, "_sheet.png", "_sheet.json", "_sheet.psd", "_01.png");     // 덮어쓰지 않음(있으면 이름_2 …)
                if (expFormat == 1)
                {
                    ExportPsdSheet(Path.Combine(ExportDir, name + "_sheet.psd"), s, pad, cols, (int)sw, (int)sh);
                    Say($"내보냄 — {name}_sheet.psd ({sw}×{sh}, {cols}열 × {rowsN}줄 · 칸마다 폴더 · 레이어 살림)");
                    RevealPath(ExportDir, Path.Combine(ExportDir, name + "_sheet.psd"));
                    CloseExport();
                    return;
                }
                string nm = name;
                var sheet = BuildSheet(s, pad, cols, sw, sh, expFrames ? (f, buf) => WritePng(Path.Combine(ExportDir, $"{nm}_{f + 1:00}.png"), buf, W, H, s) : (Action<int, byte[]>)null);
                var json = new System.Text.StringBuilder();
                json.Append("{\n");
                json.Append($"  \"name\": \"{Esc(name)}\",\n  \"image\": \"{Esc(name)}_sheet.png\",\n");
                json.Append($"  \"canvasW\": {W}, \"canvasH\": {H}, \"foot\": {foot * s}, \"scale\": {s}, \"cellW\": {cw}, \"cellH\": {ch}, \"padding\": {pad},\n");
                json.Append($"  \"columns\": {cols}, \"rows\": {rowsN}, \"sheetW\": {sw}, \"sheetH\": {sh},\n");
                json.Append($"  \"fps\": {fps}, \"loop\": {(once ? "false" : "true")},\n");
                json.Append("  \"note\": \"x, y = 칸 왼쪽 위(위 → 아래 좌표). durF = 기준 fps 의 프레임 수\",\n");
                json.Append("  \"frames\": [\n");
                for (int f = 0; f < n; f++)
                {
                    int cx = (f % cols) * (cw + pad), cy = (f / cols) * (ch + pad);
                    json.Append($"    {{ \"index\": {f}, \"x\": {cx}, \"y\": {cy}, \"w\": {cw}, \"h\": {ch}, \"durF\": {frames[f].Dur}, \"ms\": {MsOf(f).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} }}{(f < n - 1 ? "," : "")}\n");
                }
                json.Append("  ]\n}\n");
                var tex = new Texture2D((int)sw, (int)sh, TextureFormat.RGBA32, false);
                try
                {
                    tex.SetPixelData(sheet, 0);
                    tex.Apply(false, false);
                    File.WriteAllBytes(Path.Combine(ExportDir, name + "_sheet.png"), tex.EncodeToPNG());
                }
                finally { UnityEngine.Object.Destroy(tex); }
                File.WriteAllText(Path.Combine(ExportDir, name + "_sheet.json"), json.ToString(), new System.Text.UTF8Encoding(false));
                Say($"내보냄 — {name}_sheet.png ({sw}×{sh}, {cols}열 × {rowsN}줄){(expFrames ? $" + 프레임 {n}장" : "")} + json");
                RevealPath(ExportDir, Path.Combine(ExportDir, name + "_sheet.png"));
                CloseExport();
            }
            catch (Exception e) { Say("내보내기 실패: " + e.Message); }
        }

        /// <summary>PSD 시트: 같은 배치로 칸마다 폴더(‘01 · 6f’) · 그 안에 레이어(배율만큼 도트 그대로 확대). 숨긴 레이어 · 불투명도 · 섞기 · 클리핑도 그대로.</summary>
        void ExportPsdSheet(string file, int s, int pad, int cols, int sw, int sh)
        {
            var doc = new PsdDoc { W = sw, H = sh };
            var order = ExportOrder();
            int cw = W * s, ch = H * s;
            for (int f = 0; f < frames.Count; f++)
            {
                int cx = (f % cols) * (cw + pad), cy = (f / cols) * (ch + pad);
                var g = new PsdNode { Group = true, Name = $"{f + 1:00} · {frames[f].Dur}f", Parent = doc.Root };
                foreach (int r in order)
                {
                    var row = rows[r];
                    var c = r < frames[f].Cels.Count ? frames[f].Cels[r] : null;
                    int l = 0, t = 0, rr = 0, b = 0;
                    byte[] px = new byte[0];
                    if (c != null && c.Img != null && c.Img.Bounds(out l, out t, out rr, out b))
                    {
                        int w0 = rr - l, h0 = b - t;
                        var src = new byte[w0 * h0 * 4];
                        c.Img.CopyTo(src, l, t, w0, h0);
                        px = new byte[w0 * s * h0 * s * 4];
                        for (int y = 0; y < h0 * s; y++)
                            for (int x = 0; x < w0 * s; x++)
                                Buffer.BlockCopy(src, ((y / s) * w0 + x / s) * 4, px, (y * w0 * s + x) * 4, 4);
                        l = cx + l * s; t = cy + t * s; rr = l + w0 * s; b = t + h0 * s;
                    }
                    else { l = t = rr = b = 0; }
                    g.Kids.Add(new PsdNode { Name = row.Name.Replace('/', '·'), Visible = row.Visible, Clip = row.Clip, Opacity = row.Opacity, Blend = row.Blend, L = l, T = t, R = rr, B = b, Rgba = px, Parent = g });
                }
                doc.Root.Kids.Add(g);
            }
            File.WriteAllBytes(file, Psd.Write(doc));
        }

        static string Esc(string t) => (t ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");

        /// <summary>위 → 아래 줄 RGBA → PNG(배율만큼 도트 그대로 확대).</summary>
        static void WritePng(string file, byte[] topDown, int w, int h, int s)
        {
            int ow = w * s, oh = h * s;
            var buf = new byte[ow * oh * 4];
            for (int y = 0; y < oh; y++)
            {
                int src = (y / s) * w * 4, dst = (oh - 1 - y) * ow * 4;
                for (int x = 0; x < ow; x++)
                {
                    int o = src + (x / s) * 4, d = dst + x * 4;
                    buf[d] = topDown[o]; buf[d + 1] = topDown[o + 1]; buf[d + 2] = topDown[o + 2]; buf[d + 3] = topDown[o + 3];
                }
            }
            var tex = new Texture2D(ow, oh, TextureFormat.RGBA32, false);
            try { tex.SetPixelData(buf, 0); tex.Apply(false, false); File.WriteAllBytes(file, tex.EncodeToPNG()); }
            finally { UnityEngine.Object.Destroy(tex); }
        }

        /// <summary>탐색기 · Finder 로 폴더 열기(file 이 있으면 그 파일을 골라 둠).</summary>
        void RevealPath(string dir, string file)
        {
            try { Directory.CreateDirectory(dir); } catch { }
            if (file != null && !File.Exists(file)) file = null;
            try
            {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                System.Diagnostics.Process.Start("explorer.exe", file != null ? "/select,\"" + file.Replace('/', '\\') + "\"" : "\"" + dir.Replace('/', '\\') + "\"");
                return;
#elif UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
                System.Diagnostics.Process.Start("open", file != null ? "-R \"" + file + "\"" : "\"" + dir + "\"");
                return;
#endif
            }
            catch { }
            Application.OpenURL("file:///" + dir.Replace('\\', '/'));
        }
        bool SaveOpen => svDlg != null && svDlg.style.display == DisplayStyle.Flex;

        void BuildSaveDialog()
        {
            svDlg = El(Root, "ae-dlg");
            svDlg.style.display = DisplayStyle.None;
            var card = El(svDlg, "ae-dlg-card");
            svTitle = Lbl(card, "", "ae-dlg-t");
            Lbl(card, "작업 원본(PSD)을 저장해요 — 레이어 · 프레임이 그대로 남고, 미리보기 · 게임 화면이 이 파일을 읽어요. 캔버스 한 장에 프레임마다 폴더 하나가 겹쳐 쌓여요(포토샵 · 클립 스튜디오에서 폴더를 켜고 끄며 넘겨 보기).", "ae-help-l");
            svPrev = El(card, "ae-dlg-prev");
            svPrev.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
            svInfo = Lbl(card, "", "ae-dlg-info");
            svTree = Lbl(card, "", "ae-dlg-tree");
            svPath = Lbl(card, "", "ae-help-l");
            var r = El(card, "ae-wrap");
            Btn(r, "저장", () => { Save(); RefreshSaveDlg(); }, "지금 그림을 원본 PSD 로 저장(덮기 전 자동 백업)", "ae-btn--main");
            Button asb = null;
            asb = Btn(r, AutoSave ? "자동 저장 켬" : "자동 저장 끔", () => { AutoSave = !AutoSave; asb.text = AutoSave ? "자동 저장 켬" : "자동 저장 끔"; Say(AutoSave ? "자동 저장 켬 — 손을 떼고 잠깐 뒤 저장해요." : "자동 저장 끔 — Ctrl+S 나 저장 버튼으로 저장해요."); }, "바꾼 뒤 손을 떼면 1초쯤 뒤 자동으로 저장(그리는 중 · 변형 중엔 기다림)");
            Btn(r, "저장 폴더 열기", OpenSaveFolder, "저장된 PSD 가 있는 폴더 열기(지금 파일을 골라 둠) — 포토샵 · 클립 스튜디오에서 열 때");
            Btn(r, "닫기 (Esc)", CloseSaveDlg, "저장 창 닫기");
        }

        void OpenSaveDlg()
        {
            if (key == null) { Say("열린 그림이 없어요."); return; }
            if (readOnly) { Say("시트식 파일은 저장하지 않아요."); return; }
            Flush();
            svMs = 0;
            svDlg.style.display = DisplayStyle.Flex;
            svDlg.BringToFront();
            RefreshSaveDlg();
        }

        void CloseSaveDlg() { if (svDlg != null) svDlg.style.display = DisplayStyle.None; }

        void RefreshSaveDlg()
        {
            if (!SaveOpen) return;
            svTitle.text = $"저장 — {key}{(dirty ? "  · 저장 안 됨" : "  · 저장됨")}";
            float k = Mathf.Min(300f / Mathf.Max(1, W), 220f / Mathf.Max(1, H), 8f);
            svPrev.style.width = W * k; svPrev.style.height = H * k;
            int nLayers = rows.Count;
            svInfo.text = $"캔버스 {W}×{H} · 프레임 {frames.Count}개 = 폴더 {frames.Count}개 · 레이어 {nLayers}개 · {fps}fps{(once ? " · 한 번만 재생" : " · 반복")}";
            // 구성: 폴더(프레임) 마다 그림이 있는 레이어 이름 — 길면 앞쪽만
            var sb = new System.Text.StringBuilder();
            int show = Math.Min(frames.Count, 6);
            for (int f = 0; f < show; f++)
            {
                var names = new List<string>();
                for (int r = 0; r < rows.Count; r++)
                {
                    var c = r < frames[f].Cels.Count ? frames[f].Cels[r] : null;
                    if (c != null && c.Img != null && !c.Img.Empty) names.Add(rows[r].Name);
                }
                sb.Append($"▸ 폴더 {f + 1:00} · {frames[f].Dur}f — {(names.Count == 0 ? "(비어 있음)" : string.Join(", ", names.Take(6)) + (names.Count > 6 ? $" 외 {names.Count - 6}개" : ""))}");
                if (f < show - 1) sb.Append('\n');
            }
            if (frames.Count > show) sb.Append($"\n… 폴더 {frames.Count - show}개 더");
            svTree.text = sb.ToString();
            string file = path != null ? Path.GetFileName(path) : key + ".psd";
            svPath.text = "저장 위치: " + Path.Combine(ArtLib.Dir, file);
        }

        /// <summary>저장 창 미리보기: 프레임을 실제 길이대로 재생.</summary>
        void SaveDlgTick(float dt)
        {
            if (frames.Count == 0 || frameTex.Count == 0) return;
            svMs += dt * 1000f;
            float total = 0;
            for (int i = 0; i < frames.Count; i++) total += MsOf(i);
            float t = total > 0 ? Mathf.Repeat(svMs, total) : 0;
            int idx = 0;
            for (int i = 0; i < frames.Count; i++) { if (t < MsOf(i)) { idx = i; break; } t -= MsOf(i); idx = i; }
            if (idx < frameTex.Count && frameTex[idx] != null) svPrev.style.backgroundImage = new StyleBackground(frameTex[idx]);
        }

        void OpenSaveFolder()
        {
            string dir = ArtLib.Dir;
            try { Directory.CreateDirectory(dir); } catch { }
            string file = path != null && File.Exists(path) ? path : null;
            try
            {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                System.Diagnostics.Process.Start("explorer.exe", file != null ? "/select,\"" + file.Replace('/', '\\') + "\"" : "\"" + dir.Replace('/', '\\') + "\"");
                Say("저장 폴더를 열었어요" + (file != null ? $" — {Path.GetFileName(file)} 선택됨" : ""));
                return;
#elif UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
                System.Diagnostics.Process.Start("open", file != null ? "-R \"" + file + "\"" : "\"" + dir + "\"");
                Say("저장 폴더를 열었어요");
                return;
#endif
            }
            catch { }
            Application.OpenURL("file:///" + dir.Replace('\\', '/'));
            Say("저장 폴더: " + dir);
        }

        /// <summary>mode 0 한 장 → 레이어 · 1 레이어째 · 2 프레임째 · 3 새 상태로 열기.</summary>
        void ImportPsd(string path, int mode)
        {
            try
            {
                if (mode == 3)
                {
                    string k = keyField.value.Trim().ToLowerInvariant();
                    string fk = ArtLib.Tokens(Path.GetFileNameWithoutExtension(path)).FirstOrDefault()?.ToLowerInvariant();
                    if (STATES.Contains(fk)) k = fk;
                    if (string.IsNullOrEmpty(k)) { Say("위 ‘파일’ 이름 칸에 상태 이름을 적어 주세요."); return; }
                    if (ArtLib.Files().Any(f => f.key == k)) { Say($"{k} 는 이미 있어요 — 다른 이름을 적거나 지금 그림에 합쳐 주세요."); return; }
                    if (dirty) Save();
                    File.Copy(path, Path.Combine(ArtLib.Dir, k + Path.GetExtension(path).ToLowerInvariant()), false);
                    OpenKey(k);
                    Say($"{Path.GetFileName(path)} → 새 상태 {k}");
                    return;
                }
                var d = Psd.Read(File.ReadAllBytes(path));
                string nm = Path.GetFileNameWithoutExtension(path);
                var top = d.Root.Kids;
                if (mode == 0) { AddAsLayers(new List<(string, byte[])> { (nm, Place(Psd.Compose(top, 0, 0, d.W, d.H), d.W, d.H)) }); Say($"{Path.GetFileName(path)} → 한 장으로 새 레이어"); return; }
                if (mode == 1)
                {
                    var list = new List<(string, byte[])>();
                    foreach (var lf in d.Root.Leaves()) list.Add((lf.Name, Place(Psd.Compose(new[] { lf }, 0, 0, d.W, d.H), d.W, d.H)));
                    AddAsLayers(list);
                    Say($"{Path.GetFileName(path)} → 레이어 {list.Count}장");
                    return;
                }
                var groups = top.Where(n => n.Group).ToList();
                var pics = new List<byte[]>();
                if (groups.Count > 0)
                {
                    int Num(PsdNode g) { var t = g.Name.Split(new[] { ' ', '·' }, StringSplitOptions.RemoveEmptyEntries); return t.Length > 0 && int.TryParse(t[0], out var n) ? n : int.MinValue; }
                    if (groups.All(g => Num(g) != int.MinValue)) groups = groups.OrderBy(Num).ToList();
                    foreach (var g in groups) pics.Add(Place(Psd.Compose(top.Where(n => !n.Group || n == g).ToList(), 0, 0, d.W, d.H, true), d.W, d.H));
                }
                else foreach (var lf in top.Where(n => !n.Group)) pics.Add(Place(Psd.Compose(new[] { lf }, 0, 0, d.W, d.H, true), d.W, d.H));
                AddAsFrames(nm, pics);
                Say($"{Path.GetFileName(path)} → 새 프레임 {pics.Count}개(레이어 ‘{nm}’)");
            }
            catch (Exception e) { Say("가져오기 실패: " + e.Message); }
        }

        // ───────── 매 프레임 · 키 ─────────
        public void Tick(float dt)
        {
            if (SaveOpen) SaveDlgTick(dt);
            if (!Open) return;
            Flush();                 // 이번 화면에 그린 조각들을 한 번에
            TickAutoSave();          // 손을 떼고 잠깐 뒤 자동 저장
            TickArrows(dt);          // 방향키 연속 이동
            PollKeys();              // 화면 키 이벤트가 빠졌을 때(한글 입력기 등) 단축키 보조
            // 스페이스를 뗀 소식을 놓쳐 ‘손’ 상태로 굳으면 클릭이 전부 화면 이동이 됨 → 실제 키 상태로 바로잡음
            if (spaceHeld && Keys.CanPoll && !Keys.Held(Keys.K.Space)) spaceHeld = false;
            // 버튼을 눌러 타임라인을 다시 만들면 포커스가 사라짐 → 편집기로 되돌림(미리보기 조작 · 글 입력 중이 아닐 때)
            if (!KeysOff && Root.panel != null && Root.resolvedStyle.display != DisplayStyle.None)
            {
                var fe = Root.panel.focusController?.focusedElement as VisualElement;
                if (fe == null || fe.panel == null) Root.Focus();
            }
            TickXf();                // 옮기기(한 화면에 한 번)
            TickOnion();             // 어니언 윤곽선 · 실루엣
            CatchUp();               // 미뤄 둔 프레임
            if (play && frameTex.Count > 0)
            {
                playMs += dt * 1000f;
                float total = 0; for (int i = 0; i < frames.Count; i++) total += MsOf(i);
                float t = loop ? Mathf.Repeat(playMs, Mathf.Max(1, total)) : Mathf.Min(playMs, total - 0.001f);
                int f = 0;
                for (; f < frames.Count - 1; f++) { if (t < MsOf(f)) break; t -= MsOf(f); }
                if (f != fi) { fi = f; if (fi < stale.Count && stale[fi]) ComposeFrame(fi); Tex(img, frameTex[fi], 1, Color.white); RefreshTime(); RebuildTimeline(); }
                if (!loop && playMs >= total) { play = false; Refresh(); }
            }
        }
    }
}
