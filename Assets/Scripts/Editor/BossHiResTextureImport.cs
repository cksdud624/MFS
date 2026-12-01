using UnityEditor;
using UnityEngine;

/// <summary>
/// AddressableAssets/Boss/HiRes/ 아래 고화질 연출 그림을 스프라이트로, 큰 크기 그대로(최대 4096) 가져온다.
/// 기본 설정이면 가로 2048을 넘는 그림이 줄어들어 흐려진다. 압축 패턴(P2-02)의 가로지르기 그림 등에 쓴다
/// </summary>
public class BossHiResTextureImport : AssetPostprocessor
{
    #region Fields
    //이 경로가 들어간 그림만 바꾼다
    private const string Folder = "/AddressableAssets/Boss/HiRes/";
    #endregion

    #region Event Handlers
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
