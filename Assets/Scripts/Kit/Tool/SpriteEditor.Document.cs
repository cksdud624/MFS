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
    //SpriteEditor의 문서 조작: 실행 취소, 프레임, 칸, 레이어
    public sealed partial class SpriteEditor
    {
        #region Private - Undo
        private Snap Capture(Cel pxCel = null, IEnumerable<Cel> many = null) => new Snap
        {
            Rows = _rows.Select(r => r.Clone()).ToList(),
            Frames = _frames.Select(f => (f.Dur, f.Cels.ToList())).ToList(),
            Fi = _frameIndex, Ri = _rowIndex,
            PxCel = pxCel, Tiles = pxCel?.Img.Snapshot(),
            Many = many?.Select(c => (c, c.Img.Snapshot())).ToList(),
        };

        private void PushUndo(Snap s) { _undo.Add(s); if (_undo.Count > UndoMax) _undo.RemoveAt(0); _redo.Clear(); }
        private void SnapStruct() { if (_transform != null) CommitTransform(); PushUndo(Capture()); }
        private void SnapPixels(Cel c) { if (_transform != null) CommitTransform(); PushUndo(Capture(c)); }

        private void Restore(Snap s)
        {
            _rows = s.Rows.Select(r => r.Clone()).ToList();
            _frames = s.Frames.Select(x => new Frame { Dur = x.dur, Cels = x.cels.ToList() }).ToList();
            _frameIndex = s.Fi; _rowIndex = s.Ri;
            if (s.PxCel != null) s.PxCel.Img.Restore(s.Tiles);
            if (s.Many != null) foreach (var (c, t) in s.Many) if (c.Img.Count == t.Length) c.Img.Restore(t);
        }

        private void Undo()
        {
            if (_transform != null) { CancelTransform(); return; }
            if (_undo.Count == 0 || _readOnly) return;
            var s = _undo[_undo.Count - 1]; _undo.RemoveAt(_undo.Count - 1);
            _redo.Add(Capture(s.PxCel, s.Many?.Select(x => x.cel)));
            Restore(s);
            _dirty = true;
            RecomposeAll();
        }

        private void Redo()
        {
            if (_redo.Count == 0 || _readOnly) return;
            if (_transform != null) CommitTransform();
            var s = _redo[_redo.Count - 1]; _redo.RemoveAt(_redo.Count - 1);
            _undo.Add(Capture(s.PxCel, s.Many?.Select(x => x.cel)));
            Restore(s);
            _dirty = true;
            RecomposeAll();
        }
        #endregion

        #region Private - Frame
        private float MsOf(int f) => _frames[f].Dur * 1000f / _fps;

        private bool CanEdit() { if (_readOnly) { Say("보기 전용 파일이에요."); return false; } return true; }

        private void SetDur(Func<int, int> f)
        {
            if (_frames.Count == 0 || _readOnly) return;
            SnapStruct();
            foreach (int i in SelFrames()) _frames[i].Dur = Mathf.Clamp(f(_frames[i].Dur), 1, 999);
            _dirty = true; PushLive(); Refresh();
        }

        private void GoToFrame(int f)
        {
            if (_frames.Count == 0) return;
            _frameIndex = Mathf.Clamp(f, 0, _frames.Count - 1);
            _frameSel.Clear(); _frameAnchor = _frameIndex;
            _play = false;
            Refresh();
        }

        private void AddFrame(int after, bool copy)
        {
            if (!CanEdit()) return;
            SnapStruct();
            var src = _frames[Mathf.Clamp(after, 0, _frames.Count - 1)];
            var fr = new Frame { Dur = src.Dur };
            var map = new Dictionary<Cel, Cel>();
            foreach (var c in src.Cels)
            {
                if (!copy || c == null) { fr.Cels.Add(null); continue; }
                if (!map.TryGetValue(c, out var cc)) map[c] = cc = new Cel { Img = c.Img.Clone() };
                fr.Cels.Add(cc);
            }
            _frames.Insert(Mathf.Clamp(after + 1, 0, _frames.Count), fr);
            _frameIndex = Mathf.Clamp(after + 1, 0, _frames.Count - 1);
            _frameSel.Clear();
            _dirty = true;
            RecomposeAll();
        }

        /// <summary>고른 프레임들을 복사해 마지막 고른 프레임 뒤에(순서대로). 하나면 AddFrame 과 같음.</summary>
        private void DupFrames()
        {
            var idx = SelFrames();
            if (idx.Count <= 1) { AddFrame(_frameIndex, true); return; }
            if (!CanEdit()) return;
            SnapStruct();
            var map = new Dictionary<Cel, Cel>();
            var copies = new List<Frame>();
            foreach (int i in idx)
            {
                var src = _frames[i];
                var fr = new Frame { Dur = src.Dur };
                foreach (var c in src.Cels)
                {
                    if (c == null) { fr.Cels.Add(null); continue; }
                    if (!map.TryGetValue(c, out var cc)) map[c] = cc = new Cel { Img = c.Img.Clone() };     //이어 쓰던 칸은 사본끼리도 이어짐
                    fr.Cels.Add(cc);
                }
                copies.Add(fr);
            }
            int at = idx[idx.Count - 1] + 1;
            _frames.InsertRange(at, copies);
            _frameSel.Clear(); foreach (var c in copies) _frameSel.Add(c);
            _frameIndex = at;
            _dirty = true;
            RecomposeAll();
            Say($"프레임 {copies.Count}개 복제");
        }

        private void DelFrame()
        {
            if (!CanEdit()) return;
            var idx = SelFrames();
            if (idx.Count >= _frames.Count) { Say("프레임은 하나 이상 있어야 해요 — 전부 고르면 지울 수 없어요."); return; }
            SnapStruct();
            for (int k = idx.Count - 1; k >= 0; k--) _frames.RemoveAt(idx[k]);
            _frameIndex = Mathf.Clamp(idx[0] - 1, 0, _frames.Count - 1);
            _frameSel.Clear();
            _dirty = true;
            RecomposeAll();
            if (idx.Count > 1) Say($"프레임 {idx.Count}개 지움");
        }

        private void MoveFrame(int d)
        {
            var idx = SelFrames();
            if (!CanEdit() || idx.Count == 0 || (d < 0 && idx[0] == 0) || (d > 0 && idx[idx.Count - 1] == _frames.Count - 1)) return;
            SnapStruct();
            var cur = _frames[_frameIndex];
            var keep = idx.Select(i => _frames[i]).ToList();
            if (d < 0) foreach (int i in idx) (_frames[i], _frames[i - 1]) = (_frames[i - 1], _frames[i]);
            else for (int k = idx.Count - 1; k >= 0; k--) { int i = idx[k]; (_frames[i], _frames[i + 1]) = (_frames[i + 1], _frames[i]); }
            _frameIndex = _frames.IndexOf(cur);
            _frameSel.Clear(); foreach (var f in keep) _frameSel.Add(f);
            _dirty = true;
            RecomposeAll();
        }
        #endregion

        #region Private - Cel
        private byte[] Blank() => new byte[_canvasW * _canvasH * 4];
        private Cel NewCel() => new Cel { Img = new TileImage(_canvasW, _canvasH) };
        private Cel CelFrom(byte[] rgba) => new Cel { Img = TileImage.FromRgba(rgba, _canvasW, _canvasH) };

        /// <summary>고른 프레임 × 고른 레이어 칸마다(프레임 순서대로).</summary>
        private void ForSelCels(Action<int, int> a)
        {
            var rs = SelRows();
            foreach (int f in SelFrames()) foreach (int r in rs) if (!_rows[r].Locked) a(f, r);
        }

        private void CelNew()
        {
            if (!CanEdit()) return;
            SnapStruct();
            ForSelCels((f, r) => _frames[f].Cels[r] = NewCel());
            _dirty = true;
            RecomposeAll();
        }

        private void CelHold()
        {
            if (!CanEdit()) return;
            if (SelFrames().All(f => f == 0)) { Say("첫 프레임은 이어 쓸 앞 그림이 없어요."); return; }
            SnapStruct();
            ForSelCels((f, r) => { if (f > 0) _frames[f].Cels[r] = _frames[f - 1].Cels[r]; });
            _dirty = true;
            RecomposeAll();
        }

        private void CelUnlink()
        {
            if (!CanEdit()) return;
            SnapStruct();
            ForSelCels((f, r) => { var c = _frames[f].Cels[r]; if (c != null) _frames[f].Cels[r] = new Cel { Img = c.Img.Clone() }; });
            _dirty = true;
            RecomposeAll();
        }

        private void CelClear()
        {
            if (!CanEdit()) return;
            SnapStruct();
            ForSelCels((f, r) => _frames[f].Cels[r] = null);
            _dirty = true;
            RecomposeAll();
        }

        private void CelShareAll()
        {
            if (!CanEdit() || CurCel == null) { Say("지금 칸에 그림이 있어야 해요."); return; }
            SnapStruct();
            var c = CurCel;
            foreach (var fr in _frames) fr.Cels[_rowIndex] = c;
            _dirty = true;
            RecomposeAll();
        }
        #endregion

        #region Private - Layer
        /// <summary>겹치지 않는 레이어 이름(있으면 뒤에 2 · 3 …).</summary>
        private string UniqueRowName(string want, Row except = null)
        {
            want = string.IsNullOrWhiteSpace(want) ? "레이어" : want.Trim();
            bool Taken(string n) => _rows.Any(r => r != except && r.Name == n);
            if (!Taken(want)) return want;
            for (int i = 2; i < 1000; i++) { string n = $"{want} {i}"; if (!Taken(n)) return n; }
            return want + " " + DateTime.Now.ToString("HHmmss");
        }

        /// <summary>겹치는 레이어 이름을 고침(뒤쪽 것에 번호) — 고친 개수.</summary>
        private int FixDupNames()
        {
            int n = 0;
            for (int i = 0; i < _rows.Count; i++)
                for (int j = 0; j < i; j++)
                    if (_rows[j].Name == _rows[i].Name) { _rows[i].Name = UniqueRowName(_rows[i].Name, _rows[i]); n++; break; }
            if (n > 0) Say($"같은 이름 레이어 {n}개의 이름을 나눴어요(다시 열 때 하나로 합쳐지지 않게).");
            return n;
        }

        private void AddRow()
        {
            if (!CanEdit()) return;
            SnapStruct();
            int at = _rows.Count == 0 ? 0 : _rowIndex + 1;
            _rows.Insert(at, new Row { Name = UniqueRowName("레이어 " + (_rows.Count + 1)) });
            foreach (var fr in _frames) fr.Cels.Insert(at, null);
            _rowIndex = at;
            _dirty = true;
            RecomposeAll();
        }

        private void DelRow()
        {
            if (!CanEdit()) return;
            var idx = SelRows();
            if (idx.Count >= _rows.Count) { Say("레이어는 하나 이상 있어야 해요 — 전부 고르면 지울 수 없어요."); return; }
            SnapStruct();
            for (int k = idx.Count - 1; k >= 0; k--)
            {
                _rows.RemoveAt(idx[k]);
                foreach (var fr in _frames) fr.Cels.RemoveAt(idx[k]);
            }
            _rowIndex = Mathf.Clamp(idx[0] - 1, 0, _rows.Count - 1);
            _rowSel.Clear();
            _dirty = true;
            RecomposeAll();
            if (idx.Count > 1) Say($"레이어 {idx.Count}개 지움");
        }

        private void MoveRow(int d)
        {
            var idx = SelRows();
            if (!CanEdit() || idx.Count == 0 || (d < 0 && idx[0] == 0) || (d > 0 && idx[idx.Count - 1] == _rows.Count - 1)) return;
            SnapStruct();
            var cur = _rows[_rowIndex];
            var keep = idx.Select(i => _rows[i]).ToList();
            void Swap(int i, int j)
            {
                (_rows[i], _rows[j]) = (_rows[j], _rows[i]);
                foreach (var fr in _frames) (fr.Cels[i], fr.Cels[j]) = (fr.Cels[j], fr.Cels[i]);
            }
            if (d < 0) foreach (int i in idx) Swap(i, i - 1);
            else for (int k = idx.Count - 1; k >= 0; k--) Swap(idx[k], idx[k] + 1);
            _rowIndex = _rows.IndexOf(cur);
            _rowSel.Clear(); foreach (var r in keep) _rowSel.Add(r);
            _dirty = true;
            RecomposeAll();
        }

        /// <summary>고른 레이어 전부에.</summary>
        private void RowProp(Action<Row> a)
        {
            if (!CanEdit() || CurRow == null) return;
            SnapStruct();
            foreach (int r in SelRows()) a(_rows[r]);
            _dirty = true;
            RecomposeAll();
        }

        /// <summary>레이어 하나에만(타임라인의 보 · 잠 버튼).</summary>
        private void RowPropOne(int r, Action<Row> a)
        {
            if (!CanEdit() || r < 0 || r >= _rows.Count) return;
            SnapStruct();
            a(_rows[r]);
            _dirty = true;
            RecomposeAll();
        }

        /// <summary>프레임이 하나이고 레이어가 여럿일 때: 레이어 하나 = 프레임 하나(아래 레이어부터).</summary>
        private void SplitLayersToFrames()
        {
            if (!CanEdit()) return;
            if (_frames.Count != 1 || _rows.Count < 2) { Say("프레임이 하나이고 레이어가 둘 이상일 때 쓸 수 있어요."); return; }
            SnapStruct();
            var src = _frames[0];
            var nf = new List<Frame>();
            for (int r = 0; r < _rows.Count; r++)
            {
                if (src.Cels[r] == null) continue;
                nf.Add(new Frame { Dur = src.Dur, Cels = new List<Cel> { src.Cels[r] } });
            }
            if (nf.Count == 0) { _undo.RemoveAt(_undo.Count - 1); Say("나눌 그림이 없어요."); return; }
            _rows = new List<Row> { new Row { Name = "그림" } };
            _frames = nf;
            _frameIndex = 0; _rowIndex = 0;
            _dirty = true;
            RecomposeAll();
            Say($"레이어 {nf.Count}장을 프레임 {nf.Count}개로 나눴어요 — ▶ 재생으로 확인(되돌리기 Ctrl+Z).");
        }
        #endregion
    }
}
#endif
