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
    // 도트 편집기(SpriteEditor) 나눈 파일 — 타임라인 · 갱신 (2026/11/30 정리: 한 파일 35만 자를 역할별로 나눔. 필드는 모두 SpriteEditor.cs 에)
    public sealed partial class SpriteEditor
    {
        /// <summary>
        /// 휠 = 세로(Shift+휠 · 가로 휠 = 가로) · 가운데 · 오른쪽 버튼 끌기, 또는 빈 곳을 왼쪽 버튼으로 끌기 = 가로 · 세로 같이 이동.
        /// 스크롤 막대는 굵게(눌러 끌기 쉽게).
        /// </summary>
        void TlPanEnd(int id) { if (!tlPan || id != tlPanId) return; tlPan = false; if (tlScroll.HasPointerCapture(id)) tlScroll.ReleasePointer(id); tlPanId = -1; }

        void HookTimelinePan()
        {
            tlScroll.RegisterCallback<WheelEvent>(e =>
            {
                var d = e.delta;
                bool horiz = e.shiftKey || Mathf.Abs(d.x) > Mathf.Abs(d.y);
                float amt = (horiz ? (Mathf.Abs(d.x) > 0 ? d.x : d.y) : d.y) * 36f;
                var o = tlScroll.scrollOffset;
                if (horiz) o.x += amt; else o.y += amt;
                tlScroll.scrollOffset = o;
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            tlScroll.RegisterCallback<PointerDownEvent>(e =>
            {
                // 예전 끌기가 덜 끝난 채 남아 있으면 정리(손을 뗀 소식을 놓친 경우)
                if (tlPan) { if (tlPanId >= 0 && tlScroll.HasPointerCapture(tlPanId)) tlScroll.ReleasePointer(tlPanId); tlPan = false; tlPanId = -1; }
                bool empty = e.target == timeline || e.target == tlScroll.contentContainer || e.target == tlScroll.contentViewport
                             || (e.target is VisualElement ve && (ve.ClassListContains("ae-tl-row") || ve.ClassListContains("ae-tl-name")));
                // 가운데 · 오른쪽 버튼, 빈 곳 왼쪽 버튼, 스페이스를 누른 채 왼쪽 버튼 = 끌어서 이동
                if (e.button == 1 || e.button == 2 || (e.button == 0 && (empty || spaceHeld || (e.shiftKey && e.altKey))))
                {
                    tlPan = true; tlPanId = e.pointerId;
                    tlPanMouse = e.position; tlPanStart = tlScroll.scrollOffset;
                    tlScroll.CapturePointer(e.pointerId);
                    e.StopPropagation();
                }
            }, TrickleDown.TrickleDown);
            tlScroll.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!tlPan || e.pointerId != tlPanId) return;
                if (e.pressedButtons == 0) { TlPanEnd(e.pointerId); return; }            // 버튼을 이미 뗐는데 놓친 경우
                tlScroll.scrollOffset = tlPanStart - ((Vector2)e.position - tlPanMouse);
                tlKeepPending = false;                                         // 끄는 중엔 자리 되돌리기 하지 않음
                e.StopPropagation();
            });
            tlScroll.RegisterCallback<PointerUpEvent>(e => TlPanEnd(e.pointerId));
            tlScroll.RegisterCallback<PointerCaptureOutEvent>(_ => { tlPan = false; tlPanId = -1; });
            // 오른쪽 버튼 끌기에 메뉴가 뜨지 않게
            tlScroll.RegisterCallback<ContextClickEvent>(e => e.StopPropagation(), TrickleDown.TrickleDown);
        }

        void FollowCurFrame(Vector2 keep)
        {
            if (tlScroll == null) return;
            bool chg = fi != followFi || ri != followRi;
            followFi = fi; followRi = ri;
            tlKeep = keep;
            tlKeepPending = true;
            tlFollowPending |= chg;
            if (tlScroll.scrollOffset != keep) tlScroll.scrollOffset = keep;
            // 칸들의 위치가 실제로 정해진 뒤(레이아웃 끝)에 자리 되돌리기 · 따라가기 — 그 전엔 위치가 0 이라 맨 앞으로 끌려감
            timeline.UnregisterCallback<GeometryChangedEvent>(OnTimelineLaid);
            timeline.RegisterCallback<GeometryChangedEvent>(OnTimelineLaid);
            timeline.schedule.Execute(() => OnTimelineLaid(null)).StartingIn(30);   // 크기가 안 바뀌어 위 소식이 안 오는 경우
        }

        void OnTimelineLaid(GeometryChangedEvent _)
        {
            timeline.UnregisterCallback<GeometryChangedEvent>(OnTimelineLaid);
            if (!tlKeepPending) return;
            var cell = tlCurCell ?? tlCurHead;
            if (cell != null && (cell.panel == null || float.IsNaN(cell.layout.width) || cell.layout.width <= 0)) return;   // 아직 배치 전 — 다음 소식에서
            tlKeepPending = false;
            // 보던 자리로 — 다시 만들며 0 으로 밀린 축만(그사이 막대를 끌어 옮긴 건 건드리지 않음)
            var cur = tlScroll.scrollOffset;
            if (cur.x <= 0.5f && tlKeep.x > 0.5f) cur.x = tlKeep.x;
            if (cur.y <= 0.5f && tlKeep.y > 0.5f) cur.y = tlKeep.y;
            tlScroll.scrollOffset = cur;
            if (!tlFollowPending || cell == null) return;
            tlFollowPending = false;
            {
                var vp = tlScroll.contentViewport.worldBound;
                var cb = cell.worldBound;
                var o = tlScroll.scrollOffset;
                float nameW = 196f, headH = 36f;                           // 왼쪽 레이어 이름 칸 · 위 머리 줄만큼은 비워 둠
                if (cb.xMin < vp.xMin + nameW) o.x -= vp.xMin + nameW - cb.xMin;
                else if (cb.xMax > vp.xMax) o.x += cb.xMax - vp.xMax + 8;
                if (tlCurCell != null)
                {
                    if (cb.yMin < vp.yMin + headH) o.y -= vp.yMin + headH - cb.yMin;
                    else if (cb.yMax > vp.yMax) o.y += cb.yMax - vp.yMax + 4;
                }
                tlScroll.scrollOffset = o;
            }
        }

        void RebuildTimeline()
        {
            var keep = tlScroll != null ? tlScroll.scrollOffset : Vector2.zero;
            timeline.Clear();
            tlCurHead = null; tlCurCell = null;
            if (frames.Count == 0) return;
            // 머리 줄: 프레임 번호 · 길이
            var hr = El(timeline, "ae-tl-row");
            var corner = El(hr, "ae-tl-name"); Lbl(corner, "레이어 \\ 프레임", "ae-tl-cap");
            for (int f = 0; f < frames.Count; f++)
            {
                int ff = f;
                var h = new Button { text = $"{f + 1}\n{frames[f].Dur}f" };
                h.RegisterCallback<ClickEvent>(e => FrameClick(ff, e.ctrlKey || e.commandKey, e.shiftKey));
                h.AddToClassList("ae-tl-head");
                h.tooltip = $"프레임 {f + 1} · {frames[f].Dur}f = {MsOf(f):0}ms · Ctrl+누르기 = 더 고르기 · Shift+누르기 = 범위";
                h.EnableInClassList("ae-tl-head--on", f == fi);
                if (f == fi) tlCurHead = h;
                h.EnableInClassList("ae-tl-head--sel", f != fi && fSel.Contains(frames[f]));
                h.style.width = CELL + Mathf.Min(frames[f].Dur - 1, 6) * 4;      // 길수록 조금 넓게(길이 감)
                hr.Add(h);
            }
            // 레이어 줄(위 → 아래 = 앞 → 뒤)
            for (int r = rows.Count - 1; r >= 0; r--)
            {
                int rr = r;
                var row = rows[r];
                var line = El(timeline, "ae-tl-row");
                line.EnableInClassList("ae-tl-row--on", r == ri);
                line.EnableInClassList("ae-tl-row--sel", r != ri && rSel.Contains(row));
                var nm = El(line, "ae-tl-name");
                var vb = new Button(() => RowPropOne(rr, x => x.Visible = !x.Visible)) { text = row.Visible ? "보" : "숨", tooltip = "보이기 · 숨기기(이 레이어만)" };
                vb.AddToClassList("ae-tl-mini"); vb.EnableInClassList("ae-btn--on", row.Visible); nm.Add(vb);
                var lk = new Button(() => RowPropOne(rr, x => x.Locked = !x.Locked)) { text = row.Locked ? "잠" : "–", tooltip = "잠금(이 레이어만)" };
                lk.AddToClassList("ae-tl-mini"); lk.EnableInClassList("ae-btn--on", row.Locked); nm.Add(lk);
                var nb = new Button { text = row.Name + (row.Clip ? " ↳" : "") + (row.Opacity < 0.995 ? $"  {row.Opacity * 100:0}%" : ""), tooltip = "누르면 고름 · Ctrl+누르기 = 더 고르기 · Shift+누르기 = 범위 · 두 번 누르면 이름 바꾸기" };
                nb.RegisterCallback<ClickEvent>(e => { if (e.clickCount <= 1) RowClick(rr, e.ctrlKey || e.commandKey, e.shiftKey); });
                nb.AddToClassList("ae-tl-label"); nm.Add(nb);
                nb.RegisterCallback<PointerDownEvent>(e => { if (e.button == 0 && e.clickCount >= 2) { e.StopImmediatePropagation(); StartRename(nm, nb, rr); } }, TrickleDown.TrickleDown);
                if (renameReq && rr == ri) { renameReq = false; var n0 = nm; var b0 = nb; nb.schedule.Execute(() => StartRename(n0, b0, rr)); }
                for (int f = 0; f < frames.Count; f++)
                {
                    int ff = f;
                    var c = frames[f].Cels[r];
                    bool hold = c != null && f > 0 && frames[f - 1].Cels[r] == c;
                    var cell = new Button { text = c == null ? "" : hold ? "―" : "●" };
                    cell.RegisterCallback<ClickEvent>(e =>
                    {
                        bool ctrl = e.ctrlKey || e.commandKey;
                        if (ctrl || e.shiftKey) { if (rr != ri) RowClick(rr, false, false); FrameClick(ff, ctrl, e.shiftKey); }   // 같은 레이어에서 프레임 여러 개
                        else { fSel.Clear(); rSel.Clear(); fAnchor = ff; rAnchor = rr; fi = ff; ri = rr; play = false; Refresh(); }
                    });
                    cell.AddToClassList("ae-tl-cell");
                    cell.EnableInClassList("ae-tl-cell--has", c != null && !hold);
                    cell.EnableInClassList("ae-tl-cell--hold", hold);
                    cell.EnableInClassList("ae-tl-cell--col", f == fi);
                    cell.EnableInClassList("ae-tl-cell--sel", (f == fi || fSel.Contains(frames[f])) && (r == ri || rSel.Contains(row)) && !(f == fi && r == ri));
                    cell.EnableInClassList("ae-tl-cell--on", f == fi && r == ri);
                    if (f == fi && r == ri) tlCurCell = cell;
                    cell.style.width = CELL + Mathf.Min(frames[f].Dur - 1, 6) * 4;
                    line.Add(cell);
                }
            }
            FollowCurFrame(keep);
        }

        void RefreshTitle()
        {
            title.text = workshopMode ? "작업실" : "도트 편집기";
            if (fileChip != null)
            {
                string cat = key == null ? "" : BossArtExport.IsSweepKey(key) ? "압축 패턴" : CatOf(key) switch { "hero" => "플레이어", "foe" => "결투자", "boss" => "보스 연출", "ally" => "동료", _ => "기타" };
                fileChip.text = key == null ? "그림 열기 ▾" : $"{cat} ›  {key}   {W}×{H} · {fps}fps · {(centerPivot ? "가운데" : "발밑")}{(readOnly ? " · 보기만" : "")}  ▾";
            }
            if (saveState != null)
            {
                saveState.text = dirty ? "● 바뀜 · 곧 자동 저장" : savedAt != null ? $"● 자동 저장됨 {savedAt}" : "● 저장됨";
                saveState.style.color = dirty ? new Color(0.99f, 0.84f, 0.21f) : new Color(0.44f, 0.82f, 0.55f);
            }
        }

        void RefreshTime()
        {
            if (frames.Count == 0) { timeInfo.text = ""; return; }
            int tot = frames.Sum(f => f.Dur);
            timeInfo.text = $"= {MsOf(fi):0}ms   ·   프레임 {fi + 1}/{frames.Count}   ·   총 {tot}f = {tot * 1000f / fps:0}ms{SelText()}";
            durField.SetValueWithoutNotify(F.Dur);
            fpsField.SetValueWithoutNotify(fps);
        }

        void Refresh()
        {
            RefreshTitle();
            foreach (var kv in toolBtns) kv.Value.EnableInClassList("ae-btn--on", kv.Key == tool);
            if (alignBtn != null) alignBtn.text = "정렬: " + ALIGN[(int)alignMode];
            if (fitBtn != null) RefreshFit();
            if (alignBtn2 != null) alignBtn2.text = (alignMode == SpriteSheet.Align.None ? "자동" : ALIGN[(int)alignMode]) + " 정렬";
            mirrorBtn.EnableInClassList("ae-btn--on", mirror);
            pickPenBtn.EnableInClassList("ae-btn--on", pickToPen);
            pickPenBtn.text = pickToPen ? "찍고→펜 켬" : "찍고→펜 끔";
            gridBtn.EnableInClassList("ae-btn--on", grid);
            if (gridBtn2 != null) { gridBtn2.EnableInClassList("ae-btn--on", grid); gridBtn2.text = grid ? "격자 켬" : "격자 끔"; }
            if (bgBtn != null) bgBtn.text = "배경: " + BG[bgMode];
            onionBtn.EnableInClassList("ae-btn--on", onion);
            onionBtn.text = onion ? "켬" : "끔";
            onionStyleBtn.text = ONION_STYLE[onionStyle];
            onionSoloPrevBtn.EnableInClassList("ae-btn--on", onionSolo == 1);
            onionSoloNextBtn.EnableInClassList("ae-btn--on", onionSolo == 2);
            onionHoldBtn.text = onionHold ? "누르고 보기" : "계속 보기";
            onionPosBtn.text = onionOver ? "위에" : "아래에";
            onionPosBtn.EnableInClassList("ae-btn--on", onionOver);
            loopBtn.text = loop ? "반복" : "한 번만";
            loopBtn.EnableInClassList("ae-btn--on", true);
            playBtn.text = play ? "■ 정지" : "▶ 재생";
            playBtn.EnableInClassList("ae-btn--on", play);
            pinBtn.EnableInClassList("ae-btn--on", Pin);
            brushL.text = brush + "px";
            if (R != null)
            {
                rowName.SetValueWithoutNotify(R.Name);
                rowOp.SetValueWithoutNotify(Mathf.RoundToInt((float)R.Opacity * 100));
                visBtn.text = R.Visible ? "보임" : "숨김"; visBtn.EnableInClassList("ae-btn--on", R.Visible);
                lockBtn.EnableInClassList("ae-btn--on", R.Locked);
                clipBtn.EnableInClassList("ae-btn--on", R.Clip);
            }
            rwField.SetValueWithoutNotify(W); rhField.SetValueWithoutNotify(H);
            RefreshTime();
            RebuildTimeline();
            Layout();
        }

        void TogglePlay()
        {
            play = !play;
            playMs = 0;
            for (int i = 0; i < fi; i++) playMs += MsOf(i);       // 지금 프레임부터
            Refresh();
        }

        // ───────── 가져오기 ─────────
        static string ImportDir => Path.Combine(ArtLib.Dir, "import");
    }
}
