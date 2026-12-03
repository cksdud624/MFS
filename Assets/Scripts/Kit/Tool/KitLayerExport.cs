#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using InGame.Fx;
using Kit.Core.Art;
using UnityEditor;
using UnityEngine;
using static Common.GameDefine;

namespace Kit.Tool
{
    /// <summary>
    /// 레이어 프리팹을 내보낸다. 작업실 ‘게임에 넣기’의 공통 단계라서 그림 종류(캐릭터 동작, 압축 패턴, 화면 연출)와 상관없이 같다.
    /// 이름에 ‘프리팹’이 붙은 레이어(작업실 레이어 속성의 ‘프리팹’)는 본체 그림에서 빠지므로, 각 내보내기는 Split.Body를 본체 그림으로 쓴다.
    /// 빠진 레이어는 레이어마다 PNG(Art/Sprite/Character/(그림 이름)/layers/(레이어)/)로 쓰고, 본체 PNG와 같은 가져오기 설정(크기, 기준점)을 준다.
    /// 프리팹은 AddressableAssets/Fx/Layers/(그림 이름).prefab이고 게임의 InGame.Fx.SpriteLayerSet이다. 자식 하나가 레이어 하나이고,
    /// 고른 머티리얼, 게임오브젝트 레이어, 색은 다시 내보내도 그대로 남는다.
    /// 목록 에셋은 없고 게임(SpriteLayerLibrary)이 폴더째 읽는다. 프리팹 레이어가 없어진 그림은 고른 설정을 잃지 않게 프리팹의 컷 목록만 비운다.
    /// 게임은 씬을 시작할 때 읽으므로, 플레이 중에 다시 내보낸 것은 작업실 미리보기(KitLayerLive)로 바로 보이고 게임에는 다음 플레이부터 반영된다.
    /// </summary>
    public static class KitLayerExport
    {
        #region Types
        /// <summary>PSD 하나를 본체와 프리팹 레이어로 나눈 결과다.</summary>
        public sealed class Split
        {
            //캔버스 크기(px)
            public int W, H;
            //[컷] 프리팹 레이어를 뺀 본체 (위에서 아래로 RGBA)
            public readonly List<byte[]> Body = new();
            //[레이어] 프리팹 안 레이어 이름
            public readonly List<string> Names = new();
            //[레이어][컷] 레이어 그림. 그림이 없는 컷은 null이다
            public readonly List<List<byte[]>> Layers = new();
            //[레이어] 본체보다 위(+), 아래(-)로 몇 번째인지
            public readonly List<int> Order = new();
            //[레이어] 작업실에서 고른 그릴 곳
            public readonly List<SpriteLayerSet.Depth> Depths = new();
            //[컷] 몇 장 동안 보일지 (컷 폴더 이름의 ‘6f’. 없으면 1)
            public readonly List<int> Holds = new();
        }
        #endregion

        #region Fields
        //레이어 이름에 붙이는 표시 낱말
        public const string Tag = "프리팹";
        //레이어 프리팹을 두는 곳 (게임이 폴더째 읽는다. AddressableAssets 폴더 전체가 Addressables라 주소 등록이 따로 필요 없다)
        public static readonly string Dir = AssetPathFxLayers.TrimEnd('/');
        //레이어 PNG를 두는 곳 (본체 스프라이트와 같은 폴더 아래 layers/)
        public const string SpriteRoot = MainClipExport.SpriteRoot;
        //그릴 곳(정렬 레이어) 표시. 레이어 이름 안의 ‘→Effect_1’ 같은 낱말이고, 표시 뒤의 이름이 SpriteLayerSet.Depth와 같다
        public const string DepthMark = "→";
        //자체 조명의 Light2D m_LightType 값 (Global)
        private const int LightTypeGlobal = 4;
        #endregion

