#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;

namespace Kit.Core.Art
{
    /// <summary>PSD의 레이어 또는 폴더 하나다.</summary>
    public sealed class PsdNode
    {
        public string Name = "";
        //폴더인지, 보이는지, 클리핑 마스크(바로 아래 레이어의 알파로 잘린다)인지
        public bool Group, Visible = true, Clip;
        //불투명도 × 칠 불투명도 (0~1)
        public double Opacity = 1;
        //혼합 모드. PSD의 네 글자 키다 ("norm", "mul ", "scrn" …)
        public string Blend = "norm";
        //캔버스 좌표(픽셀). 레이어에만 있다
        public int L, T, R, B;
        //픽셀. (R-L)×(B-T)×4, 위에서 아래로, 곧은 알파
        public byte[] Rgba;
        //폴더에 든 노드. 아래 → 위 순서다
        public readonly List<PsdNode> Kids = new();
        public int W => R - L;
        public int H => B - T;
        //이 노드가 든 폴더
        public PsdNode Parent;

        /// <summary>이 노드 아래의 모든 레이어를 돌려준다(폴더 제외).</summary>
        public IEnumerable<PsdNode> Leaves()
        {
            if (!Group) { yield return this; yield break; }
            foreach (var k in Kids) foreach (var x in k.Leaves()) yield return x;
        }
    }

    /// <summary>읽은 PSD 하나다. 캔버스 크기와 레이어 나무를 가진다.</summary>
    public sealed class PsdDoc
    {
        //캔버스 크기(픽셀)
        public int W, H;
        //맨 위 레이어와 폴더를 담는 뿌리 폴더
        public readonly PsdNode Root = new() { Group = true, Name = "(root)" };
    }

    /// <summary>
    /// PSD(포토샵 · 클립 스튜디오가 저장한 .psd / .psb)의 레이어를 읽는다. 게임이 변환 없이 바로 쓰기 위한 최소 판이다.
    /// 지원: 8비트 RGB, 일반 픽셀 레이어, 폴더(중첩), 보이기 · 숨기기, 불투명도 · 칠 불투명도, 클리핑 마스크,
    ///       혼합 모드(일반 · 곱하기 · 스크린 · 더하기(선형 닷지). 나머지는 일반으로 읽는다), 압축 없음 · RLE.
    /// 무시: 레이어 효과 · 조정 레이어 · 레이어 마스크 · 고급 개체 · 텍스트(래스터화하면 읽힌다).
    /// 레이어가 하나도 없는(합쳐진) 파일은 합쳐진 그림을 레이어 하나로 읽는다.
    /// </summary>
    public static class Psd
    {
        #region Types
        /// <summary>바이트 배열을 앞에서부터 빅 엔디언으로 읽는다.</summary>
        private sealed class Reader
        {
            //읽고 있는 파일 전체
            private readonly byte[] _bytes;
            //다음에 읽을 위치
            public long Position;
            //큰 문서(.psb)인지. 길이 칸 일부가 4바이트가 아니라 8바이트다
            public readonly bool Big;

            public Reader(byte[] bytes, bool big = false)
            {
                _bytes = bytes;
                Big = big;
            }

            public long Length => _bytes.Length;
            public byte this[long i] => _bytes[i];

            /// <summary>읽던 위치를 그대로 둔 채 큰 문서 여부만 바꾼 새 리더를 만든다. 버전은 머리말을 읽어야 알 수 있다.</summary>
            public Reader WithBig(bool big) => new Reader(_bytes, big) { Position = Position };

            public byte U8() => _bytes[Position++];
            public int U16() { int v = (_bytes[Position] << 8) | _bytes[Position + 1]; Position += 2; return v; }
            public int I16() { int v = (short)((_bytes[Position] << 8) | _bytes[Position + 1]); Position += 2; return v; }
            public uint U32() { uint v = ((uint)_bytes[Position] << 24) | ((uint)_bytes[Position + 1] << 16) | ((uint)_bytes[Position + 2] << 8) | _bytes[Position + 3]; Position += 4; return v; }
            public int I32() => (int)U32();
            public long U64() { long hi = U32(); long lo = U32(); return (hi << 32) | lo; }

