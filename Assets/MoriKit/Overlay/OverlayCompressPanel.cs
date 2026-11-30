#if UNITY_EDITOR || MFS_DEVTOOLS
using System.Collections.Generic;
using InGame.Battle;
using InGame.Component.Controller.Boss.Commands;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Overlay
{
    /// <summary>
    /// 압축 패턴(P2-02) 고화질 그림 창 (2026/11/30, 예전 IMGUI 조절 창 BossCompressSweepPanel 을 오버레이로 옮김). ` + C 또는 위 막대 버튼으로 연다.
    /// 메인의 설정 에셋(BossCompressSweepSettings)을 바로 고치고, 에디터에서는 0.5초 뒤 에셋에 저장한다(플레이를 끝내도 남는다).
    /// 미리보기는 패턴 없이 그림만 한 번 지나가게 한다(BossCompressCyclesCommand.PreviewSweep)
    /// </summary>
    public sealed class OverlayCompressPanel : OverlayPanel
    {
        public const string PanelId = "compress-sweep";

        public override string Id => PanelId;
        public override string Title => "압축 그림";
        public override int Order => 30;
        public override Rect DefaultRect => new Rect(1060f, 72f, 500f, 760f);

        private bool _editFront = true;
        private float _saveAt = -1f;
        private Label _status, _curveWarn, _speedNote;
        private VisualElement _tabs, _facing, _cycleRow, _curve;
        private readonly List<OverlaySlider> _sliders = new();

        private static BossCompressSweepSettings Settings => BossCompressSweepSettings.Load();
        private BossCompressSweepSettings.Image Look => _editFront ? Settings.Front : Settings.Back;

        public override void Build(VisualElement body)
        {
            _tabs = OverlayUi.Choice(new[] { "근경 (Front)", "원경 (Back)" }, () => _editFront ? 0 : 1, i => { _editFront = i == 0; RefreshAll(); });
            body.Add(_tabs);

            var place = OverlayUi.Section(body, "위치 · 크기 · 밝기");
            AddSlider(place, "크기 (화면 높이 ×)", () => Look.ViewHeight, v => Look.ViewHeight = v, 0.1f, 3f, "0.00");
            AddSlider(place, "세로 위치 (칸, 위 +)", () => Look.OffsetY, v => Look.OffsetY = v, -15f, 15f, "0.0");
            AddSlider(place, "시작 위치 (칸, 지나가는 쪽 +)", () => Look.StartOffset, v => Look.StartOffset = v, -40f, 40f, "0.0");
            AddSlider(place, "끝 위치 (칸, 지나가는 쪽 +)", () => Look.EndOffset, v => Look.EndOffset = v, -40f, 40f, "0.0");
            AddSlider(place, "밝기", () => Look.Brightness, v => Look.Brightness = v, 0f, 1f, "0.00");
            _facing = OverlayUi.Choice(new[] { "← 왼쪽을 봄", "오른쪽을 봄 →" }, () => Look.FacesRight ? 1 : 0, i => { Look.FacesRight = i == 1; MarkDirty(); });
            place.Add(OverlayUi.Label("그림이 보는 쪽", "mo-text"));
            place.Add(_facing);

            var speed = OverlayUi.Section(body, "이동 속도");
            AddSlider(speed, "지나가는 시간 (박)", () => Look.TravelBeats, v => Look.TravelBeats = v, 0.5f, 16f, "0.0", 0.5f);
            _speedNote = OverlayUi.Label("", "mo-text mo-text--quiet");
            speed.Add(_speedNote);
            var presets = new VisualElement();
            presets.AddToClassList("mo-wrap-row");
            AddPreset(presets, "일정", BossCompressSweepSettings.Ease.Linear);
            AddPreset(presets, "점점 빠르게", BossCompressSweepSettings.Ease.Accelerate);
            AddPreset(presets, "점점 느리게", BossCompressSweepSettings.Ease.Decelerate);
            AddPreset(presets, "천천히 출발 · 도착", BossCompressSweepSettings.Ease.SmoothInOut);
            AddPreset(presets, "가운데서 느리게", BossCompressSweepSettings.Ease.SlowMiddle);
            speed.Add(presets);
            _curve = new VisualElement();
            _curve.AddToClassList("mo-curve");
            _curve.generateVisualContent += DrawCurve;
            speed.Add(_curve);
            speed.Add(OverlayUi.Label("가로 = 시간, 세로 = 지나간 거리. 가파를수록 빨라요 (회색 = 일정한 속도)", "mo-text mo-text--quiet mo-text--wrap"));
            _curveWarn = OverlayUi.Label("커브 끝이 1이 아니라 그림이 화면 밖으로 다 나가지 않아요", "mo-warn");
            speed.Add(_curveWarn);
#if UNITY_EDITOR
            speed.Add(OverlayUi.Button("커브 직접 그리기 (인스펙터 열기)", () =>
            {
                UnityEditor.Selection.activeObject = Settings;
                UnityEditor.EditorGUIUtility.PingObject(Settings);
                SetStatus($"인스펙터의 {(_editFront ? "Front" : "Back")} > Curve 를 눌러 그려 주세요. 다음 그림부터 바로 반영돼요");
            }));
#endif

            var order = OverlayUi.Section(body, "사이클 순서 (첫 번째 = 패턴이 나올 때)");
            _cycleRow = new VisualElement();
            _cycleRow.AddToClassList("mo-wrap-row");
            order.Add(_cycleRow);
            AddSlider(order, "여러 장일 때 초당 프레임", () => Settings.Fps, v => Settings.Fps = v, 1f, 30f, "0", 1f);

            var preview = OverlayUi.Section(body, "미리보기 (패턴 없이 그림만 한 번)");
            var row1 = new VisualElement();
            row1.AddToClassList("mo-wrap-row");
            row1.Add(OverlayUi.Button("근경 →", () => Preview(true, 1f)));
            row1.Add(OverlayUi.Button("← 근경", () => Preview(true, -1f)));
            row1.Add(OverlayUi.Button("원경 →", () => Preview(false, 1f)));
            row1.Add(OverlayUi.Button("← 원경", () => Preview(false, -1f)));
            preview.Add(row1);
#if UNITY_EDITOR
            preview.Add(OverlayUi.Label("작업실(도트 편집기)이 열려 있는 동안은 킷의 boss-compress-front / back 그림(그리는 중인 것)으로 지나가요. 작업실을 숨기면 게임 폴더 그림.", "mo-text mo-text--quiet mo-text--wrap"));
#endif

            body.Add(OverlayUi.Button("지금 그림 기본값으로", ResetLook));
            _status = OverlayUi.Label("", "mo-text mo-text--quiet mo-text--wrap");
            body.Add(_status);
            RefreshAll();
        }

        public override void Tick(float dt)
        {
            if (_saveAt > 0f && Time.unscaledTime >= _saveAt) SaveNow();
        }

        public override void OnClosed() => SaveNow();
        public override void OnOverlayHidden() => SaveNow();

        private void AddSlider(VisualElement parent, string title, System.Func<float> get, System.Action<float> set, float min, float max, string format, float step = 0f)
        {
            var slider = OverlayUi.Slider(title, get, v => { set(v); MarkDirty(); RefreshNotes(); }, min, max, format, step);
            _sliders.Add(slider);
            parent.Add(slider);
        }

        private void AddPreset(VisualElement parent, string text, BossCompressSweepSettings.Ease ease)
        {
            parent.Add(OverlayUi.Button(text, () =>
            {
                Look.Curve = BossCompressSweepSettings.PresetCurve(ease);
                MarkDirty();
                RefreshNotes();
            }));
        }

        private void RefreshAll()
        {
            foreach (var slider in _sliders) slider.Refresh();
            OverlayUi.RefreshChoice(_tabs);
            OverlayUi.RefreshChoice(_facing);
            RebuildCycles();
            RefreshNotes();
        }

        private void RefreshNotes()
        {
            if (_speedNote == null) return;
            _speedNote.text = $"≈ {Look.TravelBeats * BattleBeat.BeatSeconds:0.00}초 · 끝나면 다음 박에 도트 결투자가 들어와요";
            var curve = Look.Curve;
            bool bad = curve != null && curve.length >= 2 && Mathf.Abs(curve.Evaluate(1f) - 1f) > 0.01f;
            _curveWarn.style.display = bad ? DisplayStyle.Flex : DisplayStyle.None;
            _curve.MarkDirtyRepaint();
        }

        private void RebuildCycles()
        {
            _cycleRow.Clear();
            var settings = Settings;
            int count = global::Common.GameDefine.SpecCompressCycles;
            if (settings.Cycles == null || settings.Cycles.Length < count) System.Array.Resize(ref settings.Cycles, count);
            for (int i = 0; i < settings.Cycles.Length; i++)
            {
                int index = i;
                bool front = settings.Cycles[i] == BossCompressSweepSettings.Kind.Front;
                _cycleRow.Add(OverlayUi.Button($"{i + 1}: {(front ? "근경" : "원경")}", () =>
                {
                    settings.Cycles[index] = settings.Cycles[index] == BossCompressSweepSettings.Kind.Front ? BossCompressSweepSettings.Kind.Back : BossCompressSweepSettings.Kind.Front;
                    MarkDirty();
                    RebuildCycles();
                }, front ? "mo-btn--on" : null));
            }
        }

        //커브 그래프: 회색 대각선(일정한 속도) 위에 노란 선(지금 커브)
        private void DrawCurve(MeshGenerationContext context)
        {
            var rect = _curve.contentRect;
            if (rect.width < 10f || rect.height < 10f) return;
            float pad = 8f;
            var plot = new Rect(pad, pad, rect.width - pad * 2f, rect.height - pad * 2f);
            Vector2 At(float x, float y) => new Vector2(plot.x + x * plot.width, plot.yMax - Mathf.Clamp(y, -0.1f, 1.1f) * plot.height);
            var painter = context.painter2D;
            painter.lineWidth = 1.5f;
            painter.strokeColor = new Color(0.42f, 0.47f, 0.58f, 1f);
            painter.BeginPath();
            painter.MoveTo(At(0f, 0f));
            painter.LineTo(At(1f, 1f));
            painter.Stroke();
            painter.lineWidth = 2.5f;
            painter.strokeColor = new Color(0.99f, 0.84f, 0.21f, 1f);
            painter.BeginPath();
            const int Steps = 80;
            for (int i = 0; i <= Steps; i++)
            {
                float t = i / (float)Steps;
                var point = At(t, Look.Progress(t));
                if (i == 0) painter.MoveTo(point);
                else painter.LineTo(point);
            }
            painter.Stroke();
        }

        private void Preview(bool front, float direction)
        {
            bool ok = KitSweepLink.Preview(front, direction);
            SetStatus(ok ? "" : "결투자나 그림이 없어서 미리보기를 못 해요 (보스전 안에서 눌러 주세요)");
        }

        private void ResetLook()
        {
            var defaults = ScriptableObject.CreateInstance<BossCompressSweepSettings>();
            var source = _editFront ? defaults.Front : defaults.Back;
            var look = Look;
            look.ViewHeight = source.ViewHeight;
            look.OffsetY = source.OffsetY;
            look.StartOffset = source.StartOffset;
            look.EndOffset = source.EndOffset;
            look.Brightness = source.Brightness;
            look.FacesRight = source.FacesRight;
            look.TravelBeats = source.TravelBeats;
            look.Curve = source.Curve;
            UnityEngine.Object.Destroy(defaults);
            MarkDirty();
            RefreshAll();
        }

        private void SetStatus(string text)
        {
            if (_status != null) _status.text = text;
        }

        private void MarkDirty()
        {
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(Settings);
            _saveAt = Time.unscaledTime + 0.5f;
#endif
        }

        private void SaveNow()
        {
            if (_saveAt < 0f) return;
            _saveAt = -1f;
#if UNITY_EDITOR
            var settings = Settings;
            if (settings != null && UnityEditor.AssetDatabase.Contains(settings)) UnityEditor.AssetDatabase.SaveAssetIfDirty(settings);
#endif
        }
    }
}
namespace Mori.Overlay
{
    /// <summary>
    /// 압축 패턴 그림 ↔ 킷 작업실 (2026/11/30). 결투자 이동 그림도 다른 도트 그림과 같은 시스템(도트 편집기 · ArtLib)으로 그리고, 게임에 들어가는 곳만 다르다.
    ///  · 작업실이 보이는 동안 메인은 킷 그림(그리는 중인 것)으로 지나간다 — 메인 통로 BossCompressSweepSettings.ToolFrames
    ///  · 작업실의 압축 패턴 줄(미리보기 · 지나가는 시간 · 커브 · 초당 프레임)을 메인 설정 · 미리보기에 잇는다 (RealFx.Sweep*)
    /// </summary>
    internal static class KitSweepLink
    {
        private static readonly Dictionary<Texture2D, Sprite> Sprites = new();
        private static readonly BossCompressSweepSettings.Ease[] Eases =
        {
            BossCompressSweepSettings.Ease.Linear, BossCompressSweepSettings.Ease.Accelerate, BossCompressSweepSettings.Ease.Decelerate,
            BossCompressSweepSettings.Ease.SmoothInOut, BossCompressSweepSettings.Ease.SlowMiddle,
        };
        //고른 프리셋(커브는 값만 남으므로 고른 번호를 따로 기억)
        private static readonly int[] _ease = { 0, 0 };