        #region Public - Name
        /// <summary>레이어 이름에 ‘프리팹’이나 그릴 곳(→…) 낱말이 있는지 본다. ‘이펙트 · 프리팹’, ‘무기 프리팹 2’, ‘불꽃 · 프리팹 · →Effect_1’ 같은 이름이다.</summary>
        public static bool IsPrefabLayer(string name) => !string.IsNullOrEmpty(name) && Words(name).Any(w => w == Tag || IsDepthWord(w));

        /// <summary>이름에 적힌 그릴 곳이다. 없으면 본체와 같은 곳(Body)이다.</summary>
        public static SpriteLayerSet.Depth DepthOf(string name)
        {
            foreach (var w in Words(name ?? ""))
                if (IsDepthWord(w) && Enum.TryParse<SpriteLayerSet.Depth>(w.Substring(DepthMark.Length), out var d)) return d;
            return SpriteLayerSet.Depth.Body;
        }

        /// <summary>이름에 ‘프리팹’ 낱말을 붙이거나 뗀다. 뗄 때는 본체로 돌아가므로 그릴 곳도 같이 뗀다.</summary>
        public static string WithPrefabTag(string name, bool on)
        {
            name = (name ?? "").Trim();
            if (!on) return Strip(name);
            if (Words(name).Contains(Tag)) return name;
            var depth = DepthOf(name);
            return Compose(Strip(name), depth);
        }

        /// <summary>그릴 곳을 바꾼다. 본체와 한 장으로는 다른 정렬 레이어에 그릴 수 없어서, Body가 아니면 ‘프리팹’도 같이 켠다.</summary>
        public static string WithDepth(string name, SpriteLayerSet.Depth depth)
        {
            bool prefab = Words(name ?? "").Contains(Tag) || depth != SpriteLayerSet.Depth.Body;
            var baseName = Strip(name);
            return prefab ? Compose(baseName, depth) : baseName;
        }

        /// <summary>이름만 바꾸고 ‘프리팹’과 그릴 곳 표시는 그대로 둔다. 작업실은 표시를 뺀 이름만 보여 주고 고치게 한다.</summary>
        public static string RenameKeepingTags(string oldName, string newBase)
        {
            var b = Strip(newBase);
            var d = DepthOf(oldName);
            bool prefab = Words(oldName ?? "").Contains(Tag) || d != SpriteLayerSet.Depth.Body;
            return prefab ? Compose(b, d) : b;
        }

        /// <summary>프리팹 안 레이어 이름이다. ‘프리팹’과 그릴 곳 낱말을 뺀 이름이다.</summary>
        public static string LayerName(string name) => Strip(name);

        /// <summary>파일 이름에 쓸 수 없는 글자와 빈칸을 ‘_’로 바꾼다.</summary>
        public static string SafeName(string s) => Safe(s);
        #endregion

        #region Public - Split
        /// <summary>
        /// 그림(키)의 PSD에서 ‘프리팹’ 레이어를 떼어 낸다. 그런 레이어가 없으면 예전처럼 한 장으로 쓰도록 null을 돌려준다.
        /// 컷 폴더식(‘01 · 1f’ 폴더들)이면 폴더 하나가 컷 하나이고, 폴더가 없으면 그림 전체가 컷 하나다. 시트식(칸 크기로 자르는 그림)은 나누지 않는다.
        /// </summary>
        public static Split SplitLayers(string key) => SplitLayers(key, false);

