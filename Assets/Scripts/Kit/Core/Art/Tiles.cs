#if UNITY_EDITOR
using System;
using System.Collections.Generic;

namespace Kit.Core.Art
{
    /// <summary>
    /// 타일로 나눈 RGBA 그림이다(위 → 아래, 8비트). 큰 캔버스(4K)의 바탕으로 쓴다.
    ///  · 캔버스를 T×T 조각으로 나누고, 그린 적 있는 조각만 메모리를 쓴다(빈 조각 = null).
    ///  · 조각 배열은 되돌리기 스냅샷과 나눠 쓸 수 있다(쓰기 직전 복사 — Share() 뒤 처음 쓰는 조각만 복사한다).
    /// </summary>
    public sealed class TileImage
    {
        #region Fields
        //조각 한 변의 길이(픽셀)
        public const int T = 128;
        //캔버스 크기(픽셀)와 가로 · 세로 조각 수
        public readonly int W, H, Nx, Ny;
        //조각마다의 픽셀(RGBA). 그린 적 없는 조각은 null이다
        public byte[][] Tiles;
        //조각마다 이 그림만 쓰는 배열인지. false인 조각은 스냅샷과 나눠 쓰는 중이라 쓰기 전에 복사한다
        private bool[] _own;

        public int Count => Tiles.Length;

        public bool Empty { get { foreach (var t in Tiles) if (t != null) return false; return true; } }
        #endregion

        #region Init
        public TileImage(int w, int h)
        {
            W = Math.Max(1, w);
            H = Math.Max(1, h);
            Nx = (W + T - 1) / T;
            Ny = (H + T - 1) / T;
            Tiles = new byte[Nx * Ny][];
            _own = new bool[Nx * Ny];
        }
        #endregion

        #region Public - Tile
        /// <summary>그 열 · 행 조각의 너비와 높이. 캔버스 끝의 조각은 T보다 작을 수 있다.</summary>
        public int TW(int tx) => Math.Min(T, W - tx * T);
        public int TH(int ty) => Math.Min(T, H - ty * T);

        /// <summary>그 점이 든 조각의 번호를 돌려준다.</summary>
        public int TileOf(int x, int y) => (y / T) * Nx + x / T;

        /// <summary>조각이 캔버스에서 차지하는 자리와 크기를 돌려준다.</summary>
        public void TileRect(int i, out int x0, out int y0, out int tw, out int th)
        {
            int tx = i % Nx, ty = i / Nx;
            x0 = tx * T; y0 = ty * T; tw = TW(tx); th = TH(ty);
        }

        /// <summary>지금 조각들을 누군가와 나눠 쓴다고 표시한다. 다음에 쓰는 조각은 먼저 복사한다.</summary>
        public void Share() { Array.Clear(_own, 0, _own.Length); }

        /// <summary>조각 참조만 복사한 사본을 만든다(빠르다). 둘 다 쓰기 직전 복사로 바뀐다.</summary>
        public TileImage Clone()
        {
            var c = new TileImage(W, H);
            Array.Copy(Tiles, c.Tiles, Tiles.Length);
            Share();
            return c;
        }

        /// <summary>조각 참조 배열을 돌려준다(되돌리기용). 이 뒤로 쓰는 조각은 복사된다.</summary>
        public byte[][] Snapshot()
        {
            var s = (byte[][])Tiles.Clone();
            Share();
            return s;
        }

        /// <summary>Snapshot으로 받아 둔 조각 배열로 되돌린다. 크기가 다른 그림의 것이면 무시한다.</summary>
        public void Restore(byte[][] snap)
        {
            if (snap == null || snap.Length != Tiles.Length) return;
            Tiles = (byte[][])snap.Clone();
            Share();
        }

        /// <summary>쓸 수 있는 조각을 돌려준다(없으면 만들고, 나눠 쓰는 중이면 복사한다).</summary>
        public byte[] Writable(int i)
        {
            var t = Tiles[i];
            if (t == null)
            {
                TileRect(i, out _, out _, out int tw, out int th);
                t = Tiles[i] = new byte[tw * th * 4];
                _own[i] = true;
            }
            else if (!_own[i])
            {
                t = Tiles[i] = (byte[])t.Clone();
                _own[i] = true;
            }
            return t;
        }

        /// <summary>다 투명해진 조각은 버린다.</summary>
        public void Trim(IEnumerable<int> which = null)
        {
            if (which == null) { for (int i = 0; i < Tiles.Length; i++) TrimOne(i); return; }
            foreach (var i in which) TrimOne(i);
        }
        #endregion

        #region Public - Pixel
        /// <summary>점 하나를 쓰고 바뀐 조각 번호를 돌려준다(안 바뀌면 −1). 빈 조각에 투명을 쓰는 것은 조각을 만들지 않는다.</summary>
        public int Set(int x, int y, byte r, byte g, byte b, byte a)
        {
            if (x < 0 || y < 0 || x >= W || y >= H) return -1;
            int i = TileOf(x, y);
            var t = Tiles[i];
            int tw = TW(i % Nx);
            int k = ((y % T) * tw + (x % T)) * 4;
            if (t == null) { if (a == 0) return -1; }
            else if (t[k] == r && t[k + 1] == g && t[k + 2] == b && t[k + 3] == a) return -1;
            t = Writable(i);
            t[k] = r; t[k + 1] = g; t[k + 2] = b; t[k + 3] = a;
            return i;
        }

