using UnityEngine;

namespace InGame.Battle.View
{
    /// <summary>
    /// 전투의 임시 표시(위험물, 예고, 레이저)에 쓰는 기본 도형 스프라이트. 그림 파일을 두지 않고 처음 쓸 때 텍스처를 그려서 만든다.
    /// 위험물마다 같은 스프라이트를 따로 만들어 들던 것을 한 곳에 모았다. 상태가 아니라 한 번 만들면 바뀌지 않는 에셋 캐시라서 static으로 둔다
    /// (AttackShapeSprite와 같다). 위험물의 그림이 생기면 이 클래스째 지운다
    /// </summary>
    public static class BattleSprite
    {
        #region Fields
        //점(유도탄)과 원(폭발 범위) 텍스처의 한 변 픽셀 수
        private const int DotSize = 32;
        private const int CircleSize = 64;

        private static Sprite _white, _dot, _circle;
        #endregion

        #region Public
        /// <summary>
        /// 가로세로 1칸짜리 흰 네모. 크기를 그대로 스케일에 넣고 색을 곱해서 쓴다.
        /// 런타임에 만든 에셋은 씬이 내려가며 정리될 수 있어서 파괴되었으면 다시 만든다
        /// </summary>
        public static Sprite White
        {
            get
            {
                if (_white != null) return _white;
                var texture = new Texture2D(1, 1) { filterMode = FilterMode.Point };
                texture.SetPixel(0, 0, Color.white);
                texture.Apply();
                _white = Sprite.Create(texture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
                return _white;
            }
        }

        /// <summary>지름 1칸짜리 점. 가운데는 꽉 차고 가장자리로 갈수록 옅어진다 (유도탄)</summary>
        public static Sprite Dot
        {
            get
            {
                if (_dot != null) return _dot;
                var texture = new Texture2D(DotSize, DotSize) { filterMode = FilterMode.Point };
                float radius = DotSize * 0.5f;
                for (int y = 0; y < DotSize; y++)
                for (int x = 0; x < DotSize; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(radius, radius)) / radius;
                    float alpha = distance < 0.55f ? 1f : Mathf.Clamp01((1f - distance) / 0.45f) * 0.6f;
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
                texture.Apply();
                _dot = Sprite.Create(texture, new Rect(0, 0, DotSize, DotSize), new Vector2(0.5f, 0.5f), DotSize);
                return _dot;
            }
        }

        /// <summary>지름 1칸짜리 원. 안은 옅게 채우고 가장자리를 조금 진하게 두른다 (폭발 범위)</summary>
        public static Sprite Circle
        {
            get
            {
                if (_circle != null) return _circle;
                var texture = new Texture2D(CircleSize, CircleSize) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                float radius = CircleSize * 0.5f;
                for (int y = 0; y < CircleSize; y++)
                for (int x = 0; x < CircleSize; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(radius, radius)) / radius;
                    float alpha = distance > 1f ? 0f : (distance > 0.9f ? 1f : 0.45f);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
                texture.Apply();
                _circle = Sprite.Create(texture, new Rect(0, 0, CircleSize, CircleSize), new Vector2(0.5f, 0.5f), CircleSize);
                return _circle;
            }
        }
        #endregion
    }
}
