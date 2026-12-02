#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using InGame.Fx;
using UnityEditor;
using UnityEngine;
using static Common.GameDefine;

namespace Kit.Tool
{
    /// <summary>
    /// 화면 연출 그림(cut-…) → 게임 (2026/12/02 이식, 예전 Copy 의 같은 이름 파일). 작업실 ‘게임에 넣기’ 가 부른다.
    ///  · 컷마다 본체 그림(‘프리팹’ 레이어를 뺀 것)에서 빈 곳을 잘라 PNG 로 — Art/Sprite/Character/(그림 이름)/(그림 이름)_00.png …
    ///    기준점은 컷마다 ‘캔버스 정가운데’ 로 맞춘다(잘라도 화면 위치가 그대로)
    ///  · AddressableAssets/Fx/ScreenCuts/(그림 이름).asset (게임의 InGame.Fx.ScreenCutArt) — 컷 스프라이트 · 컷마다 몇 장(코마) · 캔버스 · 화면 크기
    ///  · ‘프리팹’ 레이어는 다른 그림과 같은 공통 단계(KitLayerExport)로 레이어 프리팹에
    /// 빌드에는 PNG · 에셋만 들어간다(PSD 는 안 쓴다)
    /// </summary>
    public static class ScreenCutExport
    {
        #region Fields
        //컷 스프라이트의 Pixels Per Unit (재생기가 화면에 맞춰 키우므로 크기에는 영향이 없다)
        private const float CutPpu = 100f;
        //캔버스(110F)와 화면(100F)의 비율
        private const float CanvasOverFrame = 1.1f;
        #endregion

        #region Public
        public static string Export(string key)
        {
            var split = KitLayerExport.SplitLayers(key, true);
            if (split == null || split.Body.Count == 0) return $"{key}: 그림 파일을 찾지 못했어요(저장했는지 확인해 주세요).";

            //1) 본체 컷 PNG (빈 곳 잘라 냄)
            string safe = KitLayerExport.SafeName(key);
            string dir = $"{MainClipExport.SpriteRoot}/{safe}";
            Directory.CreateDirectory(Full(dir));
            foreach (var old in Directory.GetFiles(Full(dir), "*.png")) { File.Delete(old); if (File.Exists(old + ".meta")) File.Delete(old + ".meta"); }
            var paths = new List<string>();
            var pivots = new List<Vector2>();
            var cuts = new List<int>();
            long fullPx = 0, keptPx = 0;
            for (int c = 0; c < split.Body.Count; c++)
            {
                var rgba = split.Body[c];
                Bounds(rgba, split.W, split.H, out int x0, out int y0, out int x1, out int y1);   //위 → 아래 좌표, 끝 제외
                int w = x1 - x0, h = y1 - y0;
                var crop = new byte[w * h * 4];
                for (int y = 0; y < h; y++) Buffer.BlockCopy(rgba, ((y0 + y) * split.W + x0) * 4, crop, y * w * 4, w * 4);
                string p = $"{dir}/{safe}_{c:00}.png";
                File.WriteAllBytes(Full(p), KitLayerExport.PngTopDown(crop, w, h));
                paths.Add(p);
                cuts.Add(c);
                //기준점 = 캔버스 정가운데를 잘라 낸 조각 기준으로 (아래 → 위)
                float bottom = split.H - y1;
                pivots.Add(new Vector2((split.W * 0.5f - x0) / w, (split.H * 0.5f - bottom) / h));
                fullPx += (long)split.W * split.H; keptPx += (long)w * h;
            }
            AssetDatabase.Refresh();
            for (int i = 0; i < paths.Count; i++)
            {
                if (!(AssetImporter.GetAtPath(paths[i]) is TextureImporter importer)) continue;
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = CutPpu;
                importer.filterMode = FilterMode.Bilinear;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.maxTextureSize = 4096;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteAlignment = (int)SpriteAlignment.Custom;
                settings.spritePivot = pivots[i];
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }

            //2) 그림 에셋
            string artDir = AssetPathFxScreenCuts.TrimEnd('/');
            Directory.CreateDirectory(Full(artDir));
            string assetPath = $"{artDir}/{safe}{AssetExtensionAsset}";
            var art = AssetDatabase.LoadAssetAtPath<ScreenCutArt>(assetPath);
            bool isNew = art == null;
            if (isNew) art = ScriptableObject.CreateInstance<ScreenCutArt>();
            art.Key = key;
            art.Cuts = paths.Select(p => AssetDatabase.LoadAssetAtPath<Sprite>(p)).ToArray();
            art.Holds = split.Holds.ToArray();
            art.CanvasW = split.W; art.CanvasH = split.H;
            art.FrameW = Mathf.RoundToInt(split.W / CanvasOverFrame); art.FrameH = Mathf.RoundToInt(art.FrameW * 9f / 16f);
            if (isNew) AssetDatabase.CreateAsset(art, assetPath); else EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssets();

            //3) 프리팹 레이어 (공통 단계) — 레이어는 캔버스 그대로라 기준점 = 가운데
            string layerNote = "";
            try { layerNote = KitLayerExport.Apply(key, split.Names.Count > 0 ? split : null, paths, cuts, new Vector2(0.5f, 0.5f)); }
            catch (Exception e) { layerNote = "레이어 프리팹 실패: " + e.Message; }

            int frames = split.Holds.Sum();
            string saved = fullPx > 0 ? $" · 빈 곳을 잘라 {100 - keptPx * 100 / fullPx}% 줄임" : "";
            return (layerNote.Length > 0 ? layerNote + "\n" : "") +
                   $"화면 연출 {key}: 컷 {paths.Count}개(코마 합 {frames}) → {assetPath}{saved}. 보스 패턴에서 규칙과 함께 불러 써요.";
        }
        #endregion

        #region Private
        private static string Full(string assetPath) => Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", assetPath);

        //그림이 있는 사각형(위 → 아래, 끝 제외). 빈 그림이면 가운데 1×1
        private static void Bounds(byte[] rgba, int w, int h, out int x0, out int y0, out int x1, out int y1)
        {
            x0 = w; y0 = h; x1 = 0; y1 = 0;
            for (int y = 0; y < h; y++)
            {
                int row = y * w * 4;
                for (int x = 0; x < w; x++)
                {
                    if (rgba[row + x * 4 + 3] == 0) continue;
                    if (x < x0) x0 = x;
                    if (x >= x1) x1 = x + 1;
                    if (y < y0) y0 = y;
                    if (y >= y1) y1 = y + 1;
                }
            }
            if (x1 <= x0 || y1 <= y0) { x0 = w / 2; y0 = h / 2; x1 = x0 + 1; y1 = y0 + 1; }
        }
        #endregion
    }
}
#endif
