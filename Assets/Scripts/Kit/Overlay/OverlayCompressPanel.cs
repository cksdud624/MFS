#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using InGame.Battle.Hazard;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using static Common.GameDefine;

namespace Kit.Overlay
{
    /// <summary>
    /// 압축 패턴(P2-02) 고화질 그림 창 (2026/11/30, 예전 IMGUI 조절 창 BossCompressSweepPanel을 오버레이로 옮겼다). ` + C 또는 위 막대 버튼으로 연다.
    /// 메인의 설정 에셋(BossCompressSweepSettings)을 바로 고치고, 0.5초 뒤 에셋에 저장한다(플레이를 끝내도 남는다).
    /// 미리보기는 패턴 없이 그림만 한 번 지나가게 한다(BossCompressCyclesCommand.PreviewSweep)
    /// </summary>
    public sealed class OverlayCompressPanel : OverlayPanel
    {
        #region Fields
        public const string PanelId = "compress-sweep";
        //고친 뒤 에셋에 저장하기까지 기다리는 시간(초). 슬라이더를 끄는 동안 매번 저장하지 않게 한다
        private const float SaveDelay = 0.5f;
        //커브 그래프 안쪽 여백(px)과 그리는 점 수
        private const float CurvePadding = 8f;
        private const int CurveSteps = 80;
        //커브 끝 값이 1에서 이만큼 넘게 벗어나면 경고한다
        private const float CurveEndTolerance = 0.01f;

        public override string Id => PanelId;
        public override string Title => "압축 그림";
        public override int Order => 30;
        public override Rect DefaultRect => new(1060f, 72f, 500f, 760f);

        //근경(Front)을 고치는 중인지. 아니면 원경(Back)
        private bool _editFront = true;
        //에셋에 저장할 시각(실제 시간). 0보다 작으면 예약 없음
        private float _saveAt = -1f;
        private Label _status, _curveWarn, _speedNote;
        //근경/원경 탭, 보는 쪽 고르기, 사이클 순서 줄, 커브 그래프
        private VisualElement _tabs, _facing, _cycleRow, _curve;
        private readonly List<OverlaySlider> _sliders = new();

        private static BossCompressSweepSettings Settings => BossCompressSweepSettings.Current;
        private BossCompressSweepSettings.Image Look => _editFront ? Settings.Front : Settings.Back;
        #endregion

        #region Init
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
            AddSlider(speed, "지나가는 시간 (박)", () => Look.TravelBeats, v => Look.TravelBeats = v, KitSweepLink.MinTravelBeats, KitSweepLink.MaxTravelBeats, "0.0", 0.5f);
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
            speed.Add(_curve);
            speed.Add(OverlayUi.Label("가로 = 시간, 세로 = 지나간 거리. 가파를수록 빨라요 (회색 = 일정한 속도)", "mo-text mo-text--quiet mo-text--wrap"));
            _curveWarn = OverlayUi.Label("커브 끝이 1이 아니라 그림이 화면 밖으로 다 나가지 않아요", "mo-warn");
            speed.Add(_curveWarn);
            speed.Add(OverlayUi.Button("커브 직접 그리기 (인스펙터 열기)", () =>
            {
                Selection.activeObject = Settings;
                EditorGUIUtility.PingObject(Settings);
                SetStatus($"인스펙터의 {(_editFront ? "Front" : "Back")} > Curve 를 눌러 그려 주세요. 다음 그림부터 바로 반영돼요");
            }));

            var order = OverlayUi.Section(body, "사이클 순서 (첫 번째 = 패턴이 나올 때)");
            _cycleRow = new VisualElement();
            _cycleRow.AddToClassList("mo-wrap-row");
            order.Add(_cycleRow);
            AddSlider(order, "여러 장일 때 초당 프레임", () => Settings.Fps, v => Settings.Fps = v, KitSweepLink.MinFps, KitSweepLink.MaxFps, "0", 1f);

            var preview = OverlayUi.Section(body, "미리보기 (패턴 없이 그림만 한 번)");
            var row1 = new VisualElement();
            row1.AddToClassList("mo-wrap-row");
            row1.Add(OverlayUi.Button("근경 →", () => Preview(true, 1f)));
            row1.Add(OverlayUi.Button("← 근경", () => Preview(true, -1f)));
            row1.Add(OverlayUi.Button("원경 →", () => Preview(false, 1f)));
            row1.Add(OverlayUi.Button("← 원경", () => Preview(false, -1f)));
            preview.Add(row1);
            preview.Add(OverlayUi.Label("작업실(도트 편집기)이 열려 있는 동안은 킷의 boss-compress-front / back 그림(그리는 중인 것)으로 지나가요. 작업실을 숨기면 게임 폴더 그림.", "mo-text mo-text--quiet mo-text--wrap"));

            body.Add(OverlayUi.Button("지금 그림 기본값으로", ResetLook));
            _status = OverlayUi.Label("", "mo-text mo-text--quiet mo-text--wrap");
            body.Add(_status);
            RefreshAll();
            _curve.generateVisualContent += DrawCurve;
        }
        #endregion

        #region LifeCycle
        public override void Tick(float dt)
        {
            if (_saveAt > 0f && Time.unscaledTime >= _saveAt) SaveNow();
        }

        public override void OnClosed() => SaveNow();
        public override void OnOverlayHidden() => SaveNow();
        #endregion

        #region Event Handlers
        //커브 그래프: 회색 대각선(일정한 속도) 위에 노란 선(지금 커브)
        private void DrawCurve(MeshGenerationContext context)
        {
            var rect = _curve.contentRect;
            if (rect.width < 10f || rect.height < 10f) return;
            var plot = new Rect(CurvePadding, CurvePadding, rect.width - CurvePadding * 2f, rect.height - CurvePadding * 2f);
            Vector2 At(float x, float y) => new(plot.x + x * plot.width, plot.yMax - Mathf.Clamp(y, -0.1f, 1.1f) * plot.height);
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
            for (int i = 0; i <= CurveSteps; i++)
            {
                float t = i / (float)CurveSteps;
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
        #endregion

        #region Private
        private void AddSlider(VisualElement parent, string title, Func<float> get, Action<float> set, float min, float max, string format, float step = 0f)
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
            _speedNote.text = $"≈ {Look.TravelBeats * BeatSeconds:0.00}초 · 끝나면 다음 박에 도트 결투자가 들어와요";
            var curve = Look.Curve;
            bool bad = curve != null && curve.length >= 2 && Mathf.Abs(curve.Evaluate(1f) - 1f) > CurveEndTolerance;
            _curveWarn.style.display = bad ? DisplayStyle.Flex : DisplayStyle.None;
            _curve.MarkDirtyRepaint();
        }

        private void RebuildCycles()
        {
            _cycleRow.Clear();
            var settings = Settings;
            int count = SpecCompressCycles;
            if (settings.Cycles == null || settings.Cycles.Length < count) Array.Resize(ref settings.Cycles, count);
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

        private void SetStatus(string text)
        {
            if (_status != null) _status.text = text;
        }

        private void MarkDirty()
        {
            EditorUtility.SetDirty(Settings);
            _saveAt = Time.unscaledTime + SaveDelay;
        }

        private void SaveNow()
        {
            if (_saveAt < 0f) return;
            _saveAt = -1f;
            var settings = Settings;
            if (settings != null && AssetDatabase.Contains(settings)) AssetDatabase.SaveAssetIfDirty(settings);
        }
        #endregion
    }
}
#endif
