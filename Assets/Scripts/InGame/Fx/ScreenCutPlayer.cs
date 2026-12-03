using System;
using System.Threading;
using Common;
using Cysharp.Threading.Tasks;
using InGame.Component;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Fx
{
    /// <summary>
    /// 화면 연출 재생기. 보이지 않는 운반체가 경로를 따라 움직이다 카메라 화면(+ 규칙의 들어옴 여유)에 들어오는 순간, 그림을 화면 전체에 처음부터 끝까지 한 번 재생한다.
    /// 그림의 화면(100F, 16:9)이 게임 화면을 꽉 채우고 넘치는 쪽은 잘린다(16:10은 좌우, 21:9는 위아래). 카메라를 따라 화면에 붙어 있고, 재생하는 동안 진행 방향으로 화면 폭 × Drift만큼 흐른다.
    /// 운반체가 오른쪽에서 왼쪽으로 가면 규칙에 따라 좌우를 뒤집는다. 끝내 화면에 들어오지 않으면 규칙에 따라 생략하거나 다 지나간 뒤 재생한다.
    /// 시간은 게임 시간(Time.time)이라 히트스톱과 느리게 하기에 같이 멈추고 느려진다. 그림과 규칙은 쓸 때 Load로 읽고 끝나면 놓는다.
    /// 특정 보스에 묶이지 않아서 다른 연출도 같은 재생기를 쓴다
    /// </summary>
    public static class ScreenCutPlayer
    {
        #region Types
        /// <summary>Load가 읽은 규칙과 그림. 다 쓰면 Release로 놓는다</summary>
        public sealed class Loaded
        {
            public ScreenCutRule Rule { get; }
            public ScreenCutArt Art { get; }
            //Addressables로 읽어서 놓아야 하는 주소. 작업 도구가 넣어 준 그림은 읽은 것이 아니라서 null이다
            private string _ruleKey, _artKey;

            /// <summary>규칙과 그림이 다 있어서 재생할 수 있는지</summary>
            public bool IsValid => Rule != null && Art != null && Art.HasCuts;
            /// <summary>그림을 한 번 재생하는 시간(초)</summary>
            public float Duration => IsValid ? Art.TotalHolds / Mathf.Max(1f, Rule.Fps) : 0f;

            public Loaded(ScreenCutRule rule, string ruleKey, ScreenCutArt art, string artKey)
            {
                Rule = rule;
                Art = art;
                _ruleKey = ruleKey;
                _artKey = artKey;
            }

            /// <summary>읽은 에셋을 놓는다. 두 번 불러도 한 번만 놓는다</summary>
            public void Release(AssetManager assets)
            {
                if (_ruleKey != null) assets.ReleaseAsset(_ruleKey);
                if (_artKey != null) assets.ReleaseAsset(_artKey);
                _ruleKey = _artKey = null;
            }
        }
        #endregion

        #region Public
        /// <summary>그림(Fx/ScreenCuts/(이름).asset)과 규칙(Fx/ScreenCuts/Rules/(이름).asset)을 읽는다. 하나라도 없으면 IsValid가 false다</summary>
        public static async UniTask<Loaded> Load(AssetManager assets, string artName, string ruleName)
        {
            if (string.IsNullOrEmpty(artName) || string.IsNullOrEmpty(ruleName)) return new Loaded(null, null, null, null);

            string ruleKey = AssetPathFxScreenCutRules + ruleName + AssetExtensionAsset;
            var rule = await assets.LoadAssetAsync<ScreenCutRule>(ruleKey, false);

            ScreenCutArt art = null;
            string artKey = null;
#if UNITY_EDITOR
            art = ToolArt?.Invoke(artName);
#endif
            if (art == null)
            {
                artKey = AssetPathFxScreenCuts + artName + AssetExtensionAsset;
                art = await assets.LoadAssetAsync<ScreenCutArt>(artKey, false);
            }
            return new Loaded(rule, rule != null ? ruleKey : null, art, art != null ? artKey : null);
        }

        /// <summary>
        /// 운반체가 지나가는 동안 화면에 들어오면 한 번 재생하고 끝난다. 카메라가 끝내 보지 못했으면 true다(규칙이 끝에서 재생이면 재생한 뒤에).
        /// carrier는 운반체의 월드 위치, carrierDone은 다 지나갔는지, direction은 +1이면 오른쪽, -1이면 왼쪽으로 간다는 뜻이다. spriteLayers가 있으면 그림의 레이어 프리팹도 띄운다. fps와 drift를 주면 규칙 값 대신 쓴다
        /// </summary>
        public static async UniTask<bool> Play(ScreenCutRule rule, ScreenCutArt art, SpriteLayerLibrary spriteLayers, Func<Vector2> carrier, Func<bool> carrierDone, float direction,
            CancellationToken cancellationToken, float? fps = null, float? drift = null)
        {
            if (rule == null || art == null || !art.HasCuts || carrier == null) return true;

            var go = new GameObject($"Screen Cut {art.Key}");
            try
            {
                var renderer = CreateRenderer(go, rule, spriteLayers);
                float rate = Mathf.Max(1f, fps ?? rule.Fps);
                float flow = Mathf.Clamp(drift ?? rule.Drift, 0f, ScreenCutMaxDrift);
                float sign = direction >= 0f ? 1f : -1f;
                int totalHolds = art.TotalHolds;
                bool missed = false;
                float start = -1f;
                while (true)
                {
                    //카메라가 이번 프레임의 자리로 옮긴 뒤에 화면에 붙인다
                    await UniTask.Yield(PlayerLoopTiming.PostLateUpdate, cancellationToken);
                    bool hasView = CameraDirector.TryGetViewRect(Camera.main, out var view);
                    if (start < 0f)
                    {
                        bool seen = hasView && IsInView(view, rule.TriggerMargin, carrier());
                        if (!seen && carrierDone != null && carrierDone())
                        {
                            missed = true;
                            if (rule.WhenMissed != ScreenCutRule.Missed.PlayAtEnd) return true;
                            seen = true;
                        }
                        if (!seen) continue;

                        start = Time.time;
                        renderer.flipX = rule.FlipByDirection && sign < 0f;
                        renderer.enabled = true;
                    }

                    float frame = (Time.time - start) * rate;
                    if (frame >= totalHolds) return missed;

                    var sprite = art.Cuts[art.CutAt(frame)];
                    if (renderer.sprite != sprite) renderer.sprite = sprite;
                    if (hasView) FitToView(go.transform, renderer, art, view, sign * flow * (frame / Mathf.Max(1, totalHolds) - 0.5f));
                }
            }
            finally
            {
                if (go != null) UnityEngine.Object.Destroy(go);
            }
        }
        #endregion

        #region Private
        //재생 전까지 숨겨 둔 렌더러. 규칙의 이펙트 정렬 레이어에 그리고, 레이어 프리팹의 레이어도 캐릭터와 같은 방식으로 따라 붙는다
        private static SpriteRenderer CreateRenderer(GameObject go, ScreenCutRule rule, SpriteLayerLibrary spriteLayers)
        {
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.enabled = false;
            int depth = Mathf.Clamp((int)rule.DrawOn, 0, SortingLayerEffects.Length - 1);
            int sortingLayer = SortingLayer.NameToID(SortingLayerEffects[depth]);
            if (SortingLayer.IsValid(sortingLayer)) renderer.sortingLayerID = sortingLayer;
            renderer.sortingOrder = ScreenCutSortingOrder;
            go.AddComponent<SpriteLayerFollower>().Init(spriteLayers);
            return renderer;
        }

        //운반체가 화면(+ 들어옴 여유) 안에 있는지
        private static bool IsInView(Rect view, float triggerMargin, Vector2 carrier)
        {
            float margin = Mathf.Max(0f, triggerMargin);
            return new Rect(view.x - margin, view.y - margin, view.width + 2f * margin, view.height + 2f * margin).Contains(carrier);
        }

        //그림의 화면(100F)이 게임 화면을 꽉 채우게 키우고 화면 가운데에 둔다. offset은 화면 폭 비율만큼 옆으로 흐른 거리다
        private static void FitToView(Transform transform, SpriteRenderer renderer, ScreenCutArt art, Rect view, float offset)
        {
            float ppu = renderer.sprite != null ? renderer.sprite.pixelsPerUnit : FxSpritePpu;
            float worldPerPixel = Mathf.Max(view.width / Mathf.Max(1, art.FrameW), view.height / Mathf.Max(1, art.FrameH));
            float scale = worldPerPixel * ppu;
            transform.localScale = new Vector3(scale, scale, 1f);
            transform.position = new Vector3(view.center.x + offset * view.width, view.center.y, 0f);
        }
        #endregion

        #region Editor
#if UNITY_EDITOR
        //작업 도구가 그리는 중인 그림을 바로 넣어 볼 때 쓴다(그림 이름 → 그림). null을 돌려주면 게임에 넣은 그림을 읽는다
        public static Func<string, ScreenCutArt> ToolArt;
#endif
        #endregion
    }
}
