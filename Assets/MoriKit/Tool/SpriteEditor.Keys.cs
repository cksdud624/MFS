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
    // 도트 편집기(SpriteEditor) 나눈 파일 — 매 프레임 · 키 듣기 · 단축키 설정 (2026/11/30 정리: 한 파일 35만 자를 역할별로 나눔. 필드는 모두 SpriteEditor.cs 에)
    public sealed partial class SpriteEditor
    {
        // ───────── 화면 전체 키 듣기 · 방향키 연속 이동 ─────────
        /// <summary>작업실 미리보기를 조작하는 중이면 true — 그동안 편집기는 키를 하나도 받지 않음(스페이스 = 대쉬가 편집기 재생이 되지 않게).</summary>
        public bool KeysOff
        {
            get => keysOff;
            set
            {
                if (keysOff == value) return;
                keysOff = value;
                spaceHeld = false; spaceUsed = true; heldArrows.Clear(); arrowPollOk.Clear();     // 누르던 키 상태도 버림
                if (onionHoldKey != KeyCode.None) EndOnionHold();
            }
        }

        void HookPanel(IPanel p)
        {
            if (p == null || hookedPanel == p) return;
            UnhookPanel();
            hookedPanel = p;
            p.visualTree.RegisterCallback<KeyDownEvent>(PanelKeyDown, TrickleDown.TrickleDown);
            p.visualTree.RegisterCallback<KeyUpEvent>(PanelKeyUp, TrickleDown.TrickleDown);
            p.visualTree.RegisterCallback<NavigationMoveEvent>(PanelNav, TrickleDown.TrickleDown);
        }

        /// <summary>변형 중 방향키가 UI 포커스 이동(다른 버튼으로 넘어감)이 되지 않게 막음 — 포커스가 편집기를 떠나 방향키가 끊기던 원인.</summary>
        void PanelNav(NavigationMoveEvent e)
        {
            if (!Open || KeysOff || xf == null || TextFocus) return;
            e.StopPropagation();
            hookedPanel?.focusController?.IgnoreEvent(e);
        }

        void UnhookPanel()
        {
            if (hookedPanel == null) return;
            hookedPanel.visualTree.UnregisterCallback<KeyDownEvent>(PanelKeyDown, TrickleDown.TrickleDown);
            hookedPanel.visualTree.UnregisterCallback<KeyUpEvent>(PanelKeyUp, TrickleDown.TrickleDown);
            hookedPanel.visualTree.UnregisterCallback<NavigationMoveEvent>(PanelNav, TrickleDown.TrickleDown);
            hookedPanel = null;
        }

        /// <summary>편집기 안에서 일어난 키는 편집기 자체 처리기가 받음 — 여기선 밖(또는 포커스 없음)만.</summary>
        bool OutsideEditor(EventBase e)
        {
            if (!(e.target is VisualElement v)) return true;
            if (v == Root || Root.Contains(v)) return false;
            if (IsTypingEl(v)) return false;     // 다른 곳의 글 입력 칸(숫자 칸 포함)
            return true;
        }

        void PanelKeyDown(KeyDownEvent e) { if (Open && !KeysOff && OutsideEditor(e)) OnKey(e); }
        void PanelKeyUp(KeyUpEvent e) { if (Open && !KeysOff && OutsideEditor(e)) OnKeyUp(e); }

        static readonly (KeyCode, Keys.K)[] ARROWS = { (KeyCode.LeftArrow, Keys.K.Left), (KeyCode.RightArrow, Keys.K.Right), (KeyCode.UpArrow, Keys.K.Up), (KeyCode.DownArrow, Keys.K.Down) };
        static bool IsArrow(KeyCode k) => k == KeyCode.LeftArrow || k == KeyCode.RightArrow || k == KeyCode.UpArrow || k == KeyCode.DownArrow;

        /// <summary>눌려 있는 방향키를 합쳐 한 걸음(오른쪽+위 = 대각선, 반대끼리는 상쇄).</summary>
        void StepArrows()
        {
            int dx = (heldArrows.Contains(KeyCode.RightArrow) ? 1 : 0) - (heldArrows.Contains(KeyCode.LeftArrow) ? 1 : 0);
            int dy = (heldArrows.Contains(KeyCode.DownArrow) ? 1 : 0) - (heldArrows.Contains(KeyCode.UpArrow) ? 1 : 0);
            int s = shiftDown ? 10 : 1;
            if (dx != 0 || dy != 0) Nudge(new Vector2Int(dx * s, dy * s));
        }

        /// <summary>
        /// 방향키 연속 이동은 운영체제 키 반복을 쓰지 않고 직접 — Shift · 다른 방향키를 눌렀다 떼도 멈추지 않음.
        /// 처음 누르면 한 걸음, 0.28초 뒤부터 초당 30걸음.
        /// </summary>
        void TickArrows(float dt)
        {
            if (xf == null || KeysOff || TextFocus) { heldArrows.Clear(); arrowPollOk.Clear(); return; }
            // 키보드를 직접 읽을 수 있으면 방향키는 전부 직접 읽기로(화면 키 이벤트 · 키 반복 · 포커스 이동에 흔들리지 않음)
            if (Keys.CanPoll)
            {
                bool fresh = false;
                foreach (var (kc, kk) in ARROWS)
                {
                    bool h = Keys.Held(kk);
                    if (h && heldArrows.Add(kc)) fresh = true;
                    else if (!h) heldArrows.Remove(kc);
                }
                shiftDown = Keys.Held(Keys.K.Shift);
                if (heldArrows.Count == 0) return;
                if (fresh) { StepArrows(); arrowRep = 0.28f; return; }      // 처음 누름 = 한 걸음, 0.28초 뒤부터 연속
                arrowRep -= dt;
                int g = 0;
                while (arrowRep <= 0 && g++ < 10) { StepArrows(); arrowRep += 1f / 30f; }
                return;
            }
            if (heldArrows.Count == 0) return;
            // 떼었는지 판단 — 키보드 직접 읽기는 ‘한 번이라도 눌림을 읽은 키’ 만 믿는다.
            // (MFS 처럼 Input System 이 키 상태를 늦게 · 못 읽는 프로젝트에선 눌렀는데도 ‘안 눌림’ 으로 읽혀 한 칸만 가고 멈췄다)
            // 직접 읽기를 못 믿으면: 키 반복 이벤트가 0.7초 넘게 안 오면 뗀 것으로 봄(떼는 이벤트는 OnKeyUp 이 바로 처리).
            float now = Time.unscaledTime;
            arrowGone.Clear();
            foreach (var k in heldArrows)
            {
                bool polled = Keys.CanPoll && Keys.Held(k == KeyCode.LeftArrow ? Keys.K.Left : k == KeyCode.RightArrow ? Keys.K.Right : k == KeyCode.UpArrow ? Keys.K.Up : Keys.K.Down);
                if (polled) { arrowPollOk.Add(k); continue; }
                float seen = arrowSeen.TryGetValue(k, out var t) ? t : now;
                if (arrowPollOk.Contains(k) ? now - seen > 0.1f : now - seen > 0.7f) arrowGone.Add(k);
            }
            foreach (var k in arrowGone) { heldArrows.Remove(k); arrowPollOk.Remove(k); }
            if (Keys.CanPoll && arrowPollOk.Count > 0) shiftDown = Keys.Held(Keys.K.Shift);
            arrowRep -= dt;
            int guard = 0;
            while (arrowRep <= 0 && heldArrows.Count > 0 && guard++ < 10) { StepArrows(); arrowRep += 1f / 30f; }
        }

        void OnKey(KeyDownEvent e)
        {
            if (!Open || KeysOff) return;
            if (e.keyCode == KeyCode.LeftShift || e.keyCode == KeyCode.RightShift) shiftDown = true;
            else shiftDown = e.shiftKey;
            if (capId != null) { Capture(e); e.StopPropagation(); return; }     // 단축키 바꾸는 중: 다음 키를 그 동작에
            if (TextFocus || IsTypingEl(e.target as VisualElement)) return;     // 글 입력 중: 단축키는 하나도 안 받음(글자가 칸으로 감)
            if (xf != null && !e.altKey)
            {
                // Ctrl · Shift 를 같이 눌러도 옮김(Shift = 10px). 키 반복(같은 키가 또 옴)은 무시하고 TickArrows 가 굴림
                if (IsArrow(e.keyCode) && Keys.CanPoll) { e.StopPropagation(); return; }      // 직접 읽기(TickArrows)가 처리
                if (IsArrow(e.keyCode)) { arrowSeen[e.keyCode] = Time.unscaledTime; if (heldArrows.Add(e.keyCode)) { arrowPollOk.Remove(e.keyCode); StepArrows(); arrowRep = 0.28f; } e.StopPropagation(); return; }
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { CommitTransform(); e.StopPropagation(); return; }
            }
            if (poly != null)
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { ClosePoly(); e.StopPropagation(); return; }
                if (e.keyCode == KeyCode.Backspace) { poly.RemoveAt(poly.Count - 1); if (poly.Count == 0) poly = null; overlay.MarkDirtyRepaint(); e.StopPropagation(); return; }
            }
            var combo = Combo(e.keyCode, e.ctrlKey || e.commandKey, e.shiftKey, e.altKey);
            if (combo == null || !lookup.TryGetValue(combo, out var id)) return;
            if (id == "play") { if (!spaceHeld) { spaceHeld = true; spaceUsed = false; playKey = e.keyCode; } e.StopPropagation(); return; }
            // 같은 누름을 키보드 직접 읽기(PollKeys)가 방금 처리했으면 건너뜀(두 번 실행 방지)
            float now = Time.unscaledTime;
            if (polledAt.TryGetValue(e.keyCode, out float pt) && now - pt < 0.15f) { e.StopPropagation(); return; }
            eventAt[e.keyCode] = now;
            Dispatch(id, e.keyCode);
            e.StopPropagation();
        }

        void Dispatch(string id, KeyCode code)
        {
            if (id == "onionViewPrev" || id == "onionViewNext" || id == "onionViewAll")
            {
                OnionViewKey(id == "onionViewPrev" ? 1 : id == "onionViewNext" ? 2 : 0, code);
                return;
            }
            Do(id);
        }
        readonly List<(string combo, string id, KeyCode code)> lookupList = new List<(string, string, KeyCode)>();

        static KeyCode CodeOf(string combo)
        {
            if (string.IsNullOrEmpty(combo)) return KeyCode.None;
            int i = combo.LastIndexOf('+');
            string k = i >= 0 && i < combo.Length - 1 ? combo.Substring(i + 1) : combo;
            return Enum.TryParse(k, out KeyCode c) ? c : KeyCode.None;
        }

        /// <summary>입력기와 상관없는 키만(방향키 · 스페이스 · Enter · Esc · 지우기는 화면 이벤트가 늘 옴, 특별 처리도 있음).</summary>
        static bool Pollable(KeyCode c) => c != KeyCode.None && !IsArrow(c) && c != KeyCode.Space && c != KeyCode.Return && c != KeyCode.KeypadEnter
            && c != KeyCode.Escape && c != KeyCode.Backspace && c != KeyCode.Delete && c != KeyCode.Tab;

        void PollKeys()
        {
            if (!Keys.CanPoll) return;
            // 누르고 보기(어니언) — 떼는 소식이 빠져도 풀리게
            if (onionHoldKey != KeyCode.None && !Keys.CodeHeld(onionHoldKey)) EndOnionHold();
            if (KeysOff || capId != null || TextFocus || renameTf != null) return;
            if (Root.panel == null || Root.resolvedStyle.display == DisplayStyle.None) return;
            bool ctrl = Keys.Held(Keys.K.Ctrl), shift = Keys.Held(Keys.K.Shift), alt = Keys.AltHeld();
            float now = Time.unscaledTime;
            (string id, KeyCode code) hit = (null, KeyCode.None);
            foreach (var (combo, id, code) in lookupList)
            {
                if (!Keys.CodeDown(code)) continue;
                if (Combo(code, ctrl, shift, alt) != combo) continue;
                if (eventAt.TryGetValue(code, out float et) && now - et < 0.15f) continue;     // 화면 이벤트가 이미 처리
                hit = (id, code);
                break;
            }
            if (hit.id == null) return;
            polledAt[hit.code] = now;
            Dispatch(hit.id, hit.code);
        }

        /// <summary>단축키 동작 실행.</summary>
        void Do(string id)
        {
            switch (id)
            {
                case "save": Save(); break;
                case "undo": Undo(); break;
                case "redo": Redo(); break;
                case "zoomIn": Zoom(1, null); break;
                case "zoomOut": Zoom(-1, null); break;
                case "fit": FitZoom(); Layout(); break;
                case "pen": SetTool(Tool.Pen); break;
                case "eraser": SetTool(Tool.Eraser); break;
                case "picker": SetTool(Tool.Picker); break;
                case "fill": SetTool(Tool.Fill); break;
                case "line": SetTool(Tool.Line); break;
                case "rect": SetTool(Tool.Rect); break;
                case "hand": SetTool(Tool.Hand); break;
                case "selRect": SetTool(Tool.SelRect); break;
                case "lasso": SetTool(Tool.Lasso); break;
                case "lassoFill": SetTool(Tool.LassoFill); break;
                case "lassoErase": SetTool(Tool.LassoErase); break;
                case "blend": SetTool(Tool.Blend); break;
                case "polyLasso": SetTool(Tool.Poly); break;
                case "selAll": SelectAll(); break;
                case "deselect": Deselect(); break;
                case "selInvert": InvertSel(); break;
                case "delSel": DeleteSel(); break;
                case "transform": BeginTransform(); break;
                case "copy": Copy(false); break;
                case "cut": Copy(true); break;
                case "paste": Paste(false); break;
                case "pasteNew": Paste(true); break;
                case "copyLayers": CopyLayers(); break;
                case "pasteLayers": PasteLayers(); break;
                case "alignLayer": AlignLayer(); break;
                case "saveFolder": OpenSaveFolder(); break;
                case "exportSheet": ExportSheet(); break;
                case "exportPanel": ToggleExport(); break;
                case "toolNext": StepTool(1); break;
                case "toolPrev": StepTool(-1); break;
                case "mirror": mirror = !mirror; Refresh(); break;
                case "grid": ToggleGrid(); break;
                case "onion": onion = !onion; OnionChanged(); break;
                case "onionStyle": NextOnionStyle(); break;
                case "onionPos": onionOver = !onionOver; OnionChanged(); break;
                case "onionHoldMode": ToggleOnionHold(); break;
                case "brushDown": brush = Math.Max(1, brush - 1); Refresh(); break;
                case "brushUp": brush = Math.Min(16, brush + 1); Refresh(); break;
                case "black": colors.SetMain(new Color32(0, 0, 0, 255)); Say("색 = 검정"); break;
                case "white": colors.SetMain(new Color32(255, 255, 255, 255)); Say("색 = 흰색"); break;
                case "swapColor": colors.Swap(); break;
                case "clearColor": colors.UseClear = !colors.UseClear; colors.SetMain(colors.Main, true); break;
                case "prevFrame": Go(fi > 0 ? fi - 1 : frames.Count - 1); break;
                case "nextFrame": Go(fi < frames.Count - 1 ? fi + 1 : 0); break;
                case "firstFrame": Go(0); break;
                case "lastFrame": Go(frames.Count - 1); break;
                case "rowUp": ri = Math.Min(rows.Count - 1, ri + 1); Refresh(); break;
                case "rowDown": ri = Math.Max(0, ri - 1); Refresh(); break;
                case "addFrame": AddFrame(fi, false); break;
                case "dupFrame": DupFrames(); break;
                case "delFrame": DelFrame(); break;
                case "addLayer": AddRow(); break;
                case "celHold": CelHold(); break;
                case "celClear": CelClear(); break;
                case "durDown": SetDur(d => d - 1); break;
                case "durUp": SetDur(d => d + 1); break;
                case "keysPanel": ToggleKeys(); break;
                case "importRefresh": BuildImports(); break;
                case "onionMore": onionPrevField.value = Mathf.Clamp(onionPrev + 1, 0, 3); onionField.value = Mathf.Clamp(onionNext + 1, 0, 3); if (!onion) { onion = true; OnionChanged(); } break;
                case "onionLess": onionPrevField.value = Mathf.Clamp(onionPrev - 1, 0, 3); onionField.value = Mathf.Clamp(onionNext - 1, 0, 3); break;
                case "loop": loop = !loop; once = !loop; dirty = true; PushLive(); Refresh(); break;
                case "addFrameEnd": AddFrame(frames.Count - 1, false); break;
                case "frameLeft": MoveFrame(-1); break;
                case "frameRight": MoveFrame(1); break;
                case "selAllFrames": SelAllFrames(); break;
                case "selAllRows": SelAllRows(); break;
                case "tlSelClear": ClearTlSel(); break;
                case "celNew": CelNew(); break;
                case "celUnlink": CelUnlink(); break;
                case "shareAll": CelShareAll(); break;
                case "delLayer": DelRow(); break;
                case "layerUp": MoveRow(1); break;
                case "layerDown": MoveRow(-1); break;
                case "layerVis": if (R != null) { bool v = !R.Visible; RowProp(r => r.Visible = v); } break;
                case "layerLock": if (R != null) { bool v = !R.Locked; RowProp(r => r.Locked = v); } break;
                case "layerClip": if (R != null) { bool v = !R.Clip; RowProp(r => r.Clip = v); } break;
                case "renameLayer": if (rows.Count > 0 && !readOnly) { renameReq = true; RebuildTimeline(); } break;
                case "splitLayers": SplitLayersToFrames(); break;
                case "cycleAlign": CycleAlign(); Say("정렬 방식: " + ALIGN[(int)alignMode]); break;
                case "pin": Pin = !Pin; Refresh(); break;
                case "help": helpBox.style.display = helpBox.resolvedStyle.display == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None; break;
            }
        }

        // ───────── 단축키 설정(작업실 · 편집기 공통) ─────────
        /// <summary>(id, 이름, 기본 키 1, 기본 키 2). 키 = ‘Ctrl+Shift+Alt+KeyCode’ 이름.</summary>
        static readonly (string id, string name, string k1, string k2)[] ACTIONS =
        {
            ("#", "파일 · 창", null, null),
            ("save", "저장", "Ctrl+S", null), ("saveFolder", "저장 폴더 열기", null, null), ("exportSheet", "시트 내보내기(PNG + json)", null, null), ("exportPanel", "내보내기 칸 열기 · 닫기", null, null), ("keysPanel", "단축키 창 열기 · 닫기", null, null),
            ("help", "도움말", null, null), ("importRefresh", "가져오기 목록 새로 고침", null, null),
            ("undo", "되돌리기", "Ctrl+Z", null), ("redo", "다시", "Ctrl+Y", "Ctrl+Shift+Z"),
            ("#", "그리기 도구", null, null),
            ("pen", "펜", "B", null), ("eraser", "지우개", "E", null), ("picker", "스포이드", "I", null), ("fill", "채우기", "G", null),
            ("line", "직선", "L", null), ("rect", "사각", "U", null), ("hand", "손", "H", null),
            ("lassoFill", "올가미 칠하기", "Shift+A", null), ("lassoErase", "올가미 지우기", "Shift+E", null), ("blend", "톤 잇기", "Shift+B", null),
            ("toolNext", "아래 도구로", "S", null), ("toolPrev", "위 도구로", "D", null),
            ("brushDown", "굵기 −", "Z", "LeftBracket"), ("brushUp", "굵기 +", "X", "RightBracket"), ("mirror", "좌우 대칭", "M", null),
            ("#", "선택 · 옮기기", null, null),
            ("selRect", "사각 선택", "R", null), ("lasso", "올가미", "A", null), ("polyLasso", "꺾은선 선택", "Q", null),
            ("selAll", "전체 선택", "Ctrl+A", null), ("deselect", "선택 해제", "Ctrl+D", null), ("selInvert", "선택 반전", "Ctrl+Shift+I", null),
            ("transform", "자유 변형(옮기기 · 크기 — 고른 칸 전부)", "Ctrl+T", null), ("delSel", "선택 영역 지우기", "Delete", null),
            ("copy", "복사(고른 영역 · 없으면 칸 전체)", "Ctrl+C", null), ("cut", "잘라내기", "Ctrl+X", null),
            ("paste", "붙여넣기(지금 레이어)", "Ctrl+V", null), ("pasteNew", "새 레이어로 붙여넣기", "Ctrl+Shift+V", null),
            ("copyLayers", "레이어 통째 복사(고른 레이어들 · 모든 프레임)", "Ctrl+Alt+C", null), ("pasteLayers", "레이어 통째 끼워 넣기(다른 동작에도)", "Ctrl+Alt+V", null),
            ("#", "색", null, null),
            ("black", "색 = 검정", "F", null), ("white", "색 = 흰색", null, null), ("swapColor", "메인 · 서브 바꾸기", null, null), ("clearColor", "투명색 켜기 · 끄기", null, null),
            ("#", "보기", null, null),
            ("zoomIn", "확대", "Ctrl+Equals", "Ctrl+KeypadPlus"), ("zoomOut", "축소", "Ctrl+Minus", "Ctrl+KeypadMinus"), ("fit", "화면에 맞추기", null, null),
            ("grid", "격자", null, null), ("onion", "어니언 켜기 · 끄기", "O", null), ("onionMore", "어니언 장 수 +(이전 · 다음)", null, null), ("onionLess", "어니언 장 수 −(이전 · 다음)", null, null),
            ("onionStyle", "어니언 보기 방식(윤곽선 · 명암 경계선 · 실루엣 · 단색 명암 · 예전 합성)", null, null), ("onionPos", "어니언 위에 · 아래에", null, null),
            ("onionViewPrev", "어니언 이전(빨강)만 보기", "Alpha3", null), ("onionViewNext", "어니언 다음(파랑)만 보기", "Alpha4", null),
            ("onionViewAll", "어니언 전부 보기", "Alpha5", null), ("onionHoldMode", "어니언 보기 키: 누르고 보기 · 계속 보기", "Alpha6", null),
            ("#", "재생 · 프레임", null, null),
            ("play", "재생 · 정지(누른 채 끌면 손)", "Space", null), ("loop", "반복 · 한 번만", null, null),
            ("prevFrame", "이전 프레임", "LeftArrow", "Comma"), ("nextFrame", "다음 프레임", "RightArrow", "Period"), ("firstFrame", "첫 프레임", null, null), ("lastFrame", "마지막 프레임", null, null),
            ("durDown", "길이 −1f(고른 프레임)", null, null), ("durUp", "길이 +1f(고른 프레임)", null, null),
            ("addFrameEnd", "끝에 빈 프레임", null, null), ("addFrame", "지금 뒤에 빈 프레임 삽입", null, null), ("dupFrame", "프레임 복제(고른 것)", null, null), ("delFrame", "프레임 삭제(고른 것)", null, null),
            ("frameLeft", "프레임 앞으로 옮김", null, null), ("frameRight", "프레임 뒤로 옮김", null, null),
            ("selAllFrames", "프레임 모두 고르기", null, null), ("tlSelClear", "고른 프레임 · 레이어 풀기", null, null),
            ("#", "칸", null, null),
            ("celNew", "칸 = 새 그림", null, null), ("celHold", "앞 그림 유지", null, null), ("celUnlink", "연결 끊기", null, null), ("celClear", "칸 비우기", null, null),
            ("shareAll", "모든 프레임 같은 그림", null, null),
            ("#", "레이어", null, null),
            ("rowUp", "위 레이어 고르기", "UpArrow", null), ("rowDown", "아래 레이어 고르기", "DownArrow", null),
            ("addLayer", "레이어 추가", null, null), ("delLayer", "레이어 삭제(고른 것)", null, null),
            ("layerUp", "레이어 위로 옮김", null, null), ("layerDown", "레이어 아래로 옮김", null, null), ("selAllRows", "레이어 모두 고르기", null, null),
            ("layerVis", "보임 · 숨김(고른 것)", null, null), ("layerLock", "잠금(고른 것)", null, null), ("layerClip", "클리핑(고른 것)", null, null),
            ("renameLayer", "레이어 이름 바꾸기", null, null), ("splitLayers", "레이어 → 프레임 나누기", null, null),
            ("alignLayer", "레이어 자동 정렬", null, null), ("cycleAlign", "정렬 방식 바꾸기(원본 · 발밑 · 몸통)", null, null),
            ("#", "결투 · 미리보기", null, null),
            ("pin", "캐릭터가 이 동작 고정", null, null),
        };

        static string KeyDir => Path.Combine(KitPaths.Data, "editor-keys");
        static string KeyFile => Path.Combine(KeyDir, "current.txt");

        static string Combo(KeyCode k, bool ctrl, bool shift, bool alt)
        {
            if (k == KeyCode.None || k == KeyCode.LeftControl || k == KeyCode.RightControl || k == KeyCode.LeftShift || k == KeyCode.RightShift
                || k == KeyCode.LeftAlt || k == KeyCode.RightAlt || k == KeyCode.LeftCommand || k == KeyCode.RightCommand || k == KeyCode.AltGr) return null;
            return (ctrl ? "Ctrl+" : "") + (shift ? "Shift+" : "") + (alt ? "Alt+" : "") + k;
        }

        /// <summary>보기 좋은 이름(Comma → , 등).</summary>
        static string Pretty(string combo)
        {
            if (string.IsNullOrEmpty(combo)) return "—";
            return combo.Replace("Alpha", "").Replace("Keypad", "숫자판 ").Replace("LeftBracket", "[").Replace("RightBracket", "]").Replace("Comma", ",").Replace("Period", ".")
                .Replace("Equals", "=").Replace("Minus", "−").Replace("UpArrow", "↑").Replace("DownArrow", "↓").Replace("LeftArrow", "←").Replace("RightArrow", "→").Replace("Space", "Space");
        }

        void DefaultKeys()
        {
            keys.Clear();
            foreach (var a in ACTIONS) if (a.id != "#") keys[a.id] = new[] { a.k1, a.k2 };
            pickMod = "Alt"; selMod = "Ctrl";
        }

        void RebuildLookup()
        {
            lookup.Clear();
            foreach (var a in ACTIONS)
                if (keys.TryGetValue(a.id, out var ks))
                    foreach (var k in ks) if (!string.IsNullOrEmpty(k) && !lookup.ContainsKey(k)) lookup[k] = a.id;
            lookupList.Clear();
            foreach (var kv in lookup) { var c = CodeOf(kv.Key); if (Pollable(c)) lookupList.Add((kv.Key, kv.Value, c)); }
            // 도구 버튼 설명에 지금 키
            foreach (var (t, id) in new[] { (Tool.Pen, "pen"), (Tool.Eraser, "eraser"), (Tool.Picker, "picker"), (Tool.Fill, "fill"), (Tool.Line, "line"), (Tool.Rect, "rect"), (Tool.SelRect, "selRect"), (Tool.Lasso, "lasso"), (Tool.Poly, "polyLasso"), (Tool.Hand, "hand"), (Tool.LassoFill, "lassoFill"), (Tool.LassoErase, "lassoErase"), (Tool.Blend, "blend") })
                if (toolBtns.TryGetValue(t, out var b)) b.tooltip = $"{b.text} ({Pretty(keys[id][0])}) · 도구 위아래 {Pretty(keys["toolPrev"][0])}/{Pretty(keys["toolNext"][0])}";
        }

        static string Serialize(Dictionary<string, string[]> ks, string pick, string sel)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("@ver=").Append(KEYS_VER).Append('\n');
            sb.Append("@pick=").Append(pick).Append('\n').Append("@select=").Append(sel).Append('\n');
            foreach (var kv in ks) sb.Append(kv.Key).Append('=').Append(kv.Value[0] ?? "").Append('|').Append(kv.Value[1] ?? "").Append('\n');
            return sb.ToString();
        }
        static readonly (int ver, string id, string key)[] KEY_MIGRATE =
        {
            (2, "prevFrame", "LeftArrow"), (2, "nextFrame", "RightArrow"),
            (3, "onion", "O"),
            (6, "lassoFill", "Shift+A"), (6, "lassoErase", "Shift+E"),
            (7, "blend", "Shift+B"),
            (5, "onionViewPrev", "Alpha3"), (5, "onionViewNext", "Alpha4"), (5, "onionViewAll", "Alpha5"), (5, "onionHoldMode", "Alpha6"),
        };

        void Deserialize(string text)
        {
            DefaultKeys();
            int ver = 1;
            var inFile = new HashSet<string>();
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq), v = line.Substring(eq + 1);
                if (k == "@ver") { int.TryParse(v, out ver); continue; }
                if (k == "@pick") { if (MODS.Contains(v)) pickMod = v; continue; }
                if (k == "@select") { if (MODS.Contains(v)) selMod = v; continue; }
                if (!keys.ContainsKey(k)) continue;
                inFile.Add(k);
                var parts = v.Split('|');
                keys[k] = new[] { parts.Length > 0 && parts[0].Length > 0 ? parts[0] : null, parts.Length > 1 && parts[1].Length > 0 ? parts[1] : null };
            }
            // 파일에 없던 동작(새로 생긴 것)의 기본 키가 파일 속 동작의 키와 겹치면 비움 — 원래 쓰던 키를 빼앗지 않게
            var used = new HashSet<string>();
            foreach (var id in inFile) foreach (var kk in keys[id]) if (!string.IsNullOrEmpty(kk)) used.Add(kk);
            foreach (var id in keys.Keys.ToList())
            {
                if (inFile.Contains(id)) continue;
                var cur = keys[id];
                for (int j = 0; j < 2; j++) if (cur[j] != null && used.Contains(cur[j])) cur[j] = null;
            }
            foreach (var (mv, id, key) in KEY_MIGRATE)
            {
                if (ver >= mv || !keys.TryGetValue(id, out var cur)) continue;
                if (cur[0] == key || cur[1] == key || keys.Any(kv => kv.Value[0] == key || kv.Value[1] == key)) continue;
                if (cur[0] == null) cur[0] = key;
                else if (cur[1] == null) cur[1] = key;
                // 두 칸 다 직접 정해 두었으면 건드리지 않음
            }
        }

        void LoadKeys()
        {
            DefaultKeys();
            try { if (File.Exists(KeyFile)) Deserialize(File.ReadAllText(KeyFile)); } catch { }
            RebuildLookup();
        }

        void SaveKeys()
        {
            try { Directory.CreateDirectory(KeyDir); KitBackup.Before(KeyFile); File.WriteAllText(KeyFile, Serialize(keys, pickMod, selMod)); } catch (Exception e) { Say("단축키 저장 실패: " + e.Message); }
            RebuildLookup();
        }

        void Capture(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Escape) { capId = null; Say("단축키 바꾸기 취소"); BuildKeys(); return; }
            var combo = Combo(e.keyCode, e.ctrlKey || e.commandKey, e.shiftKey, e.altKey);
            if (combo == null) return;                    // 조합 키만 누른 상태 — 다음 키를 기다림
            // 같은 키를 쓰던 다른 동작에서는 뺀다
            string taken = null;
            foreach (var kv in keys)
                for (int i = 0; i < 2; i++)
                    if (kv.Value[i] == combo && !(kv.Key == capId && i == capSlot)) { kv.Value[i] = null; taken = kv.Key; }
            keys[capId][capSlot] = combo;
            Say(taken != null ? $"{Pretty(combo)} → ‘{NameOf(capId)}’ (‘{NameOf(taken)}’ 에서는 뺐어요)" : $"{Pretty(combo)} → ‘{NameOf(capId)}’");
            capId = null;
            SaveKeys();
            BuildKeys();
        }

        static string NameOf(string id) => ACTIONS.FirstOrDefault(a => a.id == id).name ?? id;

        /// <summary>Esc 처리: 단축키 바꾸는 중이면 취소, 단축키 창이 열려 있으면 닫기. 처리했으면 true.</summary>
        public bool BackHandled()
        {
            if (renameTf != null) { cancelRename?.Invoke(); return true; }
            if (xf != null) { CancelTransform(); return true; }
            if (poly != null) { poly = null; overlay.MarkDirtyRepaint(); return true; }
            if (selecting) { selecting = false; lasso.Clear(); overlay.MarkDirtyRepaint(); return true; }
            if (capId != null) { capId = null; BuildKeys(); Say("단축키 바꾸기 취소"); return true; }
            if (keyPanel != null && keyPanel.style.display == DisplayStyle.Flex) { keyPanel.style.display = DisplayStyle.None; return true; }
            if (impDlg != null && impDlg.style.display == DisplayStyle.Flex) { CloseImport(); return true; }
            if (ExportOpen) { CloseExport(); return true; }
            if (SaveOpen) { CloseSaveDlg(); return true; }
            return false;
        }

        void ToggleKeys()
        {
            if (keyPanel == null) MakeKeyPanel();
            bool show = keyPanel.style.display != DisplayStyle.Flex;
            keyPanel.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show) { keyPanel.BringToFront(); BuildKeys(); BuildPresets(); }
        }

        void MakeKeyPanel()
        {
            keyPanel = new VisualElement();
            keyPanel.AddToClassList("ae-keys");
            Root.Add(keyPanel);
            var hd = El(keyPanel, "ae-hd");
            Lbl(hd, "단축키 설정", "ae-title");
            Btn(hd, "초기값으로", () => { DefaultKeys(); SaveKeys(); BuildKeys(); Say("단축키를 초기값으로 되돌렸어요."); }, "처음 단축키로");
            Btn(hd, "닫기", () => { capId = null; keyPanel.style.display = DisplayStyle.None; }, "닫기 (Esc)");
            Lbl(keyPanel, "칸을 누르고 원하는 키(Ctrl · Shift · Alt 조합 가능)를 누르세요. Esc = 취소 · ✕ = 비우기. 바로 저장돼요.", "ae-note");
            var body = El(keyPanel, "ae-keys-body");
            var sv = new ScrollView(ScrollViewMode.Vertical); sv.AddToClassList("ae-keys-sv"); body.Add(sv);
            keyList = sv.contentContainer;
            var right = El(body, "ae-keys-side");
            Sec(right, "마우스 조합", "누른 채 클릭");
            ModRow(right, "스포이드", () => pickMod, v => pickMod = v);
            ModRow(right, "레이어 고르기", () => selMod, v => selMod = v);
            Sec(right, "프리셋", "지금 단축키를 이름 붙여 저장 · 불러오기");
            var pr = El(right, "ae-row");
            presetName = new TextField { value = "내 단축키" }; presetName.AddToClassList("ae-text"); pr.Add(presetName);
            Btn(pr, "지금 값 저장", SavePreset, "지금 단축키를 이 이름의 프리셋으로");
            presetList = El(right, "ae-col");
        }

        void ModRow(VisualElement p, string name, Func<string> get, Action<string> set)
        {
            var r = El(p, "ae-row");
            Lbl(r, name, "ae-k");
            Button b = null;
            b = Btn(r, get(), () => { int i = Array.IndexOf(MODS, get()); set(MODS[(i + 1) % MODS.Length]); b.text = get(); SaveKeys(); }, "누를 때마다 Alt → Ctrl → Shift");
        }

        void BuildKeys()
        {
            if (keyList == null) return;
            keyList.Clear();
            foreach (var a in ACTIONS)
            {
                var id = a.id;
                if (id == "#") { Lbl(keyList, a.name, "ae-key-sec"); continue; }
                var r = El(keyList, "ae-key-row");
                Lbl(r, a.name, "ae-key-n");
                for (int slot = 0; slot < 2; slot++)
                {
                    int sl = slot;
                    bool cap = capId == id && capSlot == sl;
                    var b = Btn(r, cap ? "키를 누르세요…" : Pretty(keys[id][sl]), () => { capId = id; capSlot = sl; BuildKeys(); Root.Focus(); }, sl == 0 ? "주 키" : "보조 키", "ae-key-b");
                    b.EnableInClassList("ae-btn--on", cap);
                }
                Btn(r, "✕", () => { keys[id][0] = keys[id][1] = null; SaveKeys(); BuildKeys(); }, "이 동작의 키 비우기");
            }
        }

        void SavePreset()
        {
            var name = (presetName.value ?? "").Trim();
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            if (name.Length == 0) { Say("프리셋 이름을 적어 주세요."); return; }
            try { Directory.CreateDirectory(KeyDir); File.WriteAllText(Path.Combine(KeyDir, "preset · " + name + ".txt"), Serialize(keys, pickMod, selMod)); Say($"프리셋 ‘{name}’ 저장"); }
            catch (Exception e) { Say("프리셋 저장 실패: " + e.Message); }
            BuildPresets();
        }

        void BuildPresets()
        {
            if (presetList == null) return;
            presetList.Clear();
            if (!Directory.Exists(KeyDir)) return;
            foreach (var f in Directory.GetFiles(KeyDir, "preset · *.txt").OrderBy(x => x))
            {
                string ff = f, nm = Path.GetFileNameWithoutExtension(f).Substring("preset · ".Length);
                var r = El(presetList, "ae-row");
                Lbl(r, nm, "ae-key-n");
                Btn(r, "불러오기", () => { try { Deserialize(File.ReadAllText(ff)); SaveKeys(); BuildKeys(); Say($"프리셋 ‘{nm}’ 불러옴"); MakeModsFresh(); } catch (Exception e) { Say("불러오기 실패: " + e.Message); } }, "이 프리셋의 단축키로");
                Btn(r, "삭제", () => { try { File.Delete(ff); } catch { } BuildPresets(); }, "프리셋 지우기");
            }
        }

        /// <summary>프리셋을 불러온 뒤 마우스 조합 버튼 글자 갱신(창을 다시 만듦).</summary>
        void MakeModsFresh()
        {
            if (keyPanel == null) return;
            bool shown = keyPanel.style.display == DisplayStyle.Flex;
            keyPanel.RemoveFromHierarchy();
            keyPanel = null;
            MakeKeyPanel();
            keyPanel.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            BuildKeys(); BuildPresets();
        }

        /// <summary>도구 줄에서 위 · 아래로 옮겨 고르기(S 아래 · D 위).</summary>
        void StepTool(int d)
        {
            int i = Array.IndexOf(TOOL_ORDER, tool);
            SetTool(TOOL_ORDER[(i + d + TOOL_ORDER.Length) % TOOL_ORDER.Length]);
        }

        void OnKeyUp(KeyUpEvent e)
        {
            if (KeysOff) return;
            if (TextFocus || IsTypingEl(e.target as VisualElement)) return;
            if (IsArrow(e.keyCode)) heldArrows.Remove(e.keyCode);
            if (onionHoldKey != KeyCode.None && e.keyCode == onionHoldKey) EndOnionHold();
            if (e.keyCode == KeyCode.LeftShift || e.keyCode == KeyCode.RightShift) shiftDown = false;
            if (e.keyCode != playKey || !spaceHeld) return;
            spaceHeld = false;
            if (!spaceUsed && !TextFocus) TogglePlay();       // 누르고 끌지 않았으면 재생 · 정지
            e.StopPropagation();
        }
    }
}