            /// <summary>길이 칸을 읽는다. 큰 문서면 8바이트, 아니면 4바이트다.</summary>
            public long ReadLength() => Big ? U64() : U32();
            public string Ascii(int n) { var s = Encoding.ASCII.GetString(_bytes, (int)Position, n); Position += n; return s; }
            public void Skip(long n) { Position += n; }
        }

        /// <summary>파일에 적힌 레이어 레코드 하나다. 레코드를 다 읽은 뒤에 채널 데이터와 계층을 붙인다.</summary>
        private sealed class LayerRecord
        {
            //이 레코드로 만드는 노드
            public PsdNode Node;
            //채널마다 번호(−1 알파, 0~2 RGB)와 데이터 길이
            public List<(int id, long len)> Channels = new List<(int, long)>();
            //구분 표시 (DividerLayer, DividerOpenFolder, DividerClosedFolder, DividerEnd)
            public int Divider;
        }
        #endregion

        #region Fields
        //큰 문서(.psb)에서 길이가 8바이트인 추가 정보 키
        private static readonly HashSet<string> LongKeys = new() { "LMsk", "Lr16", "Lr32", "Layr", "Mt16", "Mt32", "Mtrn", "Alph", "FMsk", "lnk2", "FEid", "FXid", "PxSD" };
        //머리말의 길이(바이트). 이보다 짧으면 PSD가 아니다
        private const int HeaderLength = 26;
        //읽을 수 있는 채널 깊이(비트)와 색상 모드(RGB)
        private const int DepthSupported = 8;
        private const int ColorModeRgb = 3;
        //레이어 레코드의 구분 표시: 레이어, 폴더 머리(열림 · 닫힘), 폴더 끝
        private const int DividerLayer = 0;
        private const int DividerOpenFolder = 1;
        private const int DividerClosedFolder = 2;
        private const int DividerEnd = 3;
        //채널 데이터의 압축 방식: 압축 없음, RLE
        private const int CompressionRaw = 0;
        private const int CompressionRle = 1;
        //합칠 때 알파가 이보다 작은 픽셀은 비운 채로 둔다
        private const float AlphaEpsilon = 0.0001f;
        #endregion

        #region Public
        public static bool LooksLikePsd(byte[] b) => b != null && b.Length > HeaderLength && b[0] == '8' && b[1] == 'B' && b[2] == 'P' && b[3] == 'S';

        /// <summary>PSD 파일을 읽어 레이어 나무로 돌려준다. 읽을 수 없는 형식이면 FormatException을 던진다.</summary>
        public static PsdDoc Read(byte[] bytes)
        {
            if (!LooksLikePsd(bytes)) throw new FormatException("PSD 파일이 아니에요(8BPS 없음)");
            var r = new Reader(bytes);
            r.Skip(4);
            int ver = r.U16();
            if (ver != 1 && ver != 2) throw new FormatException("모르는 PSD 버전 " + ver);
            r = r.WithBig(ver == 2);
            r.Skip(6);
            int channels = r.U16();
            int h = r.I32(), w = r.I32();
            int depth = r.U16(), mode = r.U16();
            if (depth != DepthSupported) throw new FormatException($"8비트만 읽어요(지금 {depth}비트) — 이미지 › 모드 › 8비트");
            if (mode != ColorModeRgb) throw new FormatException($"RGB 모드만 읽어요(지금 모드 {mode}) — 이미지 › 모드 › RGB");
            var doc = new PsdDoc { W = w, H = h };
            //색상 모드 데이터와 이미지 리소스는 읽지 않고 넘긴다
            r.Skip(r.U32());
            r.Skip(r.U32());
            long lmLen = r.ReadLength();
            long lmEnd = r.Position + lmLen;
            bool any = false;
            if (lmLen > 0)
            {
                long liLen = r.ReadLength();
                long liEnd = r.Position + liLen;
                if (liLen > 0) { ReadLayers(r, doc); any = doc.Root.Kids.Count > 0; }
                r.Position = liEnd;
            }
            r.Position = lmEnd;
            if (!any) ReadMerged(r, doc, channels);
            return doc;
        }

