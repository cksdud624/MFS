#if UNITY_EDITOR
using System.Collections.Generic;
using InGame.Battle.Hazard;
using InGame.Component.Controller.Boss.Commands;
using InGame.Fx;
using Kit.Tool;
using UnityEditor;
using UnityEngine;
using static Common.GameDefine;

namespace Kit.Overlay
{
    /// <summary>
    /// 압축 패턴 그림 ↔ 킷 작업실. 결투자 이동 그림도 다른 도트 그림과 같은 시스템(도트 편집기, ArtLib)으로 그리고, 게임에 들어가는 곳만 다르다.
    ///  · 작업실이 보이는 동안 메인은 킷 그림(그리는 중인 것)으로 지나간다 (메인 통로 BossCompressSweepSettings.ToolFrames)
    ///  · 작업실의 압축 패턴 줄(미리보기, 지나가는 시간, 커브, 초당 프레임)을 메인 설정과 미리보기에 잇는다 (RealFx.Sweep*)
    /// </summary>
    internal static class KitSweepLink
    {
        #region Fields
        //지나가는 시간(박)과 초당 프레임의 범위. 압축 그림 창의 슬라이더와 같게 둔다
        public const float MinTravelBeats = 0.5f;
        public const float MaxTravelBeats = 16f;
        public const float MinFps = 1f;
        public const float MaxFps = 30f;
        //미리보기 동안 게임을 돌리는 시간: 지나가는 시간 × 여유 배율 + 여유 초. 그림이 다 지나가기 전에 게임이 다시 멈추지 않게 넉넉히 잡는다
        private const float PreviewMinBeats = 0.25f;
        private const float PreviewRunScale = 1.3f;
        private const float PreviewRunExtra = 0.6f;
        //킷 그림 스프라이트를 이만큼 넘게 쌓으면 비운다
        private const int SpriteCacheLimit = 256;
        //킷 그림 스프라이트의 Pixels Per Unit
        private const float SweepSpritePpu = 100f;
        //킷 그림 스프라이트의 기준점 (가운데)
        private static readonly Vector2 SweepSpritePivot = new(0.5f, 0.5f);

        //킷 그림 컷마다 만든 스프라이트
        private static readonly Dictionary<Texture2D, Sprite> Sprites = new();
        //작업실 ‘빠르기 변화’ 번호 순서의 프리셋
        private static readonly BossCompressSweepSettings.Ease[] Eases =
        {
            BossCompressSweepSettings.Ease.Linear, BossCompressSweepSettings.Ease.Accelerate, BossCompressSweepSettings.Ease.Decelerate,
            BossCompressSweepSettings.Ease.SmoothInOut, BossCompressSweepSettings.Ease.SlowMiddle,
        };
        //근경, 원경마다 고른 프리셋 번호. 커브에는 값만 남으므로 고른 번호를 따로 기억한다
        private static readonly int[] SelectedEases = { 0, 0 };

        private static BossCompressSweepSettings Settings => BossCompressSweepSettings.Current;
        #endregion

        #region Public
        public static void Install()
        {
            BossCompressSweepSettings.ToolFrames = Frames;
            BossArtExport.SweepFps = Settings.Fps;
            RealFx.SweepPreview = (front, direction) => Preview(front, direction);
            RealFx.GetSweepBeats = front => Look(front).TravelBeats;
            RealFx.SetSweepBeats = (front, v) => { Look(front).TravelBeats = Mathf.Clamp(v, MinTravelBeats, MaxTravelBeats); Save(); };
            RealFx.GetSweepFps = () => Settings.Fps;
            RealFx.SetSweepFps = v => { Settings.Fps = Mathf.Clamp(Mathf.Round(v), MinFps, MaxFps); BossArtExport.SweepFps = Settings.Fps; Save(); };
            RealFx.GetSweepEase = front => SelectedEases[front ? 0 : 1];
            RealFx.SetSweepEase = (front, i) =>
            {
                i = Mathf.Clamp(i, 0, Eases.Length - 1);
                SelectedEases[front ? 0 : 1] = i;
                Look(front).Curve = BossCompressSweepSettings.PresetCurve(Eases[i]);
                Save();
            };
            //화면 연출: 작업실이 보이는 동안 게임은 그리는 중인 cut- 그림을 쓰고, 작업실 ‘이 그림’ 탭에서 압축 패턴의 근경과 원경을 화면 연출로 정한다
            ScreenCutPlayer.ToolArt = name => KitRoot.Main != null && KitRoot.Main.Visible ? ScreenCutPreview.LiveArtFor(name) : null;
            RealFx.RunGameFor = seconds => DevOverlay.Instance?.RunGameFor(seconds);
            RealFx.GetCompressCut = front => (Look(front).CutArt, Look(front).CutRule);
            RealFx.SetCompressCut = (front, art, rule) => { Look(front).CutArt = art; Look(front).CutRule = rule; Save(); };
        }