        /// <summary>whole이면 프리팹 레이어가 없어도 컷마다 합친 그림을 돌려준다. 화면 연출 내보내기가 쓴다.</summary>
        public static Split SplitLayers(string key, bool whole)
        {
            var file = ArtLib.Files().Where(f => f.key == key && !f.sheet).Select(f => f.path).FirstOrDefault();
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return null;
            var d = Psd.Read(File.ReadAllBytes(file));
            var top = d.Root.Kids;
            var leaves = top.SelectMany(n => n.Leaves()).ToList();
            var pref = leaves.Where(l => IsPrefabLayer(l.Name)).ToList();
            if (pref.Count == 0 && !whole) return null;

            //컷은 ArtLib와 같은 순서로 센다(모든 폴더에 번호가 있으면 번호 순, 아니면 아래에서 위로). 폴더가 없으면 전체가 한 컷이다
            var groups = top.Where(n => n.Group).ToList();
            int Num(PsdNode g) { var w = Words(g.Name); return w.Length > 0 && int.TryParse(w[0], out var n) ? n : int.MinValue; }
            if (groups.All(g => Num(g) != int.MinValue)) groups = groups.OrderBy(Num).ToList();
            var cuts = groups.Count > 0
                ? groups.Select(g => (list: top.Where(n => !n.Group || n == g).ToList(), force: true, group: g)).ToList()
                : new List<(List<PsdNode> list, bool force, PsdNode group)> { (top.ToList(), false, null) };

            var sp = new Split { W = d.W, H = d.H };
            foreach (var l in pref) { string n = LayerName(l.Name); if (!sp.Names.Contains(n)) { sp.Names.Add(n); sp.Depths.Add(DepthOf(l.Name)); } }
            foreach (var _ in sp.Names) sp.Layers.Add(new List<byte[]>());

            var vis = leaves.ToDictionary(l => l, l => l.Visible);
            try
            {
                foreach (var cut in cuts)
                {
                    int hold = 1;
                    if (cut.group != null) foreach (var w in Words(cut.group.Name)) if (w.EndsWith("f") && int.TryParse(w.Substring(0, w.Length - 1), out var hv) && hv > 0) { hold = hv; break; }
                    sp.Holds.Add(hold);
                    foreach (var l in leaves) l.Visible = vis[l] && !IsPrefabLayer(l.Name);
                    sp.Body.Add(Psd.Compose(cut.list, 0, 0, d.W, d.H, cut.force));
                    for (int li = 0; li < sp.Names.Count; li++)
                    {
                        foreach (var l in leaves) l.Visible = vis[l] && IsPrefabLayer(l.Name) && LayerName(l.Name) == sp.Names[li];
                        var px = Psd.Compose(cut.list, 0, 0, d.W, d.H, cut.force);
                        sp.Layers[li].Add(Empty(px) ? null : px);
                    }
                }
            }
            finally { foreach (var kv in vis) kv.Key.Visible = kv.Value; }

            //본체보다 위인지 아래인지는 컷 하나 안의 레이어 순서로 정한다. 본체 레이어 맨 아래보다 밑이면 아래, 아니면 위다
            var sample = cuts.FirstOrDefault(c => c.list.SelectMany(n => n.Leaves()).Any(l => IsPrefabLayer(l.Name)));
            var order = (sample.list ?? cuts[0].list).SelectMany(n => n.Leaves()).ToList();
            var bodyIdx = order.Select((l, i) => (l, i)).Where(x => !IsPrefabLayer(x.l.Name)).Select(x => x.i).ToList();
            int bodyMin = bodyIdx.Count > 0 ? bodyIdx.Min() : -1;
            var place = sp.Names.Select(n =>
            {
                int idx = order.FindIndex(l => IsPrefabLayer(l.Name) && LayerName(l.Name) == n);
                return (name: n, idx, under: idx >= 0 && idx < bodyMin);
            }).ToList();
            var under = place.Where(p => p.under).OrderBy(p => p.idx).ToList();
            var over = place.Where(p => !p.under).OrderBy(p => p.idx).ToList();
            foreach (var n in sp.Names)
            {
                int b = under.FindIndex(p => p.name == n), a = over.FindIndex(p => p.name == n);
                sp.Order.Add(b >= 0 ? -(under.Count - b) : a + 1);
            }
            return sp;
        }

        /// <summary>위에서 아래로 쌓인 줄의 RGBA를 PNG로 만든다.</summary>
        public static byte[] PngTopDown(byte[] rgba, int w, int h)
        {
            var flip = new byte[rgba.Length];
            int row = w * 4;
            for (int y = 0; y < h; y++) Buffer.BlockCopy(rgba, y * row, flip, (h - 1 - y) * row, row);
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try { t.SetPixelData(flip, 0); t.Apply(false, false); return t.EncodeToPNG(); }
            finally { UnityEngine.Object.DestroyImmediate(t); }
        }
        #endregion