        /// <summary>
        /// 노드들(아래 → 위)을 캔버스의 한 영역(x, y, w, h)에 합쳐 곧은 알파 RGBA(위에서 아래로)로 돌려준다.
        /// forceVisible을 켜면 맨 위 폴더들의 숨김을 무시한다(컷 폴더를 켜고 끄며 작업해도 모든 컷이 읽히게).
        /// </summary>
        public static byte[] Compose(IList<PsdNode> nodes, int x, int y, int w, int h, bool forceVisible = false)
        {
            //합치는 동안은 미리 곱한 알파로 둔다
            var acc = new float[w * h * 4];
            ComposeInto(acc, nodes, x, y, w, h, forceVisible);
            var o = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
            {
                float a = acc[i * 4 + 3];
                if (a <= AlphaEpsilon) continue;
                float inv = 1f / a;
                o[i * 4] = ToByte(acc[i * 4] * inv);
                o[i * 4 + 1] = ToByte(acc[i * 4 + 1] * inv);
                o[i * 4 + 2] = ToByte(acc[i * 4 + 2] * inv);
                o[i * 4 + 3] = ToByte(a);
            }
            return o;
        }

        /// <summary>
        /// 간단한 PSD를 쓴다(테스트와 나중의 PSD 내보내기용): 8비트 RGB, 압축 없음, 폴더 · 숨김 · 불투명도 · 클리핑 · 혼합 모드.
        /// </summary>
        public static byte[] Write(PsdDoc doc)
        {
            var o = new List<byte>();
            void B(int v) => o.Add((byte)v);
            void U16(int v) { o.Add((byte)(v >> 8)); o.Add((byte)v); }
            void U32(long v) { o.Add((byte)(v >> 24)); o.Add((byte)(v >> 16)); o.Add((byte)(v >> 8)); o.Add((byte)v); }
            void Str(string s) { foreach (var ch in Encoding.ASCII.GetBytes(s)) o.Add(ch); }
            Str("8BPS"); U16(1); for (int i = 0; i < 6; i++) B(0); U16(4); U32(doc.H); U32(doc.W); U16(8); U16(3);
            U32(0); U32(0);
            //레코드(아래 → 위)로 펼친다. 폴더는 끝 표시가 먼저, 내용, 그다음 머리 순서다
            var flat = new List<(PsdNode n, int div)>();
            void Flat(PsdNode g)
            {
                foreach (var k in g.Kids)
                {
                    if (k.Group) { flat.Add((k, DividerEnd)); Flat(k); flat.Add((k, DividerOpenFolder)); }
                    else flat.Add((k, DividerLayer));
                }
            }
            Flat(doc.Root);
            var li = new List<byte>();
            void LB(int v) => li.Add((byte)v);
            void L16(int v) { li.Add((byte)(v >> 8)); li.Add((byte)v); }
            void L32(long v) { li.Add((byte)(v >> 24)); li.Add((byte)(v >> 16)); li.Add((byte)(v >> 8)); li.Add((byte)v); }
            void LStr(string s) { foreach (var ch in Encoding.ASCII.GetBytes(s)) li.Add(ch); }
            L16(flat.Count);
            foreach (var (n, div) in flat)
            {
                bool px = div == DividerLayer;
                int w = px ? n.W : 0, h = px ? n.H : 0;
                L32(px ? n.T : 0); L32(px ? n.L : 0); L32(px ? n.B : 0); L32(px ? n.R : 0);
                L16(4);
                foreach (var id in new[] { -1, 0, 1, 2 }) { L16(id & 0xFFFF); L32(2 + (long)w * h); }
                LStr("8BIM"); LStr(div == DividerEnd ? "norm" : (n.Blend ?? "norm").PadRight(4).Substring(0, 4));
                LB((int)Math.Round(Math.Max(0, Math.Min(1, n.Opacity)) * 255)); LB(n.Clip && div == DividerLayer ? 1 : 0); LB(n.Visible || div == DividerEnd ? 0 : 2); LB(0);
                string name = div == DividerEnd ? "</Layer group>" : n.Name ?? "";
                var nameU = Encoding.BigEndianUnicode.GetBytes(name);
                var nameA = new List<byte>(); foreach (var ch in name) nameA.Add(ch < 128 ? (byte)ch : (byte)'?');
                int nl = Math.Min(255, nameA.Count);
                int pascal = 1 + nl; int pascalPad = (4 - pascal % 4) % 4;
                int luniLen = 4 + nameU.Length; int luniPad = luniLen % 2;
                int extra = 4 + 4 + pascal + pascalPad + (12 + luniLen + luniPad) + (div != DividerLayer ? 12 + 4 : 0);
                L32(extra);
                L32(0); L32(0);
                LB(nl); for (int i = 0; i < nl; i++) LB(nameA[i]); for (int i = 0; i < pascalPad; i++) LB(0);
                LStr("8BIM"); LStr("luni"); L32(luniLen + luniPad); L32(name.Length); foreach (var bt in nameU) LB(bt); for (int i = 0; i < luniPad; i++) LB(0);
                if (div != DividerLayer) { LStr("8BIM"); LStr("lsct"); L32(4); L32(div); }
            }
            foreach (var (n, div) in flat)
            {
                bool px = div == DividerLayer;
                int w = px ? n.W : 0, h = px ? n.H : 0;
                foreach (var c in new[] { 3, 0, 1, 2 })
                {
                    L16(0);
                    for (int i = 0; i < w * h; i++) LB(n.Rgba[i * 4 + c]);
                }
            }
            if (li.Count % 2 == 1) LB(0);
            //레이어 · 마스크 섹션
            U32(4 + li.Count + 4);
            U32(li.Count);
            o.AddRange(li);
            //전역 마스크는 비운다
            U32(0);
            //합쳐진 그림은 빈 투명으로 쓴다(압축 없음)
            U16(0);
            for (int c = 0; c < 4; c++) for (int i = 0; i < doc.W * doc.H; i++) B(0);
            return o.ToArray();
        }
        #endregion

