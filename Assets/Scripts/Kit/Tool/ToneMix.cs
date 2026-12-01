#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace Kit.Tool
{
    /// <summary>
    /// 톤 잇기 계산. 두 색 사이의 중간색을 사람 눈에 고르게(Oklab) 뽑고, 색조를 옮기고(어두운 쪽은 차갑게 · 밝은 쪽은 따뜻하게), 팔레트에 맞춘다.
    /// 도트 편집기의 ‘톤 잇기’ 브러시와 색 패널의 ‘색 계단’이 같이 쓴다. 설정은 PlayerPrefs에 남긴다.
    /// </summary>
    public static class ToneMix
    {
        #region Fields
        //설정을 PlayerPrefs에 남길 때 키 앞에 붙이는 말
        private const string PrefTone = "mori.editor.tone.";
        //톤 잇기 방식의 수 (중간색, 디더, 명도 잇기)
        private const int ModeCount = 3;
        //명도 잇기의 밝기 단계가 가질 수 있는 범위
        private const int LumLevelsMin = 3;
        private const int LumLevelsMax = 5;
        //중간색 단계가 가질 수 있는 범위
        private const int StepsMin = 1;
        private const int StepsMax = 3;
        //색조 이동의 최대 각도(도)
        private const float HueShiftMax = 45f;
        //색조를 옮겨 갈 쪽의 색조 각도(도). 어두운 중간색은 차가운(파랑) 쪽, 밝은 중간색은 따뜻한(노랑) 쪽으로 간다
        private const float HueCool = 265f;
        private const float HueWarm = 75f;
        //색조를 옮길 때 회색에 주는 가장 작은 채도. 채도가 거의 없으면 색조를 틀어도 티가 나지 않는다
        private const float HueShiftMinChroma = 0.012f;

        /// <summary>0 = 중간색 · 1 = 디더 · 2 = 명도 잇기.</summary>
        public static int Mode
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(PrefTone + "mode", 0), 0, ModeCount - 1);
            set => PlayerPrefs.SetInt(PrefTone + "mode", ((value % ModeCount) + ModeCount) % ModeCount);
        }

        /// <summary>명도 잇기의 밝기 단계(3 · 4 · 5).</summary>
        public static int LumLevels
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(PrefTone + "lumLevels", 4), LumLevelsMin, LumLevelsMax);
            set => PlayerPrefs.SetInt(PrefTone + "lumLevels", Mathf.Clamp(value, LumLevelsMin, LumLevelsMax));
        }

        /// <summary>명도 잇기에서 단계 사이를 디더로 이을지.</summary>
        public static bool LumDither
        {
            get => PlayerPrefs.GetInt(PrefTone + "lumDither", 1) == 1;
            set => PlayerPrefs.SetInt(PrefTone + "lumDither", value ? 1 : 0);
        }

        /// <summary>명도 잇기에서 중간 톤의 채도를 살릴지.</summary>
        public static bool LumChroma
        {
            get => PlayerPrefs.GetInt(PrefTone + "lumChroma", 0) == 1;
            set => PlayerPrefs.SetInt(PrefTone + "lumChroma", value ? 1 : 0);
        }

        //4×4 바이어 행렬. 디더에서 칸마다 다른 문턱을 준다
        private static readonly float[] Bayer4 = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

        /// <summary>중간색 단계(1 ~ 3).</summary>
        public static int Steps
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(PrefTone + "steps", 2), StepsMin, StepsMax);
            set => PlayerPrefs.SetInt(PrefTone + "steps", Mathf.Clamp(value, StepsMin, StepsMax));
        }

        /// <summary>디더 농도(25 · 50 · 75 %). 읽을 때 셋 중 가까운 값으로 맞춘다.</summary>
        public static int Dither
        {
            get
            {
                int v = PlayerPrefs.GetInt(PrefTone + "dither", 50);
                return v <= 25 ? 25 : v >= 75 ? 75 : 50;
            }
            set => PlayerPrefs.SetInt(PrefTone + "dither", value);
        }

        /// <summary>색조 이동(도, 0 = 끔).</summary>
        public static float HueShift
        {
            get => PlayerPrefs.GetFloat(PrefTone + "hue", 12f);
            set => PlayerPrefs.SetFloat(PrefTone + "hue", Mathf.Clamp(value, 0, HueShiftMax));
        }

        /// <summary>팔레트에 있는 색으로만 칠할지.</summary>
        public static bool Snap
        {
            get => PlayerPrefs.GetInt(PrefTone + "snap", 0) == 1;
            set => PlayerPrefs.SetInt(PrefTone + "snap", value ? 1 : 0);
        }
        #endregion

        #region Public
        /// <summary>4×4 바이어 문턱(0 ~ 1).</summary>
        public static float Bayer(int x, int y) => (Bayer4[(y & 3) * 4 + (x & 3)] + 0.5f) / 16f;

        /// <summary>sRGB 색을 Oklab(x = 밝기, y · z = 색 축)으로 바꾼다.</summary>
        public static Vector3 ToLab(Color32 c)
        {
            float r = ToLinear(c.r / 255f), g = ToLinear(c.g / 255f), b = ToLinear(c.b / 255f);
            float l = Mathf.Pow(0.4122214708f * r + 0.5363325363f * g + 0.0514459929f * b, 1 / 3f);
            float m = Mathf.Pow(0.2119034982f * r + 0.6806995451f * g + 0.1073969566f * b, 1 / 3f);
            float s = Mathf.Pow(0.0883024619f * r + 0.2817188376f * g + 0.6299787005f * b, 1 / 3f);
            return new Vector3(0.2104542553f * l + 0.7936177850f * m - 0.0040720468f * s,
                               1.9779984951f * l - 2.4285922050f * m + 0.4505937099f * s,
                               0.0259040371f * l + 0.7827717662f * m - 0.8086757660f * s);
        }

        /// <summary>Oklab 색을 sRGB로 되돌린다. 투명도는 a를 그대로 쓴다.</summary>
        public static Color32 FromLab(Vector3 lab, byte a)
        {
            float l = lab.x + 0.3963377774f * lab.y + 0.2158037573f * lab.z;
            float m = lab.x - 0.1055613458f * lab.y - 0.0638541728f * lab.z;
            float s = lab.x - 0.0894841775f * lab.y - 1.2914855480f * lab.z;
            l = l * l * l; m = m * m * m; s = s * s * s;
            float r = 4.0767416621f * l - 3.3077115913f * m + 0.2309699292f * s;
            float g = -1.2684380046f * l + 2.6097574011f * m - 0.3413193965f * s;
            float b = -0.0041960863f * l - 0.7034186147f * m + 1.7076147010f * s;
            byte ToByte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(ToGamma(Mathf.Clamp01(v)) * 255f), 0, 255);
            return new Color32(ToByte(r), ToByte(g), ToByte(b), a);
        }

        /// <summary>a → b 사이 t(0 ~ 1)의 색. Oklab으로 잇고 색조를 옮긴다(가운데일수록 크게, 어두우면 차가운 쪽 · 밝으면 따뜻한 쪽으로).</summary>
        public static Color32 Mix(Color32 a, Color32 b, float t, float hueShiftDeg)
        {
            Vector3 la = ToLab(a), lb = ToLab(b);
            var m = Vector3.Lerp(la, lb, t);
            if (hueShiftDeg > 0.01f)
            {
                float C = Mathf.Sqrt(m.y * m.y + m.z * m.z), h = Mathf.Atan2(m.z, m.y) * Mathf.Rad2Deg;
                //어두운 끝에 가까운 중간색인지
                bool darker = la.x < lb.x ? t < 0.5f : t > 0.5f;
                float target = darker ? HueCool : HueWarm;
                float d = Mathf.DeltaAngle(h, target);
                float amt = hueShiftDeg * 4f * t * (1 - t);
                h += Mathf.Clamp(d, -amt, amt);
                //채도가 거의 없는 회색은 색조를 틀어도 티가 안 나므로 아주 조금 채도를 준다
                C = Mathf.Max(C, HueShiftMinChroma * (amt / Mathf.Max(1f, hueShiftDeg)));
                m.y = C * Mathf.Cos(h * Mathf.Deg2Rad); m.z = C * Mathf.Sin(h * Mathf.Deg2Rad);
            }
            byte al = (byte)Mathf.RoundToInt(Mathf.Lerp(a.a, b.a, t));
            return FromLab(m, al);
        }

        /// <summary>a → b 사이의 중간색 n개(양 끝은 뺀다).</summary>
        public static List<Color32> Ramp(Color32 a, Color32 b, int n, float hueShiftDeg)
        {
            var o = new List<Color32>();
            for (int k = 1; k <= n; k++) o.Add(Mix(a, b, k / (float)(n + 1), hueShiftDeg));
            return o;
        }

        /// <summary>팔레트에서 가장 가까운 색(Oklab 거리). 팔레트가 비었으면 받은 색을 그대로 돌려준다.</summary>
        public static Color32 Nearest(Color32 c, IReadOnlyList<Color32> pal)
        {
            if (pal == null || pal.Count == 0) return c;
            var lc = ToLab(c);
            float best = float.MaxValue; Color32 bc = c;
            foreach (var p in pal)
            {
                if (p.a == 0) continue;
                float d = (ToLab(p) - lc).sqrMagnitude;
                if (d < best) { best = d; bc = p; }
            }
            bc.a = c.a;
            return bc;
        }
        #endregion

        #region Private
        //sRGB 감마를 풀어 선형 값으로 바꾼다 (Oklab 변환의 앞 단계)
        private static float ToLinear(float c) => c <= 0.04045f ? c / 12.92f : Mathf.Pow((c + 0.055f) / 1.055f, 2.4f);
        //선형 값에 sRGB 감마를 다시 건다
        private static float ToGamma(float c) => c <= 0.0031308f ? c * 12.92f : 1.055f * Mathf.Pow(Mathf.Max(0, c), 1 / 2.4f) - 0.055f;
        #endregion
    }
}
#endif
