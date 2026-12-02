#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kit.Core.Art;
using UnityEditor;
using UnityEngine;

namespace Kit.Tool
{
    /// <summary>
    /// 킷 그림을 메인(MFS) 보스 연출 고화질 그림으로 내보낸다. 메인 압축 패턴(P2-02)이 Addressables로 읽는 폴더에 PNG로 낸다.
    ///  · boss-compress-front (초근경: 카메라를 가리며 지나가는 그림) → Assets/AddressableAssets/Boss/HiRes/CompressFront/
    ///  · boss-compress-back  (원경: 뒤로 작게 지나가는 그림)        → Assets/AddressableAssets/Boss/HiRes/CompressBack/
    /// 그 폴더의 예전 PNG는 지우고 새로 쓴다(남은 컷이 섞이지 않게). 여러 컷이면 이름순(_00, _01 …)으로 메인이 애니메이션으로 튼다.
    /// 가져오기 설정(고화질 · 스프라이트)은 메인의 BossHiResTextureImport가 정한다. 플레이 중에 내보내도 다음 압축 패턴부터 바로 바뀐 그림이 나온다.
    /// 킷 그림 이름(PSD 파일 이름 앞부분)을 위 키로 지으면 된다.
    /// </summary>
    public static class BossArtExport
    {
        #region Fields
        //메인이 고화질 연출 그림을 읽는 폴더
        public const string Root = "Assets/AddressableAssets/Boss/HiRes";

        //킷 그림 키 → 메인 폴더 이름. 0번이 근경, 1번이 원경이다
        private static readonly (string key, string folder)[] Slots =
        {
            ("boss-compress-front", "CompressFront"),
            ("boss-compress-back", "CompressBack"),
        };

        /// <summary>압축 패턴 그림 키. 도트 편집기 그림 목록에 다른 동작과 같이 나온다.</summary>
        public static readonly string[] SweepKeys = { "boss-compress-front", "boss-compress-back" };

        /// <summary>메인 압축 그림 설정의 초당 프레임. 작업 오버레이가 맞춰 넣고, 컷 길이를 이 기준으로 펼친다.</summary>
        public static float SweepFps = 12f;

        //시작 파일을 만들 때 게임 그림을 줄이는 배율 (¼ 크기)
        private const int StarterShrink = 4;
        #endregion

        #region Public
        public static bool IsSweepKey(string key) => key == SweepKeys[0] || key == SweepKeys[1];

        /// <summary>압축 패턴 그림의 설명(그림 목록의 도움말).</summary>
        public static string SweepTip(string key) => key == SweepKeys[0]
            ? "압축 패턴 근경 — 카메라를 가리며 앞으로 지나가는 결투자 그림(게임에 넣기 → 고화질 그림 폴더)"
            : "압축 패턴 원경 — 뒤로 작게 지나가는 결투자 그림(게임에 넣기 → 고화질 그림 폴더)";

        /// <summary>근경(front)이면 근경 그림 키, 아니면 원경 그림 키를 준다.</summary>
        public static string KeyOf(bool front) => front ? Slots[0].key : Slots[1].key;

        /// <summary>
        /// 압축 패턴 그림을 처음 열 때 부른다. 킷 파일이 없으면 지금 게임 그림(고화질 그림 폴더의 첫 PNG)을
        /// ¼ 크기로 첫 컷에 넣은 파일을 만든다.
        /// </summary>
        public static string EnsureStarter(string key)
        {
            int slot = key == SweepKeys[0] ? 0 : 1;
            string dir = Full($"{Root}/{Slots[slot].folder}");
            string png = null;
            if (Directory.Exists(dir))
            {
                var files = Directory.GetFiles(dir, "*.png");
                System.Array.Sort(files, string.CompareOrdinal);
                if (files.Length > 0) png = files[0];
            }
            return png == null ? $"{key}: 게임 그림이 없어 빈 캔버스로 시작해요." : MakeStarter(key, png, StarterShrink);
        }

