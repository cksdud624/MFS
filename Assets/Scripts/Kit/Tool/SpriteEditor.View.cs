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
    //SpriteEditor의 보기: 확대, 배치, 배경, 격자, 덧그림, 화면 갱신
    public sealed partial class SpriteEditor
    {
        #region Event Handlers
        /// <summary>픽셀 격자 — 보이는 부분의 선만(확대 6배 이상). 펜이 움직일 때는 다시 그리지 않음.</summary>
        private void DrawGrid(MeshGenerationContext ctx)
        {
            if (!_grid || _zoom < 6) return;
            var p = ctx.painter2D;
            var o = Origin();
            float vw = _view.resolvedStyle.width, vh = _view.resolvedStyle.height;
            if (float.IsNaN(vw)) vw = 600;
            if (float.IsNaN(vh)) vh = 400;
            int x0 = Mathf.Max(1, Mathf.FloorToInt(-o.x / _zoom)), x1 = Mathf.Min(_canvasW - 1, Mathf.CeilToInt((vw - o.x) / _zoom));
            int y0 = Mathf.Max(1, Mathf.FloorToInt(-o.y / _zoom)), y1 = Mathf.Min(_canvasH - 1, Mathf.CeilToInt((vh - o.y) / _zoom));
            float top = Mathf.Max(0, -o.y), bot = Mathf.Min(_canvasH * _zoom, vh - o.y), lft = Mathf.Max(0, -o.x), rgt = Mathf.Min(_canvasW * _zoom, vw - o.x);
            p.strokeColor = LightBg ? new Color(0, 0, 0, 0.12f) : new Color(1, 1, 1, 0.08f); p.lineWidth = 1;
            p.BeginPath();
            for (int x = x0; x <= x1; x++) { p.MoveTo(new Vector2(x * _zoom, top)); p.LineTo(new Vector2(x * _zoom, bot)); }
            for (int y = y0; y <= y1; y++) { p.MoveTo(new Vector2(lft, y * _zoom)); p.LineTo(new Vector2(rgt, y * _zoom)); }
            p.Stroke();
        }

        private void DrawOverlay(MeshGenerationContext ctx)
        {
            var p = ctx.painter2D;
            float cw = _canvasW * _zoom, ch = _canvasH * _zoom;
            //발밑 선(바닥) — 그 아래는 바닥을 뚫는 자리(흙빛으로 살짝)
            float fy = (_canvasH - _foot) * _zoom;
            if (_foot > 0 && !_centerPivot)
            {
                p.fillColor = new Color(0.55f, 0.32f, 0.12f, 0.22f);
                p.BeginPath(); RectPath(p, 0, fy, cw, ch - fy); p.Fill();
            }
            if (!_centerPivot)
            {
                p.strokeColor = new Color(1f, 0.83f, 0.2f, 0.9f); p.lineWidth = 2;
                p.BeginPath(); p.MoveTo(new Vector2(0, Mathf.Min(fy, ch - 1))); p.LineTo(new Vector2(cw, Mathf.Min(fy, ch - 1))); p.Stroke();
                if (_pivotMark)
                {
                    //발밑 기준점(발밑 선의 가운데)에 초록 십자와 작은 원을 그린다
                    float cx = cw / 2, cy = Mathf.Min(fy, ch - 1), r = Mathf.Max(PivotMarkMinRadius, Mathf.Min(cw, ch) * PivotMarkRadiusRatio);
                    p.strokeColor = new Color(0.3f, 0.95f, 0.45f, 0.9f); p.lineWidth = 1.5f;
                    p.BeginPath(); p.MoveTo(new Vector2(cx - r * PivotMarkCrossScale, cy)); p.LineTo(new Vector2(cx + r * PivotMarkCrossScale, cy)); p.Stroke();
                    p.BeginPath(); p.MoveTo(new Vector2(cx, cy - r * PivotMarkCrossScale)); p.LineTo(new Vector2(cx, cy + r * PivotMarkCrossScale)); p.Stroke();
                    p.lineWidth = 2;
                    p.BeginPath(); p.Arc(new Vector2(cx, cy), r, new Angle(0, AngleUnit.Degree), new Angle(360, AngleUnit.Degree)); p.Stroke();
                }
            }
            else if (_pivotMark)
            {
                //가운데 기준(이펙트용): 캔버스 정가운데 십자선 + 작은 원
                float cx = cw / 2, cy = ch / 2, r = Mathf.Max(PivotMarkMinRadius, Mathf.Min(cw, ch) * PivotMarkRadiusRatio);
                p.strokeColor = new Color(1f, 0.35f, 0.85f, 0.85f); p.lineWidth = 1.5f;
                p.BeginPath(); p.MoveTo(new Vector2(cx, 0)); p.LineTo(new Vector2(cx, ch)); p.Stroke();
                p.BeginPath(); p.MoveTo(new Vector2(0, cy)); p.LineTo(new Vector2(cw, cy)); p.Stroke();
                p.lineWidth = 2;
                p.BeginPath(); p.Arc(new Vector2(cx, cy), r, new Angle(0, AngleUnit.Degree), new Angle(360, AngleUnit.Degree)); p.Stroke();
            }
            if (_cutGuide && IsCutKey(_key)) DrawCutGuide(p, cw, ch);
            if (_mirror) { p.strokeColor = new Color(0.4f, 0.9f, 1f, 0.6f); p.BeginPath(); p.MoveTo(new Vector2(cw / 2, 0)); p.LineTo(new Vector2(cw / 2, ch)); p.Stroke(); }
            p.strokeColor = LightBg ? new Color(0, 0, 0, 0.45f) : new Color(1, 1, 1, 0.35f); p.lineWidth = 1;
            p.BeginPath(); RectPath(p, 0, 0, cw, ch); p.Stroke();
            if (_drawing && (_tool == Tool.Line || _tool == Tool.Rect))
            {
                var c = (Color)_colors.Current; c.a = Mathf.Max(0.35f, c.a * 0.6f);
                p.fillColor = c;
                p.BeginPath();
                if (_tool == Tool.Line) foreach (var q in LinePts(_downPx, _lastPx)) RectPath(p, q.x * _zoom, q.y * _zoom, _zoom, _zoom);
                else
                {
                    int x0 = Math.Min(_downPx.x, _lastPx.x), x1 = Math.Max(_downPx.x, _lastPx.x), y0 = Math.Min(_downPx.y, _lastPx.y), y1 = Math.Max(_downPx.y, _lastPx.y);
                    RectPath(p, x0 * _zoom, y0 * _zoom, (x1 - x0 + 1) * _zoom, (y1 - y0 + 1) * _zoom);
                }
                p.Fill();
            }
            //선택 미리보기
            if (_selecting && _tool == Tool.SelRect)
            {
                int x0 = Math.Min(_selDragFrom.x, _selDragTo.x), x1 = Math.Max(_selDragFrom.x, _selDragTo.x) + 1, y0 = Math.Min(_selDragFrom.y, _selDragTo.y), y1 = Math.Max(_selDragFrom.y, _selDragTo.y) + 1;
                for (int pass = 0; pass < 2; pass++)
                {
                    p.strokeColor = pass == 0 ? new Color(0, 0, 0, 0.9f) : new Color(0.55f, 0.85f, 1f, 1f); p.lineWidth = pass == 0 ? 3 : 1;
                    p.BeginPath(); RectPath(p, x0 * _zoom, y0 * _zoom, (x1 - x0) * _zoom, (y1 - y0) * _zoom); p.Stroke();
                }
            }
            var path = (_selecting && _tool == Tool.Lasso) || _lassoDraw ? _lasso : _poly;
            if (path != null && path.Count > 0)
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    p.strokeColor = pass == 0 ? new Color(0, 0, 0, 0.9f) : new Color(0.55f, 0.85f, 1f, 1f); p.lineWidth = pass == 0 ? 3 : 1;
                    p.BeginPath();
                    p.MoveTo(path[0] * _zoom);
                    for (int i = 1; i < path.Count; i++) p.LineTo(path[i] * _zoom);
                    if (path == _poly) p.LineTo(_hoverF * _zoom);
                    p.Stroke();
                }
                if (path == _poly)
                {
                    p.fillColor = new Color(1f, 0.83f, 0.2f, 1f);
                    foreach (var q in _poly) { p.BeginPath(); RectPath(p, q.x * _zoom - 3, q.y * _zoom - 3, 6, 6); p.Fill(); }
                }
            }
            //변형 상자
            if (_transform != null) DrawTransformBox(p);
            if (_hoverPx.x >= 0 && _hoverPx.y >= 0 && _hoverPx.x < _canvasW && _hoverPx.y < _canvasH && _tool != Tool.Hand && _tool != Tool.LassoFill && _tool != Tool.LassoErase && !IsSelTool(_tool) && _transform == null)
            {
                int r0 = -(_brush - 1) / 2;
                p.strokeColor = new Color(1, 1, 1, 0.9f); p.lineWidth = 1.5f;
                p.BeginPath(); RectPath(p, (_hoverPx.x + r0) * _zoom, (_hoverPx.y + r0) * _zoom, _brush * _zoom, _brush * _zoom); p.Stroke();
            }
        }
        #endregion

        #region Private - Zoom
        private void FitZoom()
        {
            float vw = _view.resolvedStyle.width, vh = _view.resolvedStyle.height;
            if (float.IsNaN(vw) || vw < 50) vw = 600;
            if (float.IsNaN(vh) || vh < 50) vh = 400;
            float fit = Mathf.Min(vw / _canvasW, vh / _canvasH) * 0.96f;
            //1배보다 작으면 1/2 · 1/4 … (큰 캔버스 · 배경)
            if (fit >= 1) _zoom = Mathf.Clamp(Mathf.Floor(fit), 1, 64);
            else { _zoom = 1; while (_zoom > fit && _zoom > ZoomMin) _zoom *= 0.5f; }
            _pan = Vector2.zero;
        }

        private void Zoom(int d, Vector2? at)
        {
            float old = _zoom;
            var o0 = Origin();
            if (_zoom < 1 || (_zoom == 1 && d < 0)) _zoom = Mathf.Clamp(d > 0 ? _zoom * 2 : _zoom * 0.5f, ZoomMin, 1);
            else _zoom = Mathf.Clamp(_zoom + d * Mathf.Max(1, Mathf.Floor(_zoom / 6)), 1, 64);
            if (at.HasValue && old != _zoom)
            {
                var rel = (at.Value - o0) / old;
                _pan = (at.Value - rel * _zoom) - Origin(false);
            }
            Layout();
        }

        //Ctrl + Space(와콤 펜 아래 버튼 등)를 누른 채 끌어 누른 곳 기준으로 확대하고 축소한다. 오른쪽으로 끌면 확대, 왼쪽으로 끌면 축소다.
        //1배 이상은 도트가 뭉개지지 않게 정수 배로, 1배 아래(큰 그림을 줄여 볼 때)는 끊기지 않고 부드럽게 바꾼다
        private void ZoomDragTo(float x)
        {
            float want = _zoomDragStart * Mathf.Pow(2f, (x - _zoomDragX) / ZoomDragPixels);
            float z = want >= 1f ? Mathf.Clamp(Mathf.Round(want), 1f, ZoomMax) : Mathf.Clamp(want, ZoomMin, 1f);
            if (Mathf.Abs(z - _zoom) < ZoomDragEpsilon) return;
            float old = _zoom;
            var o0 = Origin();
            var rel = (_zoomDragAt - o0) / old;
            _zoom = z;
            _pan = (_zoomDragAt - rel * _zoom) - Origin(false);
            Layout();
        }

        private Vector2 Origin(bool withPan = true)
        {
            float vw = _view.resolvedStyle.width, vh = _view.resolvedStyle.height;
            if (float.IsNaN(vw)) vw = 600;
            if (float.IsNaN(vh)) vh = 400;
            return new Vector2(Mathf.Round((vw - _canvasW * _zoom) / 2), Mathf.Round((vh - _canvasH * _zoom) / 2)) + (withPan ? _pan : Vector2.zero);
        }

        private void Layout()
        {
            var o = Origin();
            _canvasHost.style.left = o.x; _canvasHost.style.top = o.y;
            _canvasHost.style.width = _canvasW * _zoom; _canvasHost.style.height = _canvasH * _zoom;
            if (!_play) ShowTex(_img, _frameIndex < _frameTex.Count ? _frameTex[_frameIndex] : null, 1, Color.white);
            //어니언: 이전(빨강) · 다음(파랑), 멀수록 옅게 — 윤곽선 · 실루엣 · 단색 명암은 흰 · 회색 그림에 색을 입힘(색이 섞이지 않음)
            for (int k = 0; k < 3; k++)
            {
                int pf = _frameIndex - 1 - k, nf = _frameIndex + 1 + k;
                if (_loop && _frames.Count > 2) { pf = (pf + _frames.Count) % _frames.Count; nf %= _frames.Count; }
                //예전 합성(어니언 방식 3): 원래 색에 빨강 · 초록을 곱하고 0.35 / (k+1). 진하기 70%일 때 예전 모습과 같다
                bool old = _onionStyle == 3;
                float a = old ? 0.35f / (k + 1) * _onionAlpha / 70f : _onionAlpha / 100f * (1f - 0.3f * k);
                Texture2D OnionTex(int f, bool want)
                {
                    if (!_onion || _play || !want || f < 0 || f == _frameIndex || f >= _frames.Count) return null;
                    if (_onionStyle == 3) return f < _frameTex.Count ? _frameTex[f] : null;
                    return f < _silTex.Count && _silTex[f] != null && _silTex[f].width == _canvasW && _silTex[f].height == _canvasH ? _silTex[f] : null;
                }
                Color Tint(Color c) => c;
                ShowTex(_onionEls[k * 2], OnionTex(pf, k < _onionPrev && _onionSolo != 2), Mathf.Min(1f, a), old ? OnionOldPrev : Tint(_onionPrevCol));
                ShowTex(_onionEls[k * 2 + 1], OnionTex(nf, k < _onionNext && _onionSolo != 1), Mathf.Min(1f, a), old ? OnionOldNext : Tint(_onionNextCol));
            }
            //체크무늬 = 반복 텍스처 한 장(보이는 부분만) — 다시 그릴 일이 없다
            float vw = _view.resolvedStyle.width, vh = _view.resolvedStyle.height;
            if (float.IsNaN(vw)) vw = 600;
            if (float.IsNaN(vh)) vh = 400;
            float cl = Mathf.Max(0, -o.x), ct = Mathf.Max(0, -o.y), cr = Mathf.Min(_canvasW * _zoom, vw - o.x), cb = Mathf.Min(_canvasH * _zoom, vh - o.y);
            _checker.style.display = cr > cl && cb > ct ? DisplayStyle.Flex : DisplayStyle.None;
            _checker.style.left = cl; _checker.style.top = ct; _checker.style.right = StyleKeyword.Auto; _checker.style.bottom = StyleKeyword.Auto;
            _checker.style.width = Mathf.Max(0, cr - cl); _checker.style.height = Mathf.Max(0, cb - ct);
            _gridEl.MarkDirtyRepaint();
            _selEl.MarkDirtyRepaint();
            _overlay.MarkDirtyRepaint();
        }
        #endregion

        #region Private - Background
        private static Texture2D CheckerTex(bool light)
        {
            ref Texture2D t = ref light ? ref _checkerLightTex : ref _checkerTex;
            if (t != null) return t;
            const int N = 128, S = 8;
            var a = light ? new Color32(255, 255, 255, 255) : new Color32(51, 54, 64, 255);
            var b = light ? new Color32(204, 204, 204, 255) : new Color32(66, 69, 82, 255);
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) px[y * N + x] = ((x / S + y / S) & 1) == 0 ? a : b;
            t = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, name = light ? "Kit checker light" : "Kit checker" };
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        private void ApplyBg()
        {
            if (_bgMode <= 1)
            {
                _checker.style.backgroundImage = new StyleBackground(CheckerTex(_bgMode == 1));
                _checker.style.backgroundColor = StyleKeyword.Null;
            }
            else
            {
                _checker.style.backgroundImage = StyleKeyword.None;
                _checker.style.backgroundColor = _bgMode == 2 ? Color.white : Color.black;
            }
        }

        private void CycleBg()
        {
            _bgMode = (_bgMode + 1) % BgNames.Length;
            PlayerPrefs.SetInt("mori.editor.bg", _bgMode);
            ApplyBg();
            Refresh();
            _gridEl.MarkDirtyRepaint(); _overlay.MarkDirtyRepaint();
        }

        //기준점 표시를 켜고 끄고, 고른 것을 기억한다
        private void TogglePivotMark()
        {
            _pivotMark = !_pivotMark;
            PlayerPrefs.SetInt(PrefPivotMark, _pivotMark ? 1 : 0);
            Refresh();
            _overlay.MarkDirtyRepaint();
        }

        private void ToggleGrid()
        {
            _grid = !_grid;
            PlayerPrefs.SetInt("mori.editor.grid", _grid ? 1 : 0);
            Refresh();
            _gridEl.MarkDirtyRepaint();
        }

        private static void ShowTex(VisualElement v, Texture2D t, float a, Color tint)
        {
            v.style.display = t != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (t == null) return;
            v.style.backgroundImage = new StyleBackground(t);
            v.style.opacity = a;
            v.style.unityBackgroundImageTintColor = tint;
        }

        private static void RectPath(Painter2D p, float x, float y, float w, float h)
        {
            p.MoveTo(new Vector2(x, y)); p.LineTo(new Vector2(x + w, y)); p.LineTo(new Vector2(x + w, y + h)); p.LineTo(new Vector2(x, y + h)); p.ClosePath();
        }
        #endregion

        #region Private - Refresh
        /// <summary>머리 줄의 제목 · 지금 그림 칩 · 저장 상태를 맞춘다.</summary>
        private void RefreshTitle()
        {
            _title.text = _workshopMode ? "작업실" : "도트 편집기";
            if (_fileChip != null)
            {
                string cat = _key == null ? "" : BossArtExport.IsSweepKey(_key) ? "압축 패턴" : CatOf(_key) switch { "hero" => "플레이어", "foe" => "결투자", "boss" => "보스 연출", "ally" => "동료", _ => "기타" };
                _fileChip.text = _key == null ? "그림 열기 ▾" : $"{cat} ›  {_key}   {_canvasW}×{_canvasH} · {_fps}fps · {(_centerPivot ? "가운데" : "발밑")}{(_readOnly ? " · 보기만" : "")}  ▾";
            }
            if (_saveState != null)
            {
                _saveFull = _dirty ? "● 바뀜 · 곧 자동 저장" : _savedAt != null ? $"● 자동 저장됨 {_savedAt}" : "● 저장됨";
                _saveShort = _dirty ? "● 바뀜" : "● 저장됨";
                FitSaveState();
                //색은 KitStage.uss(바뀜 = 노랑, 저장됨 = 초록)
                _saveState.EnableInClassList("wb-state--dirty", _dirty);
            }
        }

        /// <summary>
        /// 머리 줄에 남는 자리에 맞춰 저장 상태를 긴 문구, 짧은 문구, 점만 중에서 고른다(파일 칩에 FileChipRoom은 남긴다). 긴 문구는 늘 툴팁에 둔다.
        /// 점만 남겨도 파일 칩이 최소 폭을 갖지 못하면 머리 줄을 두 줄로 접는다.
        /// </summary>
        private void FitSaveState()
        {
            if (_hdBar == null || _saveState == null || _fileChip == null) return;
            _saveState.tooltip = _saveFull.TrimStart('●', ' ');
            float total = _hdBar.resolvedStyle.width;
            if (float.IsNaN(total) || total <= 0f) { if (_saveState.text != _saveFull) _saveState.text = _saveFull; return; }
            float used = _hdBar.resolvedStyle.paddingLeft + _hdBar.resolvedStyle.paddingRight;
            foreach (var c in _hdBar.Children())
            {
                if (c == _saveState || c == _fileChip || c.resolvedStyle.display == DisplayStyle.None || c.resolvedStyle.flexGrow > 0) continue;
                used += c.resolvedStyle.width + c.resolvedStyle.marginLeft + c.resolvedStyle.marginRight;
            }
            float stateMargin = _saveState.resolvedStyle.marginLeft + _saveState.resolvedStyle.marginRight + SaveStateSlack;
            float TextW(string s) => _saveState.MeasureTextSize(s, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
            //점만으로도 칩 최소 폭이 안 나오면 두 줄로 접고 긴 문구를 그대로 보인다
            bool wrap = total - used - FileChipMinWidth - stateMargin - TextW(SaveStateDot) < 0f;
            var want = wrap ? Wrap.Wrap : Wrap.NoWrap;
            if (_hdBar.resolvedStyle.flexWrap != want) _hdBar.style.flexWrap = want;
            string pick;
            if (wrap) pick = _saveFull;
            else
            {
                float room = total - used - FileChipRoom - stateMargin;
                pick = TextW(_saveFull) <= room ? _saveFull : TextW(_saveShort) <= room ? _saveShort : SaveStateDot;
            }
            if (_saveState.text != pick) _saveState.text = pick;
        }

        private void RefreshTime()
        {
            if (_frames.Count == 0) { _timeInfo.text = ""; return; }
            int tot = _frames.Sum(f => f.Dur);
            _timeInfo.text = $"= {MsOf(_frameIndex):0}ms   ·   프레임 {_frameIndex + 1}/{_frames.Count}   ·   총 {tot}f = {tot * 1000f / _fps:0}ms{SelText()}";
            _durField.SetValueWithoutNotify(CurFrame.Dur);
            _fpsField.SetValueWithoutNotify(_fps);
        }

        private void Refresh()
        {
            RefreshTitle();
            foreach (var kv in _toolBtns) kv.Value.EnableInClassList("ae-btn--on", kv.Key == _tool);
            if (_alignBtn != null) _alignBtn.text = "정렬: " + AlignNames[(int)_alignMode];
            if (_fitBtn != null) RefreshFit();
            if (_alignBtn2 != null) _alignBtn2.text = (_alignMode == SpriteSheet.Align.None ? "자동" : AlignNames[(int)_alignMode]) + " 정렬";
            _mirrorBtn.EnableInClassList("ae-btn--on", _mirror);
            _pickPenBtn.EnableInClassList("ae-btn--on", _pickToPen);
            _pickPenBtn.text = _pickToPen ? "찍고→펜 켬" : "찍고→펜 끔";
            _gridBtn.EnableInClassList("ae-btn--on", _grid);
            if (_gridBtn2 != null) { _gridBtn2.EnableInClassList("ae-btn--on", _grid); _gridBtn2.text = _grid ? "격자 켬" : "격자 끔"; }
            if (_bgBtn != null) _bgBtn.text = "배경: " + BgNames[_bgMode];
            if (_pivotMarkBtn != null) { _pivotMarkBtn.EnableInClassList("ae-btn--on", _pivotMark); _pivotMarkBtn.text = _pivotMark ? "기준점 켬" : "기준점 끔"; }
            _pivotMarkBtn2?.EnableInClassList("ae-btn--on", _pivotMark);
            if (_cutGuideBtn != null) { _cutGuideBtn.EnableInClassList("ae-btn--on", _cutGuide); _cutGuideBtn.text = _cutGuide ? "화면 가이드 켬" : "화면 가이드 끔"; }
            _onionBtn.EnableInClassList("ae-btn--on", _onion);
            _onionBtn.text = _onion ? "켬" : "끔";
            _onionStyleBtn.text = OnionStyleNames[_onionStyle];
            _onionSoloPrevBtn.EnableInClassList("ae-btn--on", _onionSolo == 1);
            _onionSoloNextBtn.EnableInClassList("ae-btn--on", _onionSolo == 2);
            _onionHoldBtn.text = _onionHold ? "누르고 보기" : "계속 보기";
            _onionPosBtn.text = _onionOver ? "위에" : "아래에";
            _onionPosBtn.EnableInClassList("ae-btn--on", _onionOver);
            _loopBtn.text = _loop ? "반복" : "한 번만";
            _loopBtn.EnableInClassList("ae-btn--on", true);
            _playBtn.text = _play ? "■ 정지" : "▶ 재생";
            _playBtn.EnableInClassList("ae-btn--on", _play);
            _pinBtn.EnableInClassList("ae-btn--on", Pin);
            _brushLabel.text = _brush + "px";
            if (CurRow != null)
            {
                _rowName.SetValueWithoutNotify(KitLayerExport.LayerName(CurRow.Name));
                _rowOpacityField.SetValueWithoutNotify(Mathf.RoundToInt((float)CurRow.Opacity * 100));
                _visBtn.text = CurRow.Visible ? "보임" : "숨김"; _visBtn.EnableInClassList("ae-btn--on", CurRow.Visible);
                _lockBtn.EnableInClassList("ae-btn--on", CurRow.Locked);
                _clipBtn.EnableInClassList("ae-btn--on", CurRow.Clip);
                //레이어 프리팹과 그릴 곳 단추
                _prefabBtn.EnableInClassList("ae-btn--on", KitLayerExport.IsPrefabLayer(CurRow.Name));
                _depthBtn.text = DepthLabel(CurRow.Name);
                _depthBtn.EnableInClassList("ae-btn--on", KitLayerExport.DepthOf(CurRow.Name) != InGame.Fx.SpriteLayerSet.Depth.Body);
            }
            _rwField.SetValueWithoutNotify(_canvasW); _rhField.SetValueWithoutNotify(_canvasH);
            RefreshTime();
            RebuildTimeline();
            Layout();
        }

        private void TogglePlay()
        {
            _play = !_play;
            _playMs = 0;
            for (int i = 0; i < _frameIndex; i++) _playMs += MsOf(i);       //지금 프레임부터
            Refresh();
        }
        #endregion
    }
}
#endif
