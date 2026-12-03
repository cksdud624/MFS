#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Kit.Core.Art;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    //SpriteEditor의 가져오기: 그림 파일(PNG · JPG · PSD)을 레이어나 프레임으로 넣는다
    public sealed partial class SpriteEditor
    {
        #region Fields
        //PNG 폴더의 파일 이름을 비교할 때 이름 속 숫자를 채우는 자릿수
        private const int NaturalKeyDigits = 10;
        #endregion

        #region Event Handlers
        private void DrawImpGrid(MeshGenerationContext ctx)
        {
            if (_impCols <= 0 || _impRows <= 0 || _impPx == null) return;
            var p = ctx.painter2D;
            p.strokeColor = new Color(1f, 0.83f, 0.2f, 0.85f);
            p.lineWidth = 1;
            p.BeginPath();
            float w = _impW * _impScale, h = _impH * _impScale;
            for (int i = 1; i < _impCols; i++) { float x = (float)(i * _impCw * _impScale); p.MoveTo(new Vector2(x, 0)); p.LineTo(new Vector2(x, h)); }
            for (int j = 1; j < _impRows; j++) { float y = (float)(j * _impCh * _impScale); p.MoveTo(new Vector2(0, y)); p.LineTo(new Vector2(w, y)); }
            p.Stroke();
        }
        #endregion

        #region Private - List
        /// <summary>가져오기 창(import 폴더의 파일 목록)을 띄우고 목록을 다시 읽는다.</summary>
        private void ShowImportList()
        {
            ShowDlg(_importListDlg);
            BuildImports();
        }

        private void BuildImports()
        {
            _importList.Clear();
            _cellW.SetValueWithoutNotify(_cellW.value > 0 ? _cellW.value : _canvasW);
            if (!Directory.Exists(ImportDir)) { Lbl(_importList, "import 폴더가 아직 없어요 — ‘폴더 열기’ 를 누르면 만들어져요.", "ae-note"); return; }
            var files = Directory.GetFiles(ImportDir).Where(f => { var e = Path.GetExtension(f).ToLowerInvariant(); return e == ".png" || e == ".jpg" || e == ".jpeg" || e == ".psd" || e == ".psb"; }).OrderBy(f => f).ToList();
            var folders = Directory.GetDirectories(ImportDir).Select(d => (path: d, count: PngFiles(d).Count)).Where(d => d.count > 0).OrderBy(d => d.path).ToList();
            if (files.Count == 0 && folders.Count == 0) { Lbl(_importList, "비어 있어요 — PNG · JPG · PSD 나 PNG 가 든 폴더를 넣고 ‘새로 고침’.", "ae-note"); return; }
            var hidden = LoadHidden();
            int nHidden = files.Count(f => hidden.Contains(Path.GetFileName(f))) + folders.Count(d => hidden.Contains(Path.GetFileName(d.path)));
            _hiddenBtn.text = _showHidden ? "뺀 것 숨기기" : $"뺀 것 보기 ({nHidden})";
            _hiddenBtn.EnableInClassList("ae-btn--on", _showHidden);
            _hiddenBtn.SetEnabled(nHidden > 0 || _showHidden);
            if (!_showHidden && nHidden == files.Count + folders.Count) { Lbl(_importList, $"모두 목록에서 뺐어요 — ‘뺀 것 보기 ({nHidden})’ 로 다시 넣을 수 있어요.", "ae-note"); return; }
            foreach (var (dir, count) in folders)
            {
                string dd = dir, dname = Path.GetFileName(dir);
                bool isHidden = hidden.Contains(dname);
                if (isHidden && !_showHidden) continue;
                var box = El(_importList, "ae-imp");
                box.EnableInClassList("ae-imp--hidden", isHidden);
                var head = El(box, "ae-imp-h");
                Lbl(head, $"{dname}/ · PNG {count}장", "ae-imp-n");
                if (isHidden) { Btn(head, "다시 넣기", () => { hidden.Remove(dname); SaveHidden(hidden); BuildImports(); }, "목록에 다시 보이기"); continue; }
                Btn(head, "가져오기", () => ImportPngFolder(dd), $"폴더 안 그림 {count}장을 이름 순서(2 가 10 보다 앞)로 지금 동작 뒤에 새 프레임으로 — 파일 이름 규칙은 안 봐요", "ae-btn--main");
                Btn(head, "✕", () => { hidden.Add(dname); SaveHidden(hidden); BuildImports(); Say($"‘{dname}’ 폴더를 목록에서 뺐어요(파일은 그대로) — ‘뺀 것 보기’ 로 되돌리기"); }, "목록에서 빼기(파일은 지우지 않음)", "ae-imp-x");
            }
            foreach (var f in files)
            {
                string ff = f, fname = Path.GetFileName(f);
                bool isHidden = hidden.Contains(fname);
                if (isHidden && !_showHidden) continue;
                bool psd = Path.GetExtension(f).ToLowerInvariant().StartsWith(".ps");
                var box = El(_importList, "ae-imp");
                box.EnableInClassList("ae-imp--hidden", isHidden);
                var head = El(box, "ae-imp-h");
                Lbl(head, fname, "ae-imp-n");
                if (isHidden) { Btn(head, "다시 넣기", () => { hidden.Remove(fname); SaveHidden(hidden); BuildImports(); }, "목록에 다시 보이기"); continue; }
                Btn(head, "가져오기…", () => OpenImport(ff), psd ? "PSD 가져오기 — 한 장 · 레이어째 · 컷 폴더째 · 새 동작으로" : "그림 가져오기 — 새 레이어 · 칸 자동 · 칸 크기로 잘라 프레임", "ae-btn--main");
                Btn(head, "✕", () => { hidden.Add(fname); SaveHidden(hidden); BuildImports(); Say($"‘{fname}’ 을 목록에서 뺐어요(파일은 그대로) — ‘뺀 것 보기’ 로 되돌리기"); }, "목록에서 빼기(파일은 지우지 않음)", "ae-imp-x");
            }
        }

        /// <summary>폴더 안의 PNG와 JPG를 이름 순으로 돌려준다. 이름 속 숫자는 자릿수를 맞춰 비교해서 2가 10보다 앞에 온다.</summary>
        private static List<string> PngFiles(string dir)
        {
            try
            {
                return Directory.GetFiles(dir)
                    .Where(f => { var e = Path.GetExtension(f).ToLowerInvariant(); return e == ".png" || e == ".jpg" || e == ".jpeg"; })
                    .OrderBy(f => NaturalKey(Path.GetFileNameWithoutExtension(f)), StringComparer.Ordinal).ToList();
            }
            catch { return new List<string>(); }
        }

        //이름 속 숫자를 NaturalKeyDigits 자리로 채운 비교용 이름
        private static string NaturalKey(string s) => Regex.Replace(s.ToLowerInvariant(), @"\d+", m => m.Value.PadLeft(NaturalKeyDigits, '0'));

        private static HashSet<string> LoadHidden()
        {
            try { if (File.Exists(HiddenFile)) return new HashSet<string>(File.ReadAllLines(HiddenFile).Select(l => l.Trim()).Where(l => l.Length > 0)); } catch { }
            return new HashSet<string>();
        }

        private void SaveHidden(HashSet<string> h)
        {
            try { Directory.CreateDirectory(ImportDir); File.WriteAllLines(HiddenFile, h.OrderBy(x => x)); } catch (Exception e) { Say("목록 저장 실패: " + e.Message); }
        }

        private void PickFile()
        {
            var src = UnityEditor.EditorUtility.OpenFilePanel("가져올 그림", "", "png,jpg,jpeg,psd,psb");
            if (string.IsNullOrEmpty(src)) return;
            try { Directory.CreateDirectory(ImportDir); File.Copy(src, Path.Combine(ImportDir, Path.GetFileName(src)), true); Say("import 폴더로 복사했어요: " + Path.GetFileName(src)); }
            catch (Exception e) { Say("복사 실패: " + e.Message); }
            BuildImports();
        }
        #endregion

        #region Private - Dialog
        private void BuildImportDialog()
        {
            _impDlg = El(Root, "ae-dlg");
            _impDlg.style.display = DisplayStyle.None;
            var card = El(_impDlg, "ae-dlg-card");
            _impTitle = Lbl(card, "", "ae-dlg-t");
            _impPrev = El(card, "ae-dlg-prev");
            _impPrev.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
            _impGrid = new VisualElement { pickingMode = PickingMode.Ignore };
            _impGrid.style.position = Position.Absolute;
            _impGrid.style.left = 0; _impGrid.style.top = 0; _impGrid.style.right = 0; _impGrid.style.bottom = 0;
            _impGrid.generateVisualContent += DrawImpGrid;
            _impPrev.Add(_impGrid);
            Lbl(card, "넣는 방식", "ae-k");
            _impModeRow = El(card, "ae-wrap");
            _impOpts = El(card, "ae-col");
            _impCellRow = El(_impOpts, "ae-row");
            Lbl(_impCellRow, "칸 크기", "ae-k");
            _cellW = Int(_impCellRow, 64); Lbl(_impCellRow, "×", "ae-k"); _cellH = Int(_impCellRow, 64);
            _cellW.RegisterValueChangedCallback(_ => ImpUpdate());
            _cellH.RegisterValueChangedCallback(_ => ImpUpdate());
            _impFitBox = El(_impOpts, "ae-col");
            Lbl(_impFitBox, "캔버스에 맞추기", "ae-k");
            var fr = El(_impFitBox, "ae-wrap");
            string[] fitTip = { "1:1 그대로(넘치면 잘림 — 잠금을 끄면 캔버스를 키움)", "칸 · 그림이 캔버스보다 크면 비율대로 줄임, 작으면 그대로", "캔버스에 꽉 차게 늘리거나 줄임" };
            for (int i = 0; i < FitNames.Length; i++)
            {
                int ii = i;
                _fitSeg.Add(Btn(fr, FitNames[i], () => { _fitMode = ii; PlayerPrefs.SetInt("mori.editor.fitMode", _fitMode); RefreshFit(); ImpUpdate(); }, fitTip[i]));
            }
            _lockCanvasBtn = Btn(fr, "캔버스 잠금", () => { ToggleCanvasLock(); ImpUpdate(); }, "켜면 가져오기가 캔버스 크기를 바꾸지 않아요(기본). 끄면 넘치는 그림에 맞춰 캔버스를 키워 안 잘리게.");
            _impAlignRow = El(_impOpts, "ae-col");
            Lbl(_impAlignRow, "컷 정렬", "ae-k");
            var ar = El(_impAlignRow, "ae-wrap");
            string[] alTip = { "칸 그대로", "발을 아래 가운데에 맞춤", "컷끼리 몸통을 겹쳐 가로만 맞춤(위아래 움직임은 살림)" };
            for (int i = 0; i < AlignNames.Length; i++)
            {
                int ii = i;
                _alignSeg.Add(Btn(ar, AlignNames[i], () => { _alignMode = (SpriteSheet.Align)ii; Refresh(); ImpUpdate(); }, alTip[i]));
            }
            _impInfo = Lbl(card, "", "ae-dlg-info");
            var br = El(card, "ae-wrap");
            Btn(br, "가져오기", DoImport, "고른 방식으로 가져오기", "ae-btn--main");
            Btn(br, "취소 (Esc)", CloseImport, "닫기");
        }

        private void OpenImport(string file)
        {
            try
            {
                _impPath = file;
                _impPsd = Path.GetExtension(file).ToLowerInvariant().StartsWith(".ps");
                if (_impPsd)
                {
                    var d = Psd.Read(File.ReadAllBytes(file));
                    _impW = d.W; _impH = d.H;
                    _impPx = Psd.Compose(d.Root.Kids, 0, 0, d.W, d.H);
                    _impGroups = d.Root.Kids.Count(n => n.Group);
                    _impLayers = d.Root.Kids.Count(n => !n.Group);
                    _impMode = _impGroups > 1 ? 2 : 0;
                }
                else
                {
                    _impPx = LoadImage(file, out _impW, out _impH);
                    _impMode = 1;
                }
                if (_impTex != null) TexGrave.Kill(_impTex);
                _impTex = new Texture2D(_impW, _impH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                var flip = new byte[_impPx.Length];
                int row = _impW * 4;
                for (int y = 0; y < _impH; y++) Buffer.BlockCopy(_impPx, y * row, flip, (_impH - 1 - y) * row, row);
                _impTex.SetPixelData(flip, 0);
                _impTex.Apply(false, false);
                _impPrev.style.backgroundImage = new StyleBackground(_impTex);
                _impScale = Mathf.Min(440f / Mathf.Max(1, _impW), 260f / Mathf.Max(1, _impH), 8f);
                _impPrev.style.width = _impW * _impScale; _impPrev.style.height = _impH * _impScale;
                _impTitle.text = $"가져오기 — {Path.GetFileName(file)}  ({_impW}×{_impH})";
                _impModeRow.Clear(); _impModeBtns.Clear();
                var names = _impPsd ? ImpPsd : ImpPng; var tips = _impPsd ? ImpPsdTip : ImpPngTip;
                for (int i = 0; i < names.Length; i++)
                {
                    int ii = i;
                    _impModeBtns.Add(Btn(_impModeRow, names[i], () => { _impMode = ii; ImpUpdate(); }, tips[i]));
                }
                if (_cellW.value <= 0) _cellW.SetValueWithoutNotify(_canvasW);
                if (_cellH.value <= 0) _cellH.SetValueWithoutNotify(_canvasH);
                RefreshFit();
                _impDlg.style.display = DisplayStyle.Flex;
                _impDlg.BringToFront();
                ImpUpdate();
            }
            catch (Exception e) { Say("미리보기를 열지 못했어요: " + e.Message); CloseImport(); }
        }

        private void CloseImport()
        {
            if (_impDlg != null) _impDlg.style.display = DisplayStyle.None;
            if (_impTex != null) { TexGrave.Kill(_impTex); _impTex = null; }
            _impPx = null;
        }

        /// <summary>고른 방식 · 칸에 맞춰 격자와 ‘무엇이 어떻게 들어오는지’ 를 미리 보여 줌.</summary>
        private void ImpUpdate()
        {
            if (_impPx == null) return;
            for (int i = 0; i < _impModeBtns.Count; i++) _impModeBtns[i].EnableInClassList("ae-btn--on", i == _impMode);
            bool sheet = !_impPsd && _impMode >= 1;
            _impCellRow.style.display = sheet && _impMode == 2 ? DisplayStyle.Flex : DisplayStyle.None;
            _impAlignRow.style.display = sheet ? DisplayStyle.Flex : DisplayStyle.None;
            _impFitBox.style.display = _impPsd && _impMode == 3 ? DisplayStyle.None : DisplayStyle.Flex;
            _impCols = _impRows = 0;
            string lockNote = _canvasLock ? "캔버스 잠금 켬(크기 그대로)" : "잠금 끔(넘치면 캔버스를 키움)";
            if (sheet)
            {
                if (_impMode == 1) SpriteSheet.Detect(_impPx, _impW, _impH, out _impCols, out _impRows);
                else { int cw = Mathf.Clamp(_cellW.value, 1, _impW), ch = Mathf.Clamp(_cellH.value, 1, _impH); _impCols = Math.Max(1, _impW / cw); _impRows = Math.Max(1, _impH / ch); }
                if (_impCols * _impRows <= 1 && _impMode == 1) { _impInfo.text = "칸을 찾지 못했어요(컷 사이에 빈 줄이 없음) — ‘칸 크기 → 프레임’ 으로 칸 크기를 적어 주세요."; _impGrid.MarkDirtyRepaint(); return; }
                _impCw = (double)_impW / _impCols; _impCh = (double)_impH / _impRows;
                if (_impMode == 2) { _impCw = Mathf.Clamp(_cellW.value, 1, _impW); _impCh = Mathf.Clamp(_cellH.value, 1, _impH); }
                int n = 0;
                try { n = SpriteSheet.Split(_impPx, _impW, _impH, _impCw, _impCh, _impCols, _impRows, _alignMode).Count; } catch { }
                float k = FitScale((int)Math.Ceiling(_impCw), (int)Math.Ceiling(_impCh));
                _impInfo.text = $"{_impCols}×{_impRows} 칸 · 칸 {_impCw:0.#}×{_impCh:0.#} → 컷 {n}개(빈 칸 제외)를 지금 그림 뒤에 새 프레임으로 · 정렬 {AlignNames[(int)_alignMode]}\n캔버스 {_canvasW}×{_canvasH}{(k != 1 ? $" · {k * 100:0}% 로 맞춤" : " · 1:1")} · {lockNote}";
            }
            else if (!_impPsd)
            {
                float k = FitScale(_impW, _impH);
                _impInfo.text = $"지금 프레임({_frameIndex + 1})의 새 레이어로 · 그림 {_impW}×{_impH} → 캔버스 {_canvasW}×{_canvasH}{(k != 1 ? $" · {k * 100:0}% 로 맞춤" : " · 1:1")} · {lockNote}";
            }
            else
            {
                string what = _impMode == 0 ? $"PSD 전체를 합쳐 지금 프레임({_frameIndex + 1})의 새 레이어 하나로"
                    : _impMode == 1 ? $"레이어 {_impLayers + _impGroups}개를 지금 프레임의 새 레이어들로"
                    : _impMode == 2 ? $"{(_impGroups > 0 ? $"컷 폴더 {_impGroups}개" : $"레이어 {_impLayers}개")}를 뒤에 새 프레임들로"
                    : $"이 PSD 를 ‘{_keyField.value}’ 동작으로 복사해서 열기(이미 있으면 안 함)";
                _impInfo.text = what + (_impMode == 3 ? "" : $"\n그림 {_impW}×{_impH} → 캔버스 {_canvasW}×{_canvasH} · {lockNote}");
            }
            _impGrid.MarkDirtyRepaint();
        }

        private void DoImport()
        {
            string f = _impPath;
            bool psd = _impPsd; int m = _impMode;
            CloseImport();
            if (f == null) return;
            if (psd) ImportPsd(f, m);
            else if (m == 0) ImportImage(f, false);
            else ImportSheet(f, m == 1);
        }

        private void CycleAlign() { _alignMode = (SpriteSheet.Align)(((int)_alignMode + 1) % AlignNames.Length); Refresh(); }

        private void RefreshFit()
        {
            if (_fitBtn != null) { _fitBtn.text = "맞추기: " + FitNames[_fitMode]; _fitBtn.EnableInClassList("ae-btn--on", _fitMode != 0); }
            for (int i = 0; i < _fitSeg.Count; i++) _fitSeg[i].EnableInClassList("ae-btn--on", i == _fitMode);
            for (int i = 0; i < _alignSeg.Count; i++) _alignSeg[i].EnableInClassList("ae-btn--on", i == (int)_alignMode);
            foreach (var b in new[] { _lockCanvasBtn, _lockCanvasBtn2 })
            {
                if (b == null) continue;
                b.text = b == _lockCanvasBtn ? (_canvasLock ? "캔버스 잠금 켬" : "캔버스 잠금 끔") : (_canvasLock ? "잠금 켬" : "잠금 끔");
                b.EnableInClassList("ae-btn--on", _canvasLock);
            }
        }
        #endregion

        #region Private - Import
        /// <summary>PNG · JPG → 위에서 아래로 RGBA.</summary>
        private static byte[] LoadImage(string path, out int w, out int h)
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
        private byte[] Place(byte[] src, int sw, int sh)
        {
            float k = FitScale(sw, sh);
            int tw = Mathf.Max(1, Mathf.RoundToInt(sw * k)), th = Mathf.Max(1, Mathf.RoundToInt(sh * k));
            int ox = (_canvasW - tw) / 2, oy = _canvasH - th;
            var o = Blank();
            for (int y = 0; y < th; y++)
            {
                int cy = y + oy; if (cy < 0 || cy >= _canvasH) continue;
                int sy = Mathf.Min(sh - 1, (int)(y / k));
                for (int x = 0; x < tw; x++)
                {
                    int cx = x + ox; if (cx < 0 || cx >= _canvasW) continue;
                    int sx = Mathf.Min(sw - 1, (int)(x / k));
                    Buffer.BlockCopy(src, (sy * sw + sx) * 4, o, (cy * _canvasW + cx) * 4, 4);
                }
            }
            return o;
        }

        private static bool IsEmpty(byte[] px) { for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) return false; return true; }

        /// <summary>지금 프레임에 새 레이어(고른 레이어 위)로.</summary>
        private void AddAsLayers(List<(string name, byte[] px)> layers)
        {
            if (!CanEdit() || layers.Count == 0) return;
            SnapStruct();
            int at = _rows.Count == 0 ? 0 : _rowIndex + 1;
            foreach (var (name, px) in layers)
            {
                _rows.Insert(at, new Row { Name = UniqueRowName(name) });
                for (int f = 0; f < _frames.Count; f++) _frames[f].Cels.Insert(at, f == _frameIndex ? CelFrom(px) : null);
                _rowIndex = at;
                at++;
            }
            _dirty = true;
            RecomposeAll();
        }

        /// <summary>뒤에 새 프레임들로(새 레이어 하나에).</summary>
        private void AddAsFrames(string name, List<byte[]> pics)
        {
            if (!CanEdit() || pics.Count == 0) return;
            SnapStruct();
            int at = _rows.Count == 0 ? 0 : _rowIndex + 1;
            _rows.Insert(at, new Row { Name = name });
            foreach (var fr in _frames) fr.Cels.Insert(at, null);
            int dur = _frames.Count > 0 ? CurFrame.Dur : 6;
            int first = _frames.Count;
            foreach (var px in pics)
            {
                var fr = new Frame { Dur = dur };
                for (int r = 0; r < _rows.Count; r++) fr.Cels.Add(r == at ? CelFrom(px) : null);
                _frames.Add(fr);
            }
            _rowIndex = at; _frameIndex = first;
            _dirty = true;
            RecomposeAll();
        }

        private void ImportImage(string path, bool sheet)
        {
            if (sheet) { ImportSheet(path, false); return; }
            try
            {
                var src = LoadImage(path, out int sw, out int sh);
                string nm = Path.GetFileNameWithoutExtension(path);
                bool grew = GrowFor(sw, sh);
                AddAsLayers(new List<(string, byte[])> { (nm, Place(src, sw, sh)) });
                Say($"{Path.GetFileName(path)} → 새 레이어 ‘{nm}’{(grew ? $" · 안 잘리게 캔버스를 {_canvasW}×{_canvasH} 로 키움" : "")}");
            }
            catch (Exception e) { Say("가져오기 실패: " + e.Message); }
        }

        /// <summary>PNG 폴더를 지금 동작 뒤에 새 프레임들로 넣는다. 한 장이 한 프레임이고 아래 가운데 기준이다. 캔버스 잠금을 껐으면 가장 큰 그림에 맞춰 캔버스를 키운다.</summary>
        private void ImportPngFolder(string dir)
        {
            try
            {
                if (!CanEdit()) return;
                var files = PngFiles(dir);
                string nm = Path.GetFileName(dir);
                if (files.Count == 0) { Say($"‘{nm}’ 폴더에 PNG · JPG 가 없어요."); return; }
                var imgs = new List<(byte[] px, int w, int h)>();
                foreach (var f in files) { var px = LoadImage(f, out int w, out int h); imgs.Add((px, w, h)); }
                int maxW = imgs.Max(i => i.w), maxH = imgs.Max(i => i.h);
                bool grew = GrowFor(maxW, maxH);
                bool cut = FitScale(maxW, maxH) >= 1 && (maxW > _canvasW || maxH > _canvasH);
                int first = _frames.Count + 1;
                AddAsFrames(UniqueRowName(nm), imgs.Select(i => Place(i.px, i.w, i.h)).ToList());
                Say($"‘{nm}’ PNG {files.Count}장 → 프레임 {first}~{_frames.Count}(레이어 ‘{CurRow?.Name}’){(grew ? $" · 안 잘리게 캔버스를 {_canvasW}×{_canvasH} 로 키움(크기 바꾸기는 되돌리기 안 됨)" : "")}{(cut ? " · 캔버스 밖으로 나간 부분은 잘림(잠금을 끄면 캔버스를 키움)" : "")}");
            }
            catch (Exception e) { Say("가져오기 실패: " + e.Message); }
        }

        /// <summary>시트 → 새 프레임들. auto = 칸 수를 스스로 찾아 등분(443.5 같은 칸도 밀림 없이).</summary>
        private void ImportSheet(string path, bool auto)
        {
            try
            {
                if (!CanEdit()) return;
                var src = LoadImage(path, out int sw, out int sh);
                string nm = Path.GetFileNameWithoutExtension(path);
                int cols, rws; double cwD, chD;
                if (auto)
                {
                    SpriteSheet.Detect(src, sw, sh, out cols, out rws);
                    if (cols * rws <= 1) { Say("칸을 찾지 못했어요(컷 사이에 빈 줄이 없음) — ‘칸’ 크기를 적고 ‘칸 크기로 잘라’."); return; }
                    cwD = (double)sw / cols; chD = (double)sh / rws;
                    _cellW.SetValueWithoutNotify((int)Math.Round(cwD)); _cellH.SetValueWithoutNotify((int)Math.Round(chD));
                }
                else
                {
                    int cw = Mathf.Clamp(_cellW.value, 1, sw), ch = Mathf.Clamp(_cellH.value, 1, sh);
                    cols = Math.Max(1, sw / cw); rws = Math.Max(1, sh / ch); cwD = cw; chD = ch;
                }
                var cells = SpriteSheet.Split(src, sw, sh, cwD, chD, cols, rws, _alignMode);
                if (cells.Count == 0) { Say("잘라 보니 빈 칸뿐이에요 — 칸 크기를 확인해 주세요."); return; }
                //기준점(바닥 가운데)에서 그림이 뻗은 거리 → 캔버스에 들어가는지
                double left = 0, right = 0, up = 0;
                foreach (var c in cells)
                    if (BBox(c.Px, c.W, c.H, out int l, out int t, out int r, out int b))
                    { left = Math.Max(left, c.Ax - l); right = Math.Max(right, r - c.Ax); up = Math.Max(up, c.Ay - t); }
                int needW = (int)Math.Ceiling(Math.Max(left, right) * 2), needH = (int)Math.Ceiling(up);
                bool grew = GrowFor(needW, needH);
                float k = FitScale((int)Math.Ceiling(cwD), (int)Math.Ceiling(chD));      //칸 크기 기준(512 칸 → 512 캔버스 = 1:1)
                var pics = cells.Select(c => PlaceAt(c.Px, c.W, c.H, c.Ax, c.Ay, k)).ToList();
                AddAsFrames(nm, pics);
                Say($"{Path.GetFileName(path)} → {cols}×{rws} 칸(칸 {cwD:0.#}×{chD:0.#}) · {pics.Count}컷 · 정렬 {AlignNames[(int)_alignMode]}{(grew ? $" · 안 잘리게 캔버스를 {_canvasW}×{_canvasH} 로 키움(크기 바꾸기는 되돌리기 안 됨)" : "")}{(k != 1 ? $" · {k * 100:0}% 로 맞춤" : "")}{(_canvasLock && (needW > _canvasW || needH > _canvasH) && k >= 1 ? " · 칸 밖으로 나간 부분은 캔버스에서 잘림(잠금을 끄면 캔버스를 키움)" : "")}");
            }
            catch (Exception e) { Say("가져오기 실패: " + e.Message); }
        }

        /// <summary>mode 0 한 장 → 레이어 · 1 레이어째 · 2 프레임째 · 3 새 상태로 열기.</summary>
        private void ImportPsd(string path, int mode)
        {
            try
            {
                if (mode == 3)
                {
                    string k = _keyField.value.Trim().ToLowerInvariant();
                    string fk = ArtLib.Tokens(Path.GetFileNameWithoutExtension(path)).FirstOrDefault()?.ToLowerInvariant();
                    if (States.Contains(fk)) k = fk;
                    if (string.IsNullOrEmpty(k)) { Say("위 ‘파일’ 이름 칸에 상태 이름을 적어 주세요."); return; }
                    if (ArtLib.Files().Any(f => f.key == k)) { Say($"{k} 는 이미 있어요 — 다른 이름을 적거나 지금 그림에 합쳐 주세요."); return; }
                    if (_dirty) Save();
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

        /// <summary>
        /// 가져올 그림이 캔버스보다 크면(‘크면 줄이기’ 꺼짐) 캔버스를 키운다 — 잘려서 없어지는 픽셀이 없게.
        /// 아래 가운데 기준이라 그려 둔 그림은 발 위치 그대로. 최대 4096 을 넘으면 키울 수 있는 만큼만(나머지는 ‘크면 줄이기’).
        /// </summary>
        private bool GrowFor(int needW, int needH)
        {
            if (_canvasLock || _fitMode == 2 || (needW <= _canvasW && needH <= _canvasH)) return false;
            int nw = Math.Min(CanvasMax, Math.Max(_canvasW, (needW + 7) / 8 * 8)), nh = Math.Min(CanvasMax, Math.Max(_canvasH, (needH + 7) / 8 * 8));
            if (nw == _canvasW && nh == _canvasH) return false;
            KitBackup.Before(_path, true);           //캔버스 키우기는 되돌리기가 지워짐 → 지금 파일을 백업
            Resize(nw, nh);
            return true;
        }

        /// <summary>w×h(칸 또는 그림)를 캔버스에 맞출 배율 — 맞추기 방식대로.</summary>
        private float FitScale(int w, int h)
        {
            if (w <= 0 || h <= 0) return 1;
            float k = Mathf.Min((float)_canvasW / w, (float)_canvasH / h);
            if (_fitMode == 2) return k;
            if (_fitMode == 1) return k < 1 ? k : 1;
            return 1;
        }

        private bool DocEmpty() => _frames.All(f => f.Cels.All(c => c == null || c.Img.Empty));

        private static bool BBox(byte[] px, int w, int h, out int l, out int t, out int r, out int b)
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
        private byte[] PlaceAt(byte[] src, int sw, int sh, double ax, double ay, float k)
        {
            var o = Blank();
            double cx0 = _canvasW / 2.0, cy0 = _canvasH;
            int xa = Math.Max(0, (int)Math.Floor(cx0 - ax * k)), xb = Math.Min(_canvasW, (int)Math.Ceiling(cx0 + (sw - ax) * k));
            int ya = Math.Max(0, (int)Math.Floor(cy0 - ay * k)), yb = Math.Min(_canvasH, (int)Math.Ceiling(cy0 + (sh - ay) * k));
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
                    Buffer.BlockCopy(src, si, o, (y * _canvasW + x) * 4, 4);
                }
            }
            return o;
        }
        #endregion

        #region Private - Align
        /// <summary>이 레이어의 모든 프레임을 자동 정렬(지금 프레임이 기준).</summary>
        private void AlignLayer()
        {
            if (!CanEdit() || CurRow == null) return;
            if (_alignMode == SpriteSheet.Align.None) { Say("정렬 방식을 고르세요 — 가져오기 칸의 ‘정렬:’ 버튼(발밑 · 몸통)."); return; }
            if (CurRow.Locked) { Say("잠긴 레이어예요."); return; }
            var cels = new List<Cel>();
            foreach (var fr in _frames) { var c = fr.Cels[_rowIndex]; if (c != null && !c.Img.Empty && !cels.Contains(c)) cels.Add(c); }
            if (cels.Count == 0) { Say("이 레이어에 그림이 없어요."); return; }
            int refIdx = CurCel != null && cels.Contains(CurCel) ? cels.IndexOf(CurCel) : 0;
            var imgs = cels.Select(c => c.Img.ToRgba()).ToList();
            var sh = SpriteSheet.Shifts(imgs, _canvasW, _canvasH, _alignMode, refIdx, _canvasW / 2.0, _canvasH);
            if (_transform != null) CommitTransform();
            PushUndo(Capture(null, cels));
            int moved = 0;
            for (int i = 0; i < cels.Count; i++)
            {
                if (sh[i].dx == 0 && sh[i].dy == 0) continue;
                cels[i].Img = Shifted(cels[i].Img, sh[i].dx, sh[i].dy);
                moved++;
            }
            _dirty = true;
            RecomposeAll();
            Say($"‘{CurRow.Name}’ {cels.Count}컷 중 {moved}컷을 {AlignNames[(int)_alignMode]} 기준으로 맞춤(기준 = 프레임 {_frameIndex + 1}) — 마음에 안 들면 Ctrl+Z, 한 컷만 손볼 땐 이동(V).");
        }

        private TileImage Shifted(TileImage src, int dx, int dy)
        {
            var ni = new TileImage(_canvasW, _canvasH);
            for (int i = 0; i < src.Count; i++)
            {
                var t = src.Tiles[i];
                if (t == null) continue;
                src.TileRect(i, out int x0, out int y0, out int tw, out int th);
                ni.Blit(t, tw, th, x0 + dx, y0 + dy);
            }
            return ni;
        }
        #endregion
    }
}
#endif
