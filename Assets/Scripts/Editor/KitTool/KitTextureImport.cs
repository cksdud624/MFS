using UnityEditor;
using UnityEngine;

namespace KitTool
{
    /// <summary>
    /// UI 그림(Assets/Scripts/Kit/Tool/Resources 아래 png) 가져오기 규칙.
    /// Unity 기본값은 2의 거듭제곱이 아닌 그림을 가까운 크기로 늘이거나 줄여서(240×320 → 256×256)
    /// 인물·배경이 찌그러지고 잘려 보인다. 여기서 원래 크기 그대로, 밉맵 없이, 투명 테두리가 번지지 않게 가져온다.
    /// 처음 한 번은 메뉴 Kit ▸ UI 그림 다시 가져오기 를 누르거나, 프로젝트를 열 때 자동으로 고친다.
    /// </summary>
    public sealed class KitTextureImport : AssetPostprocessor
    {
        #region Fields
        private const string Root = "Assets/Scripts/Kit/Tool/Resources";
        #endregion

        #region Init
        [InitializeOnLoadMethod]
        private static void OnLoad() => EditorApplication.delayCall += () => Fix(false);
        #endregion

        #region Public
        [MenuItem("Kit/UI 그림 다시 가져오기")]
        public static void ReimportAll() => Fix(true);
        #endregion

        #region Event Handlers
        private void OnPreprocessTexture()
        {
            if (!Mine(assetPath)) return;
            Apply((TextureImporter)assetImporter);
        }
        #endregion

        #region Private
        private static bool Mine(string path) => path.Replace('\\', '/').StartsWith(Root) && path.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase);

        private static bool Apply(TextureImporter ti)
        {
            bool changed = ti.textureType != TextureImporterType.Default || ti.npotScale != TextureImporterNPOTScale.None
                || ti.mipmapEnabled || !ti.alphaIsTransparency || ti.wrapMode != TextureWrapMode.Clamp
                || ti.maxTextureSize < 4096 || ti.textureCompression != TextureImporterCompression.CompressedHQ;
            ti.textureType = TextureImporterType.Default;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.sRGBTexture = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.maxTextureSize = 4096;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            return changed;
        }

        private static void Fix(bool force)
        {
            int n = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!Mine(path) || !(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
                    if (Apply(ti) || force) { ti.SaveAndReimport(); n++; }
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
            if (n > 0) Debug.Log($"[킷] UI 그림 {n}개를 원래 크기로 다시 가져왔습니다.");
        }
        #endregion
    }
}
