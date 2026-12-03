#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using InGame;
using InGame.Battle;
using InGame.Fx;
using UnityEngine;

namespace Kit.Tool
{
    /// <summary>
    /// 화면 연출 미리보기. 작업실에서 ‘이 그림 + 이 규칙’을 실제 게임 화면(미리보기 칸, F4)에 재생한다.
    /// 그림은 지금 그리는 그림(저장하지 않은 것도 담긴 ArtLib 실시간 그림)이다. ‘프리팹’ 레이어가 있으면 본체와 레이어는 저장된 PSD를 나눈 것이고(KitLayerLive),
    /// 레이어는 게임과 같이 따로 그려진다.
    /// 재생은 게임과 똑같은 재생기(InGame.Fx.ScreenCutPlayer)가 한다. 보이지 않는 물체가 화면 한쪽 밖에서 반대쪽 밖으로 지나가다 화면에 들어오면 재생한다.
    /// ‘화면 밖으로’는 카메라가 못 보는 길(화면 위)로 지나가게 해서 규칙의 ‘못 봤을 때’를 시험한다.
    /// 작업실이 게임을 멈춰 두었어도 재생하는 동안은 게임을 돌린다(RealFx.RunGameFor).
    /// 지나가는 시간은 미리보기용이고, 실제 게임에서는 부르는 보스 패턴이 정한다.
    /// </summary>
    public static class ScreenCutPreview
    {
        #region Fields
        //물체가 지나가는 시간을 기억하는 PlayerPrefs 키
        private const string PrefTravel = "mori.cut.travel";
        //미리보기 스프라이트를 이만큼 넘게 쌓으면 비운다
        private const int SpriteCacheLimit = 256;
        //미리보기 스프라이트의 Pixels Per Unit
        private const float PreviewPpu = 100f;
        //게임을 돌리는 시간에 더하는 여유(초)
        private const float RunExtraSeconds = 0.5f;
        //물체가 지나가는 시간(초)의 처음 값과 범위
        private const float TravelDefault = 1.2f;
        private const float TravelMin = 0.2f;
        private const float TravelMax = 6f;
        //캔버스(110F)와 화면(100F)의 비율
        private const float CanvasOverFrame = 1.1f;
        //화면(16:9)의 높이 ÷ 폭
        private const float FrameHeightOverWidth = 9f / 16f;
        //출발점과 도착점을 화면(+ 여유) 밖으로 더 밀어 두는 거리(칸)
        private const float OutsideExtra = 1f;
        //미리보기 컷의 기준점 (화면 연출은 화면 가운데 기준이다)
        private static readonly Vector2 CenterPivot = new(0.5f, 0.5f);

        //지금 그리는 그림으로 만든 화면 연출 그림 (게임에 넣지 않음)
        private static ScreenCutArt _art;
        //레이어를 나누지 못할 때 합친 그림 텍스처마다 만든 미리보기 스프라이트
        private static readonly Dictionary<Texture2D, Sprite> Sprites = new();
        //재생 중인 미리보기를 멈추는 데 쓴다
        private static CancellationTokenSource _cts;

        /// <summary>그림 이름으로 컷마다 몇 장인지 찾는다. 작업실이 넣고, 그 그림이 편집기에 열려 있을 때만 값을 주고 아니면 null이다.</summary>
        public static Func<string, int[]> HoldsOf;

        /// <summary>미리보기 진행 상황 (없으면 null)</summary>
        public static string Status { get; private set; }

