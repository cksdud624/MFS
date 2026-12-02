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
    //SpriteEditor의 어니언: 이전 · 다음 프레임을 비쳐 본다
    public sealed partial class SpriteEditor
    {
        #region Private - Onion
        private static Color LoadCol(string key, Color def)
        {
            var hex = PlayerPrefs.GetString(key, "");
            return hex.Length > 0 && ColorUtility.TryParseHtmlString("#" + hex, out var c) ? c : def;
        }

        /// <summary>
        /// fullBuf(방금 합친 프레임) → 어니언 그림. 윤곽선 = 흰 테두리, 실루엣 = 흰 덩어리,
        /// 단색 명암 = 원래 색을 버리고 밝기만 회색(어두운 곳도 보이게 70 ~ 255) + 테두리는 흰색 — 칠할 때 빨강 · 파랑 한 색으로 입혀짐.
        /// </summary>
        private void MakeSil(int f)
        {
            int n = _canvasW * _canvasH;
            if (_silBuf.Length != n * 4) _silBuf = new byte[n * 4];
            var src = _fullBuf; var d = _silBuf;
            bool outline = _onionStyle == 0, mono = _onionStyle == 2, shade = _onionStyle == 4;
            for (int y = 0; y < _canvasH; y++)
            {
                int row = y * _canvasW;
                for (int x = 0; x < _canvasW; x++)
                {
                    int i = row + x, k = i * 4;
                    byte a = src[k + 3];
                    bool on = a > 24;
                    //테두리 = 옆(4방향)에 빈 칸이 있는 픽셀
                    bool edge = on && (x == 0 || x == _canvasW - 1 || y == 0 || y == _canvasH - 1
                        || src[k - 4 + 3] <= 24 || src[k + 4 + 3] <= 24 || src[k - _canvasW * 4 + 3] <= 24 || src[k + _canvasW * 4 + 3] <= 24);
                    byte g = 255;
                    if (shade && on && !edge)
                    {
                        //명암 경계선 = 옆(4방향) 픽셀보다 SHADE_STEP 넘게 밝은 쪽 픽셀(1px 선 — 밝은 면 가장자리에)
                        float me = Lum(src, k);
                        bool line = me - Lum(src, k - 4) > ShadeStep || me - Lum(src, k + 4) > ShadeStep
                            || me - Lum(src, k - _canvasW * 4) > ShadeStep || me - Lum(src, k + _canvasW * 4) > ShadeStep;
                        on = line;
                        g = 210;                                     //바깥 윤곽선보다 살짝 어둡게 — 둘이 구분되게
                    }
                    if (outline) on = edge;
                    if (mono && on && !edge)
                    {
                        float lum = (0.299f * src[k] + 0.587f * src[k + 1] + 0.114f * src[k + 2]) / 255f;
                        g = (byte)(70 + 185 * lum);
                    }
                    d[k] = d[k + 1] = d[k + 2] = g;
                    d[k + 3] = on ? (byte)255 : (byte)0;
                }
            }
            while (_silTex.Count <= f) _silTex.Add(null);
            var t = _silTex[f];
            if (t == null || t.width != _canvasW || t.height != _canvasH)
            {
                if (t != null) TexGrave.Kill(t);
                t = _silTex[f] = new Texture2D(_canvasW, _canvasH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Kit onion " + f };
            }
            t.SetPixelData(_silBuf, 0);
            t.Apply(false, false);
            _silStale[f] = false;
        }

        /// <summary>
        /// 어니언 보기 키. want 0 = 전부 · 1 = 이전만 · 2 = 다음만.
        /// 누르고 보기: 누르는 동안만(키 반복은 무시) — 떼면 누르기 전 상태(켬 · 끔 · 한쪽만)로.
        /// 계속 보기: 이미 그 모습이면 끄고, 아니면 그 모습으로 켬.
        /// </summary>
        private void OnionViewKey(int want, KeyCode key)
        {
            if (_onionHold)
            {
                if (_onionHoldKey == key) return;                       //누르고 있는 중(키 반복)
                if (_onionHoldKey == KeyCode.None) { _holdSavedOn = _onion; _holdSavedSolo = _onionSolo; }
                _onionHoldKey = key;
                _onion = true; _onionSolo = want;
            }
            else if (_onion && _onionSolo == want) _onion = false;
            else { _onion = true; _onionSolo = want; }
            OnionChanged();
        }

        private void EndOnionHold()
        {
            _onionHoldKey = KeyCode.None;
            _onion = _holdSavedOn; _onionSolo = _holdSavedSolo;
            OnionChanged();
        }

        private void ToggleOnionHold()
        {
            if (_onionHoldKey != KeyCode.None) EndOnionHold();
            _onionHold = !_onionHold;
            PlayerPrefs.SetInt("mori.editor.onionHold", _onionHold ? 1 : 0);
            Say("어니언 보기 키: " + (_onionHold ? "누르고 보기(누르는 동안만)" : "계속 보기(누를 때마다 켜고 끔)"));
            Refresh();
        }

        /// <summary>어니언 색 견본 — 이 색이 어느 쪽인지. 누르면 그 쪽 색 고르기 줄이 열림(다시 누르면 닫힘).</summary>
        private VisualElement Swatch(VisualElement p, int side)
        {
            var sw = new VisualElement(); sw.AddToClassList("ae-onion-sw");
            sw.tooltip = (side == 1 ? "이전" : "다음") + " 프레임 색 — 눌러서 바꾸기";
            sw.RegisterCallback<ClickEvent>(_ => { _onionPickSide = _onionPickSide == side ? 0 : side; BuildOnionPick(); });
            p.Add(sw);
            return sw;
        }

        private void BuildOnionPick()
        {
            _onionPrevSwatch.style.backgroundColor = _onionPrevCol;
            _onionNextSwatch.style.backgroundColor = _onionNextCol;
            _onionPrevSwatch.EnableInClassList("ae-onion-sw--on", _onionPickSide == 1);
            _onionNextSwatch.EnableInClassList("ae-onion-sw--on", _onionPickSide == 2);
            _onionPick.Clear();
            _onionPick.style.display = _onionPickSide == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            if (_onionPickSide == 0) return;
            int side = _onionPickSide;
            Lbl(_onionPick, side == 1 ? "이전 색" : "다음 색", "ae-k");
            foreach (var (name, c) in OnionColors)
            {
                var cc = c;
                var b = new VisualElement(); b.AddToClassList("ae-onion-pc");
                b.style.backgroundColor = c;
                b.tooltip = name;
                b.EnableInClassList("ae-onion-pc--on", Same(c, side == 1 ? _onionPrevCol : _onionNextCol));
                b.RegisterCallback<ClickEvent>(_ => SetOnionCol(side, cc));
                _onionPick.Add(b);
            }
            Btn(_onionPick, "지금 색으로", () => { var m = (Color)_colors.Main; m.a = 1; SetOnionCol(side, m); }, "편집기에서 고른 메인 색을 이 쪽 색으로");
            Btn(_onionPick, "기본", () => SetOnionCol(side, side == 1 ? OnionPrevColorDefault : OnionNextColorDefault), "기본 색으로(이전 = 빨강 · 다음 = 파랑)");
            Btn(_onionPick, "닫기", () => { _onionPickSide = 0; BuildOnionPick(); }, "색 고르기 닫기");
            static bool Same(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.02f;
        }

        private void SetOnionCol(int side, Color c)
        {
            if (side == 1) { _onionPrevCol = c; PlayerPrefs.SetString("mori.editor.onionPrevCol", ColorUtility.ToHtmlStringRGB(c)); }
            else { _onionNextCol = c; PlayerPrefs.SetString("mori.editor.onionNextCol", ColorUtility.ToHtmlStringRGB(c)); }
            if (!_onion) _onion = true;
            BuildOnionPick();
            OnionChanged();
        }

        private static float Lum(byte[] p, int k) => (0.299f * p[k] + 0.587f * p[k + 1] + 0.114f * p[k + 2]) / 255f;

        private void MarkSilAll() { for (int i = 0; i < _silStale.Count; i++) _silStale[i] = true; }

        private void OnionChanged()
        {
            PlayerPrefs.SetInt("mori.editor.onionPrev", _onionPrev); PlayerPrefs.SetInt("mori.editor.onionNext", _onionNext);
            PlayerPrefs.SetInt("mori.editor.onionStyle", _onionStyle); PlayerPrefs.SetInt("mori.editor.onionAlpha", _onionAlpha);
            PlayerPrefs.SetInt("mori.editor.onionOver", _onionOver ? 1 : 0);
            ApplyOnionOrder();
            Refresh();
        }

        /// <summary>보기 방식 다음으로. 예전 합성으로 넘어가면 예전처럼 ‘아래에’ 로(다시 ‘위에’ 로 바꿀 수 있음).</summary>
        private void NextOnionStyle()
        {
            _onionStyle = OnionStyleOrder[(Array.IndexOf(OnionStyleOrder, _onionStyle) + 1) % OnionStyleOrder.Length];
            if (_onionStyle == 3) _onionOver = false;
            MarkSilAll();
            OnionChanged();
        }

        /// <summary>
        /// 위에 = 지금 그림 위, 아래에 = 밑. 어니언끼리는 이전 프레임(빨강)이 다음 프레임보다 항상 위,
        /// 같은 쪽에서는 가까운 프레임이 위. 아래 → 위: 뒤 3 · 2 · 1 → 앞 3 · 2 · 1.
        /// </summary>
        private void ApplyOnionOrder()
        {
            if (_rigFrontEl == null || _rigBackEl == null || _onionEls.Count < 6) return;
            var order = new[] { _onionEls[5], _onionEls[3], _onionEls[1], _onionEls[4], _onionEls[2], _onionEls[0] };   //[k*2] = 앞, [k*2+1] = 뒤
            if (_onionOver)
            {
                var at = _rigFrontEl;
                foreach (var el in order) { el.PlaceInFront(at); at = el; }
            }
            else
            {
                var at = _rigBackEl;
                for (int i = order.Length - 1; i >= 0; i--) { order[i].PlaceBehind(at); at = order[i]; }
            }
        }

        /// <summary>어니언으로 보일 프레임의 윤곽선 · 실루엣이 낡았으면 새로(그 프레임을 다시 합침).</summary>
        private void TickOnion()
        {
            if (!_onion || _play || _onionStyle == 3 || _frames.Count < 2) return;
            //2026/12/02 : 그리는 중엔 미룬다. 여러 프레임이 같이 쓰는 그림에 그리면 옆 프레임 윤곽선을 매 화면 통째로 다시 만들어 끊겼다. 손을 떼면 바로
            if (_drawing) return;
            bool changed = false;
            foreach (int f in OnionFrames())
            {
                bool need = f >= _silStale.Count || _silStale[f] || f >= _silTex.Count || _silTex[f] == null || _silTex[f].width != _canvasW || _silTex[f].height != _canvasH;
                if (!need) continue;
                ComposeFull(f);
                MakeSil(f);
                changed = true;
            }
            if (changed) Layout();
        }

        private IEnumerable<int> OnionFrames()
        {
            for (int k = 0; k < 3; k++)
            {
                int pf = _frameIndex - 1 - k, nf = _frameIndex + 1 + k;
                if (_loop && _frames.Count > 2) { pf = (pf + _frames.Count) % _frames.Count; nf %= _frames.Count; }
                if (k < _onionPrev && pf >= 0 && pf < _frames.Count && pf != _frameIndex) yield return pf;
                if (k < _onionNext && nf >= 0 && nf < _frames.Count && nf != _frameIndex) yield return nf;
            }
        }
        #endregion
    }
}
#endif