        #region Public - Prefab
        /// <summary>
        /// 본체 PNG를 쓰고 가져온 뒤에 부른다. bodyPngs[i]가 몇 번째 컷인지는 cutOfPng[i]에 있다.
        /// split이 null(프리팹 레이어 없음)이면 이 그림의 레이어 프리팹 컷 목록만 비우고, 프리팹 파일과 고른 설정은 남겨 둔다.
        /// </summary>
        public static string Apply(string key, Split split, IList<string> bodyPngs, IList<int> cutOfPng, Vector2? layerPivot = null)
        {
            string prefabPath = $"{Dir}/{Safe(key)}.prefab";
            if (split == null || bodyPngs == null || bodyPngs.Count == 0)
            {
                ClearEntries(prefabPath);
                return "";
            }

            //1) 레이어 PNG. 컷마다 한 장이고, 그림이 없는 컷은 쓰지 않는다
            var layerPaths = new List<string[]>();
            for (int li = 0; li < split.Names.Count; li++)
            {
                string dir = $"{SpriteRoot}/{Safe(key)}/layers/{Safe(split.Names[li])}";
                Directory.CreateDirectory(Full(dir));
                foreach (var old in Directory.GetFiles(Full(dir), "*.png")) { File.Delete(old); if (File.Exists(old + ".meta")) File.Delete(old + ".meta"); }
                var paths = new string[split.Layers[li].Count];
                for (int c = 0; c < paths.Length; c++)
                {
                    var px = split.Layers[li][c];
                    if (px == null) continue;
                    paths[c] = $"{dir}/{Safe(key)}_{Safe(split.Names[li])}_{c:00}.png";
                    File.WriteAllBytes(Full(paths[c]), PngTopDown(px, split.W, split.H));
                }
                layerPaths.Add(paths);
            }
            AssetDatabase.Refresh();

            //2) 가져오기 설정(크기, 기준점, 도트)을 본체 PNG와 똑같이 맞춘다. 그래야 본체가 어디에 어떻게 그려지든 겹쳐 맞는다
            var template = bodyPngs.Where(p => p != null).Select(p => AssetImporter.GetAtPath(p) as TextureImporter).FirstOrDefault(t => t != null);
            foreach (var paths in layerPaths)
                foreach (var p in paths)
                {
                    if (p == null || !(AssetImporter.GetAtPath(p) is TextureImporter importer)) continue;
                    if (template != null)
                    {
                        var settings = new TextureImporterSettings();
                        template.ReadTextureSettings(settings);
                        //본체를 컷마다 잘라 기준점이 컷마다 다르면(화면 연출) 레이어는 캔버스 그대로라 기준점을 따로 준다
                        if (layerPivot.HasValue) { settings.spriteAlignment = (int)SpriteAlignment.Custom; settings.spritePivot = layerPivot.Value; }
                        importer.SetTextureSettings(settings);
                        importer.textureCompression = template.textureCompression;
                        importer.maxTextureSize = template.maxTextureSize;
                    }
                    else
                    {
                        importer.textureType = TextureImporterType.Sprite;
                        importer.filterMode = FilterMode.Point;
                        importer.textureCompression = TextureImporterCompression.Uncompressed;
                        importer.mipmapEnabled = false;
                    }
                    importer.SaveAndReimport();
                }

            //3) 프리팹. 있으면 고쳐 써서 자식의 머티리얼, 레이어, 색을 그대로 둔다
            Directory.CreateDirectory(Full(Dir));
            bool exists = File.Exists(Full(prefabPath));
            var root = exists ? PrefabUtility.LoadPrefabContents(prefabPath) : new GameObject($"Layers_{key}");
            string note;
            try
            {
                var set = root.GetComponent<SpriteLayerSet>();
                if (set == null) set = root.AddComponent<SpriteLayerSet>();
                set.Key = key;
                var layers = new List<SpriteLayerSet.Layer>();
                for (int li = 0; li < split.Names.Count; li++)
                {
                    string n = split.Names[li];
                    var child = root.transform.Find(n);
                    if (child == null) { child = new GameObject(n).transform; child.SetParent(root.transform, false); }
                    var renderer = child.GetComponent<SpriteRenderer>();
                    if (renderer == null) renderer = child.gameObject.AddComponent<SpriteRenderer>();
                    renderer.sprite = null;
                    var keep = set.Layers?.FirstOrDefault(x => x != null && x.Name == n);
                    //그릴 곳은 작업실에서 고른 것이 프리팹에서 바꾼 것보다 앞선다
                    layers.Add(new SpriteLayerSet.Layer { Name = n, Renderer = renderer, SortOffset = split.Order[li], FollowColor = keep?.FollowColor ?? true, DrawOn = split.Depths[li] });
                }
                //이번에 없는 레이어 자식은 고른 설정을 잃지 않게 지우지 않고 꺼 둔다
                foreach (Transform c in root.transform)
                    if (split.Names.Contains(c.name)) c.gameObject.SetActive(true);
                    else if (set.Layers != null && set.Layers.Any(x => x != null && x.Name == c.name)) c.gameObject.SetActive(false);
                set.Layers = layers;

                var entries = new List<SpriteLayerSet.Entry>();
                for (int i = 0; i < bodyPngs.Count; i++)
                {
                    var body = bodyPngs[i] != null ? AssetDatabase.LoadAssetAtPath<Sprite>(bodyPngs[i]) : null;
                    if (body == null) continue;
                    int cut = cutOfPng[i];
                    var entry = new SpriteLayerSet.Entry { Body = body, Layers = new Sprite[split.Names.Count] };
                    for (int li = 0; li < split.Names.Count; li++)
                    {
                        var p = cut >= 0 && cut < layerPaths[li].Length ? layerPaths[li][cut] : null;
                        if (p != null) entry.Layers[li] = AssetDatabase.LoadAssetAtPath<Sprite>(p);
                    }
                    entries.Add(entry);
                }
                set.Entries = entries;
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                note = $"레이어 프리팹 {key}: {string.Join(", ", split.Names)} → {prefabPath}";
            }
            finally
            {
                if (exists) PrefabUtility.UnloadPrefabContents(root);
                else UnityEngine.Object.DestroyImmediate(root);
            }

            //4) 자체 조명은 없을 때만 만든다
            try { EnsureOwnLightSetup(); }
            catch (Exception e) { note += $" · 자체 조명 준비 실패({e.Message})"; }
            AssetDatabase.SaveAssets();
            return note;
        }

