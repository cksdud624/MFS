#if UNITY_EDITOR
using System;
using System.Collections.Generic;

namespace Kit.Core.Art
{
    /// <summary>
    /// 레이어 조각을 합친다(Psd.Compose와 같은 결과 — 미리 곱한 알파, 클리핑, 일반 · 곱하기 · 스크린 · 더하기).
    /// 같은 크기 조각 여러 장을 한 장으로 만든다. 임시 버퍼는 호출하는 쪽이 재사용한다(쓰레기 없음).
    /// </summary>
    public static class TileComp
    {
        #region Types
        /// <summary>합칠 레이어 하나의 조각이다.</summary>
        public struct Layer
        {
            //tw×th RGBA. null이면 투명이다
            public byte[] Px;
            //보이는지, 클리핑 마스크(바로 아래 기준 레이어의 알파로 잘린다)인지
            public bool Visible, Clip;
            //불투명도(0~1)
            public float Opacity;
            //혼합 모드. 0 일반 · 1 곱하기 · 2 스크린 · 3 더하기 (ModeOf가 정한다)
            public int Mode;
        }

        /// <summary>합치는 동안 쓰는 임시 버퍼다. 조각마다 새로 만들지 않도록 호출하는 쪽이 하나를 들고 계속 넘긴다.</summary>
        public sealed class Scratch
        {
            //합치는 중인 그림(미리 곱한 알파, 픽셀마다 4칸)과 클리핑 기준 레이어의 알파(픽셀마다 1칸)
            public float[] Acc = new float[0], BaseA = new float[0];

            /// <summary>픽셀 n개를 담을 수 있게 한다. 모자랄 때만 새로 잡는다.</summary>
            public void Need(int n)
            {
                if (Acc.Length >= n * 4) return;
                Acc = new float[n * 4];
                BaseA = new float[n];
            }
        }
        #endregion

        #region Fields
        //혼합 모드 번호 (Layer.Mode)
        private const int ModeNormal = 0;
        private const int ModeMultiply = 1;
        private const int ModeScreen = 2;
        private const int ModeAdd = 3;
        //합친 알파가 이보다 작은 픽셀은 비운다
        private const float AlphaEpsilon = 0.0001f;
        #endregion

        #region Public
        /// <summary>PSD의 혼합 모드 키를 번호로 바꾼다. 모르는 모드는 일반으로 본다.</summary>
        public static int ModeOf(string blend) => blend == "mul " ? ModeMultiply : blend == "scrn" ? ModeScreen : blend == "lddg" || blend == "lnDg" ? ModeAdd : ModeNormal;

        /// <summary>
        /// layers(아래 → 위)를 합쳐 dst에 쓴다. dst의 (dstX, dstY)부터 쓰고, 한 줄은 dstW 픽셀이다.
        /// flip을 켜면 아래 → 위 줄 순서로 쓴다(유니티 텍스처). 그 경우 dstH는 dst 전체 높이다.
        /// </summary>
        public static void Compose(IList<Layer> layers, int tw, int th, Scratch s, byte[] dst, int dstX, int dstY, int dstW, int dstH, bool flip)
        {
            int n = tw * th;
            s.Need(n);
            var acc = s.Acc; var baseA = s.BaseA;
            Array.Clear(acc, 0, n * 4);
            bool any = false;
            //baseLive는 기준 레이어에 그림이 있는지다(없으면 클리핑된 것도 안 보인다)
            bool baseOn = false, baseLive = false;
            for (int li = 0; li < layers.Count; li++)
            {
                var L = layers[li];
                if (!L.Clip)
                {
                    baseOn = L.Visible;
                    baseLive = false;
                    if (!L.Visible || L.Px == null || L.Opacity <= 0) continue;
                    baseLive = true;
                    float op = L.Opacity / 255f;
                    var p = L.Px;
                    for (int i = 0; i < n; i++) baseA[i] = p[i * 4 + 3] * op;
                    Blend(acc, p, baseA, null, L.Mode, n, op);
                    any = true;
                }
                else
                {
                    if (!L.Visible || !baseOn || !baseLive || L.Px == null || L.Opacity <= 0) continue;
                    Blend(acc, L.Px, null, baseA, L.Mode, n, L.Opacity / 255f);
                    any = true;
                }
            }
            //dst에 쓴다(미리 곱한 알파 → 곧은 알파)
            for (int y = 0; y < th; y++)
            {
                int row = flip ? dstH - 1 - (dstY + y) : dstY + y;
                int d = (row * dstW + dstX) * 4;
                int a0 = y * tw * 4;
                if (!any) { Array.Clear(dst, d, tw * 4); continue; }
                for (int x = 0; x < tw; x++, d += 4)
                {
                    int o = a0 + x * 4;
                    float a = acc[o + 3];
                    if (a <= AlphaEpsilon) { dst[d] = dst[d + 1] = dst[d + 2] = dst[d + 3] = 0; continue; }
                    float inv = 1f / a;
                    dst[d] = ToByte(acc[o] * inv); dst[d + 1] = ToByte(acc[o + 1] * inv); dst[d + 2] = ToByte(acc[o + 2] * inv); dst[d + 3] = ToByte(a);
                }
            }
        }
        #endregion

        #region Private
        private static byte ToByte(float v) => (byte)(v <= 0 ? 0 : v >= 1 ? 255 : (int)(v * 255f + 0.5f));

        /// <summary>
        /// 레이어 한 장을 d(미리 곱한 알파)에 쌓는다.
        /// srcA가 있으면 그 값이 소스 알파(불투명도 적용)이고, 없으면 픽셀 알파 × op를 쓴다. clipA가 있으면 클리핑 기준 알파를 더 곱한다.
        /// </summary>
        private static void Blend(float[] d, byte[] p, float[] srcA, float[] clipA, int m, int n, float op)
        {
            const float k255 = 1f / 255f;
            for (int i = 0; i < n; i++)
            {
                int o = i * 4;
                float sa = srcA != null ? srcA[i] : p[o + 3] * op;
                if (clipA != null) sa *= clipA[i];
                if (sa <= 0) continue;
                float sr = p[o] * k255 * sa, sg = p[o + 1] * k255 * sa, sb = p[o + 2] * k255 * sa;
                float da = d[o + 3];
                if (m == ModeNormal || da <= 0)
                {
                    float k = 1 - sa;
                    d[o] = sr + d[o] * k; d[o + 1] = sg + d[o + 1] * k; d[o + 2] = sb + d[o + 2] * k; d[o + 3] = sa + da * k;
                    continue;
                }
                d[o] = Mix(sr, d[o], sa, da, m);
                d[o + 1] = Mix(sg, d[o + 1], sa, da, m);
                d[o + 2] = Mix(sb, d[o + 2], sa, da, m);
                d[o + 3] = sa + da - sa * da;
            }
        }

        /// <summary>색 한 칸을 혼합 모드대로 섞는다: C = (1−da)·Cs + (1−sa)·Cd + sa·da·B(cs, cd).</summary>
        private static float Mix(float s, float d, float sa, float da, int m)
        {
            float cs = s / sa, cd = d / da;
            float bl = m == ModeMultiply ? cs * cd : m == ModeScreen ? cs + cd - cs * cd : Math.Min(1f, cs + cd);
            return (1 - da) * s + (1 - sa) * d + sa * da * bl;
        }
        #endregion
    }
}
#endif
