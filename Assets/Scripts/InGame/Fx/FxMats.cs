using UnityEngine;

namespace InGame.Fx
{
    /// <summary>‘셰이더 값 곡선’ 적용: 트랙의 mats 를 렌더러들에 MaterialPropertyBlock 으로(머티리얼 파일은 안 바뀜).</summary>
    public static class FxMats
    {
        private static MaterialPropertyBlock _mpb;

        /// <summary>침식 셰이더. FxPlayerLoader가 Addressables로 읽어 넣는다. 없으면 침식 머티리얼을 만들지 않는다</summary>
        public static Shader ErodeShader { get; set; }

        public static void Apply(Renderer[] rs, FxTrack k, float prog)
        {
            if (rs == null || k.mats == null || k.mats.Count == 0) return;
            _mpb ??= new MaterialPropertyBlock();
            foreach (var r in rs)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                foreach (var m in k.mats) if (m != null && !string.IsNullOrEmpty(m.name)) _mpb.SetFloat(m.name, m.At(prog));
                r.SetPropertyBlock(_mpb);
            }
        }

        /// <summary>값을 걸었던 렌더러를 원래대로(풀에 돌려줄 때).</summary>
        public static void Clear(Renderer[] rs)
        {
            if (rs == null) return;
            foreach (var r in rs) if (r != null) r.SetPropertyBlock(null);
        }

        /// <summary>침식 셰이더 머티리얼(빛 · 보통). 없으면 null.</summary>
        public static Material Erode(bool add)
        {
            var sh = ErodeShader;
            if (sh == null || !sh.isSupported) return null;
            var m = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)(add ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            return m;
        }
    }
}
