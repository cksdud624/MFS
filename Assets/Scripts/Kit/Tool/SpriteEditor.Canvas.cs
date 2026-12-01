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
    //SpriteEditor의 캔버스: 그림 설정 창, 크기, 기준점, 발밑 선
    public sealed partial class SpriteEditor
    {
        #region Private - Dialog
        /// <summary>그림 설정 창(캔버스 ▸ 그림 설정)을 만든다. 캔버스 크기 · 발밑 선 · 기준점.</summary>
        private void BuildCanvasDialog()
        {
            _canvasDlg = Dlg("그림 설정 — 캔버스 · 발밑 선 · 기준점", 620, out var card);
            Sec(card, "캔버스", "캔버스만 = 그림 크기 그대로 판만 넓히거나 자름(아래 가운데 = 발 기준) · 그림째 = 그림도 같이 늘이거나 줄임");
            var cs = El(card, "ae-row");
            _rwField = Int(cs, 64); Lbl(cs, "×", "ae-k"); _rhField = Int(cs, 64);
            _lockCanvasBtn2 = Btn(cs, "잠금", ToggleCanvasLock, "캔버스 크기 잠금 켜기 · 끄기");
            var cs2 = El(card, "ae-wrap");
            Btn(cs2, "캔버스만 바꾸기", () => { if (CanvasLocked()) return; int w = _rwField.value, h = _rhField.value; AskCanvas($"캔버스만 {_canvasW}×{_canvasH} → {w}×{h}", () => Resize(w, h)); },
                "그림은 그대로 두고 판 크기만(넓히면 빈칸 · 줄이면 잘림) — 아래 가운데(발) 기준 · 잠금을 끈 뒤");
            Btn(cs2, "그림째 늘이기 · 줄이기", () => { if (CanvasLocked()) return; int w = _rwField.value, h = _rhField.value; AskCanvas($"그림째 {_canvasW}×{_canvasH} → {w}×{h}", () => ScaleCanvas(w, h)); },
                "그림을 새 크기에 맞게 같이 늘이거나 줄임(도트 그대로 — 가장 가까운 점) · 잠금을 끈 뒤");
            Btn(cs2, "½", () => { if (CanvasLocked()) return; int w = Math.Max(1, _canvasW / 2), h = Math.Max(1, _canvasH / 2); AskCanvas($"그림째 {_canvasW}×{_canvasH} → {w}×{h}", () => ScaleCanvas(w, h)); }, "그림째 반으로(예: 256 → 128)");
            Btn(cs2, "¼", () => { if (CanvasLocked()) return; int w = Math.Max(1, _canvasW / 4), h = Math.Max(1, _canvasH / 4); AskCanvas($"그림째 {_canvasW}×{_canvasH} → {w}×{h}", () => ScaleCanvas(w, h)); }, "그림째 4분의 1로(예: 256 → 64)");
            Btn(cs2, "×2", () => { if (CanvasLocked()) return; int w = _canvasW * 2, h = _canvasH * 2; AskCanvas($"그림째 {_canvasW}×{_canvasH} → {w}×{h}", () => ScaleCanvas(w, h)); }, "그림째 두 배로");

            Sec(card, "발밑 선", "발이 닿는 바닥 줄(캔버스 맨 아래에서 px). 그 아래 = 바닥을 뚫고 나가는 자리(참격 등) — 결투 · MFS 내보내기도 이 선을 바닥에 맞춤");
            var fr = El(card, "ae-row");
            Lbl(fr, "아래에서", "ae-k");
            _footField = Int(fr, 0);
            _footField.tooltip = "0 = 캔버스 맨 아래가 바닥(예전과 같음)";
            _footField.RegisterValueChangedCallback(e => SetFoot(e.newValue));
            Lbl(fr, "px", "ae-k");
            var fr2 = El(card, "ae-wrap");
            Btn(fr2, "아래로 +16", () => ExtendDownAsk(16), "캔버스를 아래로만 16px 늘리고 발밑 선도 16 올림 — 캐릭터는 제자리, 밑에 빈 공간");
            Btn(fr2, "아래로 +32", () => ExtendDownAsk(32), "캔버스를 아래로만 32px 늘리고 발밑 선도 32 올림");
            Btn(fr2, "캐릭터 전체에 맞추기", ApplyFootAll, "같은 캐릭터(hero- 또는 foe-)의 모든 그림 파일을 이 발밑 선으로(파일 이름만 바뀜 — 상태가 바뀔 때 발이 흔들리지 않게)");
            //캔버스 기준점: 발밑(캐릭터 — 기본) · 가운데(이펙트용 — 폭발 · 참격 · 섬광처럼 한 점에서 퍼지는 그림)
            Sec(card, "캔버스 기준", "이 그림의 기준점. 발밑 = 캐릭터(캔버스 아래 가운데 · 발밑 선) · 가운데 = 이펙트용(캔버스 정가운데). 이펙트 카드에 넣으면 기준이 자동으로 맞춰지고, MFS 내보내기 피벗도 같아요.");
            var pv = El(card, "ae-wrap");
            _pivotBtn = Btn(pv, "기준: 발밑(캐릭터)", TogglePivot, "누를 때마다 발밑(캐릭터) ↔ 가운데(이펙트용) — 파일 이름에 ‘가운데’ 로 저장");
        }
        #endregion

        #region Private - Size
        /// <summary>되돌릴 수 없는 캔버스 작업: 한 번 묻고, 하기 직전 지금 파일을 백업(프로젝트 밖)에 남김.</summary>
        private void AskCanvas(string what, Action go)
        {
            Dialog.Confirm("캔버스 크기 바꾸기", what + "\n되돌리기(Ctrl+Z)가 안 되는 작업이에요. 하기 직전에 지금 저장된 파일을 백업 폴더에 남겨 둘게요.", "바꾸기", true, () =>
            {
                if (_dirty) Save();                      //지금 그린 것까지 저장한 뒤
                KitBackup.Before(_path, true);           //그 파일을 백업
                go();
            });
        }

        private bool CanvasLocked()
        {
            if (!_canvasLock) return false;
            Say("캔버스 크기가 잠겨 있어요 — ‘잠금’ 을 끄고 바꿔 주세요.");
            return true;
        }

        private void ToggleCanvasLock()
        {
            _canvasLock = !_canvasLock;
            PlayerPrefs.SetInt("mori.editor.canvasLock", _canvasLock ? 1 : 0);
            RefreshFit();
            Say(_canvasLock ? "캔버스 크기 잠금 — 가져와도 캔버스가 안 바뀌어요." : "캔버스 잠금 풀림 — 넘치는 그림에 맞춰 캔버스를 키울 수 있어요.");
        }

        /// <summary>그림째 크기 바꾸기: 모든 프레임 · 레이어를 새 크기로 늘이거나 줄임(가장 가까운 점 — 도트가 번지지 않음).</summary>
        private void ScaleCanvas(int nw, int nh)
        {
            if (!CanEdit()) return;
            nw = Mathf.Clamp(nw, 1, CanvasMax); nh = Mathf.Clamp(nh, 1, CanvasMax);
            if (nw == _canvasW && nh == _canvasH) return;
            var done = new HashSet<Cel>();
            foreach (var fr in _frames)
                foreach (var c in fr.Cels)
                {
                    if (c == null || !done.Add(c)) continue;
                    var src = c.Img.ToRgba();
                    var dst = new byte[nw * nh * 4];
                    for (int y = 0; y < nh; y++)
                    {
                        int sy = Math.Min(_canvasH - 1, (int)((y + 0.5) * _canvasH / nh));
                        for (int x = 0; x < nw; x++)
                        {
                            int sx = Math.Min(_canvasW - 1, (int)((x + 0.5) * _canvasW / nw));
                            Buffer.BlockCopy(src, (sy * _canvasW + sx) * 4, dst, (y * nw + x) * 4, 4);
                        }
                    }
                    c.Img = TileImage.FromRgba(dst, nw, nh);
                }
            if (_transform != null) CommitTransform();
            int ow = _canvasW, oh = _canvasH;
            _foot = Mathf.Clamp(Mathf.RoundToInt(_foot * nh / (float)Mathf.Max(1, _canvasH)), 0, nh - 1);
            _footField?.SetValueWithoutNotify(_foot);
            _canvasW = nw; _canvasH = nh;
            _rwField.SetValueWithoutNotify(_canvasW); _rhField.SetValueWithoutNotify(_canvasH);
            _poly = null; SetSel(null);
            _undo.Clear(); _redo.Clear();
            _dirty = true;
            FitZoom();
            RecomposeAll();
            Say($"그림째 {ow}×{oh} → {_canvasW}×{_canvasH} — 되돌릴 수 없어요(저장 전이면 파일을 다시 열면 원래대로).");
        }

        private void Resize(int nw, int nh)
        {
            if (!CanEdit()) return;
            nw = Mathf.Clamp(nw, 4, CanvasMax); nh = Mathf.Clamp(nh, 4, CanvasMax);
            if (nw == _canvasW && nh == _canvasH) return;
            int dx = (nw - _canvasW) / 2, dy = nh - _canvasH;           //아래 가운데 기준(발 위치 유지)
            var done = new HashSet<Cel>();
            foreach (var fr in _frames)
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
            if (_transform != null) CommitTransform();
            _canvasW = nw; _canvasH = nh;
            _foot = Mathf.Clamp(_foot, 0, _canvasH - 1); _footField?.SetValueWithoutNotify(_foot);
            _poly = null; SetSel(null);
            _undo.Clear(); _redo.Clear();          //크기가 바뀐 그림은 되돌릴 수 없음
            _dirty = true;
            FitZoom();
            RecomposeAll();
            Say($"캔버스 {_canvasW}×{_canvasH} — 크기 바꾸기는 되돌릴 수 없어요(저장 전이면 파일을 다시 열면 원래대로).");
        }
        #endregion

        #region Private - Pivot
        private void TogglePivot()
        {
            if (_readOnly) { Say("시트식 파일은 보기만 해요."); return; }
            _centerPivot = !_centerPivot;
            _dirty = true;
            PaintPivot();
            _overlay.MarkDirtyRepaint();
            PushLive();
            Say(_centerPivot ? "캔버스 기준 = 가운데(이펙트용) — 캔버스 정가운데가 기준점이에요(십자선)." : "캔버스 기준 = 발밑(캐릭터) — 캔버스 아래 가운데 · 발밑 선이 기준점이에요.");
        }

        private void PaintPivot()
        {
            if (_pivotBtn == null) return;
            _pivotBtn.text = _centerPivot ? "기준: 가운데(이펙트용)" : "기준: 발밑(캐릭터)";
            _pivotBtn.EnableInClassList("ae-btn--on", _centerPivot);
        }
        #endregion

        #region Private - Foot
        private void SetFoot(int v)
        {
            v = Mathf.Clamp(v, 0, Math.Max(0, _canvasH - 1));
            _footField.SetValueWithoutNotify(v);
            if (v == _foot) return;
            if (_readOnly) { _footField.SetValueWithoutNotify(_foot); Say("시트식 파일은 보기만 해요."); return; }
            _foot = v;
            _dirty = true;
            _overlay.MarkDirtyRepaint();
            PushLive();
            Say($"발밑 선 = 아래에서 {_foot}px" + (_foot > 0 ? " — 그 아래는 바닥을 뚫는 자리" : " (캔버스 맨 아래)"));
        }

        /// <summary>같은 캐릭터의 다른 그림 파일에 쓰인 발밑 선(가장 많이 쓰인 값, 없으면 0).</summary>
        private int SharedFoot(string k)
        {
            int dash = k.IndexOf('-');
            if (dash <= 0) return 0;
            string pre = k.Substring(0, dash + 1);
            var vals = ArtLib.Files().Where(f => f.key.StartsWith(pre) && f.key != k).Select(f => ArtLib.FootOf(Path.GetFileNameWithoutExtension(f.path))).ToList();
            return vals.Count == 0 ? 0 : vals.GroupBy(x => x).OrderByDescending(g => g.Count()).First().Key;
        }

        private void ExtendDownAsk(int n)
        {
            if (CanvasLocked()) return;
            AskCanvas($"캔버스를 아래로 {n}px 늘림({_canvasW}×{_canvasH} → {_canvasW}×{_canvasH + n}) · 발밑 선 {_foot} → {_foot + n}", () => ExtendDown(n));
        }

        /// <summary>캔버스를 아래로만 늘림: 그림은 제자리(위 기준), 아래에 빈 줄 · 발밑 선도 그만큼 올림 → 결투에서 캐릭터 위치 그대로.</summary>
        private void ExtendDown(int n)
        {
            if (!CanEdit()) return;
            int nh = Mathf.Clamp(_canvasH + n, 4, CanvasMax);
            if (nh == _canvasH) return;
            int add = nh - _canvasH;
            var done = new HashSet<Cel>();
            foreach (var fr in _frames)
                foreach (var c in fr.Cels)
                {
                    if (c == null || !done.Add(c)) continue;
                    var old = c.Img;
                    var ni = new TileImage(_canvasW, nh);
                    for (int i = 0; i < old.Count; i++)
                    {
                        if (old.Tiles[i] == null) continue;
                        old.TileRect(i, out int x0, out int y0, out int tw, out int th);
                        ni.Blit(old.Tiles[i], tw, th, x0, y0);
                    }
                    c.Img = ni;
                }
            if (_transform != null) CommitTransform();
            _canvasH = nh;
            _foot = Mathf.Clamp(_foot + add, 0, _canvasH - 1);
            _footField.SetValueWithoutNotify(_foot);
            _rwField.SetValueWithoutNotify(_canvasW); _rhField.SetValueWithoutNotify(_canvasH);
            _poly = null; SetSel(null);
            _undo.Clear(); _redo.Clear();
            _dirty = true;
            FitZoom();
            RecomposeAll();
            Say($"캔버스 아래로 +{add}px → {_canvasW}×{_canvasH} · 발밑 선 {_foot}px — 캐릭터는 제자리예요(되돌릴 수 없음).");
        }

        /// <summary>같은 캐릭터 그림 파일 모두 이 발밑 선으로(파일 이름의 ‘발밑N’ 만 바꿈 — 그림 내용은 그대로).</summary>
        private void ApplyFootAll()
        {
            if (_key == null) return;
            int dash = _key.IndexOf('-');
            if (dash <= 0) { Say("캐릭터 그림(hero- · foe-)에서만 쓸 수 있어요."); return; }
            string pre = _key.Substring(0, dash + 1);
            Dialog.Confirm("발밑 선 맞추기", $"‘{pre}’ 로 시작하는 모든 그림 파일의 발밑 선을 {_foot}px 로 맞출까요?\n파일 이름만 바뀌고 그림은 그대로예요. 캔버스 높이가 다른 그림도 아래에서 {_foot}px 가 바닥이 돼요.", "맞추기", false, () =>
            {
                if (_dirty) Save();
                int n = 0;
                foreach (var f in ArtLib.Files().Where(x => x.key.StartsWith(pre)).ToList())
                {
                    try
                    {
                        string nm = Path.GetFileNameWithoutExtension(f.path);
                        var toks = ArtLib.Tokens(nm).ToList();
                        if (toks.Count == 0) continue;
                        var rest = toks.Skip(1).Where(t => !ArtLib.IsFootToken(t)).ToList();
                        if (_foot > 0) rest.Add("발밑" + _foot);
                        string nn = toks[0] + string.Concat(rest.Select(t => " · " + t)) + Path.GetExtension(f.path);
                        string target = Path.Combine(Path.GetDirectoryName(f.path) ?? ArtLib.Dir, nn);
                        if (string.Equals(Path.GetFullPath(target), Path.GetFullPath(f.path), StringComparison.OrdinalIgnoreCase)) continue;
                        if (File.Exists(target)) continue;
                        KitBackup.Before(f.path, true);
                        File.Move(f.path, target);
                        if (string.Equals(Path.GetFullPath(f.path), Path.GetFullPath(_path ?? ""), StringComparison.OrdinalIgnoreCase)) _path = target;
                        n++;
                    }
                    catch (Exception e) { Debug.LogWarning("[킷] 발밑 선 맞추기 실패: " + e.Message); }
                }
                BuildFiles();
                Say(n > 0 ? $"‘{pre}’ 그림 {n}개의 발밑 선을 {_foot}px 로 맞췄어요." : "바꿀 파일이 없었어요(이미 같은 값).");
            });
        }
        #endregion
    }
}
#endif