        /// <summary>
        /// 레이어의 그릴 곳(이펙트 정렬 레이어)을 비추는 공용 자체 조명 AddressableAssets/Fx/OwnLight.prefab을 준비한다.
        /// 이펙트 정렬 레이어(GameDefine.SortingLayerEffects)만 비추는 글로벌 라이트다. 씬의 글로벌 라이트는 이 레이어들을 비추지 않게 해 둔다.
        /// 공격 이펙트와 같이 쓰는 레이어(SortingLayerEffectShared)는 씬의 글로벌 라이트를 받으므로 비추지 않는다.
        /// 처음 만들 때만 밝기 1, 흰색으로 두고, 그 뒤에는 고친 밝기와 색을 지키며 대상 정렬 레이어만 맞춘다.
        /// 정렬 레이어가 프로젝트 설정(Tags and Layers)에 없으면 예외를 던진다.
        /// </summary>
        public static void EnsureOwnLightSetup()
        {
            var ids = new List<int>();
            var missing = new List<string>();
            foreach (var n in SortingLayerEffects)
            {
                if (n == SortingLayerEffectShared) continue;

                var l = SortingLayer.layers.FirstOrDefault(x => x.name == n);
                if (l.name == n) ids.Add(l.id); else missing.Add(n);
            }
            if (missing.Count > 0) throw new Exception("정렬 레이어가 없어요: " + string.Join(", ", missing) + " (Project Settings › Tags and Layers)");
            var type = Type.GetType("UnityEngine.Rendering.Universal.Light2D, Unity.RenderPipelines.Universal.2D.Runtime")
                       ?? Type.GetType("UnityEngine.Rendering.Universal.Light2D, Unity.RenderPipelines.Universal.Runtime");
            if (type == null) throw new Exception("Light2D 를 찾지 못했어요");
            bool exists = File.Exists(Full(AssetPathFxOwnLight));
            var go = exists ? PrefabUtility.LoadPrefabContents(AssetPathFxOwnLight) : new GameObject("OwnLight");
            try
            {
                var c = go.GetComponent(type);
                if (c == null) c = go.AddComponent(type);
                var so = new SerializedObject(c);
                if (!exists)
                {
                    so.FindProperty("m_LightType").intValue = LightTypeGlobal;
                    so.FindProperty("m_Intensity").floatValue = 1f;
                    so.FindProperty("m_Color").colorValue = Color.white;
                }
                var arr = so.FindProperty("m_ApplyToSortingLayers");
                bool same = arr.arraySize == ids.Count;
                for (int i = 0; same && i < ids.Count; i++) same = arr.GetArrayElementAtIndex(i).intValue == ids[i];
                if (exists && same) return;
                arr.arraySize = ids.Count;
                for (int i = 0; i < ids.Count; i++) arr.GetArrayElementAtIndex(i).intValue = ids[i];
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(go, AssetPathFxOwnLight);
            }
            finally
            {
                if (exists) PrefabUtility.UnloadPrefabContents(go);
                else UnityEngine.Object.DestroyImmediate(go);
            }
        }
        #endregion

