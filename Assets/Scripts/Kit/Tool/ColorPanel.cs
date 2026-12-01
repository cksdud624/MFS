#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    /// <summary>
    /// 색 패널이다 (클립 스튜디오식). 메인 · 서브 · 투명색 칩, 컬러 서클(색상 고리 + 채도 · 명도 사각), 컬러 세트(팔레트), 컬러 슬라이더(RGB · HSV · CMYK + 투명도)로 이루어진다.
    /// 팔레트는 킷 그림 폴더(Assets/.Kit/Fight)의 palette.txt에 저장한다 (포토샵이나 다른 컴퓨터와 같이 쓸 수 있는 #RRGGBBAA 줄 목록이다).
    /// </summary>
    public sealed class ColorPanel
    {
        #region Fields
        //패널의 루트
        public readonly VisualElement Root;
        //메인 색과 서브 색
        public Color32 Main = new(255, 255, 255, 255), Sub = new(0, 0, 0, 255);
        /// <summary>투명색(지우기)을 고른 상태인지.</summary>
        public bool UseClear;
        /// <summary>지금 칠할 색. 투명색을 골랐으면 완전히 투명한 색이다.</summary>
        public Color32 Current => UseClear ? new Color32(0, 0, 0, 0) : Main;
        /// <summary>칠할 색이 바뀌었다 (메인 색을 바꿨거나 메인 · 투명 칩을 골랐다).</summary>
        public event Action OnChanged;

        //메인 색의 HSV. 채도가 0일 때도 색상을 기억하려고 색과 따로 둔다
        private float _hue;
        private float _sat = 0;
        private float _val = 1;
        //지금 보이는 슬라이더 묶음 (ModeChannels의 키)
        private string _mode = "RGB";
        //컬러 세트에서 고른 칸. 없으면 -1이다
        private int _selectedSwatch = -1;
        //컬러 세트의 색
        private List<Color32> _palette = new();
        /// <summary>색 세트 (톤 잇기 ‘팔레트에 맞추기’가 쓴다).</summary>
        public IReadOnlyList<Color32> Palette => _palette;
        //색 계단을 만들 때의 색조 이동(도)
        private float _rampHue = 12f;

        //메인 · 서브 · 투명색 칩
        private readonly VisualElement _mainChip;
        private readonly VisualElement _subChip;
        private readonly VisualElement _clearChip;
        //컬러 서클의 색상 고리
        private readonly VisualElement _ring;
        //컬러 서클 가운데의 채도 · 명도 사각
        private readonly VisualElement _svBox;
        //고리와 사각 위에서 지금 값을 가리키는 표식
        private readonly VisualElement _ringMark;
        private readonly VisualElement _svMark;
        //컬러 세트의 칸들이 놓이는 곳
        private readonly VisualElement _setGrid;
        //슬라이더 줄들이 놓이는 곳
        private readonly VisualElement _sliders;
        //색상 고리의 그림. 한 번만 만든다
        private readonly Texture2D _ringTex;
        //채도 · 명도 사각의 그림. 다시 그릴 때마다 지금 색상으로 칠한다
        private readonly Texture2D _svTex;
        //슬라이더 묶음을 고르는 버튼 (RGB, HSV, CMYK)
        private readonly Dictionary<string, Button> _modeBtns = new();
        //지금 보이는 슬라이더 줄 (채널 이름, 띠 그림, 띠, 표식, 값 글자)
        private readonly List<(string name, Texture2D tex, VisualElement track, VisualElement mark, Label val)> _rows = new();
        //#RRGGBBAA 입력 칸
        private readonly TextField _hex;
        //컬러 서클의 한 변(px)
        private const int CircleSize = 176;
        //색상 고리의 안쪽 반지름(px)
        private const int RingInner = 66;
        //색상 고리의 바깥쪽 반지름(px)
        private const int RingOuter = 86;
        //채도 · 명도 사각의 한 변(px)
        private const int SvSize = 88;

        //───────── 슬라이더 ─────────
        //슬라이더 묶음마다 보여 줄 채널. A는 투명도다
        private static readonly Dictionary<string, string[]> ModeChannels = new()
        {
            ["RGB"] = new[] { "R", "G", "B", "A" },
            ["HSV"] = new[] { "H", "S", "V", "A" },
            ["CMYK"] = new[] { "C", "M", "Y", "K", "A" },
        };

        //───────── 컬러 세트 ─────────
        private static string PalettePath => Path.Combine(ArtLib.Dir, "palette.txt");

        //채도 · 명도 사각 그림의 한 변(px)
        private const int SvTexSize = 48;
        //슬라이더 띠 그림의 가로(px)
        private const int SliderTexSize = 64;
        //색상 고리 그림의 한 변(px)
        private const int RingTexSize = 256;
        //색상 값의 상한. 1은 0과 같은 색(빨강)이 된다
        private const float HueMax = 0.9999f;
        //색상 띠를 그릴 때 쓰는 채도 · 명도의 하한. 지금 색이 흐리거나 어두워도 띠의 색은 보인다
        private const float HueStripMin = 0.6f;
        //채도나 명도가 이보다 작으면 기억해 둔 색상을 그대로 둔다
        private const float HueKeepThreshold = 0.001f;
        //‘색 계단’이 메인 색과 서브 색 사이에 만드는 중간색 수
        private const int RampSteps = 5;
        //고리를 누를 때 안팎으로 봐주는 여유(px)
        private const float RingPickMargin = 4;
        //사각을 누를 때 바깥으로 봐주는 여유(px)
        private const float SvPickMargin = 2;
        //띠의 폭을 아직 잴 수 없을 때 대신 쓰는 폭(px)
        private const float TrackFallbackWidth = 120;
        #endregion

        #region Init
        public ColorPanel(VisualElement parent)
        {
            Root = new VisualElement();
            Root.AddToClassList("cp");
            parent.Add(Root);

            //── 칩: 메인 · 서브 · 투명
            var chips = AddElement(Root, "cp-chips");
            _mainChip = AddChip(chips, "메인", () => { UseClear = false; NotifyChanged(); });
            _subChip = AddChip(chips, "서브", Swap);
            _clearChip = AddChip(chips, "투명", () => { UseClear = true; NotifyChanged(); });
            _clearChip.AddToClassList("cp-chip--clear");
            var sw = new Button(Swap) { text = "바꿈", tooltip = "메인 · 서브 바꾸기" }; sw.AddToClassList("ae-btn"); chips.Add(sw);
            _hex = new TextField { value = "#FFFFFFFF" };
            _hex.AddToClassList("ae-text");
            _hex.RegisterCallback<FocusOutEvent>(_ => ApplyHex());
            _hex.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) ApplyHex(); });
            //색 값 칸은 슬라이더 방식 줄 끝에 둔다 (아래에서 옮긴다)
            _hex.style.flexGrow = 0; _hex.style.width = 104; _hex.style.minWidth = 90;

            //클립 스튜디오 배치: 위 = 서클(왼쪽) · 세트(오른쪽), 아래 = 슬라이더(가로 전체).
            //제목 줄(컬러 서클 · 세트 · 슬라이더)은 뺐다. 창 높이를 줄여 화면 안에 다 들어오게 한다
            var topRow = AddElement(Root, "ae-row");
            topRow.style.alignItems = Align.FlexStart;
            topRow.style.marginBottom = 2;
            var paneCircle = AddElement(topRow, "ae-col");
            var paneSet = AddElement(topRow, "ae-col");
            paneSet.style.flexGrow = 1;
            paneSet.style.flexShrink = 1;
            paneSet.style.minWidth = 0;
            paneSet.style.marginLeft = 8;
            var paneSlider = AddElement(Root, "ae-col");
            //칩(메인 · 서브 · 투명 · 바꾸기)은 클립 스튜디오처럼 서클 칸 안, 서클 아래에 둔다
            chips.RemoveFromHierarchy();

            //── 컬러 서클
            var circle = AddElement(paneCircle, "cp-circle");
            circle.style.width = CircleSize; circle.style.height = CircleSize;
            _ringTex = MakeRing();
            _svTex = new Texture2D(SvTexSize, SvTexSize, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _ring = AddAbsolute(circle, 0, 0, CircleSize, CircleSize); _ring.style.backgroundImage = new StyleBackground(_ringTex);
            float sq0 = (CircleSize - SvSize) / 2f;
            _svBox = AddAbsolute(circle, sq0, sq0, SvSize, SvSize); _svBox.style.backgroundImage = new StyleBackground(_svTex);
            _ringMark = AddAbsolute(circle, 0, 0, 12, 12); _ringMark.AddToClassList("cp-mark");
            _svMark = AddAbsolute(circle, 0, 0, 10, 10); _svMark.AddToClassList("cp-mark");
            foreach (var x in new[] { _ring, _svBox, _ringMark, _svMark }) x.pickingMode = PickingMode.Ignore;
            bool dragRing = false, dragSv = false;
            circle.RegisterCallback<PointerDownEvent>(e =>
            {
                var p = (Vector2)e.localPosition - new Vector2(CircleSize / 2f, CircleSize / 2f);
                float d = p.magnitude;
                dragRing = d >= RingInner - RingPickMargin && d <= RingOuter + RingPickMargin;
                dragSv = !dragRing && Mathf.Abs(p.x) <= SvSize / 2f + SvPickMargin && Mathf.Abs(p.y) <= SvSize / 2f + SvPickMargin;
                if (!dragRing && !dragSv) return;
                circle.CapturePointer(e.pointerId);
                CirclePick(p, dragRing);
                e.StopPropagation();
            });
            circle.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!dragRing && !dragSv) return;
                CirclePick((Vector2)e.localPosition - new Vector2(CircleSize / 2f, CircleSize / 2f), dragRing);
            });
            circle.RegisterCallback<PointerUpEvent>(e => { dragRing = dragSv = false; circle.ReleasePointer(e.pointerId); });

            //── 컬러 세트
            var sb = AddElement(paneSet, "ae-wrap");
            Btn(sb, "+ 추가", () => { _palette.Add(Main); _selectedSwatch = _palette.Count - 1; SavePalette(); BuildSet(); }, "지금 메인 색을 세트에 추가");
            Btn(sb, "삭제", () => { if (_selectedSwatch >= 0 && _selectedSwatch < _palette.Count) { _palette.RemoveAt(_selectedSwatch); _selectedSwatch = -1; SavePalette(); BuildSet(); } }, "고른 칸 빼기(오른쪽 클릭도 됨)");
            Btn(sb, "표준 세트로", () => { _palette = StandardPalette(); _selectedSwatch = -1; SavePalette(); BuildSet(); }, "기본 48색으로 되돌리기");
            Btn(sb, "색 계단", () =>
            {
                //메인 → 서브 사이의 중간색을 세트에 추가한다 (사람 눈에 고르게. 색조 이동은 톤 잇기 설정을 따른다)
                foreach (var c in ToneMix.Ramp(Main, Sub, RampSteps, _rampHue)) if (!_palette.Contains(c)) _palette.Add(c);
                _selectedSwatch = -1; SavePalette(); BuildSet();
            }, "메인 색 → 보조 색 사이 중간색 5개를 세트에 추가(톤 잇기 색조 이동 설정을 따름)");
            _setGrid = AddElement(paneSet, "cp-set");

            //── 컬러 슬라이더
            var mb = AddElement(paneSlider, "ae-wrap");
            foreach (var m in new[] { "RGB", "HSV", "CMYK" })
            {
                var mm = m;
                _modeBtns[m] = Btn(mb, m, () => { _mode = mm; BuildSliders(); Refresh(); }, null);
            }
            mb.Add(_hex);
            _sliders = AddElement(paneSlider, "cp-sliders");
            paneCircle.Add(chips);
            chips.style.maxWidth = CircleSize + 8;

            LoadPalette();
            BuildSet();
            BuildSliders();
            SetMain(Main, true);
        }
        #endregion

        #region Public
        /// <summary>색 계단의 색조 이동(도)을 정한다. 도트 편집기의 톤 잇기 설정과 같은 값으로 맞춘다.</summary>
        public void SetRampHue(float deg) => _rampHue = deg;

        /// <summary>메인 색을 바꾼다. silent면 바뀌었다고 알리지 않는다.</summary>
        public void SetMain(Color32 c, bool silent = false)
        {
            Main = c;
            UseClear = false;
            Color.RGBToHSV(c, out float hh, out float ss, out float vv);
            if (ss > HueKeepThreshold && vv > HueKeepThreshold) _hue = hh;
            _sat = ss; _val = vv;
            Refresh();
            if (!silent) OnChanged?.Invoke();
        }

        /// <summary>메인 색과 서브 색을 맞바꾼다.</summary>
        public void Swap()
        {
            (Main, Sub) = (Sub, Main);
            SetMain(Main);
        }
        #endregion

        #region Private - Pick
        /// <summary>컬러 서클에서 고른다. p는 서클 가운데에서 잰 위치다. 고리면 색상을, 사각이면 채도 · 명도를 바꾼다.</summary>
        private void CirclePick(Vector2 p, bool isRing)
        {
            if (isRing)
            {
                //오른쪽이 0°이고 반시계로 돈다
                float a = Mathf.Atan2(-p.y, p.x) * Mathf.Rad2Deg;
                _hue = Mathf.Repeat(a, 360f) / 360f;
            }
            else
            {
                _sat = Mathf.Clamp01(p.x / SvSize + 0.5f);
                _val = Mathf.Clamp01(0.5f - p.y / SvSize);
            }
            FromHsv();
        }

        /// <summary>기억해 둔 HSV로 메인 색을 다시 만든다. 투명도는 그대로 둔다.</summary>
        private void FromHsv()
        {
            var c = (Color32)Color.HSVToRGB(_hue, _sat, _val);
            c.a = Main.a;
            Main = c;
            UseClear = false;
            Refresh();
            OnChanged?.Invoke();
        }

        private void NotifyChanged() { Refresh(); OnChanged?.Invoke(); }

        /// <summary>16진수 칸에 적은 색을 메인 색으로 넣는다. 읽을 수 없는 글이면 그대로 둔다.</summary>
        private void ApplyHex()
        {
            var t = _hex.value.Trim();
            if (!t.StartsWith("#")) t = "#" + t;
            if (ColorUtility.TryParseHtmlString(t, out var c)) SetMain(c);
        }

        #endregion

        #region Private - Sliders
        /// <summary>지금 묶음(_mode)의 채널마다 슬라이더 줄을 다시 만든다. 앞의 줄이 쓰던 띠 그림은 버린다.</summary>
        private void BuildSliders()
        {
            foreach (var r in _rows) TexGrave.Kill(r.tex);
            _rows.Clear();
            _sliders.Clear();
            foreach (var kv in _modeBtns) kv.Value.EnableInClassList("ae-btn--on", kv.Key == _mode);
            foreach (var ch in ModeChannels[_mode])
            {
                var name = ch;
                var row = AddElement(_sliders, "cp-row");
                var lb = new Label(name == "A" ? "투명도" : name); lb.AddToClassList("cp-ch"); row.Add(lb);
                var track = AddElement(row, "cp-track");
                var tex = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                track.style.backgroundImage = new StyleBackground(tex);
                var mark = new VisualElement { pickingMode = PickingMode.Ignore }; mark.AddToClassList("cp-tmark"); track.Add(mark);
                var val = new Label(); val.AddToClassList("cp-val"); row.Add(val);
                Btn(row, "▼", () => Nudge(name, -1), null);
                Btn(row, "▲", () => Nudge(name, 1), null);
                bool drag = false;
                track.RegisterCallback<PointerDownEvent>(e => { drag = true; track.CapturePointer(e.pointerId); SetChannel(name, e.localPosition.x / Mathf.Max(1, track.resolvedStyle.width)); e.StopPropagation(); });
                track.RegisterCallback<PointerMoveEvent>(e => { if (drag) SetChannel(name, e.localPosition.x / Mathf.Max(1, track.resolvedStyle.width)); });
                track.RegisterCallback<PointerUpEvent>(e => { drag = false; track.ReleasePointer(e.pointerId); });
                _rows.Add((name, tex, track, mark, val));
            }
        }

        /// <summary>채널의 지금 값(0~1).</summary>
        private float GetChannel(string ch)
        {
            var c = (Color)Main;
            ToCmyk(c, out float C, out float M, out float Y, out float K);
            switch (ch)
            {
                case "R": return c.r; case "G": return c.g; case "B": return c.b; case "A": return c.a;
                case "H": return _hue; case "S": return _sat; case "V": return _val;
                case "C": return C; case "M": return M; case "Y": return Y; case "K": return K;
            }
            return 0;
        }

        /// <summary>채널 하나를 x(0~1)로 바꾼다.</summary>
        private void SetChannel(string ch, float x)
        {
            x = Mathf.Clamp01(x);
            var c = (Color)Main;
            switch (ch)
            {
                case "A": var m = Main; m.a = (byte)Mathf.RoundToInt(x * 255); Main = m; UseClear = false; NotifyChanged(); return;
                case "H": _hue = Mathf.Min(x, HueMax); FromHsv(); return;
                case "S": _sat = x; FromHsv(); return;
                case "V": _val = x; FromHsv(); return;
                case "R": c.r = x; break; case "G": c.g = x; break; case "B": c.b = x; break;
                default:
                    ToCmyk(c, out float C, out float M, out float Y, out float K);
                    if (ch == "C") C = x; else if (ch == "M") M = x; else if (ch == "Y") Y = x; else K = x;
                    c = FromCmyk(C, M, Y, K, c.a);
                    break;
            }
            var cc = (Color32)c; cc.a = Main.a;
            SetMain(cc);
        }

        /// <summary>채널을 한 눈금(색상 1°, RGB · 투명도 1/255, 그 밖은 1%)만큼 올리거나 내린다.</summary>
        private void Nudge(string ch, int d)
        {
            float steps = ch == "H" ? 360 : ch == "R" || ch == "G" || ch == "B" || ch == "A" ? 255 : 100;
            SetChannel(ch, (Mathf.Round(GetChannel(ch) * steps) + d) / steps);
        }

        private static void ToCmyk(Color c, out float C, out float M, out float Y, out float K)
        {
            K = 1 - Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            if (K >= 0.9999f) { C = M = Y = 0; return; }
            C = (1 - c.r - K) / (1 - K); M = (1 - c.g - K) / (1 - K); Y = (1 - c.b - K) / (1 - K);
        }

        private static Color FromCmyk(float C, float M, float Y, float K, float a) => new Color((1 - C) * (1 - K), (1 - M) * (1 - K), (1 - Y) * (1 - K), a);

        /// <summary>채널 값이 x일 때의 색 (슬라이더 띠를 그릴 때 쓴다).</summary>
        private Color Sample(string ch, float x)
        {
            var c = (Color)Main; c.a = 1;
            switch (ch)
            {
                case "R": c.r = x; return c; case "G": c.g = x; return c; case "B": c.b = x; return c;
                case "A": var a = (Color)Main; a.a = x; return a;
                case "H": return Color.HSVToRGB(Mathf.Min(x, HueMax), Mathf.Max(_sat, HueStripMin), Mathf.Max(_val, HueStripMin));
                case "S": return Color.HSVToRGB(_hue, x, _val);
                case "V": return Color.HSVToRGB(_hue, _sat, x);
            }
            ToCmyk(c, out float C, out float M, out float Y, out float K);
            if (ch == "C") C = x; else if (ch == "M") M = x; else if (ch == "Y") Y = x; else K = x;
            return FromCmyk(C, M, Y, K, 1);
        }

        private string ValueText(string ch)
        {
            float x = GetChannel(ch);
            if (ch == "H") return $"{Mathf.RoundToInt(x * 360) % 360}°";
            if (ch == "R" || ch == "G" || ch == "B" || ch == "A") return Mathf.RoundToInt(x * 255).ToString();
            return $"{Mathf.RoundToInt(x * 100)}%";
        }

        #endregion

        #region Private - Draw
        /// <summary>지금 색에 맞춰 칩, 16진수 칸, 채도 · 명도 사각, 표식, 슬라이더 띠, 컬러 세트의 고른 칸을 다시 그린다.</summary>
        private void Refresh()
        {
            _mainChip.style.backgroundColor = (Color)Main;
            _subChip.style.backgroundColor = (Color)Sub;
            _mainChip.EnableInClassList("cp-chip--on", !UseClear);
            _clearChip.EnableInClassList("cp-chip--on", UseClear);
            _hex.SetValueWithoutNotify("#" + ColorUtility.ToHtmlStringRGBA(Main));
            //채도 · 명도 사각
            var px = new Color32[SvTexSize * SvTexSize];
            for (int y = 0; y < SvTexSize; y++) for (int x = 0; x < SvTexSize; x++) px[y * SvTexSize + x] = Color.HSVToRGB(_hue, x / (SvTexSize - 1f), y / (SvTexSize - 1f));
            _svTex.SetPixels32(px); _svTex.Apply(false);
            float ang = _hue * Mathf.PI * 2, rr = (RingInner + RingOuter) / 2f;
            _ringMark.style.left = CircleSize / 2f + Mathf.Cos(ang) * rr - 6; _ringMark.style.top = CircleSize / 2f - Mathf.Sin(ang) * rr - 6;
            float sq0 = (CircleSize - SvSize) / 2f;
            _svMark.style.left = sq0 + _sat * SvSize - 5; _svMark.style.top = sq0 + (1 - _val) * SvSize - 5;
            //슬라이더
            foreach (var r in _rows)
            {
                var line = new Color32[SliderTexSize];
                for (int i = 0; i < SliderTexSize; i++) line[i] = Sample(r.name, i / (SliderTexSize - 1f));
                r.tex.SetPixels32(line); r.tex.Apply(false);
                float w = r.track.resolvedStyle.width;
                if (float.IsNaN(w) || w <= 0) w = TrackFallbackWidth;
                r.mark.style.left = GetChannel(r.name) * w - 3;
                r.val.text = ValueText(r.name);
            }
            for (int i = 0; i < _setGrid.childCount; i++) _setGrid[i].EnableInClassList("cp-sw--on", i == _selectedSwatch);
        }

        /// <summary>색상 고리의 그림을 만든다. 고리의 안팎 가장자리는 반 픽셀 폭으로 투명해진다.</summary>
        private static Texture2D MakeRing()
        {
            const int N = RingTexSize;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[N * N];
            float k = N / (float)CircleSize, rin = RingInner * k, rout = RingOuter * k, c = N / 2f;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = x + 0.5f - c, dy = y + 0.5f - c, d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(Mathf.Min(d - rin, rout - d) + 0.5f);
                    if (a <= 0) { px[y * N + x] = new Color32(0, 0, 0, 0); continue; }
                    //텍스처는 아래 → 위로 쌓여서 dy가 위쪽(+)이다. 그래서 반시계로 돈다
                    float hue = Mathf.Repeat(Mathf.Atan2(dy, dx) * Mathf.Rad2Deg, 360f) / 360f;
                    var col = (Color32)Color.HSVToRGB(hue, 1, 1);
                    col.a = (byte)(a * 255);
                    px[y * N + x] = col;
                }
            t.SetPixels32(px); t.Apply(false, true);
            return t;
        }

        #endregion

        #region Private - Palette
        /// <summary>표준 세트(기본 48색).</summary>
        private static List<Color32> StandardPalette()
        {
            var hx = new[]
            {
                "#000000", "#FFFFFF", "#FF3366", "#FF5A4E", "#FF8A47", "#C27A26", "#FFC23D", "#FFF7C4",
                "#FFFF3D", "#CCFF7A", "#88E066", "#30A030", "#1F6B3A", "#38A88A", "#26D8D0", "#8AF5FF",
                "#C2EEFF", "#7EC8FF", "#3399EE", "#2B6FDB", "#1A3FD6", "#5555FF", "#6640DD", "#B888FF",
                "#9933CC", "#EE88FF", "#FFC4F5", "#FF55BB", "#AA3366", "#AA7766", "#774433", "#4A3020",
                "#D98060", "#F2B090", "#FFD0C8", "#FFE4DC", "#FFEEDD", "#FFD8B0", "#F0B888", "#D89458",
                "#E85870", "#FF8A8A", "#FFAA90", "#D8B0A8", "#DDA0AA", "#AAA8D8", "#B8A088", "#8C8C8C",
            };
            var o = new List<Color32>();
            foreach (var x in hx) if (ColorUtility.TryParseHtmlString(x, out var c)) o.Add(c);
            return o;
        }

        /// <summary>저장해 둔 세트를 읽는다. 파일이 없거나 읽은 색이 없으면 표준 세트를 쓴다.</summary>
        private void LoadPalette()
        {
            _palette = new List<Color32>();
            try
            {
                if (File.Exists(PalettePath))
                    foreach (var line in File.ReadAllLines(PalettePath))
                        if (ColorUtility.TryParseHtmlString(line.Trim(), out var c)) _palette.Add(c);
            }
            catch { }
            if (_palette.Count == 0) _palette = StandardPalette();
        }

        /// <summary>세트를 파일에 쓴다. 덮어쓰기 전에 백업을 남긴다.</summary>
        private void SavePalette()
        {
            try { Directory.CreateDirectory(ArtLib.Dir); KitBackup.Before(PalettePath); File.WriteAllLines(PalettePath, _palette.Select(c => "#" + ColorUtility.ToHtmlStringRGBA(c))); }
            catch { }
        }

        /// <summary>컬러 세트의 칸을 다시 만든다. 칸을 누르면 그 색이 메인 색이 되고, 오른쪽 클릭이면 세트에서 뺀다.</summary>
        private void BuildSet()
        {
            _setGrid.Clear();
            for (int i = 0; i < _palette.Count; i++)
            {
                int ii = i;
                var sw = new VisualElement();
                sw.AddToClassList("cp-sw");
                sw.style.backgroundColor = (Color)_palette[i];
                sw.tooltip = "#" + ColorUtility.ToHtmlStringRGBA(_palette[i]);
                sw.RegisterCallback<PointerDownEvent>(e =>
                {
                    _selectedSwatch = ii;
                    if (e.button == 1) { _palette.RemoveAt(ii); _selectedSwatch = -1; SavePalette(); BuildSet(); }
                    else SetMain(_palette[ii]);
                    e.StopPropagation();
                });
                _setGrid.Add(sw);
            }
            Refresh();
        }

        #endregion

        #region Private - UI
        private static VisualElement AddElement(VisualElement p, string cls) { var v = new VisualElement(); v.AddToClassList(cls); p.Add(v); return v; }

        private static Button Btn(VisualElement p, string t, Action a, string tip)
        {
            var b = new Button(a) { text = t };
            if (tip != null) b.tooltip = tip;
            b.AddToClassList("ae-btn");
            p.Add(b);
            return b;
        }

        //부모 안의 정해진 자리와 크기에 놓이는 칸을 만든다
        private static VisualElement AddAbsolute(VisualElement p, float x, float y, float w, float h)
        {
            var v = new VisualElement();
            v.style.position = Position.Absolute;
            v.style.left = x; v.style.top = y; v.style.width = w; v.style.height = h;
            p.Add(v);
            return v;
        }

        //누르면 a를 부르는 색 칩을 만든다
        private static VisualElement AddChip(VisualElement p, string tip, Action a)
        {
            var c = new VisualElement { tooltip = tip };
            c.AddToClassList("cp-chip");
            c.RegisterCallback<PointerDownEvent>(e => { a(); e.StopPropagation(); });
            p.Add(c);
            return c;
        }
        #endregion
    }
}
#endif