        #region Private - Read
        /// <summary>레이어 정보를 읽는다. 레코드를 모두 읽고, 채널 데이터를 풀고, 마지막에 폴더 계층을 세운다.</summary>
        private static void ReadLayers(Reader r, PsdDoc doc)
        {
            int count = Math.Abs(r.I16());
            var recs = new List<LayerRecord>(count);
            for (int i = 0; i < count; i++)
            {
                var n = new PsdNode();
                int t = r.I32(), l = r.I32(), bt = r.I32(), rt = r.I32();
                n.T = t; n.L = l; n.B = bt; n.R = rt;
                var rec = new LayerRecord { Node = n };
                int nch = r.U16();
                for (int c = 0; c < nch; c++) rec.Channels.Add((r.I16(), r.ReadLength()));
                //혼합 모드 앞의 표시(8BIM)를 넘긴다
                r.Skip(4);
                n.Blend = r.Ascii(4);
                double opacity = r.U8() / 255.0, fill = 1;
                n.Clip = r.U8() != 0;
                int flags = r.U8();
                n.Visible = (flags & 2) == 0;
                r.Skip(1);
                long extraLen = r.U32();
                long extraEnd = r.Position + extraLen;
                //레이어 마스크와 혼합 범위는 읽지 않고 넘긴다
                r.Skip(r.U32());
                r.Skip(r.U32());
                int nl = r.U8();
                var nameBytes = new byte[nl];
                for (int k = 0; k < nl; k++) nameBytes[k] = r.U8();
                n.Name = Encoding.UTF8.GetString(nameBytes);
                int pad = (1 + nl) % 4; if (pad != 0) r.Skip(4 - pad);
                while (r.Position + 12 <= extraEnd)
                {
                    string sig = r.Ascii(4);
                    if (sig != "8BIM" && sig != "8B64") break;
                    string key = r.Ascii(4);
                    long len = r.Big && LongKeys.Contains(key) ? r.U64() : r.U32();
                    long dEnd = r.Position + len;
                    if (key == "luni" && len >= 4)
                    {
                        int cnt = (int)r.U32();
                        var sb = new StringBuilder(cnt);
                        for (int k = 0; k < cnt && r.Position + 2 <= dEnd; k++) sb.Append((char)r.U16());
                        n.Name = sb.ToString().TrimEnd('\0');
                    }
                    else if ((key == "lsct" || key == "lsdk") && len >= 4)
                    {
                        rec.Divider = (int)r.U32();
                        if (len >= 12) { r.Skip(4); string bk = r.Ascii(4); if (rec.Divider == DividerOpenFolder || rec.Divider == DividerClosedFolder) n.Blend = bk; }
                    }
                    else if (key == "iOpa" && len >= 1) fill = r.U8() / 255.0;
                    r.Position = dEnd;
                }
                r.Position = extraEnd;
                n.Opacity = opacity * fill;
                recs.Add(rec);
            }
            //채널 데이터를 읽는다(레코드 순서대로 들어 있다)
            foreach (var rec in recs)
            {
                var n = rec.Node;
                int lw = n.W, lh = n.H;
                byte[] rr = null, gg = null, bb = null, aa = null;
                foreach (var (id, len) in rec.Channels)
                {
                    long start = r.Position;
                    if (len < 2) { r.Position = start + len; continue; }
                    int comp = r.U16();
                    if (id >= -1 && id <= 2 && lw > 0 && lh > 0 && rec.Divider == DividerLayer)
                    {
                        var plane = Decode(r, comp, lw, lh, start + len);
                        if (id == 0) rr = plane; else if (id == 1) gg = plane; else if (id == 2) bb = plane; else aa = plane;
                    }
                    r.Position = start + len;
                }
                if (rec.Divider == DividerLayer && lw > 0 && lh > 0)
                {
                    var px = new byte[lw * lh * 4];
                    for (int i = 0, o = 0; i < lw * lh; i++, o += 4)
                    {
                        px[o] = rr?[i] ?? 0; px[o + 1] = gg?[i] ?? 0; px[o + 2] = bb?[i] ?? 0; px[o + 3] = aa?[i] ?? 255;
                    }
                    n.Rgba = px;
                }
            }
            //계층을 세운다. 레코드는 아래 → 위 순서이고, 폴더는 끝 표시가 먼저 나온 뒤 내용, 그다음 폴더 머리가 나온다
            var stack = new Stack<PsdNode>();
            var cur = doc.Root;
            foreach (var rec in recs)
            {
                var n = rec.Node;
                if (rec.Divider == DividerEnd)
                {
                    var g = new PsdNode { Group = true, Parent = cur };
                    cur.Kids.Add(g);
                    stack.Push(cur);
                    cur = g;
                }
                else if (rec.Divider == DividerOpenFolder || rec.Divider == DividerClosedFolder)
                {
                    //짝 없는 머리는 무시한다
                    if (stack.Count == 0) continue;
                    cur.Name = n.Name; cur.Visible = n.Visible; cur.Opacity = n.Opacity; cur.Blend = n.Blend; cur.Clip = n.Clip;
                    cur = stack.Pop();
                }
                else
                {
                    //빈 레이어는 넣지 않는다
                    if (n.Rgba == null) continue;
                    n.Parent = cur;
                    cur.Kids.Add(n);
                }
            }
        }