        #region Private - Name
        //낱말이 Body가 아닌 그릴 곳 표시(→EffectBack 등)인지
        private static bool IsDepthWord(string w) => w.StartsWith(DepthMark) && Enum.TryParse<SpriteLayerSet.Depth>(w.Substring(DepthMark.Length), out var d) && d != SpriteLayerSet.Depth.Body;

        //이름에서 ‘프리팹’과 그릴 곳 낱말을 뺀다. 남는 것이 없으면 ‘레이어’다
        private static string Strip(string name)
        {
            var parts = (name ?? "").Trim().Split('·').Select(p => string.Join(" ", p.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w != Tag && !IsDepthWord(w)))).Where(p => p.Length > 0);
            var s = string.Join(" · ", parts);
            return s.Length > 0 ? s : "레이어";
        }

        //표시를 뺀 이름에 ‘프리팹’과 그릴 곳(Body가 아닐 때만)을 붙인다
        private static string Compose(string baseName, SpriteLayerSet.Depth depth)
            => baseName + " · " + Tag + (depth != SpriteLayerSet.Depth.Body ? " · " + DepthMark + depth : "");

        private static string[] Words(string s) => s.Split(new[] { ' ', '·', '\t' }, StringSplitOptions.RemoveEmptyEntries);

        private static string Safe(string s) { foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_'); return s.Replace(' ', '_'); }

        private static string Full(string assetPath) => Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", assetPath);
        #endregion

        #region Private - Prefab
        //알파가 모두 0인지
        private static bool Empty(byte[] px) { for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) return false; return true; }

        //프리팹 레이어가 없어진 그림은 게임에서 레이어가 뜨지 않게 컷 목록만 비운다
        private static void ClearEntries(string prefabPath)
        {
            if (!File.Exists(Full(prefabPath))) return;
            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                var set = root.GetComponent<SpriteLayerSet>();
                if (set == null || set.Entries == null || set.Entries.Count == 0) return;
                set.Entries = new List<SpriteLayerSet.Entry>();
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        #endregion
    }
}
#endif