        public static void Uninstall()
        {
            BossCompressSweepSettings.ToolFrames = null;
            RealFx.SweepPreview = null;
            RealFx.GetSweepBeats = null;
            RealFx.SetSweepBeats = null;
            RealFx.GetSweepFps = null;
            RealFx.SetSweepFps = null;
            RealFx.GetSweepEase = null;
            RealFx.SetSweepEase = null;
            ScreenCutPlayer.ToolArt = null;
            RealFx.RunGameFor = null;
            RealFx.GetCompressCut = null;
            RealFx.SetCompressCut = null;
        }

        /// <summary>그 그림만 한 번 지나가게 한다. 작업실이 게임을 멈춰 두었어도 지나가는 동안은 게임을 돌린다</summary>
        public static bool Preview(bool front, float direction)
        {
            var look = Look(front);
            DevOverlay.Instance?.RunGameFor(Mathf.Max(PreviewMinBeats, look.TravelBeats) * BeatSeconds * PreviewRunScale + PreviewRunExtra);
            return BossCompressCyclesCommand.PreviewSweep(front, direction);
        }
        #endregion

        #region Event Handlers
        //메인이 압축 그림을 읽을 때(BossCompressSweepSettings.ToolFrames). 작업실이 보이는 동안만 킷 그림을 주고, 숨기면 null(게임 폴더 그림)
        private static Sprite[] Frames(string path)
        {
            var kit = KitRoot.Main;
            if (kit == null || !kit.Visible) return null;
            bool front = path == SpecCompressFrontImagePath;
            if (!front && path != SpecCompressBackImagePath) return null;
            //프리팹 레이어가 있으면 본체만 쓴다. 레이어는 작업실 미리보기 레이어(KitLayerLive)로 게임과 같이 따로(이펙트 정렬 레이어, 자체 조명) 그린다
            string key = BossArtExport.KeyOf(front);
            var body = KitLayerLive.BodySprites(key, SweepSpritePivot, SweepSpritePpu);
            var cuts = body != null ? BossArtExport.ExpandedCuts(key, Settings.Fps) : null;
            if (cuts != null && cuts.Length > 0)
            {
                bool all = true;
                for (int i = 0; i < cuts.Length && all; i++) all = cuts[i] >= 0 && cuts[i] < body.Length && body[cuts[i]] != null;
                if (all)
                {
                    var bodies = new Sprite[cuts.Length];
                    for (int i = 0; i < cuts.Length; i++) bodies[i] = body[cuts[i]];
                    return bodies;
                }
            }
            var textures = BossArtExport.Expanded(key, Settings.Fps);
            if (textures == null || textures.Length == 0) return null;
            if (Sprites.Count > SpriteCacheLimit) Sprites.Clear();
            var sprites = new Sprite[textures.Length];
            for (int i = 0; i < textures.Length; i++)
            {
                var texture = textures[i];
                if (texture == null) return null;
                if (!Sprites.TryGetValue(texture, out var sprite) || sprite == null)
                {
                    sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), SweepSpritePivot, SweepSpritePpu);
                    sprite.name = $"kit sweep {i:00}";
                    Sprites[texture] = sprite;
                }
                sprites[i] = sprite;
            }
            return sprites;
        }
        #endregion

        #region Private
        private static BossCompressSweepSettings.Image Look(bool front) => front ? Settings.Front : Settings.Back;

        private static void Save()
        {
            var settings = Settings;
            if (settings == null || !AssetDatabase.Contains(settings)) return;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssetIfDirty(settings);
        }
        #endregion
    }
}
#endif
