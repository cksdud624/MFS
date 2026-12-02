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
    //SpriteEditor의 단축키: 키 입력 받기, 동작 실행, 키 설정 창
    public sealed partial class SpriteEditor
    {
        #region Event Handlers
        private void HandleKeyDown(KeyDownEvent e)
        {
            if (!Open || KeysOff) return;
            if (e.keyCode == KeyCode.LeftShift || e.keyCode == KeyCode.RightShift) _shiftDown = true;
            else _shiftDown = e.shiftKey;
            if (_capId != null) { CaptureKey(e); e.StopPropagation(); return; }     //단축키 바꾸는 중: 다음 키를 그 동작에
            if (TextFocus || IsTypingEl(e.target as VisualElement)) return;     //글 입력 중: 단축키는 하나도 안 받음(글자가 칸으로 감)
            if (_transform != null && !e.altKey)
            {
                //Ctrl · Shift 를 같이 눌러도 옮김(Shift = 10px). 키 반복(같은 키가 또 옴)은 무시하고 TickArrows 가 굴림
                if (IsArrow(e.keyCode) && Keys.CanPoll) { e.StopPropagation(); return; }      //직접 읽기(TickArrows)가 처리
                if (IsArrow(e.keyCode)) { _arrowSeen[e.keyCode] = Time.unscaledTime; if (_heldArrows.Add(e.keyCode)) { _arrowPollOk.Remove(e.keyCode); StepArrows(); _arrowRep = 0.28f; } e.StopPropagation(); return; }
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { CommitTransform(); e.StopPropagation(); return; }
            }
            if (_poly != null)
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { ClosePoly(); e.StopPropagation(); return; }
                if (e.keyCode == KeyCode.Backspace) { _poly.RemoveAt(_poly.Count - 1); if (_poly.Count == 0) _poly = null; _overlay.MarkDirtyRepaint(); e.StopPropagation(); return; }
            }
            var combo = Combo(e.keyCode, e.ctrlKey || e.commandKey, e.shiftKey, e.altKey);
            if (combo == null || !_lookup.TryGetValue(combo, out var id))
            {
                //2026/12/02 : Ctrl + Space 가 따로 정해져 있지 않으면 Space(재생 · 누른 채 끌면 손)처럼 받는다 — 누른 채 끌면 확대 · 축소
                if (e.keyCode != KeyCode.Space || !(e.ctrlKey || e.commandKey)) return;
                var plain = Combo(KeyCode.Space, false, e.shiftKey, e.altKey);
                if (plain == null || !_lookup.TryGetValue(plain, out id) || id != "play") return;
            }
            if (id == "play") { if (!_spaceHeld) { _spaceHeld = true; _spaceUsed = false; _playKey = e.keyCode; } e.StopPropagation(); return; }
            //같은 누름을 키보드 직접 읽기(PollKeys)가 방금 처리했으면 건너뜀(두 번 실행 방지)
            float now = Time.unscaledTime;
            if (_polledAt.TryGetValue(e.keyCode, out float pt) && now - pt < 0.15f) { e.StopPropagation(); return; }
            _eventAt[e.keyCode] = now;
            Dispatch(id, e.keyCode);
            e.StopPropagation();
        }

        private void HandleKeyUp(KeyUpEvent e)
        {
            if (KeysOff) return;
            if (TextFocus || IsTypingEl(e.target as VisualElement)) return;
            if (IsArrow(e.keyCode)) _heldArrows.Remove(e.keyCode);
            if (_onionHoldKey != KeyCode.None && e.keyCode == _onionHoldKey) EndOnionHold();
            if (e.keyCode == KeyCode.LeftShift || e.keyCode == KeyCode.RightShift) _shiftDown = false;
            if (e.keyCode != _playKey || !_spaceHeld) return;
            _spaceHeld = false;
            if (!_spaceUsed && !TextFocus) TogglePlay();       //누르고 끌지 않았으면 재생 · 정지
            e.StopPropagation();
        }

        private void HandlePanelKeyDown(KeyDownEvent e) { if (Open && !KeysOff && OutsideEditor(e)) HandleKeyDown(e); }
        private void HandlePanelKeyUp(KeyUpEvent e) { if (Open && !KeysOff && OutsideEditor(e)) HandleKeyUp(e); }

        /// <summary>변형 중 방향키가 UI 포커스 이동(다른 버튼으로 넘어감)이 되지 않게 막음 — 포커스가 편집기를 떠나 방향키가 끊기던 원인.</summary>
        private void HandlePanelNavigationMove(NavigationMoveEvent e)
        {
            if (!Open || KeysOff || _transform == null || TextFocus) return;
            e.StopPropagation();
            _hookedPanel?.focusController?.IgnoreEvent(e);
        }
        #endregion

        #region Private - Panel Hook
        private void HookPanel(IPanel p)
        {
            if (p == null || _hookedPanel == p) return;
            UnhookPanel();
            _hookedPanel = p;
            p.visualTree.RegisterCallback<KeyDownEvent>(HandlePanelKeyDown, TrickleDown.TrickleDown);
            p.visualTree.RegisterCallback<KeyUpEvent>(HandlePanelKeyUp, TrickleDown.TrickleDown);
            p.visualTree.RegisterCallback<NavigationMoveEvent>(HandlePanelNavigationMove, TrickleDown.TrickleDown);
        }

        private void UnhookPanel()
        {
            if (_hookedPanel == null) return;
            _hookedPanel.visualTree.UnregisterCallback<KeyDownEvent>(HandlePanelKeyDown, TrickleDown.TrickleDown);
            _hookedPanel.visualTree.UnregisterCallback<KeyUpEvent>(HandlePanelKeyUp, TrickleDown.TrickleDown);
            _hookedPanel.visualTree.UnregisterCallback<NavigationMoveEvent>(HandlePanelNavigationMove, TrickleDown.TrickleDown);
            _hookedPanel = null;
        }

        /// <summary>편집기 안에서 일어난 키는 편집기 자체 처리기가 받음 — 여기선 밖(또는 포커스 없음)만.</summary>
        private bool OutsideEditor(EventBase e)
        {
            if (!(e.target is VisualElement v)) return true;
            if (v == Root || Root.Contains(v)) return false;
            if (IsTypingEl(v)) return false;     //다른 곳의 글 입력 칸(숫자 칸 포함)
            return true;
        }
        #endregion

        #region Private - Arrow
        private static bool IsArrow(KeyCode k) => k == KeyCode.LeftArrow || k == KeyCode.RightArrow || k == KeyCode.UpArrow || k == KeyCode.DownArrow;

        /// <summary>눌려 있는 방향키를 합쳐 한 걸음(오른쪽+위 = 대각선, 반대끼리는 상쇄).</summary>
        private void StepArrows()
        {
            int dx = (_heldArrows.Contains(KeyCode.RightArrow) ? 1 : 0) - (_heldArrows.Contains(KeyCode.LeftArrow) ? 1 : 0);
            int dy = (_heldArrows.Contains(KeyCode.DownArrow) ? 1 : 0) - (_heldArrows.Contains(KeyCode.UpArrow) ? 1 : 0);
            int s = _shiftDown ? 10 : 1;
            if (dx != 0 || dy != 0) Nudge(new Vector2Int(dx * s, dy * s));
        }

        /// <summary>
        /// 방향키 연속 이동은 운영체제 키 반복을 쓰지 않고 직접 — Shift · 다른 방향키를 눌렀다 떼도 멈추지 않음.
        /// 처음 누르면 한 걸음, 0.28초 뒤부터 초당 30걸음.
        /// </summary>
        private void TickArrows(float dt)
        {
            if (_transform == null || KeysOff || TextFocus) { _heldArrows.Clear(); _arrowPollOk.Clear(); return; }
            //키보드를 직접 읽을 수 있으면 방향키는 전부 직접 읽기로(화면 키 이벤트 · 키 반복 · 포커스 이동에 흔들리지 않음)
            if (Keys.CanPoll)
            {
                bool fresh = false;
                foreach (var (kc, kk) in Arrows)
                {
                    bool h = Keys.Held(kk);
                    if (h && _heldArrows.Add(kc)) fresh = true;
                    else if (!h) _heldArrows.Remove(kc);
                }
                _shiftDown = Keys.Held(Keys.K.Shift);
                if (_heldArrows.Count == 0) return;
                if (fresh) { StepArrows(); _arrowRep = 0.28f; return; }      //처음 누름 = 한 걸음, 0.28초 뒤부터 연속
                _arrowRep -= dt;
                int g = 0;
                while (_arrowRep <= 0 && g++ < 10) { StepArrows(); _arrowRep += 1f / 30f; }
                return;
            }
            if (_heldArrows.Count == 0) return;
            //떼었는지 판단 — 키보드 직접 읽기는 ‘한 번이라도 눌림을 읽은 키’ 만 믿는다.
            //(MFS 처럼 Input System 이 키 상태를 늦게 · 못 읽는 프로젝트에선 눌렀는데도 ‘안 눌림’ 으로 읽혀 한 칸만 가고 멈췄다)
            //직접 읽기를 못 믿으면: 키 반복 이벤트가 0.7초 넘게 안 오면 뗀 것으로 봄(떼는 이벤트는 HandleKeyUp 이 바로 처리).
            float now = Time.unscaledTime;
            _arrowGone.Clear();
            foreach (var k in _heldArrows)
            {
                bool polled = Keys.CanPoll && Keys.Held(k == KeyCode.LeftArrow ? Keys.K.Left : k == KeyCode.RightArrow ? Keys.K.Right : k == KeyCode.UpArrow ? Keys.K.Up : Keys.K.Down);
                if (polled) { _arrowPollOk.Add(k); continue; }
                float seen = _arrowSeen.TryGetValue(k, out var t) ? t : now;
                if (_arrowPollOk.Contains(k) ? now - seen > 0.1f : now - seen > 0.7f) _arrowGone.Add(k);
            }
            foreach (var k in _arrowGone) { _heldArrows.Remove(k); _arrowPollOk.Remove(k); }
            if (Keys.CanPoll && _arrowPollOk.Count > 0) _shiftDown = Keys.Held(Keys.K.Shift);
            _arrowRep -= dt;
            int guard = 0;
            while (_arrowRep <= 0 && _heldArrows.Count > 0 && guard++ < 10) { StepArrows(); _arrowRep += 1f / 30f; }
        }
        #endregion

        #region Private - Dispatch
        private void Dispatch(string id, KeyCode code)
        {
            if (id == "onionViewPrev" || id == "onionViewNext" || id == "onionViewAll")
            {
                OnionViewKey(id == "onionViewPrev" ? 1 : id == "onionViewNext" ? 2 : 0, code);
                return;
            }
            RunAction(id);
        }

        private static KeyCode CodeOf(string combo)
        {
            if (string.IsNullOrEmpty(combo)) return KeyCode.None;
            int i = combo.LastIndexOf('+');
            string k = i >= 0 && i < combo.Length - 1 ? combo.Substring(i + 1) : combo;
            return Enum.TryParse(k, out KeyCode c) ? c : KeyCode.None;
        }

        /// <summary>입력기와 상관없는 키만(방향키 · 스페이스 · Enter · Esc · 지우기는 화면 이벤트가 늘 옴, 특별 처리도 있음).</summary>
        private static bool Pollable(KeyCode c) => c != KeyCode.None && !IsArrow(c) && c != KeyCode.Space && c != KeyCode.Return && c != KeyCode.KeypadEnter
            && c != KeyCode.Escape && c != KeyCode.Backspace && c != KeyCode.Delete && c != KeyCode.Tab;

        private void PollKeys()
        {
            if (!Keys.CanPoll) return;
            //누르고 보기(어니언) — 떼는 소식이 빠져도 풀리게
            if (_onionHoldKey != KeyCode.None && !Keys.CodeHeld(_onionHoldKey)) EndOnionHold();
            if (KeysOff || _capId != null || TextFocus || _renameTf != null) return;
            if (Root.panel == null || Root.resolvedStyle.display == DisplayStyle.None) return;
            bool ctrl = Keys.Held(Keys.K.Ctrl), shift = Keys.Held(Keys.K.Shift), alt = Keys.AltHeld();
            float now = Time.unscaledTime;
            (string id, KeyCode code) hit = (null, KeyCode.None);
            foreach (var (combo, id, code) in _lookupList)
            {
                if (!Keys.CodeDown(code)) continue;
                if (Combo(code, ctrl, shift, alt) != combo) continue;
                if (_eventAt.TryGetValue(code, out float et) && now - et < 0.15f) continue;     //화면 이벤트가 이미 처리
                hit = (id, code);
                break;
            }
            if (hit.id == null) return;
            _polledAt[hit.code] = now;
            Dispatch(hit.id, hit.code);
        }

        /// <summary>단축키 동작 실행.</summary>
        private void RunAction(string id)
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
                case "flipH": FlipH(false); break;
                case "flipHAll": FlipH(true); break;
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
                case "mirror": _mirror = !_mirror; Refresh(); break;
                case "grid": ToggleGrid(); break;
                case "onion": _onion = !_onion; OnionChanged(); break;
                case "onionStyle": NextOnionStyle(); break;
                case "onionPos": _onionOver = !_onionOver; OnionChanged(); break;
                case "onionHoldMode": ToggleOnionHold(); break;
                case "brushDown": _brush = Math.Max(1, _brush - 1); Refresh(); break;
                case "brushUp": _brush = Math.Min(16, _brush + 1); Refresh(); break;
                case "black": _colors.SetMain(new Color32(0, 0, 0, 255)); Say("색 = 검정"); break;
                case "white": _colors.SetMain(new Color32(255, 255, 255, 255)); Say("색 = 흰색"); break;
                case "swapColor": _colors.Swap(); break;
                case "clearColor": _colors.UseClear = !_colors.UseClear; _colors.SetMain(_colors.Main, true); break;
                case "prevFrame": GoToFrame(_frameIndex > 0 ? _frameIndex - 1 : _frames.Count - 1); break;
                case "nextFrame": GoToFrame(_frameIndex < _frames.Count - 1 ? _frameIndex + 1 : 0); break;
                case "firstFrame": GoToFrame(0); break;
                case "lastFrame": GoToFrame(_frames.Count - 1); break;
                case "rowUp": _rowIndex = Math.Min(_rows.Count - 1, _rowIndex + 1); Refresh(); break;
                case "rowDown": _rowIndex = Math.Max(0, _rowIndex - 1); Refresh(); break;
                case "addFrame": AddFrame(_frameIndex, false); break;
                case "dupFrame": DupFrames(); break;
                case "delFrame": DelFrame(); break;
                case "addLayer": AddRow(); break;
                case "celHold": CelHold(); break;
                case "celClear": CelClear(); break;
                case "durDown": SetDur(d => d - 1); break;
                case "durUp": SetDur(d => d + 1); break;
                case "keysPanel": ToggleKeys(); break;
                case "importRefresh": BuildImports(); break;
                case "onionMore": _onionPrevField.value = Mathf.Clamp(_onionPrev + 1, 0, 3); _onionNextField.value = Mathf.Clamp(_onionNext + 1, 0, 3); if (!_onion) { _onion = true; OnionChanged(); } break;
                case "onionLess": _onionPrevField.value = Mathf.Clamp(_onionPrev - 1, 0, 3); _onionNextField.value = Mathf.Clamp(_onionNext - 1, 0, 3); break;
                case "loop": _loop = !_loop; _once = !_loop; _dirty = true; PushLive(); Refresh(); break;
                case "addFrameEnd": AddFrame(_frames.Count - 1, false); break;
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
                case "layerVis": if (CurRow != null) { bool v = !CurRow.Visible; RowProp(r => r.Visible = v); } break;
                case "layerLock": if (CurRow != null) { bool v = !CurRow.Locked; RowProp(r => r.Locked = v); } break;
                case "layerClip": if (CurRow != null) { bool v = !CurRow.Clip; RowProp(r => r.Clip = v); } break;
                case "renameLayer": if (_rows.Count > 0 && !_readOnly) { _renameReq = true; RebuildTimeline(); } break;
                case "splitLayers": SplitLayersToFrames(); break;
                case "cycleAlign": CycleAlign(); Say("정렬 방식: " + AlignNames[(int)_alignMode]); break;
                case "pin": Pin = !Pin; Refresh(); break;
                case "help": _helpBox.style.display = _helpBox.resolvedStyle.display == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None; break;
            }
        }
        #endregion

        #region Private - Binding
        private static string Combo(KeyCode k, bool ctrl, bool shift, bool alt)
        {
            if (k == KeyCode.None || k == KeyCode.LeftControl || k == KeyCode.RightControl || k == KeyCode.LeftShift || k == KeyCode.RightShift
                || k == KeyCode.LeftAlt || k == KeyCode.RightAlt || k == KeyCode.LeftCommand || k == KeyCode.RightCommand || k == KeyCode.AltGr) return null;
            return (ctrl ? "Ctrl+" : "") + (shift ? "Shift+" : "") + (alt ? "Alt+" : "") + k;
        }

        /// <summary>보기 좋은 이름(Comma → , 등).</summary>
        private static string Pretty(string combo)
        {
            if (string.IsNullOrEmpty(combo)) return "—";
            return combo.Replace("Alpha", "").Replace("Keypad", "숫자판 ").Replace("LeftBracket", "[").Replace("RightBracket", "]").Replace("Comma", ",").Replace("Period", ".")
                .Replace("Equals", "=").Replace("Minus", "−").Replace("UpArrow", "↑").Replace("DownArrow", "↓").Replace("LeftArrow", "←").Replace("RightArrow", "→").Replace("Space", "Space");
        }

        private void DefaultKeys()
        {
            _keys.Clear();
            foreach (var a in Actions) if (a.id != "#") _keys[a.id] = new[] { a.k1, a.k2 };
            _pickMod = "Alt"; _selMod = "Ctrl";
        }

        private void RebuildLookup()
        {
            _lookup.Clear();
            foreach (var a in Actions)
                if (_keys.TryGetValue(a.id, out var ks))
                    foreach (var k in ks) if (!string.IsNullOrEmpty(k) && !_lookup.ContainsKey(k)) _lookup[k] = a.id;
            _lookupList.Clear();
            foreach (var kv in _lookup) { var c = CodeOf(kv.Key); if (Pollable(c)) _lookupList.Add((kv.Key, kv.Value, c)); }
            //도구 버튼 설명에 지금 키
            foreach (var (t, id) in new[] { (Tool.Pen, "pen"), (Tool.Eraser, "eraser"), (Tool.Picker, "picker"), (Tool.Fill, "fill"), (Tool.Line, "line"), (Tool.Rect, "rect"), (Tool.SelRect, "selRect"), (Tool.Lasso, "lasso"), (Tool.Poly, "polyLasso"), (Tool.Hand, "hand"), (Tool.LassoFill, "lassoFill"), (Tool.LassoErase, "lassoErase"), (Tool.Blend, "blend") })
                if (_toolBtns.TryGetValue(t, out var b)) b.tooltip = $"{b.text} ({Pretty(_keys[id][0])}) · 도구 위아래 {Pretty(_keys["toolPrev"][0])}/{Pretty(_keys["toolNext"][0])}";
        }

        private static string Serialize(Dictionary<string, string[]> ks, string pick, string sel)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("@ver=").Append(KeysVer).Append('\n');
            sb.Append("@pick=").Append(pick).Append('\n').Append("@select=").Append(sel).Append('\n');
            foreach (var kv in ks) sb.Append(kv.Key).Append('=').Append(kv.Value[0] ?? "").Append('|').Append(kv.Value[1] ?? "").Append('\n');
            return sb.ToString();
        }

        private void Deserialize(string text)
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
                if (k == "@pick") { if (ModNames.Contains(v)) _pickMod = v; continue; }
                if (k == "@select") { if (ModNames.Contains(v)) _selMod = v; continue; }
                if (!_keys.ContainsKey(k)) continue;
                inFile.Add(k);
                var parts = v.Split('|');
                _keys[k] = new[] { parts.Length > 0 && parts[0].Length > 0 ? parts[0] : null, parts.Length > 1 && parts[1].Length > 0 ? parts[1] : null };
            }
            //파일에 없던 동작(새로 생긴 것)의 기본 키가 파일 속 동작의 키와 겹치면 비움 — 원래 쓰던 키를 빼앗지 않게
            var used = new HashSet<string>();
            foreach (var id in inFile) foreach (var kk in _keys[id]) if (!string.IsNullOrEmpty(kk)) used.Add(kk);
            foreach (var id in _keys.Keys.ToList())
            {
                if (inFile.Contains(id)) continue;
                var cur = _keys[id];
                for (int j = 0; j < 2; j++) if (cur[j] != null && used.Contains(cur[j])) cur[j] = null;
            }
            foreach (var (mv, id, key) in KeyMigrate)
            {
                if (ver >= mv || !_keys.TryGetValue(id, out var cur)) continue;
                if (cur[0] == key || cur[1] == key || _keys.Any(kv => kv.Value[0] == key || kv.Value[1] == key)) continue;
                if (cur[0] == null) cur[0] = key;
                else if (cur[1] == null) cur[1] = key;
                //두 칸 다 직접 정해 두었으면 건드리지 않음
            }
        }

        private void LoadKeys()
        {
            DefaultKeys();
            try { if (File.Exists(KeyFile)) Deserialize(File.ReadAllText(KeyFile)); } catch { }
            RebuildLookup();
        }

        private void SaveKeys()
        {
            try { Directory.CreateDirectory(KeyDir); KitBackup.Before(KeyFile); File.WriteAllText(KeyFile, Serialize(_keys, _pickMod, _selMod)); } catch (Exception e) { Say("단축키 저장 실패: " + e.Message); }
            RebuildLookup();
        }

        private void CaptureKey(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Escape) { _capId = null; Say("단축키 바꾸기 취소"); BuildKeys(); return; }
            var combo = Combo(e.keyCode, e.ctrlKey || e.commandKey, e.shiftKey, e.altKey);
            if (combo == null) return;                    //조합 키만 누른 상태 — 다음 키를 기다림
            //같은 키를 쓰던 다른 동작에서는 뺀다
            string taken = null;
            foreach (var kv in _keys)
                for (int i = 0; i < 2; i++)
                    if (kv.Value[i] == combo && !(kv.Key == _capId && i == _capSlot)) { kv.Value[i] = null; taken = kv.Key; }
            _keys[_capId][_capSlot] = combo;
            Say(taken != null ? $"{Pretty(combo)} → ‘{NameOf(_capId)}’ (‘{NameOf(taken)}’ 에서는 뺐어요)" : $"{Pretty(combo)} → ‘{NameOf(_capId)}’");
            _capId = null;
            SaveKeys();
            BuildKeys();
        }

        private static string NameOf(string id) => Actions.FirstOrDefault(a => a.id == id).name ?? id;
        #endregion

        #region Private - Key Panel
        private void ToggleKeys()
        {
            if (_keyPanel == null) MakeKeyPanel();
            bool show = _keyPanel.style.display != DisplayStyle.Flex;
            _keyPanel.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show) { _keyPanel.BringToFront(); BuildKeys(); BuildPresets(); }
        }

        private void MakeKeyPanel()
        {
            _keyPanel = new VisualElement();
            _keyPanel.AddToClassList("ae-keys");
            Root.Add(_keyPanel);
            var hd = El(_keyPanel, "ae-hd");
            Lbl(hd, "단축키 설정", "ae-title");
            Btn(hd, "초기값으로", () => { DefaultKeys(); SaveKeys(); BuildKeys(); Say("단축키를 초기값으로 되돌렸어요."); }, "처음 단축키로");
            Btn(hd, "닫기", () => { _capId = null; _keyPanel.style.display = DisplayStyle.None; }, "닫기 (Esc)");
            Lbl(_keyPanel, "칸을 누르고 원하는 키(Ctrl · Shift · Alt 조합 가능)를 누르세요. Esc = 취소 · ✕ = 비우기. 바로 저장돼요.", "ae-note");
            var body = El(_keyPanel, "ae-keys-body");
            var sv = new ScrollView(ScrollViewMode.Vertical); sv.AddToClassList("ae-keys-sv"); body.Add(sv);
            _keyList = sv.contentContainer;
            var right = El(body, "ae-keys-side");
            Sec(right, "마우스 조합", "누른 채 클릭");
            ModRow(right, "스포이드", () => _pickMod, v => _pickMod = v);
            ModRow(right, "레이어 고르기", () => _selMod, v => _selMod = v);
            Sec(right, "프리셋", "지금 단축키를 이름 붙여 저장 · 불러오기");
            var pr = El(right, "ae-row");
            _presetName = new TextField { value = "내 단축키" }; _presetName.AddToClassList("ae-text"); pr.Add(_presetName);
            Btn(pr, "지금 값 저장", SavePreset, "지금 단축키를 이 이름의 프리셋으로");
            _presetList = El(right, "ae-col");
        }

        private void ModRow(VisualElement p, string name, Func<string> get, Action<string> set)
        {
            var r = El(p, "ae-row");
            Lbl(r, name, "ae-k");
            Button b = null;
            b = Btn(r, get(), () => { int i = Array.IndexOf(ModNames, get()); set(ModNames[(i + 1) % ModNames.Length]); b.text = get(); SaveKeys(); }, "누를 때마다 Alt → Ctrl → Shift");
        }

        private void BuildKeys()
        {
            if (_keyList == null) return;
            _keyList.Clear();
            foreach (var a in Actions)
            {
                var id = a.id;
                if (id == "#") { Lbl(_keyList, a.name, "ae-key-sec"); continue; }
                var r = El(_keyList, "ae-key-row");
                Lbl(r, a.name, "ae-key-n");
                for (int slot = 0; slot < 2; slot++)
                {
                    int sl = slot;
                    bool cap = _capId == id && _capSlot == sl;
                    var b = Btn(r, cap ? "키를 누르세요…" : Pretty(_keys[id][sl]), () => { _capId = id; _capSlot = sl; BuildKeys(); Root.Focus(); }, sl == 0 ? "주 키" : "보조 키", "ae-key-b");
                    b.EnableInClassList("ae-btn--on", cap);
                }
                Btn(r, "✕", () => { _keys[id][0] = _keys[id][1] = null; SaveKeys(); BuildKeys(); }, "이 동작의 키 비우기");
            }
        }

        private void SavePreset()
        {
            var name = (_presetName.value ?? "").Trim();
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            if (name.Length == 0) { Say("프리셋 이름을 적어 주세요."); return; }
            try { Directory.CreateDirectory(KeyDir); File.WriteAllText(Path.Combine(KeyDir, "preset · " + name + ".txt"), Serialize(_keys, _pickMod, _selMod)); Say($"프리셋 ‘{name}’ 저장"); }
            catch (Exception e) { Say("프리셋 저장 실패: " + e.Message); }
            BuildPresets();
        }

        private void BuildPresets()
        {
            if (_presetList == null) return;
            _presetList.Clear();
            if (!Directory.Exists(KeyDir)) return;
            foreach (var f in Directory.GetFiles(KeyDir, "preset · *.txt").OrderBy(x => x))
            {
                string ff = f, nm = Path.GetFileNameWithoutExtension(f).Substring("preset · ".Length);
                var r = El(_presetList, "ae-row");
                Lbl(r, nm, "ae-key-n");
                Btn(r, "불러오기", () => { try { Deserialize(File.ReadAllText(ff)); SaveKeys(); BuildKeys(); Say($"프리셋 ‘{nm}’ 불러옴"); MakeModsFresh(); } catch (Exception e) { Say("불러오기 실패: " + e.Message); } }, "이 프리셋의 단축키로");
                Btn(r, "삭제", () => { try { File.Delete(ff); } catch { } BuildPresets(); }, "프리셋 지우기");
            }
        }

        /// <summary>프리셋을 불러온 뒤 마우스 조합 버튼 글자 갱신(창을 다시 만듦).</summary>
        private void MakeModsFresh()
        {
            if (_keyPanel == null) return;
            bool shown = _keyPanel.style.display == DisplayStyle.Flex;
            _keyPanel.RemoveFromHierarchy();
            _keyPanel = null;
            MakeKeyPanel();
            _keyPanel.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            BuildKeys(); BuildPresets();
        }
        #endregion
    }
}
#endif
