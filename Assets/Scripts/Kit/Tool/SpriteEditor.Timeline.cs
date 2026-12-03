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
    //SpriteEditor의 타임라인: 프레임 · 레이어 고르기, 스크롤, 다시 만들기
    public sealed partial class SpriteEditor
    {
        #region Event Handlers
        private void HandleTimelineLaidOut(GeometryChangedEvent _)
        {
            _timeline.UnregisterCallback<GeometryChangedEvent>(HandleTimelineLaidOut);
            if (!_tlKeepPending) return;
            var cell = _tlCurCell ?? _tlCurHead;
            if (cell != null && (cell.panel == null || float.IsNaN(cell.layout.width) || cell.layout.width <= 0)) return;   //아직 배치 전 — 다음 소식에서
            _tlKeepPending = false;
            //보던 자리로 — 다시 만들며 0 으로 밀린 축만(그사이 막대를 끌어 옮긴 건 건드리지 않음)
            var cur = _tlScroll.scrollOffset;
            if (cur.x <= 0.5f && _tlKeep.x > 0.5f) cur.x = _tlKeep.x;
            if (cur.y <= 0.5f && _tlKeep.y > 0.5f) cur.y = _tlKeep.y;
            _tlScroll.scrollOffset = cur;
            if (!_tlFollowPending || cell == null) return;
            _tlFollowPending = false;
            {
                var vp = _tlScroll.contentViewport.worldBound;
                var cb = cell.worldBound;
                var o = _tlScroll.scrollOffset;
                float nameW = 196f, headH = 36f;                           //왼쪽 레이어 이름 칸 · 위 머리 줄만큼은 비워 둠
                if (cb.xMin < vp.xMin + nameW) o.x -= vp.xMin + nameW - cb.xMin;
                else if (cb.xMax > vp.xMax) o.x += cb.xMax - vp.xMax + 8;
                if (_tlCurCell != null)
                {
                    if (cb.yMin < vp.yMin + headH) o.y -= vp.yMin + headH - cb.yMin;
                    else if (cb.yMax > vp.yMax) o.y += cb.yMax - vp.yMax + 4;
                }
                _tlScroll.scrollOffset = o;
            }
        }
        #endregion

        #region Private - Select
        private List<int> SelFrames()
        {
            var l = new List<int>();
            for (int i = 0; i < _frames.Count; i++) if (i == _frameIndex || _frameSel.Contains(_frames[i])) l.Add(i);
            return l;
        }

        private List<int> SelRows()
        {
            var l = new List<int>();
            for (int i = 0; i < _rows.Count; i++) if (i == _rowIndex || _rowSel.Contains(_rows[i])) l.Add(i);
            return l;
        }

        private void PruneSel()
        {
            _frameSel.RemoveWhere(x => !_frames.Contains(x));
            _rowSel.RemoveWhere(x => !_rows.Contains(x));
        }

        private void FrameClick(int f, bool ctrl, bool shift)
        {
            if (f < 0 || f >= _frames.Count) return;
            if (_transform != null) CommitTransform();
            if (shift)
            {
                int a = _frameAnchor >= 0 && _frameAnchor < _frames.Count ? _frameAnchor : _frameIndex;
                _frameSel.Clear();
                for (int i = Math.Min(a, f); i <= Math.Max(a, f); i++) _frameSel.Add(_frames[i]);
                _frameIndex = f;
            }
            else if (ctrl)
            {
                if (_frameIndex < _frames.Count) _frameSel.Add(_frames[_frameIndex]);
                if (_frameSel.Contains(_frames[f]) && _frameSel.Count > 1)
                {
                    _frameSel.Remove(_frames[f]);
                    if (f == _frameIndex) _frameIndex = _frames.IndexOf(_frameSel.First(x => _frames.Contains(x)));
                }
                else { _frameSel.Add(_frames[f]); _frameIndex = f; }
                _frameAnchor = f;
            }
            else { _frameSel.Clear(); _frameAnchor = f; _frameIndex = f; }
            _play = false;
            Refresh();
        }

        private void RowClick(int r, bool ctrl, bool shift)
        {
            if (r < 0 || r >= _rows.Count) return;
            if (_transform != null) CommitTransform();
            if (shift)
            {
                int a = _rowAnchor >= 0 && _rowAnchor < _rows.Count ? _rowAnchor : _rowIndex;
                _rowSel.Clear();
                for (int i = Math.Min(a, r); i <= Math.Max(a, r); i++) _rowSel.Add(_rows[i]);
                _rowIndex = r;
            }
            else if (ctrl)
            {
                if (_rowIndex < _rows.Count) _rowSel.Add(_rows[_rowIndex]);
                if (_rowSel.Contains(_rows[r]) && _rowSel.Count > 1)
                {
                    _rowSel.Remove(_rows[r]);
                    if (r == _rowIndex) _rowIndex = _rows.IndexOf(_rowSel.First(x => _rows.Contains(x)));
                }
                else { _rowSel.Add(_rows[r]); _rowIndex = r; }
                _rowAnchor = r;
            }
            else { _rowSel.Clear(); _rowAnchor = r; _rowIndex = r; }
            Refresh();
        }

        private void SelAllFrames() { _frameSel.Clear(); foreach (var f in _frames) _frameSel.Add(f); Refresh(); Say($"프레임 {_frames.Count}개 모두 고름"); }
        private void SelAllRows() { _rowSel.Clear(); foreach (var r in _rows) _rowSel.Add(r); Refresh(); Say($"레이어 {_rows.Count}개 모두 고름"); }
        private void ClearTlSel() { _frameSel.Clear(); _rowSel.Clear(); Refresh(); }

        private string SelText()
        {
            int nf = SelFrames().Count, nr = SelRows().Count;
            if (nf <= 1 && nr <= 1) return "";
            return $"   ·   고름: 프레임 {nf}개 · 레이어 {nr}개";
        }
        #endregion

        #region Private - Scroll
        /// <summary>
        /// 휠 = 세로(Shift+휠 · 가로 휠 = 가로) · 가운데 · 오른쪽 버튼 끌기, 또는 빈 곳을 왼쪽 버튼으로 끌기 = 가로 · 세로 같이 이동.
        /// 스크롤 막대는 굵게(눌러 끌기 쉽게).
        /// </summary>
        private void TlPanEnd(int id) { if (!_tlPan || id != _tlPanId) return; _tlPan = false; if (_tlScroll.HasPointerCapture(id)) _tlScroll.ReleasePointer(id); _tlPanId = -1; }

        private void HookTimelinePan()
        {
            _tlScroll.RegisterCallback<WheelEvent>(e =>
            {
                var d = e.delta;
                bool horiz = e.shiftKey || Mathf.Abs(d.x) > Mathf.Abs(d.y);
                float amt = (horiz ? (Mathf.Abs(d.x) > 0 ? d.x : d.y) : d.y) * 36f;
                var o = _tlScroll.scrollOffset;
                if (horiz) o.x += amt; else o.y += amt;
                _tlScroll.scrollOffset = o;
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            _tlScroll.RegisterCallback<PointerDownEvent>(e =>
            {
                //예전 끌기가 덜 끝난 채 남아 있으면 정리(손을 뗀 소식을 놓친 경우)
                if (_tlPan) { if (_tlPanId >= 0 && _tlScroll.HasPointerCapture(_tlPanId)) _tlScroll.ReleasePointer(_tlPanId); _tlPan = false; _tlPanId = -1; }
                bool empty = e.target == _timeline || e.target == _tlScroll.contentContainer || e.target == _tlScroll.contentViewport
                             || (e.target is VisualElement ve && (ve.ClassListContains("ae-tl-row") || ve.ClassListContains("ae-tl-name")));
                //가운데 · 오른쪽 버튼, 빈 곳 왼쪽 버튼, 스페이스를 누른 채 왼쪽 버튼 = 끌어서 이동
                if (e.button == 1 || e.button == 2 || (e.button == 0 && (empty || _spaceHeld || (e.shiftKey && e.altKey))))
                {
                    _tlPan = true; _tlPanId = e.pointerId;
                    _tlPanMouse = e.position; _tlPanStart = _tlScroll.scrollOffset;
                    _tlScroll.CapturePointer(e.pointerId);
                    e.StopPropagation();
                }
            }, TrickleDown.TrickleDown);
            _tlScroll.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!_tlPan || e.pointerId != _tlPanId) return;
                if (e.pressedButtons == 0) { TlPanEnd(e.pointerId); return; }            //버튼을 이미 뗐는데 놓친 경우
                _tlScroll.scrollOffset = _tlPanStart - ((Vector2)e.position - _tlPanMouse);
                _tlKeepPending = false;                                         //끄는 중엔 자리 되돌리기 하지 않음
                e.StopPropagation();
            });
            _tlScroll.RegisterCallback<PointerUpEvent>(e => TlPanEnd(e.pointerId));
            _tlScroll.RegisterCallback<PointerCaptureOutEvent>(_ => { _tlPan = false; _tlPanId = -1; });
            //오른쪽 버튼 끌기에 메뉴가 뜨지 않게
            _tlScroll.RegisterCallback<ContextClickEvent>(e => e.StopPropagation(), TrickleDown.TrickleDown);
        }

        private void FollowCurFrame(Vector2 keep)
        {
            if (_tlScroll == null) return;
            bool chg = _frameIndex != _followFi || _rowIndex != _followRi;
            _followFi = _frameIndex; _followRi = _rowIndex;
            _tlKeep = keep;
            _tlKeepPending = true;
            _tlFollowPending |= chg;
            if (_tlScroll.scrollOffset != keep) _tlScroll.scrollOffset = keep;
            //칸들의 위치가 실제로 정해진 뒤(레이아웃 끝)에 자리 되돌리기 · 따라가기 — 그 전엔 위치가 0 이라 맨 앞으로 끌려감
            _timeline.UnregisterCallback<GeometryChangedEvent>(HandleTimelineLaidOut);
            _timeline.RegisterCallback<GeometryChangedEvent>(HandleTimelineLaidOut);
            _timeline.schedule.Execute(() => HandleTimelineLaidOut(null)).StartingIn(30);   //크기가 안 바뀌어 위 소식이 안 오는 경우
        }
        #endregion

        #region Private - Build
        private void RebuildTimeline()
        {
            var keep = _tlScroll != null ? _tlScroll.scrollOffset : Vector2.zero;
            _timeline.Clear();
            _tlCurHead = null; _tlCurCell = null;
            if (_frames.Count == 0) return;
            //머리 줄: 프레임 번호 · 길이
            var hr = El(_timeline, "ae-tl-row");
            var corner = El(hr, "ae-tl-name"); Lbl(corner, "레이어 \\ 프레임", "ae-tl-cap");
            for (int f = 0; f < _frames.Count; f++)
            {
                int ff = f;
                var h = new Button { text = $"{f + 1}\n{_frames[f].Dur}f" };
                h.RegisterCallback<ClickEvent>(e => FrameClick(ff, e.ctrlKey || e.commandKey, e.shiftKey));
                h.AddToClassList("ae-tl-head");
                h.tooltip = $"프레임 {f + 1} · {_frames[f].Dur}f = {MsOf(f):0}ms · Ctrl+누르기 = 더 고르기 · Shift+누르기 = 범위";
                h.EnableInClassList("ae-tl-head--on", f == _frameIndex);
                if (f == _frameIndex) _tlCurHead = h;
                h.EnableInClassList("ae-tl-head--sel", f != _frameIndex && _frameSel.Contains(_frames[f]));
                h.style.width = TimelineCell + Mathf.Min(_frames[f].Dur - 1, 6) * 4;      //길수록 조금 넓게(길이 감)
                hr.Add(h);
            }
            //레이어 줄(위 → 아래 = 앞 → 뒤)
            for (int r = _rows.Count - 1; r >= 0; r--)
            {
                int rr = r;
                var row = _rows[r];
                var line = El(_timeline, "ae-tl-row");
                line.EnableInClassList("ae-tl-row--on", r == _rowIndex);
                line.EnableInClassList("ae-tl-row--sel", r != _rowIndex && _rowSel.Contains(row));
                var nm = El(line, "ae-tl-name");
                var vb = new Button(() => RowPropOne(rr, x => x.Visible = !x.Visible)) { text = row.Visible ? "보" : "숨", tooltip = "보이기 · 숨기기(이 레이어만)" };
                vb.AddToClassList("ae-tl-mini"); vb.EnableInClassList("ae-btn--on", row.Visible); nm.Add(vb);
                var lk = new Button(() => RowPropOne(rr, x => x.Locked = !x.Locked)) { text = row.Locked ? "잠" : "–", tooltip = "잠금(이 레이어만)" };
                lk.AddToClassList("ae-tl-mini"); lk.EnableInClassList("ae-btn--on", row.Locked); nm.Add(lk);
                //칸 안에서는 이름이 줄어들 수 있으므로 표시까지 붙은 전체 이름을 툴팁 첫 줄에 보인다
                var nb = new Button { text = KitLayerExport.LayerName(row.Name) + (KitLayerExport.IsPrefabLayer(row.Name) ? " ◆" : "") + (row.Clip ? " ↳" : "") + (row.Opacity < OpacityLabelMax ? $"  {row.Opacity * 100:0}%" : ""), tooltip = row.Name + "\n누르면 고름 · Ctrl+누르기 = 더 고르기 · Shift+누르기 = 범위 · 두 번 누르면 이름 바꾸기" };
                nb.RegisterCallback<ClickEvent>(e => { if (e.clickCount <= 1) RowClick(rr, e.ctrlKey || e.commandKey, e.shiftKey); });
                nb.AddToClassList("ae-tl-label"); nm.Add(nb);
                nb.RegisterCallback<PointerDownEvent>(e => { if (e.button == 0 && e.clickCount >= 2) { e.StopImmediatePropagation(); StartRename(nm, nb, rr); } }, TrickleDown.TrickleDown);
                if (_renameReq && rr == _rowIndex) { _renameReq = false; var n0 = nm; var b0 = nb; nb.schedule.Execute(() => StartRename(n0, b0, rr)); }
                for (int f = 0; f < _frames.Count; f++)
                {
                    int ff = f;
                    var c = _frames[f].Cels[r];
                    bool hold = c != null && f > 0 && _frames[f - 1].Cels[r] == c;
                    var cell = new Button { text = c == null ? "" : hold ? "―" : "●" };
                    cell.RegisterCallback<ClickEvent>(e =>
                    {
                        bool ctrl = e.ctrlKey || e.commandKey;
                        if (ctrl || e.shiftKey) { if (rr != _rowIndex) RowClick(rr, false, false); FrameClick(ff, ctrl, e.shiftKey); }   //같은 레이어에서 프레임 여러 개
                        else { _frameSel.Clear(); _rowSel.Clear(); _frameAnchor = ff; _rowAnchor = rr; _frameIndex = ff; _rowIndex = rr; _play = false; Refresh(); }
                    });
                    cell.AddToClassList("ae-tl-cell");
                    cell.EnableInClassList("ae-tl-cell--has", c != null && !hold);
                    cell.EnableInClassList("ae-tl-cell--hold", hold);
                    cell.EnableInClassList("ae-tl-cell--col", f == _frameIndex);
                    cell.EnableInClassList("ae-tl-cell--sel", (f == _frameIndex || _frameSel.Contains(_frames[f])) && (r == _rowIndex || _rowSel.Contains(row)) && !(f == _frameIndex && r == _rowIndex));
                    cell.EnableInClassList("ae-tl-cell--on", f == _frameIndex && r == _rowIndex);
                    if (f == _frameIndex && r == _rowIndex) _tlCurCell = cell;
                    cell.style.width = TimelineCell + Mathf.Min(_frames[f].Dur - 1, 6) * 4;
                    line.Add(cell);
                }
            }
            FollowCurFrame(keep);
        }

        private void StartRename(VisualElement host, Button nb, int r)
        {
            if (_readOnly || r < 0 || r >= _rows.Count) return;
            _rowIndex = r;
            //표시(프리팹, 그릴 곳)를 뺀 이름만 고친다
            var tf = new TextField { value = KitLayerExport.LayerName(_rows[r].Name) };
            tf.AddToClassList("ae-text"); tf.AddToClassList("ae-tl-rename");
            int at = host.IndexOf(nb);
            host.Remove(nb);
            host.Insert(Math.Max(0, at), tf);
            _renameTf = tf;
            bool done = false;
            void Finish(bool ok)
            {
                if (done) return;
                done = true;
                _renameTf = null; _cancelRename = null;
                var v = (tf.value ?? "").Trim();
                if (ok && v.Length > 0 && r < _rows.Count && v != KitLayerExport.LayerName(_rows[r].Name)) { SnapStruct(); _rows[r].Name = UniqueRowName(KitLayerExport.RenameKeepingTags(_rows[r].Name, v), _rows[r]); _dirty = true; Say($"레이어 이름 → ‘{v}’"); }
                Refresh();
                Root.Focus();
            }
            _cancelRename = () => Finish(false);
            tf.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { Finish(true); e.StopPropagation(); }
                else if (e.keyCode == KeyCode.Escape) { Finish(false); e.StopPropagation(); }
            }, TrickleDown.TrickleDown);
            tf.RegisterCallback<FocusOutEvent>(_ => Finish(true));
            tf.schedule.Execute(() => { tf.Focus(); tf.SelectAll(); });
        }
        #endregion
    }
}
#endif