        /// <summary>채널 하나(w×h 바이트)를 푼다. 읽지 못하는 압축이면 0으로 채운 채 돌려준다.</summary>
        private static byte[] Decode(Reader r, int comp, int w, int h, long end)
        {
            var o = new byte[w * h];
            if (comp == CompressionRaw)
            {
                int n = (int)Math.Min(w * h, end - r.Position);
                for (int i = 0; i < n; i++) o[i] = r.U8();
            }
            else if (comp == CompressionRle)
            {
                //줄마다의 바이트 수 표는 쓰지 않고 넘긴다
                r.Skip((long)h * (r.Big ? 4 : 2));
                int pos = 0, total = w * h;
                while (pos < total && r.Position < end)
                {
                    int hdr = (sbyte)r.U8();
                    if (hdr >= 0) { int c = hdr + 1; for (int i = 0; i < c && r.Position < end; i++) { byte v = r.U8(); if (pos < total) o[pos++] = v; } }
                    else if (hdr > -128) { int c = 1 - hdr; byte v = r.U8(); for (int i = 0; i < c; i++) if (pos < total) o[pos++] = v; }
                }
            }
            //2 · 3(ZIP)은 읽지 않는다. 투명으로 남는다
            return o;
        }

        /// <summary>레이어 정보가 없는 파일이면 맨 끝의 합쳐진 그림을 레이어 하나로 읽는다.</summary>
        private static void ReadMerged(Reader r, PsdDoc doc, int channels)
        {
            int w = doc.W, h = doc.H;
            if (r.Position + 2 > r.Length) return;
            int comp = r.U16();
            var planes = new byte[Math.Min(channels, 4)][];
            if (comp == CompressionRaw)
            {
                for (int c = 0; c < channels; c++)
                {
                    var p = new byte[w * h];
                    for (int i = 0; i < w * h && r.Position < r.Length; i++) p[i] = r.U8();
                    if (c < planes.Length) planes[c] = p;
                }
            }
            else if (comp == CompressionRle)
            {
                r.Skip((long)h * channels * (r.Big ? 4 : 2));
                for (int c = 0; c < channels; c++)
                {
                    var p = new byte[w * h];
                    int pos = 0, total = w * h;
                    while (pos < total && r.Position < r.Length)
                    {
                        int hdr = (sbyte)r.U8();
                        if (hdr >= 0) { int k = hdr + 1; for (int i = 0; i < k; i++) { byte v = r.U8(); if (pos < total) p[pos++] = v; } }
                        else if (hdr > -128) { int k = 1 - hdr; byte v = r.U8(); for (int i = 0; i < k; i++) if (pos < total) p[pos++] = v; }
                    }
                    if (c < planes.Length) planes[c] = p;
                }
            }
            else return;
            var px = new byte[w * h * 4];
            for (int i = 0, o = 0; i < w * h; i++, o += 4)
            {
                px[o] = planes.Length > 0 && planes[0] != null ? planes[0][i] : (byte)0;
                px[o + 1] = planes.Length > 1 && planes[1] != null ? planes[1][i] : (byte)0;
                px[o + 2] = planes.Length > 2 && planes[2] != null ? planes[2][i] : (byte)0;
                px[o + 3] = planes.Length > 3 && planes[3] != null ? planes[3][i] : (byte)255;
            }
            doc.Root.Kids.Add(new PsdNode { Name = "합쳐진 그림", L = 0, T = 0, R = w, B = h, Rgba = px, Parent = doc.Root });
        }