        /// <summary>점 하나를 읽는다. 캔버스 밖이나 빈 조각은 투명(0)이다.</summary>
        public void Get(int x, int y, out byte r, out byte g, out byte b, out byte a)
        {
            r = g = b = a = 0;
            if (x < 0 || y < 0 || x >= W || y >= H) return;
            int i = TileOf(x, y);
            var t = Tiles[i];
            if (t == null) return;
            int k = ((y % T) * TW(i % Nx) + (x % T)) * 4;
            r = t[k]; g = t[k + 1]; b = t[k + 2]; a = t[k + 3];
        }

        public byte Alpha(int x, int y) { Get(x, y, out _, out _, out _, out var a); return a; }

        /// <summary>sw×sh RGBA를 (dx, dy)에 그대로 덮어 쓴다(투명 픽셀도). 빈 조각은 만들지 않는다.</summary>
        public void Blit(byte[] src, int sw, int sh, int dx, int dy)
        {
            if (src == null) return;
            int x0 = Math.Max(0, dx), y0 = Math.Max(0, dy), x1 = Math.Min(W, dx + sw), y1 = Math.Min(H, dy + sh);
            if (x0 >= x1 || y0 >= y1) return;
            for (int ty = y0 / T; ty <= (y1 - 1) / T; ty++)
                for (int tx = x0 / T; tx <= (x1 - 1) / T; tx++)
                {
                    int i = ty * Nx + tx;
                    int ax = Math.Max(x0, tx * T), bx = Math.Min(x1, tx * T + TW(tx));
                    int ay = Math.Max(y0, ty * T), by = Math.Min(y1, ty * T + TH(ty));
                    //이 조각에 들어갈 부분이 다 투명하고 조각도 없으면 건너뛴다
                    if (Tiles[i] == null)
                    {
                        bool any = false;
                        for (int y = ay; y < by && !any; y++)
                        {
                            int s = ((y - dy) * sw + (ax - dx)) * 4 + 3;
                            for (int x = ax; x < bx; x++, s += 4) if (src[s] != 0) { any = true; break; }
                        }
                        if (!any) continue;
                    }
                    var t = Writable(i);
                    int tw = TW(tx);
                    for (int y = ay; y < by; y++)
                        Buffer.BlockCopy(src, ((y - dy) * sw + (ax - dx)) * 4, t, ((y - ty * T) * tw + (ax - tx * T)) * 4, (bx - ax) * 4);
                }
        }

        public static TileImage FromRgba(byte[] rgba, int w, int h)
        {
            var im = new TileImage(w, h);
            im.Blit(rgba, w, h, 0, 0);
            return im;
        }

        public byte[] ToRgba()
        {
            var o = new byte[W * H * 4];
            CopyTo(o, 0, 0, W, H);
            return o;
        }

        /// <summary>(x, y, w, h) 영역을 w×h RGBA로 dst에 복사한다. 빈 조각 자리는 dst를 건드리지 않는다.</summary>
        public void CopyTo(byte[] dst, int x, int y, int w, int h)
        {
            for (int i = 0; i < Tiles.Length; i++)
            {
                var t = Tiles[i];
                if (t == null) continue;
                TileRect(i, out int tx0, out int ty0, out int tw, out int th);
                int ax = Math.Max(x, tx0), bx = Math.Min(x + w, tx0 + tw), ay = Math.Max(y, ty0), by = Math.Min(y + h, ty0 + th);
                if (ax >= bx || ay >= by) continue;
                for (int yy = ay; yy < by; yy++)
                    Buffer.BlockCopy(t, ((yy - ty0) * tw + (ax - tx0)) * 4, dst, ((yy - y) * w + (ax - x)) * 4, (bx - ax) * 4);
            }
        }

        /// <summary>그려진 영역(투명하지 않은 픽셀이 있는 최소 사각형)을 구한다. 비었으면 false를 돌려준다.</summary>
        public bool Bounds(out int l, out int t, out int r, out int b)
        {
            l = W; t = H; r = 0; b = 0;
            for (int i = 0; i < Tiles.Length; i++)
            {
                var p = Tiles[i];
                if (p == null) continue;
                TileRect(i, out int x0, out int y0, out int tw, out int th);
                for (int y = 0; y < th; y++)
                {
                    int k = y * tw * 4 + 3;
                    for (int x = 0; x < tw; x++, k += 4)
                    {
                        if (p[k] == 0) continue;
                        if (x0 + x < l) l = x0 + x;
                        if (x0 + x >= r) r = x0 + x + 1;
                        if (y0 + y < t) t = y0 + y;
                        if (y0 + y >= b) b = y0 + y + 1;
                    }
                }
            }
            return r > l && b > t;
        }

        /// <summary>보이는 그림이 같은지 본다. 투명한 픽셀의 색과 빈 조각 · 다 투명한 조각의 차이는 따지지 않는다.</summary>
        public bool SameAs(TileImage o)
        {
            if (o == null || o.W != W || o.H != H) return false;
            for (int i = 0; i < Tiles.Length; i++)
            {
                var a = Tiles[i]; var b = o.Tiles[i];
                if (ReferenceEquals(a, b)) continue;
                if (a == null || b == null)
                {
                    var n = a ?? b;
                    for (int k = 3; k < n.Length; k += 4) if (n[k] != 0) return false;
                    continue;
                }
                for (int k = 0; k < a.Length; k++)
                {
                    if (a[k] == b[k]) continue;
                    //둘 다 투명이면 색은 상관없다
                    int q = k - k % 4;
                    if (a[q + 3] == 0 && b[q + 3] == 0) { k = q + 3; continue; }
                    return false;
                }
            }
            return true;
        }
        #endregion

        #region Private
        private void TrimOne(int i)
        {
            var t = Tiles[i];
            if (t == null) return;
            for (int k = 3; k < t.Length; k += 4) if (t[k] != 0) return;
            Tiles[i] = null;
            _own[i] = false;
        }
        #endregion
    }
}
#endif
