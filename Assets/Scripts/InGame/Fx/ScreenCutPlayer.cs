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
    /// 화면 연출 재생기 (범용, 다른 보스전에서도 쓴다). 보이지 않는 물체(운반체)가 경로를 따라 움직이다 카메라 화면(+ 규칙의 들어옴 여유)에 들어오는 순간,
    /// 그림을 화면 전체에 처음부터 끝까지 한 번 재생한다.
    ///  · 화면 맞추기: 그림의 100F(16:9)가 화면을 꽉 채운다(넘치는 쪽은 잘린다 — 16:10은 좌우, 21:9는 위아래). 카메라를 따라 화면에 붙어 있다
    ///  · 방향: 운반체가 왼쪽 → 오른쪽이면 그린 그대로, 오른쪽 → 왼쪽이면 규칙에 따라 좌우를 뒤집는다
    ///  · 흐르기: 재생하는 동안 진행 방향으로 화면 폭 × Drift만큼 흐른다
    ///  · 그릴 곳: 규칙의 이펙트 정렬 레이어(씬 조명 대신 자체 조명). 작업실의 ‘프리팹’ 레이어도 SpriteLayerFollower로 같이 붙는다
    ///  · 끝내 못 보면: 규칙에 따라 생략하거나, 운반체가 다 지나간 뒤 강제로 재생한다
    /// 시간은 게임 시간(Time.time)을 따르므로 히트스톱과 느리게 하기에 같이 멈추고 느려진다. 그림과 규칙은 쓸 때 Load로 읽고 끝나면 놓는다
    /// </summary>
    public static class ScreenCutPlayer
    {
        #region Types
        /// <summary>Load가 읽은 규칙과 그림. Release로 놓는다(작업 도구가 넣어 준 그림은 Addressables로 읽은 것이 아니라 놓지 않는다)</summary>
        public sealed class Loaded
        {
            public ScreenCutRule Rule;
            public ScreenCutArt Art;
            //Addressables로 읽어서 놓아야 하는 주소
            public string RuleKey, ArtKey;

            public bool IsValid => Rule != null && Art != null && Art.Cuts != null && Art.Cuts.Length > 0;

            public void Release(AssetManager assets)
            {
                if (RuleKey != null) assets.ReleaseAsset(RuleKey);
                if (ArtKey != null) assets.ReleaseAsset(ArtKey);
                RuleKey = ArtKey = null;
            }
        }
        #endregion

        #region Fields
#if UNITY_EDITOR
        /// <summary>작업 도구가 그리는 중인 그림을 바로 넣어 볼 때 쓴다 (그림 이름 → 그림). null을 돌려주면 게임에 넣은 그림을 쓴다</summary>
        public static Func<string, ScreenCutArt> ToolArt;
#endif
        #endregion

        #region Public
        /// <summary>그림(Fx/ScreenCuts/(이름).asset)과 규칙(Fx/ScreenCuts/Rules/(이름).asset)을 읽는다. 하나라도 없으면 IsValid가 false다</summary>
        public static async UniTask<Loaded> Load(AssetManager assets, string artName, string ruleName)
        {
            var loaded = new Loaded();
            if (string.IsNullOrEmpty(artName) || string.IsNullOrEmpty(ruleName)) return loaded;
            string ruleKey = AssetPathFxScreenCutRules + ruleName + AssetExtensionAsset;
            loaded.Rule = await assets.LoadAssetAsync<ScreenCutRule>(ruleKey, false);
            if (loaded.Rule != null) loaded.RuleKey = ruleKey;
#if UNITY_EDITOR
            loaded.Art = ToolArt?.Invoke(artName);
#endif
            if (loaded.Art == null)
            {
                string artKey = AssetPathFxScreenCuts + artName + AssetExtensionAsset;
                loaded.Art = await assets.LoadAssetAsync<ScreenCutArt>(artKey, false);
                if (loaded.Art != null) loaded.ArtKey = artKey;
            }
            return loaded;
        }

        /// <summary>
        /// 운반체가 지나가는 동안 화면에 들어오면 한 번 재생하고 끝난다. 카메라가 끝내 못 봤으면 true(규칙이 끝에서 재생이면 재생한 뒤에).
        /// carrier = 운반체 위치(월드), carrierDone = 다 지나갔는지, direction = +1 오른쪽으로, -1 왼쪽으로. fps와 drift를 주면 규칙 값을 덮어쓴다
        /// </summary>
        public static async UniTask<bool> Play(ScreenCutRule rule, ScreenCutArt art, Func<Vector2> carrier, Func<bool> carrierDone, float direction,
            CancellationToken cancellationToken, float? fps = null, float? drift = null)
        {
            if (rule == null || art == null || art.Cuts == null || art.Cuts.Length == 0 || carrier == null) return true;
            var go = new GameObject($"Screen Cut {art.Key}");
            try
            {
                var renderer = go.AddComponent<SpriteRenderer>();
                renderer.enabled = false;
                int depth = Mathf.Clamp((int)rule.DrawOn, 0, SortingLayerEffects.Length - 1);
                int layer = SortingLayer.NameToID(SortingLayerEffects[depth]);
                if (SortingLayer.IsValid(layer)) renderer.sortingLayerID = layer;
                renderer.sortingOrder = ScreenCutSortingOrder;
                //작업실의 ‘프리팹’ 레이어도 캐릭터와 같은 장치로 따라 붙는다
                go.AddComponent<SpriteLayerFollower>().Init();

                float rate = Mathf.Max(1f, fps ?? rule.Fps);
                float flow = Mathf.Clamp(drift ?? rule.Drift, 0f, ScreenCutMaxDrift);
                float dir = direction >= 0f ? 1f : -1f;
                bool missed = false;
                float start = -1f;
                while (true)
                {
                    //카메라가 이번 프레임 자리로 옮긴 뒤에 화면에 붙인다
                    await UniTask.Yield(PlayerLoopTiming.PostLateUpdate, cancellationToken);
                    var hasView = TryGetViewRect(Camera.main, out var view);
                    if (start < 0f)
                    {
                        float margin = Mathf.Max(0f, rule.TriggerMargin);
                        bool seen = hasView && new Rect(view.x - margin, view.y - margin, view.width + 2f * margin, view.height + 2f * margin).Contains(carrier());
                        if (!seen && carrierDone != null && carrierDone())
                        {
                            missed = true;
                            if (rule.WhenMissed != ScreenCutRule.Missed.PlayAtEnd) return true;
                            seen = true;
                        }
                        if (!seen) continue;
                        start = Time.time;
                        renderer.flipX = rule.FlipByDirection && dir < 0f;
                        renderer.enabled = true;
                    }

                    float frame = (Time.time - start) * rate;
                    int total = art.TotalHolds;
                    if (frame >= total) return missed;
                    int cut = art.Cuts.Length - 1, sum = 0;
                    for (int i = 0; i < art.Cuts.Length; i++)
                    {
                        sum += art.HoldAt(i);
                        if (frame < sum) { cut = i; break; }
                    }
                    if (renderer.sprite != art.Cuts[cut]) renderer.sprite = art.Cuts[cut];
                    if (!hasView) continue;
                    //100F가 화면을 꽉 채우게, 카메라 가운데 + 흐르기
                    float ppu = renderer.sprite != null ? renderer.sprite.pixelsPerUnit : FxSpritePpu;
                    float perPixel = Mathf.Max(view.width / Mathf.Max(1, art.FrameW), view.height / Mathf.Max(1, art.FrameH));
                    float scale = perPixel * ppu;
                    go.transform.localScale = new Vector3(scale, scale, 1f);
                    float t = Mathf.Clamp01(frame / Mathf.Max(1, total));
                    go.transform.position = new Vector3(view.center.x + dir * flow * view.width * (t - 0.5f), view.center.y, 0f);
                }
            }
            finally
            {
                if (go != null) UnityEngine.Object.Destroy(go);
            }
        }

        /// <summary>카메라가 지금 보는 월드 영역(게임 평면 z = 0 기준). 게임 카메라는 원근이라 거리와 화각으로 잰다. 카메라가 없으면 false</summary>
        public static bool TryGetViewRect(Camera camera, out Rect rect)
        {
            rect = default;
            if (camera == null) return false;
            Vector3 position = camera.transform.position;
            float height;
            if (camera.orthographic) height = camera.orthographicSize * 2f;
            else
            {
                float distance = Mathf.Max(0.1f, Mathf.Abs(position.z));
                height = 2f * distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            }
            float width = height * camera.aspect;
            rect = new Rect(position.x - width * 0.5f, position.y - height * 0.5f, width, height);
            return true;
        }
        #endregion
    }
}