        #endregion

        #region Private - Compose
        private static byte ToByte(float v) => (byte)(v <= 0 ? 0 : v >= 1 ? 255 : (int)(v * 255f + 0.5f));

        /// <summary>노드들을 아래에서 위로 dst(미리 곱한 알파)에 쌓는다. 클리핑 레이어는 바로 아래 기준 레이어의 알파로 잘라서 쌓는다.</summary>
        private static void ComposeInto(float[] dst, IList<PsdNode> nodes, int x, int y, int w, int h, bool forceVisible)
        {
            //클리핑 기준 레이어의 알파(이 영역)
            float[] baseA = null;
            bool baseOn = false;
            foreach (var n in nodes)
            {
                //숨김을 무시하는 것은 폴더(컷)뿐이다. 공통 레이어의 숨김은 그대로 따른다
                bool vis = n.Visible || (forceVisible && n.Group);
                if (!n.Clip)
                {
                    baseOn = vis;
                    if (!vis) { baseA = null; continue; }
                    var src = Source(n, x, y, w, h);
                    if (src == null) { baseA = null; continue; }
                    baseA = new float[w * h];
                    for (int i = 0; i < w * h; i++) baseA[i] = src[i * 4 + 3];
                    BlendInto(dst, src, n.Blend, w * h);
                }
                else
                {
                    if (!vis || !baseOn || baseA == null) continue;
                    var src = Source(n, x, y, w, h);
                    if (src == null) continue;
                    for (int i = 0; i < w * h; i++)
                    {
                        float k = baseA[i];
                        src[i * 4] *= k; src[i * 4 + 1] *= k; src[i * 4 + 2] *= k; src[i * 4 + 3] *= k;
                    }
                    BlendInto(dst, src, n.Blend, w * h);
                }
            }
        }