        /// <summary>
        /// 킷 컷 길이를 메인 초당 프레임(fps)에 맞춰 펼친다. 2배 길이 컷은 같은 그림 두 장이 된다.
        /// 메인은 모든 장을 같은 간격(설정의 초당 프레임)으로 틀기 때문에, 이렇게 해야 킷에서 컷마다 정한 길이가 그대로 살아난다.
        /// </summary>
        public static Texture2D[] Expanded(string key, float fps)
        {
            var a = ArtLib.Get(key);
            if (a == null || a.Frames == null || a.Frames.Length == 0) return null;
            return ExpandedCuts(a, fps).Select(i => a.Frames[i]).ToArray();
        }

        /// <summary>펼친 순서대로 몇 번째 컷인지 (작업실 미리보기와 레이어 프리팹이 본체 장 ↔ 컷을 맞출 때 쓴다). 그림이 없으면 null (2026/12/02 레이어 프리팹 이식)</summary>
        public static int[] ExpandedCuts(string key, float fps)
        {
            var a = ArtLib.Get(key);
            return a == null || a.Frames == null || a.Frames.Length == 0 ? null : ExpandedCuts(a, fps);
        }

        /// <summary>압축 패턴 그림을 초당 fps장 기준으로 컷 길이를 펼쳐 메인 폴더에 내보낸다. 결과를 알리는 글을 돌려준다.</summary>
        public static string Export(float fps)
        {
            var anims = ArtLib.AllAnims.Where(a => a != null && !string.IsNullOrEmpty(a.Key) && a.Frames != null && a.Frames.Length > 0)
                .GroupBy(a => a.Key).ToDictionary(g => g.Key, g => g.Last());
            int done = 0, frames = 0;
            var missing = new List<string>();
            var notes = new List<string>();
            var written = new List<(string key, KitLayerExport.Split split, List<string> pngs, List<int> cuts)>();
            foreach (var (key, folder) in Slots)
            {
                if (!anims.TryGetValue(key, out var a)) { missing.Add(key); continue; }
                string dir = $"{Root}/{folder}";
                Directory.CreateDirectory(Full(dir));
                //예전 그림을 메타까지 같이 지운다. 남은 컷이 새 그림과 섞이지 않게 한다
                foreach (var old in Directory.GetFiles(Full(dir), "*.png"))
                {
                    File.Delete(old);
                    if (File.Exists(old + ".meta")) File.Delete(old + ".meta");
                }
                //‘프리팹’ 레이어가 있으면 본체에서 뺀다 (KitLayerExport) (2026/12/02 레이어 프리팹 이식)
                KitLayerExport.Split split = null;
                try { split = KitLayerExport.SplitLayers(key); }
                catch (System.Exception e) { notes.Add($"{key}: 레이어를 나누지 못함({e.Message})"); }
                if (split != null && split.Body.Count != a.Frames.Length) { notes.Add($"{key}: 컷 수가 맞지 않아 레이어를 나누지 않음(저장 직후면 잠시 뒤 다시)"); split = null; }
                //컷 길이만큼 펼쳐서 쓴다. 같은 컷은 한 번만 PNG로 만들고 이어 쓴다
                var expanded = ExpandedCuts(a, fps);
                var pngOf = new Dictionary<int, byte[]>();
                var paths = new List<string>();
                var cuts = new List<int>();
                for (int i = 0; i < expanded.Length; i++)
                {
                    int c = expanded[i];
                    if (!pngOf.TryGetValue(c, out var png))
                        pngOf[c] = png = split != null ? KitLayerExport.PngTopDown(split.Body[c], split.W, split.H) : KitPng.Png(a.Frames[c]);
                    if (png == null) continue;
                    string p = $"{dir}/{key}_{i:00}.png";
                    File.WriteAllBytes(Full(p), png);
                    paths.Add(p);
                    cuts.Add(c);
                    frames++;
                }
                written.Add((key, split, paths, cuts));
                done++;
            }
            AssetDatabase.Refresh();
            //레이어 프리팹 (본체 PNG 를 가져온 뒤 — 같은 가져오기 설정으로 맞춘다)
            foreach (var w in written)
            {
                try { var n = KitLayerExport.Apply(w.key, w.split, w.pngs, w.cuts); if (n.Length > 0) notes.Add(n); }
                catch (System.Exception e) { notes.Add($"{w.key}: 레이어 프리팹 실패({e.Message})"); }
            }
            string msg = done > 0 ? $"보스 연출 그림 {done}개({frames}장 · 초당 {fps:0}장 기준으로 컷 길이를 펼침) → {Root}. 플레이 중이면 다음 압축 패턴부터 바로 바뀌어요." : "내보낼 보스 연출 그림이 없어요.";
            if (missing.Count > 0) msg += $" 킷에 없는 그림: {string.Join(", ", missing)} (그림 이름을 이 키로 지어 주세요)";
            if (notes.Count > 0) msg = string.Join("\n", notes) + "\n" + msg;
            return msg;
        }
        #endregion

