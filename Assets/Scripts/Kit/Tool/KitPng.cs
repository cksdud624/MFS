#if UNITY_EDITOR
using UnityEngine;

namespace Kit.Tool
{
    /// <summary>텍스처를 PNG 바이트로 바꾼다 (게임에 넣기와 압축 패턴 그림이 쓴다). 예전 잠긴 내보내기(KitExport)에서 이것만 떼어 냈다.</summary>
    public static class KitPng
    {
        /// <summary>텍스처를 PNG로 만든다. GPU에만 있는 텍스처도 렌더 텍스처로 옮겨 읽는다.</summary>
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
                Object.DestroyImmediate(tmp);
            }
        }
    }
}
#endif