        /// <summary>물체가 지나가는 시간(초, 미리보기용)</summary>
        public static float Travel
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat(PrefTravel, TravelDefault), TravelMin, TravelMax);
            set => PlayerPrefs.SetFloat(PrefTravel, Mathf.Clamp(Mathf.Round(value * 10f) / 10f, TravelMin, TravelMax));
        }
        #endregion

        #region Public
        /// <summary>게임(압축 패턴 등)이 그 그림을 쓸 때 부른다. 편집기에 열려 있으면 그리는 중인 그림을, 아니면 게임에 넣은 그림을 쓰도록 null을 돌려준다.</summary>
        public static ScreenCutArt LiveArtFor(string key)
        {
            var holds = HoldsOf?.Invoke(key);
            return holds == null ? null : LiveArt(key, holds);
        }

        /// <summary>지금 그리는 그림으로 만든 화면 연출 그림이다. 게임에 넣지 않고 미리보기에만 쓴다. 그림이 없으면 null이다.</summary>
        public static ScreenCutArt LiveArt(string key, IList<int> holds)
        {
            var a = ArtLib.Get(key);
            if (a == null || a.Frames == null || a.Frames.Length == 0) return null;
            int n = a.Frames.Length;

            Sprite[] cuts;
            var body = KitLayerLive.BodySprites(key, CenterPivot, PreviewPpu);
            if (body != null && body.Length == n && body.All(s => s != null)) cuts = body;
            else
            {
                if (Sprites.Count > SpriteCacheLimit) Sprites.Clear();
                cuts = new Sprite[n];
                for (int i = 0; i < n; i++)
                {
                    var t = a.Frames[i];
                    if (t == null) return null;
                    if (!Sprites.TryGetValue(t, out var s) || s == null || s.texture != t || (int)s.rect.width != t.width || (int)s.rect.height != t.height)
                    {
                        s = Sprite.Create(t, new Rect(0f, 0f, t.width, t.height), CenterPivot, PreviewPpu, 0, SpriteMeshType.FullRect);
                        s.name = $"kit cut preview {key} {i:00}";
                        s.hideFlags = HideFlags.DontSave;
                        Sprites[t] = s;
                    }
                    cuts[i] = s;
                }
            }

            if (_art == null)
            {
                _art = ScriptableObject.CreateInstance<ScreenCutArt>();
                _art.hideFlags = HideFlags.DontSave;
                _art.name = "화면 연출 미리보기";
            }
            _art.Key = key;
            _art.Cuts = cuts;
            _art.Holds = Enumerable.Range(0, n).Select(i => holds != null && i < holds.Count ? Mathf.Max(1, holds[i]) : 1).ToArray();
            _art.CanvasW = a.W; _art.CanvasH = a.H;
            _art.FrameW = Mathf.Max(1, Mathf.RoundToInt(a.W / CanvasOverFrame));
            _art.FrameH = Mathf.Max(1, Mathf.RoundToInt(_art.FrameW * FrameHeightOverWidth));
            return _art;
        }

        /// <summary>
        /// 미리보기를 재생한다. dir이 +1이면 왼쪽에서 오른쪽으로, -1이면 오른쪽에서 왼쪽으로 지나간다. offscreen이면 카메라가 못 보는 길(화면 위)로 지나간다.
        /// 재생하지 못하면 그 이유를, 재생을 시작했으면 null을 돌려준다.
        /// </summary>
        public static string Play(ScreenCutRule rule, string key, IList<int> holds, float dir, bool offscreen)
        {
            if (rule == null) return "연출 규칙이 없어요.";
            if (!CameraDirector.TryGetViewRect(Camera.main, out var view)) return "게임 카메라가 없어요 — 전투 화면에서 해 주세요.";
            var art = LiveArt(key, holds);
            if (art == null) return "그림이 아직 없어요 — 한 획이라도 그린 뒤에 해 주세요.";
            Stop();

            dir = dir >= 0f ? 1f : -1f;
            float margin = Mathf.Max(0f, rule.TriggerMargin);
            //화면 가운데에서 이만큼 떨어지면 화면(+ 여유) 밖이다
            float reach = view.width + margin + OutsideExtra;
            float y = offscreen ? view.yMax + margin + view.height : view.center.y;
            var from = new Vector2(view.center.x - dir * reach, y);
            var to = new Vector2(view.center.x + dir * reach, y);
            float travel = Travel;
            _cts = new CancellationTokenSource();
            Status = "물체가 지나가는 중 — 화면에 들어오면 재생해요";
            Run(rule, art, from, to, travel, dir, _cts.Token).Forget();
            RealFx.RunGameFor?.Invoke(travel + art.TotalHolds / Mathf.Max(1f, rule.Fps) + RunExtraSeconds);
            return null;
        }

        /// <summary>재생 중인 미리보기를 지운다.</summary>
        public static void Stop()
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
            Status = null;
        }
        #endregion

        #region Private
        //물체를 from에서 to로 travel초 동안 옮기며 재생기에 맡기고, 끝나면 결과를 Status에 남긴다
        private static async UniTaskVoid Run(ScreenCutRule rule, ScreenCutArt art, Vector2 from, Vector2 to, float travel, float dir, CancellationToken token)
        {
            float begin = Time.time;
            try
            {
                bool missed = await ScreenCutPlayer.Play(rule, art, BattleToolLink.Battle?.SpriteLayers,
                    () => Vector2.LerpUnclamped(from, to, Mathf.Clamp01((Time.time - begin) / travel)),
                    () => Time.time - begin >= travel, dir, token);
                Status = !missed ? "다 재생했어요"
                    : rule.WhenMissed == ScreenCutRule.Missed.PlayAtEnd ? "카메라가 못 봐서, 물체가 다 지나간 뒤 재생했어요(끝에서 재생)"
                    : "카메라가 못 봐서 재생하지 않았어요(생략)";
            }
            catch (OperationCanceledException) { }
        }
        #endregion
    }
}
#endif