        #region Private
        //펼친 순서대로 몇 번째 컷인지. 2배 길이 컷은 같은 번호가 두 번 나온다
        private static int[] ExpandedCuts(ArtLib.Anim a, float fps)
        {
            float step = 1000f / Mathf.Max(1f, fps);
            var list = new List<int>();
            for (int i = 0; i < a.Frames.Length; i++)
            {
                float ms = a.Ms != null && i < a.Ms.Length ? a.Ms[i] : step;
                int copies = Mathf.Max(1, Mathf.RoundToInt(ms / step));
                for (int k = 0; k < copies; k++) list.Add(i);
            }
            return list.ToArray();
        }

        /// <summary>
        /// 시작 파일을 만든다. 그 PNG를 1/factor 크기로 줄여 첫 컷에 둔 킷 그림(이름: 키 · 12fps · 가운데)이다.
        /// 이미 있으면 건드리지 않는다.
        /// </summary>
        private static string MakeStarter(string key, string png, int factor)
        {
            if (ArtLib.Get(key) != null || (Directory.Exists(ArtLib.Dir) && Directory.GetFiles(ArtLib.Dir, key + "*.psd").Length > 0)) return $"{key}: 이미 있어요.";
            if (string.IsNullOrEmpty(png) || !File.Exists(png)) return $"{key}: 게임 그림이 없어요.";
            var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!src.LoadImage(File.ReadAllBytes(png))) return $"{key}: PNG 를 읽지 못했어요.";
                int f = Mathf.Max(1, factor);
                int w = Mathf.Max(1, src.width / f), h = Mathf.Max(1, src.height / f);
                var px = src.GetPixels32();
                var rgba = new byte[w * h * 4];
                //f × f 칸을 평균한다(선이 뭉개지지 않게 상자 거르기). 유니티는 아래 → 위, PSD는 위 → 아래로 줄을 센다
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int r = 0, g = 0, b = 0, a = 0, n = 0;
                        for (int dy = 0; dy < f; dy++)
                            for (int dx = 0; dx < f; dx++)
                            {
                                int sx = x * f + dx, sy = src.height - 1 - (y * f + dy);
                                if (sx >= src.width || sy < 0) continue;
                                var c = px[sy * src.width + sx];
                                r += c.r * c.a; g += c.g * c.a; b += c.b * c.a; a += c.a; n++;
                            }
                        int o = (y * w + x) * 4;
                        if (a > 0) { rgba[o] = (byte)(r / a); rgba[o + 1] = (byte)(g / a); rgba[o + 2] = (byte)(b / a); }
                        rgba[o + 3] = (byte)(n > 0 ? a / n : 0);
                    }
                var doc = new PsdDoc { W = w, H = h };
                var group = new PsdNode { Group = true, Name = "01 · 1f", Parent = doc.Root };
                group.Kids.Add(new PsdNode { Name = "지금 게임 그림", L = 0, T = 0, R = w, B = h, Rgba = rgba, Parent = group });
                doc.Root.Kids.Add(group);
                Directory.CreateDirectory(ArtLib.Dir);
                File.WriteAllBytes(Path.Combine(ArtLib.Dir, $"{key} · 12fps · 가운데.psd"), Psd.Write(doc));
                return $"{key}: 지금 게임 그림을 ¼ 크기({w}×{h})로 첫 컷에 넣어 시작했어요. 컷을 더해 러프를 잡아 주세요.";
            }
            finally { Object.DestroyImmediate(src); }
        }

        //프로젝트 기준 에셋 경로(Assets/…)를 디스크 경로로 바꾼다
        private static string Full(string assetPath) => Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", assetPath);
        #endregion
    }
}
#endif
