#if UNITY_EDITOR || MFS_DEVTOOLS
using System.Collections.Generic;
using InGame.Battle;
using InGame.Component.Controller;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Overlay
{
    /// <summary>
    /// 패턴 실행 창 (2026/11/30, 킷 재정비 3단계): 지금 보스의 패턴을 목록에서 골라 바로 실행 · 반복하고, 페이즈를 넘기고, 게임 빠르기를 늦춘다.
    /// 메인의 연결 지점만 쓴다: ControllerBossAI.GetTestPatterns · RunTestPattern · SkipPhaseForTest · TestStateName, BattleFeel.ToolTimeScale.
    /// 빠르기는 오버레이를 닫거나 이 창을 닫으면 1로 돌아간다
    /// </summary>
    public sealed class OverlayPatternPanel : OverlayPanel
    {
        private static readonly float[] Speeds = { 0f, 0.25f, 0.5f, 1f };
        private static readonly string[] SpeedNames = { "멈춤", "0.25배", "0.5배", "1배" };

        public override string Id => "patterns";
        public override string Title => "패턴 실행";
        public override int Order => 10;
        public override Rect DefaultRect => new Rect(520f, 72f, 520f, 640f);

        private ControllerBossAI _boss;
        private Label _state, _empty;
        private VisualElement _list, _speed;
        private Button _repeatButton;
        private readonly Dictionary<long, Button> _runButtons = new();
        private long _repeatId;
        private bool _repeat;
        private float _nextLook, _repeatReadyAt;
        private string _listKey = "";

        public override void Build(VisualElement body)
        {
            var status = OverlayUi.Section(body, "지금 상태");
            _state = OverlayUi.Label("보스를 찾는 중…", "mo-text mo-text--wrap");
            status.Add(_state);

            var control = OverlayUi.Section(body, "조작");
            var row = new VisualElement();
            row.AddToClassList("mo-wrap-row");
            _repeatButton = OverlayUi.Button("반복 꺼짐", ToggleRepeat);
            row.Add(_repeatButton);
            row.Add(OverlayUi.Button("다음 페이즈로", () => { if (_boss != null) _boss.SkipPhaseForTest(); }));
            row.Add(OverlayUi.Button("목록 새로고침", () => { _listKey = ""; Look(); }));
            control.Add(row);
            control.Add(OverlayUi.Label("게임 빠르기 (박자도 같이 느려져요)", "mo-text"));
            _speed = OverlayUi.Choice(SpeedNames, CurrentSpeedIndex, i => BattleFeel.ToolTimeScale = Speeds[i]);
            control.Add(_speed);
            control.Add(OverlayUi.Label("반복을 켜면 마지막으로 실행한 패턴을 끝날 때마다 다시 실행해요.", "mo-text mo-text--quiet mo-text--wrap"));

            var patterns = OverlayUi.Section(body, "패턴 (표 번호순, 페이즈와 상관없이 실행)");
            _empty = OverlayUi.Label("보스전에서 열어 주세요.", "mo-text mo-text--quiet");
            patterns.Add(_empty);
            _list = new VisualElement();
            patterns.Add(_list);
            Look();
        }

        public override void Tick(float dt)
        {
            if (Time.unscaledTime >= _nextLook)
            {
                _nextLook = Time.unscaledTime + 0.25f;
                Look();
            }
            //반복: 보스가 쉬는 중이 되면 같은 패턴을 다시
            if (_repeat && _repeatId != 0 && _boss != null && _boss.IsEngaged && Time.unscaledTime >= _repeatReadyAt
                && _boss.TestStateName == "Idle" && _boss.CurrentPatternId == 0)
            {
                Run(_repeatId);
            }
        }

        public override void OnClosed() => ResetSpeed();
        public override void OnOverlayHidden() => ResetSpeed();

        private void ResetSpeed()
        {
            if (BattleFeel.ToolTimeScale < 1f) BattleFeel.ToolTimeScale = 1f;
            OverlayUi.RefreshChoice(_speed);
        }

        private int CurrentSpeedIndex()
        {
            float current = BattleFeel.ToolTimeScale;
            for (int i = 0; i < Speeds.Length; i++) if (Mathf.Approximately(Speeds[i], current)) return i;
            return Speeds.Length - 1;
        }

        //보스를 찾고 상태 · 목록을 갱신한다
        private void Look()
        {
            if (_boss == null) _boss = UnityEngine.Object.FindAnyObjectByType<ControllerBossAI>();
            if (_boss == null)
            {
                _state.text = "보스가 없어요. 보스전에서 열어 주세요.";
                _empty.style.display = DisplayStyle.Flex;
                if (_listKey != "") { _list.Clear(); _runButtons.Clear(); _listKey = ""; }
                return;
            }
            var context = _boss.Context;
            int phaseCount = context != null ? context.PhaseCount : 1;
            string patternName = context != null && !string.IsNullOrEmpty(context.PatternName) ? context.PatternName : "-";
            _state.text = $"{_boss.Definition?.Name ?? "보스"} · 페이즈 {_boss.Phase + 1}/{phaseCount} · 상태 {_boss.TestStateName}\n"
                + $"지금 패턴: {(_boss.CurrentPatternId != 0 ? $"{_boss.CurrentPatternId} " : "")}{patternName} · 박 {BattleBeat.Now:0.0}"
                + (_boss.IsEngaged ? "" : "\n(아직 전투 시작 전이라 실행할 수 없어요)");
            RebuildList();
            foreach (var pair in _runButtons) pair.Value.EnableInClassList("mo-btn--on", pair.Key == _boss.CurrentPatternId || (_repeat && pair.Key == _repeatId));
        }

        private void RebuildList()
        {
            var patterns = _boss.GetTestPatterns();
            string key = _boss.GetHashCode() + ":" + patterns.Count;
            if (key == _listKey) return;
            _listKey = key;
            _list.Clear();
            _runButtons.Clear();
            _empty.style.display = patterns.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (patterns.Count == 0) _empty.text = "고를 수 있는 패턴이 없어요.";
            for (int i = 0; i < patterns.Count; i++)
            {
                var pattern = patterns[i];
                var line = new VisualElement();
                line.AddToClassList("mo-pattern");
                line.Add(OverlayUi.Label(i < 10 ? $"`{(i + 1) % 10}" : "", "mo-pattern__key"));
                line.Add(OverlayUi.Label($"{pattern.Id}  {pattern.Name}", "mo-pattern__name"));
                line.Add(OverlayUi.Label(PhaseText(pattern.Phases), "mo-pattern__phase"));
                long id = pattern.Id;
                var run = OverlayUi.Button("실행", () => Run(id));
                _runButtons[id] = run;
                line.Add(run);
                _list.Add(line);
            }
        }

        private static string PhaseText(IReadOnlyList<int> phases)
        {
            if (phases == null || phases.Count == 0) return "전 페이즈";
            var parts = new string[phases.Count];
            for (int i = 0; i < phases.Count; i++) parts[i] = $"P{phases[i] + 1}";
            return string.Join(" · ", parts);
        }

        private void Run(long id)
        {
            if (_boss == null) return;
            _repeatId = id;
            //실행 직후에는 아직 쉬는 중으로 보이므로 잠시 뒤부터 반복을 본다
            _repeatReadyAt = Time.unscaledTime + 0.6f;
            _boss.RunTestPattern(id);
        }

        private void ToggleRepeat()
        {
            _repeat = !_repeat;
            _repeatButton.text = _repeat ? "반복 켜짐" : "반복 꺼짐";
            _repeatButton.EnableInClassList("mo-btn--on", _repeat);
        }
    }
}
#endif
