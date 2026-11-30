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
    // 도트 편집기(SpriteEditor) 나눈 파일 — 가져오기 · 가져오기 창 (2026/11/30 정리: 한 파일 35만 자를 역할별로 나눔. 필드는 모두 SpriteEditor.cs 에)
    public sealed partial class SpriteEditor
    {
        void BuildImports()
        {
            importList.Clear();
            cellW.SetValueWithoutNotify(cellW.value > 0 ? cellW.value : W);
            if (!Directory.Exists(ImportDir)) { Lbl(importList, "import 폴더가 아직 없어요 — ‘폴더 열기’ 를 누르면 만들어져요.", "ae-note"); return; }
            var files = Directory.GetFiles(ImportDir).Where(f => { var e = Path.GetExtension(f).ToLowerInvariant(); return e == ".png" || e == ".jpg" || e == ".jpeg" || e == ".psd" || e == ".psb"; }).OrderBy(f => f).ToList();
            if (files.Count == 0) { Lbl(importList, "비어 있어요 — PNG · JPG · PSD 를 넣고 ‘새로 고침’.", "ae-note"); return; }
            var hidden = LoadHidden();
            int nHidden = files.Count(f => hidden.Contains(Path.GetFileName(f)));
            hiddenBtn.text = showHidden ? "뺀 것 숨기기" : $"뺀 것 보기 ({nHidden})";
            hiddenBtn.EnableInClassList("ae-btn--on", showHidden);
            hiddenBtn.SetEnabled(nHidden > 0 || showHidden);
            if (!showHidden && nHidden == files.Count) { Lbl(importList, $"모두 목록에서 뺐어요 — ‘뺀 것 보기 ({nHidden})’ 로 다시 넣을 수 있어요.", "ae-note"); return; }
            foreach (var f in files)
            {
                string ff = f, fname = Path.GetFileName(f);
                bool isHidden = hidden.Contains(fname);
                if (isHidden && !showHidden) continue;
                bool psd = Path.GetExtension(f).ToLowerInvariant().StartsWith(".ps");
                var box = El(importList, "ae-imp");
                box.EnableInClassList("ae-imp--hidden", isHidden);
                var head = El(box, "ae-imp-h");
                Lbl(head, fname, "ae-imp-n");
                if (isHidden) { Btn(head, "다시 넣기", () => { hidden.Remove(fname); SaveHidden(hidden); BuildImports(); }, "목록에 다시 보이기"); continue; }
                Btn(head, "가져오기…", () => OpenImport(ff), psd ? "PSD 가져오기 — 한 장 · 레이어째 · 컷 폴더째 · 새 동작으로" : "그림 가져오기 — 새 레이어 · 칸 자동 · 칸 크기로 잘라 프레임", "ae-btn--main");
                Btn(head, "✕", () => { hidden.Add(fname); SaveHidden(hidden); BuildImports(); Say($"‘{fname}’ 을 목록에서 뺐어요(파일은 그대로) — ‘뺀 것 보기’ 로 되돌리기"); }, "목록에서 빼기(파일은 지우지 않음)", "ae-imp-x");
            }
        }

        void BuildImportDialog()
        {
            impDlg = El(Root, "ae-dlg");
            impDlg.style.display = DisplayStyle.None;
            var card = El(impDlg, "ae-dlg-card");
            impTitle = Lbl(card, "", "ae-dlg-t");
            impPrev = El(card, "ae-dlg-prev");
            impPrev.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
            impGrid = new VisualElement { pickingMode = PickingMode.Ignore };
            impGrid.style.position = Position.Absolute;
            impGrid.style.left = 0; impGrid.style.top = 0; impGrid.style.right = 0; impGrid.style.bottom = 0;
            impGrid.generateVisualContent += DrawImpGrid;
            impPrev.Add(impGrid);
            Lbl(card, "넣는 방식", "ae-k");
            impModeRow = El(card, "ae-wrap");
            impOpts = El(card, "ae-col");
            impCellRow = El(impOpts, "ae-row");
            Lbl(impCellRow, "칸 크기", "ae-k");
            cellW = Int(impCellRow, 64); Lbl(impCellRow, "×", "ae-k"); cellH = Int(impCellRow, 64);
            cellW.RegisterValueChangedCallback(_ => ImpUpdate());
            cellH.RegisterValueChangedCallback(_ => ImpUpdate());
            impFitBox = El(impOpts, "ae-col");
            Lbl(impFitBox, "캔버스에 맞추기", "ae-k");
            var fr = El(impFitBox, "ae-wrap");
            string[] fitTip = { "1:1 그대로(넘치면 잘림 — 잠금을 끄면 캔버스를 키움)", "칸 · 그림이 캔버스보다 크면 비율대로 줄임, 작으면 그대로", "캔버스에 꽉 차게 늘리거나 줄임" };
            for (int i = 0; i < FIT.Length; i++)
            {
                int ii = i;
                fitSeg.Add(Btn(fr, FIT[i], () => { fitMode = ii; PlayerPrefs.SetInt("mori.editor.fitMode", fitMode); RefreshFit(); ImpUpdate(); }, fitTip[i]));
            }
            lockCanvasBtn = Btn(fr, "캔버스 잠금", () => { ToggleCanvasLock(); ImpUpdate(); }, "켜면 가져오기가 캔버스 크기를 바꾸지 않아요(기본). 끄면 넘치는 그림에 맞춰 캔버스를 키워 안 잘리게.");
            impAlignRow = El(impOpts, "ae-col");
            Lbl(impAlignRow, "컷 정렬", "ae-k");
            var ar = El(impAlignRow, "ae-wrap");
            string[] alTip = { "칸 그대로", "발을 아래 가운데에 맞춤", "컷끼리 몸통을 겹쳐 가로만 맞춤(위아래 움직임은 살림)" };
            for (int i = 0; i < ALIGN.Length; i++)
            {
                int ii = i;
                alignSeg.Add(Btn(ar, ALIGN[i], () => { alignMode = (SpriteSheet.Align)ii; Refresh(); ImpUpdate(); }, alTip[i]));
            }
            impInfo = Lbl(card, "", "ae-dlg-info");
            var br = El(card, "ae-wrap");
            Btn(br, "가져오기", DoImport, "고른 방식으로 가져오기", "ae-btn--main");
            Btn(br, "취소 (Esc)", CloseImport, "닫기");
        }

        void OpenImport(string file)
        {
            try
            {
                impPath = file;
                impPsd = Path.GetExtension(file).ToLowerInvariant().StartsWith(".ps");
                if (impPsd)
                {
                    var d = Psd.Read(File.ReadAllBytes(file));
                    impW = d.W; impH = d.H;
                    impPx = Psd.Compose(d.Root.Kids, 0, 0, d.W, d.H);
                    impGroups = d.Root.Kids.Count(n => n.Group);
                    impLayers = d.Root.Kids.Count(n => !n.Group);
                    impMode = impGroups > 1 ? 2 : 0;
                }
                else
                {
                    impPx = LoadImage(file, out impW, out impH);
                    impMode = 1;
                }
                if (impTex != null) TexGrave.Kill(impTex);
                impTex = new Texture2D(impW, impH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                var flip = new byte[impPx.Length];
                int row = impW * 4;
                for (int y = 0; y < impH; y++) Buffer.BlockCopy(impPx, y * row, flip, (impH - 1 - y) * row, row);
                impTex.SetPixelData(flip, 0);
                impTex.Apply(false, false);
                impPrev.style.backgroundImage = new StyleBackground(impTex);
                impScale = Mathf.Min(440f / Mathf.Max(1, impW), 260f / Mathf.Max(1, impH), 8f);
                impPrev.style.width = impW * impScale; impPrev.style.height = impH * impScale;
                impTitle.text = $"가져오기 — {Path.GetFileName(file)}  ({impW}×{impH})";
                impModeRow.Clear(); impModeBtns.Clear();
                var names = impPsd ? IMP_PSD : IMP_PNG; var tips = impPsd ? IMP_PSD_TIP : IMP_PNG_TIP;
                for (int i = 0; i < names.Length; i++)
                {
                    int ii = i;
                    impModeBtns.Add(Btn(impModeRow, names[i], () => { impMode = ii; ImpUpdate(); }, tips[i]));
                }
                if (cellW.value <= 0) cellW.SetValueWithoutNotify(W);
                if (cellH.value <= 0) cellH.SetValueWithoutNotify(H);
                RefreshFit();
                impDlg.style.display = DisplayStyle.Flex;
                impDlg.BringToFront();
                ImpUpdate();
            }
            catch (Exception e) { Say("미리보기를 열지 못했어요: " + e.Message); CloseImport(); }
        }

        void CloseImport()
        {
            if (impDlg != null) impDlg.style.display = DisplayStyle.None;
            if (impTex != null) { TexGrave.Kill(impTex); impTex = null; }
            impPx = null;
        }

        /// <summary>고른 방식 · 칸에 맞춰 격자와 ‘무엇이 어떻게 들어오는지’ 를 미리 보여 줌.</summary>
        void ImpUpdate()
        {
            if (impPx == null) return;
            for (int i = 0; i < impModeBtns.Count; i++) impModeBtns[i].EnableInClassList("ae-btn--on", i == impMode);
            bool sheet = !impPsd && impMode >= 1;
            impCellRow.style.display = sheet && impMode == 2 ? DisplayStyle.Flex : DisplayStyle.None;
            impAlignRow.style.display = sheet ? DisplayStyle.Flex : DisplayStyle.None;
            impFitBox.style.display = impPsd && impMode == 3 ? DisplayStyle.None : DisplayStyle.Flex;
            impCols = impRows = 0;
            string lockNote = canvasLock ? "캔버스 잠금 켬(크기 그대로)" : "잠금 끔(넘치면 캔버스를 키움)";
            if (sheet)
            {
                if (impMode == 1) SpriteSheet.Detect(impPx, impW, impH, out impCols, out impRows);
                else { int cw = Mathf.Clamp(cellW.value, 1, impW), ch = Mathf.Clamp(cellH.value, 1, impH); impCols = Math.Max(1, impW / cw); impRows = Math.Max(1, impH / ch); }
                if (impCols * impRows <= 1 && impMode == 1) { impInfo.text = "칸을 찾지 못했어요(컷 사이에 빈 줄이 없음) — ‘칸 크기 → 프레임’ 으로 칸 크기를 적어 주세요."; impGrid.MarkDirtyRepaint(); return; }
                impCw = (double)impW / impCols; impCh = (double)impH / impRows;
                if (impMode == 2) { impCw = Mathf.Clamp(cellW.value, 1, impW); impCh = Mathf.Clamp(cellH.value, 1, impH); }
                int n = 0;
                try { n = SpriteSheet.Split(impPx, impW, impH, impCw, impCh, impCols, impRows, alignMode).Count; } catch { }
                float k = FitScale((int)Math.Ceiling(impCw), (int)Math.Ceiling(impCh));
                impInfo.text = $"{impCols}×{impRows} 칸 · 칸 {impCw:0.#}×{impCh:0.#} → 컷 {n}개(빈 칸 제외)를 지금 그림 뒤에 새 프레임으로 · 정렬 {ALIGN[(int)alignMode]}\n캔버스 {W}×{H}{(k != 1 ? $" · {k * 100:0}% 로 맞춤" : " · 1:1")} · {lockNote}";
            }
            else if (!impPsd)
            {
                float k = FitScale(impW, impH);
                impInfo.text = $"지금 프레임({fi + 1})의 새 레이어로 · 그림 {impW}×{impH} → 캔버스 {W}×{H}{(k != 1 ? $" · {k * 100:0}% 로 맞춤" : " · 1:1")} · {lockNote}";
            }
            else
            {
                string what = impMode == 0 ? $"PSD 전체를 합쳐 지금 프레임({fi + 1})의 새 레이어 하나로"
                    : impMode == 1 ? $"레이어 {impLayers + impGroups}개를 지금 프레임의 새 레이어들로"
                    : impMode == 2 ? $"{(impGroups > 0 ? $"컷 폴더 {impGroups}개" : $"레이어 {impLayers}개")}를 뒤에 새 프레임들로"
                    : $"이 PSD 를 ‘{keyField.value}’ 동작으로 복사해서 열기(이미 있으면 안 함)";
                impInfo.text = what + (impMode == 3 ? "" : $"\n그림 {impW}×{impH} → 캔버스 {W}×{H} · {lockNote}");
            }
            impGrid.MarkDirtyRepaint();
        }

        void DrawImpGrid(MeshGenerationContext ctx)
        {
            if (impCols <= 0 || impRows <= 0 || impPx == null) return;
            var p = ctx.painter2D;
            p.strokeColor = new Color(1f, 0.83f, 0.2f, 0.85f);
            p.lineWidth = 1;
            p.BeginPath();
            float w = impW * impScale, h = impH * impScale;
            for (int i = 1; i < impCols; i++) { float x = (float)(i * impCw * impScale); p.MoveTo(new Vector2(x, 0)); p.LineTo(new Vector2(x, h)); }
            for (int j = 1; j < impRows; j++) { float y = (float)(j * impCh * impScale); p.MoveTo(new Vector2(0, y)); p.LineTo(new Vector2(w, y)); }
            p.Stroke();
        }

        void DoImport()
        {
            string f = impPath;
            bool psd = impPsd; int m = impMode;
            CloseImport();
            if (f == null) return;
            if (psd) ImportPsd(f, m);
            else if (m == 0) ImportImage(f, false);
            else ImportSheet(f, m == 1);
        }

        // 목록에서 뺀 파일 이름들(import 폴더의 숨김 파일 한 줄에 하나) — 파일 자체는 그대로
        static string HiddenFile => Path.Combine(ImportDir, ".목록에서-뺀-파일.txt");

        static HashSet<string> LoadHidden()
        {
            try { if (File.Exists(HiddenFile)) return new HashSet<string>(File.ReadAllLines(HiddenFile).Select(l => l.Trim()).Where(l => l.Length > 0)); } catch { }
            return new HashSet<string>();
        }

        void SaveHidden(HashSet<string> h)
        {
            try { Directory.CreateDirectory(ImportDir); File.WriteAllLines(HiddenFile, h.OrderBy(x => x)); } catch (Exception e) { Say("목록 저장 실패: " + e.Message); }
        }

#if UNITY_EDITOR
        void PickFile()
        {
            var src = UnityEditor.EditorUtility.OpenFilePanel("가져올 그림", "", "png,jpg,jpeg,psd,psb");
            if (string.IsNullOrEmpty(src)) return;
            try { Directory.CreateDirectory(ImportDir); File.Copy(src, Path.Combine(ImportDir, Path.GetFileName(src)), true); Say("import 폴더로 복사했어요: " + Path.GetFileName(src)); }
            catch (Exception e) { Say("복사 실패: " + e.Message); }
            BuildImports();
        }
#endif

        /// <summary>PNG · JPG → 위에서 아래로 RGBA.</summary>
        static byte[] LoadImage(string path, out int w, out int h)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!t.LoadImage(File.ReadAllBytes(path))) throw new Exception("그림을 읽지 못했어요");
                w = t.width; h = t.height;
                var px = t.GetPixels32();
                var o = new byte[w * h * 4];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        var c = px[(h - 1 - y) * w + x];
                        int i = (y * w + x) * 4;
                        o[i] = c.r; o[i + 1] = c.g; o[i + 2] = c.b; o[i + 3] = c.a;
                    }
                return o;
            }
            finally { UnityEngine.Object.Destroy(t); }
        }

        /// <summary>그림(sw×sh) → 캔버스 크기: 아래 가운데 기준. 크면 줄이기가 켜져 있으면 비율 그대로(가장 가까운 픽셀) 줄여 맞춤.</summary>
        byte[] Place(byte[] src, int sw, int sh)
        {
            float k = FitScale(sw, sh);
            int tw = Mathf.Max(1, Mathf.RoundToInt(sw * k)), th = Mathf.Max(1, Mathf.RoundToInt(sh * k));
            int ox = (W - tw) / 2, oy = H - th;
            var o = Blank();
            for (int y = 0; y < th; y++)
            {
                int cy = y + oy; if (cy < 0 || cy >= H) continue;
                int sy = Mathf.Min(sh - 1, (int)(y / k));
                for (int x = 0; x < tw; x++)
                {
                    int cx = x + ox; if (cx < 0 || cx >= W) continue;
                    int sx = Mathf.Min(sw - 1, (int)(x / k));
                    Buffer.BlockCopy(src, (sy * sw + sx) * 4, o, (cy * W + cx) * 4, 4);
                }
            }
            return o;
        }

        static bool IsEmpty(byte[] px) { for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) return false; return true; }

        /// <summary>지금 프레임에 새 레이어(고른 레이어 위)로.</summary>
        void AddAsLayers(List<(string name, byte[] px)> layers)
        {
            if (!Edit() || layers.Count == 0) return;
            SnapStruct();
            int at = rows.Count == 0 ? 0 : ri + 1;
            foreach (var (name, px) in layers)
            {
                rows.Insert(at, new Row { Name = UniqueRowName(name) });
                for (int f = 0; f < frames.Count; f++) frames[f].Cels.Insert(at, f == fi ? CelFrom(px) : null);
                ri = at;
                at++;
            }
            dirty = true;
            RecomposeAll();
        }

        /// <summary>뒤에 새 프레임들로(새 레이어 하나에).</summary>
        void AddAsFrames(string name, List<byte[]> pics)
        {
            if (!Edit() || pics.Count == 0) return;
            SnapStruct();
            int at = rows.Count == 0 ? 0 : ri + 1;
            rows.Insert(at, new Row { Name = name });
            foreach (var fr in frames) fr.Cels.Insert(at, null);
            int dur = frames.Count > 0 ? F.Dur : 6;
            int first = frames.Count;
            foreach (var px in pics)
            {
                var fr = new Frame { Dur = dur };
                for (int r = 0; r < rows.Count; r++) fr.Cels.Add(r == at ? CelFrom(px) : null);
                frames.Add(fr);
            }
            ri = at; fi = first;
            dirty = true;
            RecomposeAll();
        }

        void ImportImage(string path, bool sheet)
        {
            if (sheet) { ImportSheet(path, false); return; }
            try
            {
                var src = LoadImage(path, out int sw, out int sh);
                string nm = Path.GetFileNameWithoutExtension(path);
                bool grew = GrowFor(sw, sh);
                AddAsLayers(new List<(string, byte[])> { (nm, Place(src, sw, sh)) });
                Say($"{Path.GetFileName(path)} → 새 레이어 ‘{nm}’{(grew ? $" · 안 잘리게 캔버스를 {W}×{H} 로 키움" : "")}");
            }
            catch (Exception e) { Say("가져오기 실패: " + e.Message); }
        }

        void CycleAlign() { alignMode = (SpriteSheet.Align)(((int)alignMode + 1) % ALIGN.Length); Refresh(); }

        /// <summary>시트 → 새 프레임들. auto = 칸 수를 스스로 찾아 등분(443.5 같은 칸도 밀림 없이).</summary>
        void ImportSheet(string path, bool auto)
        {
            try
            {
                if (!Edit()) return;
                var src = LoadImage(path, out int sw, out int sh);
                string nm = Path.GetFileNameWithoutExtension(path);
                int cols, rws; double cwD, chD;
                if (auto)
                {
                    SpriteSheet.Detect(src, sw, sh, out cols, out rws);
                    if (cols * rws <= 1) { Say("칸을 찾지 못했어요(컷 사이에 빈 줄이 없음) — ‘칸’ 크기를 적고 ‘칸 크기로 잘라’."); return; }
                    cwD = (double)sw / cols; chD = (double)sh / rws;
                    cellW.SetValueWithoutNotify((int)Math.Round(cwD)); cellH.SetValueWithoutNotify((int)Math.Round(chD));
                }
                else
                {
                    int cw = Mathf.Clamp(cellW.value, 1, sw), ch = Mathf.Clamp(cellH.value, 1, sh);
                    cols = Math.Max(1, sw / cw); rws = Math.Max(1, sh / ch); cwD = cw; chD = ch;
                }
                var cells = SpriteSheet.Split(src, sw, sh, cwD, chD, cols, rws, alignMode);
                if (cells.Count == 0) { Say("잘라 보니 빈 칸뿐이에요 — 칸 크기를 확인해 주세요."); return; }
                // 기준점(바닥 가운데)에서 그림이 뻗은 거리 → 캔버스에 들어가는지
                double left = 0, right = 0, up = 0;
                foreach (var c in cells)
                    if (BBox(c.Px, c.W, c.H, out int l, out int t, out int r, out int b))
                    { left = Math.Max(left, c.Ax - l); right = Math.Max(right, r - c.Ax); up = Math.Max(up, c.Ay - t); }
                int needW = (int)Math.Ceiling(Math.Max(left, right) * 2), needH = (int)Math.Ceiling(up);
                bool grew = GrowFor(needW, needH);
                float k = FitScale((int)Math.Ceiling(cwD), (int)Math.Ceiling(chD));      // 칸 크기 기준(512 칸 → 512 캔버스 = 1:1)
                var pics = cells.Select(c => PlaceAt(c.Px, c.W, c.H, c.Ax, c.Ay, k)).ToList();
                AddAsFrames(nm, pics);
                Say($"{Path.GetFileName(path)} → {cols}×{rws} 칸(칸 {cwD:0.#}×{chD:0.#}) · {pics.Count}컷 · 정렬 {ALIGN[(int)alignMode]}{(grew ? $" · 안 잘리게 캔버스를 {W}×{H} 로 키움(크기 바꾸기는 되돌리기 안 됨)" : "")}{(k != 1 ? $" · {k * 100:0}% 로 맞춤" : "")}{(canvasLock && (needW > W || needH > H) && k >= 1 ? " · 칸 밖으로 나간 부분은 캔버스에서 잘림(잠금을 끄면 캔버스를 키움)" : "")}");
            }
            catch (Exception e) { Say("가져오기 실패: " + e.Message); }
        }

        /// <summary>
        /// 가져올 그림이 캔버스보다 크면(‘크면 줄이기’ 꺼짐) 캔버스를 키운다 — 잘려서 없어지는 픽셀이 없게.
        /// 아래 가운데 기준이라 그려 둔 그림은 발 위치 그대로. 최대 4096 을 넘으면 키울 수 있는 만큼만(나머지는 ‘크면 줄이기’).
        /// </summary>
        bool GrowFor(int needW, int needH)
        {
            if (canvasLock || fitMode == 2 || (needW <= W && needH <= H)) return false;
            int nw = Math.Min(MAX, Math.Max(W, (needW + 7) / 8 * 8)), nh = Math.Min(MAX, Math.Max(H, (needH + 7) / 8 * 8));
            if (nw == W && nh == H) return false;
            KitBackup.Before(path, true);           // 캔버스 키우기는 되돌리기가 지워짐 → 지금 파일을 백업
            Resize(nw, nh);
            return true;
        }

        /// <summary>w×h(칸 또는 그림)를 캔버스에 맞출 배율 — 맞추기 방식대로.</summary>
        float FitScale(int w, int h)
        {
            if (w <= 0 || h <= 0) return 1;
            float k = Mathf.Min((float)W / w, (float)H / h);
            if (fitMode == 2) return k;
            if (fitMode == 1) return k < 1 ? k : 1;
            return 1;
        }

        void ToggleCanvasLock()
        {
            canvasLock = !canvasLock;
            PlayerPrefs.SetInt("mori.editor.canvasLock", canvasLock ? 1 : 0);
            RefreshFit();
            Say(canvasLock ? "캔버스 크기 잠금 — 가져와도 캔버스가 안 바뀌어요." : "캔버스 잠금 풀림 — 넘치는 그림에 맞춰 캔버스를 키울 수 있어요.");
        }

        void RefreshFit()
        {
            if (fitBtn != null) { fitBtn.text = "맞추기: " + FIT[fitMode]; fitBtn.EnableInClassList("ae-btn--on", fitMode != 0); }
            for (int i = 0; i < fitSeg.Count; i++) fitSeg[i].EnableInClassList("ae-btn--on", i == fitMode);
            for (int i = 0; i < alignSeg.Count; i++) alignSeg[i].EnableInClassList("ae-btn--on", i == (int)alignMode);
            foreach (var b in new[] { lockCanvasBtn, lockCanvasBtn2 })
            {
                if (b == null) continue;
                b.text = b == lockCanvasBtn ? (canvasLock ? "캔버스 잠금 켬" : "캔버스 잠금 끔") : (canvasLock ? "잠금 켬" : "잠금 끔");
                b.EnableInClassList("ae-btn--on", canvasLock);
            }
        }

        bool DocEmpty() => frames.All(f => f.Cels.All(c => c == null || c.Img.Empty));

        static bool BBox(byte[] px, int w, int h, out int l, out int t, out int r, out int b)
        {
            l = w; t = h; r = 0; b = 0;
            for (int y = 0; y < h; y++)
            {
                int k = y * w * 4 + 3;
                for (int x = 0; x < w; x++, k += 4)
                {
                    if (px[k] == 0) continue;
                    if (x < l) l = x;
                    if (x + 1 > r) r = x + 1;
                    if (y < t) t = y;
                    b = y + 1;
                }
            }
            return r > l && b > t;
        }

        /// <summary>그림의 바닥 기준점 (ax, ay) 를 캔버스 아래 가운데에 — k 배(가장 가까운 픽셀).</summary>
        byte[] PlaceAt(byte[] src, int sw, int sh, double ax, double ay, float k)
        {
            var o = Blank();
            double cx0 = W / 2.0, cy0 = H;
            int xa = Math.Max(0, (int)Math.Floor(cx0 - ax * k)), xb = Math.Min(W, (int)Math.Ceiling(cx0 + (sw - ax) * k));
            int ya = Math.Max(0, (int)Math.Floor(cy0 - ay * k)), yb = Math.Min(H, (int)Math.Ceiling(cy0 + (sh - ay) * k));
            for (int y = ya; y < yb; y++)
            {
                int sy = (int)Math.Floor((y + 0.5 - cy0) / k + ay);
                if (sy < 0 || sy >= sh) continue;
                for (int x = xa; x < xb; x++)
                {
                    int sx = (int)Math.Floor((x + 0.5 - cx0) / k + ax);
                    if (sx < 0 || sx >= sw) continue;
                    int si = (sy * sw + sx) * 4;
                    if (src[si + 3] == 0) continue;
                    Buffer.BlockCopy(src, si, o, (y * W + x) * 4, 4);
                }
            }
            return o;
        }

        /// <summary>이 레이어의 모든 프레임을 자동 정렬(지금 프레임이 기준).</summary>
        void AlignLayer()
        {
            if (!Edit() || R == null) return;
            if (alignMode == SpriteSheet.Align.None) { Say("정렬 방식을 고르세요 — 가져오기 칸의 ‘정렬:’ 버튼(발밑 · 몸통)."); return; }
            if (R.Locked) { Say("잠긴 레이어예요."); return; }
            var cels = new List<Cel>();
            foreach (var fr in frames) { var c = fr.Cels[ri]; if (c != null && !c.Img.Empty && !cels.Contains(c)) cels.Add(c); }
            if (cels.Count == 0) { Say("이 레이어에 그림이 없어요."); return; }
            int refIdx = CurCel != null && cels.Contains(CurCel) ? cels.IndexOf(CurCel) : 0;
            var imgs = cels.Select(c => c.Img.ToRgba()).ToList();
            var sh = SpriteSheet.Shifts(imgs, W, H, alignMode, refIdx, W / 2.0, H);
            if (xf != null) CommitTransform();
            Push(Capture(null, cels));
            int moved = 0;
            for (int i = 0; i < cels.Count; i++)
            {
                if (sh[i].dx == 0 && sh[i].dy == 0) continue;
                cels[i].Img = Shifted(cels[i].Img, sh[i].dx, sh[i].dy);
                moved++;
            }
            dirty = true;
            RecomposeAll();
            Say($"‘{R.Name}’ {cels.Count}컷 중 {moved}컷을 {ALIGN[(int)alignMode]} 기준으로 맞춤(기준 = 프레임 {fi + 1}) — 마음에 안 들면 Ctrl+Z, 한 컷만 손볼 땐 이동(V).");
        }

        TileImage Shifted(TileImage src, int dx, int dy)
        {
            var ni = new TileImage(W, H);
            for (int i = 0; i < src.Count; i++)
            {
                var t = src.Tiles[i];
                if (t == null) continue;
                src.TileRect(i, out int x0, out int y0, out int tw, out int th);
                ni.Blit(t, tw, th, x0 + dx, y0 + dy);
            }
            return ni;
        }
    }
}