        /// <summary>노드 하나를 영역 크기의 미리 곱한 RGBA(불투명도 적용)로 만든다. 영역과 안 겹치면 null을 돌려준다.</summary>
        private static float[] Source(PsdNode n, int x, int y, int w, int h)
        {
            if (n.Group)
            {
                var g = new float[w * h * 4];
                ComposeInto(g, n.Kids, x, y, w, h, false);
                if (n.Opacity < 1) { float o = (float)n.Opacity; for (int i = 0; i < g.Length; i++) g[i] *= o; }
                return g;
            }
            int x0 = Math.Max(x, n.L), y0 = Math.Max(y, n.T), x1 = Math.Min(x + w, n.R), y1 = Math.Min(y + h, n.B);
            if (x0 >= x1 || y0 >= y1 || n.Rgba == null) return null;
            var s = new float[w * h * 4];
            float op = (float)n.Opacity / 255f;
            int lw = n.W;
            for (int yy = y0; yy < y1; yy++)
            {
                int si = ((yy - n.T) * lw + (x0 - n.L)) * 4;
                int di = ((yy - y) * w + (x0 - x)) * 4;
                for (int xx = x0; xx < x1; xx++, si += 4, di += 4)
                {
                    float a = n.Rgba[si + 3] * op;
                    if (a <= 0) continue;
                    s[di] = n.Rgba[si] / 255f * a;
                    s[di + 1] = n.Rgba[si + 1] / 255f * a;
                    s[di + 2] = n.Rgba[si + 2] / 255f * a;
                    s[di + 3] = a;
                }
            }
            return s;
        }

        /// <summary>미리 곱한 알파로 혼합한다: C = (1−da)·Cs + (1−sa)·Cd + sa·da·B(cs, cd).</summary>
        private static void BlendInto(float[] d, float[] s, string mode, int n)
        {
            //0 일반 · 1 곱하기 · 2 스크린 · 3 더하기(선형 닷지). 모르는 모드는 일반으로 본다
            int m = mode == "mul " ? 1 : mode == "scrn" ? 2 : mode == "lddg" || mode == "lnDg" ? 3 : 0;
            for (int i = 0; i < n; i++)
            {
                int o = i * 4;
                float sa = s[o + 3];
                if (sa <= 0) continue;
                float da = d[o + 3];
                if (m == 0 || da <= 0)
                {
                    float k = 1 - sa;
                    d[o] = s[o] + d[o] * k; d[o + 1] = s[o + 1] + d[o + 1] * k; d[o + 2] = s[o + 2] + d[o + 2] * k; d[o + 3] = sa + da * k;
                    continue;
                }
                for (int c = 0; c < 3; c++)
                {
                    float cs = s[o + c] / sa, cd = d[o + c] / da;
                    float bl = m == 1 ? cs * cd : m == 2 ? cs + cd - cs * cd : Math.Min(1f, cs + cd);
                    d[o + c] = (1 - da) * s[o + c] + (1 - sa) * d[o + c] + sa * da * bl;
                }
                d[o + 3] = sa + da - sa * da;
            }
        }
        #endregion
    }
}
#endif
