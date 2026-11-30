using UnityEngine;

namespace Mori.Client
{
    /// <summary>텍스처 → PNG 바이트(게임에 넣기 · 압축 패턴 그림이 씀). 2026/11/30 정리 6: 예전 잠긴 내보내기(KitExport)에서 이것만 떼어 냄</summary>
    public static class KitPng
    {
        /// <summary>GPU 에만 있는 텍스처도 PNG 로(렌더 텍스처로 옮겨 읽음).</summary>
        public static byte[] Png(Texture2D t)
        {
            if (t == null) return null;
            if (t.isReadable) return t.EncodeToPNG();
            var rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            var tmp = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(t, rt);
                RenderTexture.active = rt;
                tmp.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0, false);
                tmp.Apply(false, false);
                return tmp.EncodeToPNG();
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.DestroyImmediate(tmp);
            }
        }
    }
}