        private static BossCompressSweepSettings Settings => BossCompressSweepSettings.Load();
        private static BossCompressSweepSettings.Image Look(bool front) => front ? Settings.Front : Settings.Back;

        public static void Install()
        {
#if UNITY_EDITOR
            BossCompressSweepSettings.ToolFrames = Frames;
            Mori.Client.BossArtExport.SweepFps = Settings.Fps;
            Mori.Client.RealFx.SweepPreview = (front, direction) => Preview(front, direction);
            Mori.Client.RealFx.GetSweepBeats = front => Look(front).TravelBeats;
            Mori.Client.RealFx.SetSweepBeats = (front, v) => { Look(front).TravelBeats = Mathf.Clamp(v, 0.5f, 16f); Save(); };
            Mori.Client.RealFx.GetSweepFps = () => Settings.Fps;
            Mori.Client.RealFx.SetSweepFps = v => { Settings.Fps = Mathf.Clamp(Mathf.Round(v), 1f, 30f); Mori.Client.BossArtExport.SweepFps = Settings.Fps; Save(); };
            Mori.Client.RealFx.GetSweepEase = front => _ease[front ? 0 : 1];
            Mori.Client.RealFx.SetSweepEase = (front, i) =>
            {
                i = Mathf.Clamp(i, 0, Eases.Length - 1);
                _ease[front ? 0 : 1] = i;
                Look(front).Curve = BossCompressSweepSettings.PresetCurve(Eases[i]);
                Save();
            };
#endif
        }

