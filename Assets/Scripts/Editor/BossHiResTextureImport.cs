using UnityEditor;
using UnityEngine;

/// <summary>
/// 고화질 연출 이미지 가져오기 설정 (2026/11/30). Resources/BossHiRes/ 아래 그림은 스프라이트로, 큰 크기 그대로(최대 4096) 가져온다.
/// 기본 설정이면 가로 2048을 넘는 그림이 줄어들어 흐려진다. 압축 패턴(P2-02)의 가로지르기 그림 등에 쓴다
/// </summary>
public class BossHiResTextureImport : AssetPostprocessor
{
    #region Fields
    private const string Folder = "/Resources/BossHiRes/";
    #endregion

    #region Import
    private void OnPreprocessTexture()
    {
        if (!assetPath.Replace('\\', '/').Contains(Folder)) return;
        var importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 100f;
        importer.maxTextureSize = 4096;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.mipmapEnabled = false;
        importer.alphaIsTransparency = true;
        importer.filterMode = FilterMode.Bilinear;
    }
    #endregion
}
