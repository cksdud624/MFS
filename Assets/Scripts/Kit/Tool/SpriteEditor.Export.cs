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
    //SpriteEditor의 내보내기: 스프라이트 시트(PNG + json, PSD)와 프레임별 PNG, 게임에 넣기
    public sealed partial class SpriteEditor
    {
        #region Event Handlers
        private void DrawExpGrid(MeshGenerationContext ctx)
        {
            if (_pvCols <= 0 || _pvRows <= 0 || !ExportOpen) return;
            var p = ctx.painter2D;
            p.strokeColor = new Color(1f, 0.83f, 0.2f, 0.85f);
            p.lineWidth = 1;
            int n = _frames.Count;
            for (int f = 0; f < n; f++)
            {
                float x = (f % _pvCols) * (_pvCw + _pvPad) * _expPrevScale, y = (f / _pvCols) * (_pvCh + _pvPad) * _expPrevScale;
                float w = _pvCw * _expPrevScale, h = _pvCh * _expPrevScale;
                p.BeginPath();
                p.MoveTo(new Vector2(x, y)); p.LineTo(new Vector2(x + w, y)); p.LineTo(new Vector2(x + w, y + h)); p.LineTo(new Vector2(x, y + h)); p.ClosePath();
                p.Stroke();
            }
        }
        #endregion

        #region Private - Dialog
        private static int ScaleOk(int v) => v == 2 || v == 4 ? v : 1;

        private void SaveExportPrefs()
        {
            PlayerPrefs.SetInt("mori.export.layout", _expLayout); PlayerPrefs.SetInt("mori.export.cols", _expCols);
            PlayerPrefs.SetInt("mori.export.pad", _expPad); PlayerPrefs.SetInt("mori.export.scale", _expScale);
            PlayerPrefs.SetInt("mori.export.frames", _expFrames ? 1 : 0);
            PlayerPrefs.SetInt("mori.export.format", _expFormat);
            ExpUpdate();
        }

        private void BuildExportDialog()
        {
            _expDlg = El(Root, "ae-dlg");
            _expDlg.style.display = DisplayStyle.None;
            var card = El(_expDlg, "ae-dlg-card");
            _expTitle = Lbl(card, "", "ae-dlg-t");
            var pr = El(card, "ae-wrap");
            Lbl(pr, "빠른 설정", "ae-k");
            Btn(pr, "게임용으로 채우기", () => { _expFormat = 0; _expLayout = 1; _expPad = 2; _expScale = 1; _expFrames = true; SaveExportPrefs(); },
                "아래 값을 게임(MFS)에 넣기 좋게 채워요: PNG · 가로 한 줄 · 여백 2px · ×1 · 프레임별 PNG");
            Btn(pr, "보여주기용으로 채우기", () => { _expFormat = 0; _expLayout = 0; _expPad = 0; _expScale = 4; _expFrames = false; SaveExportPrefs(); },
                "발표 · SNS: PNG · 자동 배치 · 여백 없음 · 도트 ×4");
            _expPrev = El(card, "ae-dlg-prev");
            _expPrev.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
            _expGrid = new VisualElement { pickingMode = PickingMode.Ignore };
            _expGrid.style.position = Position.Absolute;
            _expGrid.style.left = 0; _expGrid.style.top = 0; _expGrid.style.right = 0; _expGrid.style.bottom = 0;
            _expGrid.generateVisualContent += DrawExpGrid;
            _expPrev.Add(_expGrid);

            var r0 = El(card, "ae-wrap");
            Lbl(r0, "저장 방식", "ae-k");
            _expFormatBtns.Add(Btn(r0, "PNG", () => { _expFormat = 0; SaveExportPrefs(); }, "레이어를 합친 그림 한 장 + 설명(json) — 게임 · 공유용"));
            _expFormatBtns.Add(Btn(r0, "PSD", () => { _expFormat = 1; SaveExportPrefs(); }, "같은 배치로, 레이어를 살린 채 — 칸마다 폴더 하나(그 안에 레이어). 포토샵에서 시트째 고칠 때"));

            var r1 = El(card, "ae-wrap");
            Lbl(r1, "배치", "ae-k");
            string[] layTip = { "8프레임 이하면 가로 한 줄, 넘으면 한 줄 8칸 격자", "모든 프레임을 가로 한 줄로", "모든 프레임을 세로 한 줄로", "열 수를 정해 격자로" };
            for (int i = 0; i < ExpLayoutNames.Length; i++) { int ii = i; _expLayoutBtns.Add(Btn(r1, ExpLayoutNames[i], () => { _expLayout = ii; SaveExportPrefs(); }, layTip[i])); }
            _expColsRow = El(r1, "ae-row");
            Lbl(_expColsRow, "열", "ae-k");
            _expColsField = Int(_expColsRow, _expCols);
            _expColsField.tooltip = "격자 한 줄의 칸 수(1 ~ 64)";
            _expColsField.RegisterValueChangedCallback(e => { _expCols = Mathf.Clamp(e.newValue, 1, 64); SaveExportPrefs(); });

            var r2 = El(card, "ae-wrap");
            Lbl(r2, "여백", "ae-k");
            _expPadBtns.Add(Btn(r2, "0px", () => { _expPad = 0; SaveExportPrefs(); }, "칸 사이 간격 없음"));
            _expPadBtns.Add(Btn(r2, "2px", () => { _expPad = 2; SaveExportPrefs(); }, "유니티에서 옆 칸 색이 번질 때(게임용 추천)"));
            Lbl(r2, "직접", "ae-k");
            _expPadField = Int(r2, _expPad);
            _expPadField.tooltip = "칸 사이 간격(0 ~ 64px)";
            _expPadField.RegisterValueChangedCallback(e => { _expPad = Mathf.Clamp(e.newValue, 0, 64); SaveExportPrefs(); });

            var r3 = El(card, "ae-wrap");
            Lbl(r3, "배율", "ae-k");
            foreach (var v in new[] { 1, 2, 4 }) { int vv = v; _expScaleBtns.Add(Btn(r3, "×" + v, () => { _expScale = vv; SaveExportPrefs(); }, v == 1 ? "도트 그대로(게임에 쓸 때)" : "도트를 깨짐 없이 확대 — 발표 · SNS 용")); }

            _expFramesRow = El(card, "ae-wrap");
            Lbl(_expFramesRow, "프레임별 낱장도 같이", "ae-k");
            _expFramesOnBtn = Btn(_expFramesRow, "켬", () => { _expFrames = true; SaveExportPrefs(); }, "시트와 함께 프레임마다 한 장씩(이름_01.png …)");
            _expFramesOffBtn = Btn(_expFramesRow, "끔", () => { _expFrames = false; SaveExportPrefs(); }, "시트 한 장만");

            _expInfo = Lbl(card, "", "ae-dlg-info");
            var r5 = El(card, "ae-wrap");
            Btn(r5, "내보내기", ExportSheet, "위 설정대로 파일 만들기(저장 안 한 것도 화면 그대로)", "ae-btn--main");
            Btn(r5, "내보낸 폴더 열기", () => RevealPath(ExportDir, null), "킷 데이터/sprite-export");
            Btn(r5, "닫기 (Esc)", CloseExport, "내보내기 창 닫기");
        }

        private void ToggleExport()
        {
            if (_expDlg.style.display == DisplayStyle.Flex) { CloseExport(); return; }
            if (_frames.Count == 0 || _rows.Count == 0) { Say("내보낼 그림이 없어요."); return; }
            Flush();
            _expDlg.style.display = DisplayStyle.Flex;
            _expDlg.BringToFront();
            ExpUpdate();
        }

        private void CloseExport()
        {
            if (_expDlg != null) _expDlg.style.display = DisplayStyle.None;
            if (_expTex != null) { TexGrave.Kill(_expTex); _expTex = null; }
        }

        /// <summary>창의 버튼 상태 · 미리보기(배율 ×1 로 만든 시트 — 크기 · 칸 모양은 같음) · 결과 한 줄.</summary>
        private void ExpUpdate()
        {
            if (_expDlg == null) return;
            for (int i = 0; i < _expFormatBtns.Count; i++) _expFormatBtns[i].EnableInClassList("ae-btn--on", i == _expFormat);
            for (int i = 0; i < _expLayoutBtns.Count; i++) _expLayoutBtns[i].EnableInClassList("ae-btn--on", i == _expLayout);
            _expPadBtns[0].EnableInClassList("ae-btn--on", _expPad == 0); _expPadBtns[1].EnableInClassList("ae-btn--on", _expPad == 2);
            _expPadField.SetValueWithoutNotify(_expPad);
            _expColsField.SetValueWithoutNotify(_expCols);
            _expColsRow.style.display = _expLayout == 3 ? DisplayStyle.Flex : DisplayStyle.None;
            int[] sv = { 1, 2, 4 };
            for (int i = 0; i < _expScaleBtns.Count; i++) _expScaleBtns[i].EnableInClassList("ae-btn--on", sv[i] == _expScale);
            _expFramesOnBtn.EnableInClassList("ae-btn--on", _expFrames); _expFramesOffBtn.EnableInClassList("ae-btn--on", !_expFrames);
            _expFramesRow.style.display = _expFormat == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (!ExportOpen) return;
            string name = string.IsNullOrEmpty(_key) ? "sprite" : _key;
            _expTitle.text = $"내보내기 — {name}  ({_canvasW}×{_canvasH} · 프레임 {_frames.Count}개)";
            ExpLayout(_expScale, _expPad, out int cols, out int rowsN, out long sw, out long sh);
            bool big = sw > 16384 || sh > 16384;
            //미리보기: ×1 시트(여백은 배율에 맞춰 줄여 모양을 같게)
            int ppad = Mathf.Max(0, Mathf.RoundToInt((float)_expPad / _expScale));
            ExpLayout(1, ppad, out int pc, out int pr, out long pw, out long ph);
            if (_expTex != null) { TexGrave.Kill(_expTex); _expTex = null; }
            if (pw * ph <= 4096L * 4096L)
            {
                var px = BuildSheet(1, ppad, pc, pw, ph);
                _expTex = new Texture2D((int)pw, (int)ph, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                _expTex.SetPixelData(px, 0);
                _expTex.Apply(false, false);
                _expPrev.style.backgroundImage = new StyleBackground(_expTex);
            }
            else _expPrev.style.backgroundImage = StyleKeyword.None;
            _expPrevScale = Mathf.Min(440f / Mathf.Max(1, pw), 220f / Mathf.Max(1, ph), 8f);
            _expPrev.style.width = pw * _expPrevScale; _expPrev.style.height = ph * _expPrevScale;
            _pvCols = pc; _pvRows = pr; _pvCw = _canvasW; _pvCh = _canvasH; _pvPad = ppad;
            _expGrid.MarkDirtyRepaint();
            string unique = KitBackup.Unique(ExportDir, name, "_sheet.png", "_sheet.json", "_sheet.psd", "_01.png");
            string what = _expFormat == 0
                ? $"{unique}_sheet.png + .json{(_expFrames ? $" + 낱장 {_frames.Count}장({unique}_01.png …)" : "")}"
                : $"{unique}_sheet.psd(칸마다 폴더 · 레이어 살림)";
            _expInfo.text = $"시트 {sw}×{sh}px · {cols}열 × {rowsN}줄 · 칸 {_canvasW * _expScale}×{_canvasH * _expScale} · 여백 {_expPad}px\n→ 킷 데이터/sprite-export/{what}" +
                (big ? "\n너무 커요(최대 16384) — 격자로 바꾸거나 배율을 낮춰 주세요." : "");
            _expInfo.EnableInClassList("ae-dlg-info--bad", big);
        }
        #endregion

        #region Private - Sheet
        /// <summary>배치 계산(칸 수 · 시트 크기).</summary>
        private void ExpLayout(int s, int pad, out int cols, out int rowsN, out long sw, out long sh)
        {
            int n = Math.Max(1, _frames.Count);
            cols = _expLayout == 1 ? n : _expLayout == 2 ? 1 : _expLayout == 3 ? Math.Min(_expCols, n) : (n <= 8 ? n : 8);
            rowsN = (n + cols - 1) / cols;
            sw = (long)cols * _canvasW * s + (cols - 1) * pad;
            sh = (long)rowsN * _canvasH * s + (rowsN - 1) * pad;
        }

        /// <summary>시트 픽셀(아래 → 위 줄 = 텍스처 순서). frameCb = 프레임마다 위 → 아래 RGBA(낱장 저장용).</summary>
        private byte[] BuildSheet(int s, int pad, int cols, long sw, long sh, Action<int, byte[]> frameCb = null)
        {
            int n = _frames.Count, cw = _canvasW * s, ch = _canvasH * s;
            var order = ExportOrder();
            var frameBuf = new byte[_canvasW * _canvasH * 4];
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
                    int srow = sy * _canvasW * 4;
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

        /// <summary>내보낼 레이어 순서(아래 → 위). 숨긴 레이어는 Compose 에서 빠짐.</summary>
        private List<int> ExportOrder()
        {
            var order = new List<int>();
            for (int r = 0; r < _rows.Count; r++) order.Add(r);
            return order;
        }

        /// <summary>프레임 f 를 위 → 아래 줄 순서 RGBA 로(PNG 용).</summary>
        private void ComposeExport(int f, List<int> order, byte[] dst)
        {
            var fr = _frames[f];
            var L = new TileComp.Layer[order.Count];
            var sc = new TileComp.Scratch();
            int n = TilesX * TilesY;
            for (int i = 0; i < n; i++)
            {
                TileRect(i, out int x0, out int y0, out int tw, out int th);
                for (int k = 0; k < order.Count; k++)
                {
                    int r = order[k];
                    var row = _rows[r];
                    var c = r < fr.Cels.Count ? fr.Cels[r] : null;
                    L[k] = new TileComp.Layer
                    {
                        Px = c != null && c.Img != null && i < c.Img.Count ? c.Img.Tiles[i] : null,
                        Visible = row.Visible, Clip = row.Clip, Opacity = (float)row.Opacity, Mode = TileComp.ModeOf(row.Blend),
                    };
                }
                TileComp.Compose(L, tw, th, sc, dst, x0, y0, _canvasW, _canvasH, false);
            }
        }

        private void ExportSheet()
        {
            if (_frames.Count == 0 || _rows.Count == 0) { Say("내보낼 그림이 없어요."); return; }
            Flush();
            int n = _frames.Count, s = _expScale, pad = _expPad;
            ExpLayout(s, pad, out int cols, out int rowsN, out long sw, out long sh);
            int cw = _canvasW * s, ch = _canvasH * s;
            const int MAXT = 16384;
            if (sw > MAXT || sh > MAXT) { Say($"시트가 너무 커요({sw}×{sh}, 최대 {MAXT}) — 배치를 격자로 바꾸거나 배율을 낮춰 주세요."); return; }
            string name = string.IsNullOrEmpty(_key) ? "sprite" : _key;
            try
            {
                Directory.CreateDirectory(ExportDir);
                name = KitBackup.Unique(ExportDir, name, "_sheet.png", "_sheet.json", "_sheet.psd", "_01.png");     //덮어쓰지 않음(있으면 이름_2 …)
                if (_expFormat == 1)
                {
                    ExportPsdSheet(Path.Combine(ExportDir, name + "_sheet.psd"), s, pad, cols, (int)sw, (int)sh);
                    Say($"내보냄 — {name}_sheet.psd ({sw}×{sh}, {cols}열 × {rowsN}줄 · 칸마다 폴더 · 레이어 살림)");
                    RevealPath(ExportDir, Path.Combine(ExportDir, name + "_sheet.psd"));
                    CloseExport();
                    return;
                }
                string nm = name;
                var sheet = BuildSheet(s, pad, cols, sw, sh, _expFrames ? (f, buf) => WritePng(Path.Combine(ExportDir, $"{nm}_{f + 1:00}.png"), buf, _canvasW, _canvasH, s) : (Action<int, byte[]>)null);
                var json = new System.Text.StringBuilder();
                json.Append("{\n");
                json.Append($"  \"name\": \"{EscapeJson(name)}\",\n  \"image\": \"{EscapeJson(name)}_sheet.png\",\n");
                json.Append($"  \"canvasW\": {_canvasW}, \"canvasH\": {_canvasH}, \"foot\": {_foot * s}, \"scale\": {s}, \"cellW\": {cw}, \"cellH\": {ch}, \"padding\": {pad},\n");
                json.Append($"  \"columns\": {cols}, \"rows\": {rowsN}, \"sheetW\": {sw}, \"sheetH\": {sh},\n");
                json.Append($"  \"fps\": {_fps}, \"loop\": {(_once ? "false" : "true")},\n");
                json.Append("  \"note\": \"x, y = 칸 왼쪽 위(위 → 아래 좌표). durF = 기준 fps 의 프레임 수\",\n");
                json.Append("  \"frames\": [\n");
                for (int f = 0; f < n; f++)
                {
                    int cx = (f % cols) * (cw + pad), cy = (f / cols) * (ch + pad);
                    json.Append($"    {{ \"index\": {f}, \"x\": {cx}, \"y\": {cy}, \"w\": {cw}, \"h\": {ch}, \"durF\": {_frames[f].Dur}, \"ms\": {MsOf(f).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} }}{(f < n - 1 ? "," : "")}\n");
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
                Say($"내보냄 — {name}_sheet.png ({sw}×{sh}, {cols}열 × {rowsN}줄){(_expFrames ? $" + 프레임 {n}장" : "")} + json");
                RevealPath(ExportDir, Path.Combine(ExportDir, name + "_sheet.png"));
                CloseExport();
            }
            catch (Exception e) { Say("내보내기 실패: " + e.Message); }
        }

        /// <summary>PSD 시트: 같은 배치로 칸마다 폴더(‘01 · 6f’) · 그 안에 레이어(배율만큼 도트 그대로 확대). 숨긴 레이어 · 불투명도 · 섞기 · 클리핑도 그대로.</summary>
        private void ExportPsdSheet(string file, int s, int pad, int cols, int sw, int sh)
        {
            var doc = new PsdDoc { W = sw, H = sh };
            var order = ExportOrder();
            int cw = _canvasW * s, ch = _canvasH * s;
            for (int f = 0; f < _frames.Count; f++)
            {
                int cx = (f % cols) * (cw + pad), cy = (f / cols) * (ch + pad);
                var g = new PsdNode { Group = true, Name = $"{f + 1:00} · {_frames[f].Dur}f", Parent = doc.Root };
                foreach (int r in order)
                {
                    var row = _rows[r];
                    var c = r < _frames[f].Cels.Count ? _frames[f].Cels[r] : null;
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

        private static string EscapeJson(string t) => (t ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");

        /// <summary>위 → 아래 줄 RGBA → PNG(배율만큼 도트 그대로 확대).</summary>
        private static void WritePng(string file, byte[] topDown, int w, int h, int s)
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
        #endregion

        #region Private - Game Export
        /// <summary>
        /// 게임에 넣기: 그림 종류에 따라 알맞은 곳으로 보낸다. 캐릭터 동작은 메인 애니메이션 클립으로, 압축 패턴 그림은 고화질 그림 폴더로.
        /// 떠 있는 변형은 확정하고 바뀐 것은 먼저 저장해서, 화면에 보이는 그대로 들어가게 한다.
        /// </summary>
        private void GameExport()
        {
            if (_transform != null) CommitTransform();
            if (_dirty) Save();
            //화면 연출(cut-) 그림은 화면 연출 에셋으로 (2026/12/02 화면 연출 이식)
            try { Say(IsCutKey(_key) ? ScreenCutExport.Export(_key) : BossArtExport.IsSweepKey(_key) ? BossArtExport.Export(BossArtExport.SweepFps) : MainClipExport.Export()); }
            catch (Exception e) { Say("게임에 넣기 실패: " + e.Message); }
        }
        #endregion
    }
}
#endif