        public static void Uninstall()
        {
#if UNITY_EDITOR
            BossCompressSweepSettings.ToolFrames = null;
            Mori.Client.RealFx.SweepPreview = null;
            Mori.Client.RealFx.GetSweepBeats = null;
            Mori.Client.RealFx.SetSweepBeats = null;
            Mori.Client.RealFx.GetSweepFps = null;
            Mori.Client.RealFx.SetSweepFps = null;
            Mori.Client.RealFx.GetSweepEase = null;
            Mori.Client.RealFx.SetSweepEase = null;
#endif
        }

        /// <summary>그 그림만 한 번 지나가게. 작업실이 게임을 멈춰 두었어도 지나가는 동안은 게임을 돌린다</summary>
        public static bool Preview(bool front, float direction)
        {
            var look = Look(front);
            DevOverlay.Instance?.RunGameFor(Mathf.Max(0.25f, look.TravelBeats) * BattleBeat.BeatSeconds * 1.3f + 0.6f);
            return BossCompressCyclesCommand.PreviewSweep(front, direction);
        }

        private static void Save()
        {
#if UNITY_EDITOR
            var settings = Settings;
            if (settings == null || !UnityEditor.AssetDatabase.Contains(settings)) return;
            UnityEditor.EditorUtility.SetDirty(settings);
            UnityEditor.AssetDatabase.SaveAssetIfDirty(settings);
#endif
        }

#if UNITY_EDITOR
        //작업실이 보이는 동안만 킷 그림 (숨기면 게임 폴더 그림)
        private static Sprite[] Frames(string path)
        {
            var kit = Mori.Client.KitRoot.Main;
            if (kit == null || !kit.Visible) return null;
            bool front = path == Common.GameDefine.SpecCompressFrontImagePath;
            if (!front && path != Common.GameDefine.SpecCompressBackImagePath) return null;
            var textures = Mori.Client.BossArtExport.Expanded(Mori.Client.BossArtExport.KeyOf(front), Settings.Fps);
            if (textures == null || textures.Length == 0) return null;
            if (Sprites.Count > 256) Sprites.Clear();
            var sprites = new Sprite[textures.Length];
            for (int i = 0; i < textures.Length; i++)
            {
                var texture = textures[i];
                if (texture == null) return null;
                if (!Sprites.TryGetValue(texture, out var sprite) || sprite == null)
                {
                    sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
                    sprite.name = $"kit sweep {i:00}";
                    Sprites[texture] = sprite;
                }
                sprites[i] = sprite;
            }
            return sprites;
        }
#endif
    }
}
#endif
