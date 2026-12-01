#if UNITY_EDITOR
using System.Collections.Generic;
using InGame.Battle;
using InGame.Component.Controller;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Overlay
{
    /// <summary>
    /// 패턴 실행 창 (2026/11/30): 지금 보스의 패턴을 목록에서 골라 바로 실행하거나 반복하고, 페이즈를 넘기고, 게임 빠르기를 늦춘다.
    /// 메인의 연결 지점만 쓴다: ControllerBossAI.GetTestPatterns, RunTestPattern, SkipPhaseForTest, TestStateName, BattleToolLink.TimeScale.
    /// 빠르기는 오버레이를 닫거나 이 창을 닫으면 1로 돌아간다
    /// </summary>
    public sealed class OverlayPatternPanel : OverlayPanel
    {
        #region Fields
        //게임 빠르기 고르기 (배율과 버튼 이름)
        private static readonly float[] Speeds = { 0f, 0.25f, 0.5f, 1f };
        private static readonly string[] SpeedNames = { "멈춤", "0.25배", "0.5배", "1배" };
        //보스와 상태를 다시 보는 간격(초)
        private const float LookInterval = 0.25f;
        //실행 직후에는 아직 쉬는 중으로 보이므로 이만큼(초) 뒤부터 반복을 본다
        private const float RepeatStartDelay = 0.6f;
        //보스 AI가 쉬는 상태의 이름 (반복은 이때 다시 실행한다)
        private const string IdleStateName = "Idle";

        public override string Id => "patterns";
        public override string Title => "패턴 실행";
        public override int Order => 10;
        public override Rect DefaultRect => new(520f, 72f, 520f, 640f);

        //지금 보스 (없으면 다시 찾는다)
        private ControllerBossAI _boss;
        private Label _state, _empty;
        //패턴 목록 칸과 빠르기 고르기 줄
        private VisualElement _list, _speed;
        private Button _repeatButton;
        //패턴 번호마다 실행 버튼
        private readonly Dictionary<long, Button> _runButtons = new();
        //반복할 패턴 번호 (마지막으로 실행한 것)
        private long _repeatId;
        //반복이 켜져 있는지
        private bool _repeat;
        //다음에 보스를 다시 볼 시각과 반복을 보기 시작할 시각 (실제 시간)
        private float _nextLook, _repeatReadyAt;
        //지금 목록을 만든 보스와 패턴 수. 바뀌면 목록을 다시 만든다
        private string _listKey = "";
        #endregion

        #region Init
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
            _speed = OverlayUi.Choice(SpeedNames, CurrentSpeedIndex, i => BattleToolLink.TimeScale = Speeds[i]);
            control.Add(_speed);
            control.Add(OverlayUi.Label("반복을 켜면 마지막으로 실행한 패턴을 끝날 때마다 다시 실행해요.", "mo-text mo-text--quiet mo-text--wrap"));

            var patterns = OverlayUi.Section(body, "패턴 (표 번호순, 페이즈와 상관없이 실행)");
            _empty = OverlayUi.Label("보스전에서 열어 주세요.", "mo-text mo-text--quiet");
            patterns.Add(_empty);
            _list = new VisualElement();
            patterns.Add(_list);
            Look();
        }
        #endregion

        #region LifeCycle
        public override void Tick(float dt)
        {
            if (Time.unscaledTime >= _nextLook)
            {
                _nextLook = Time.unscaledTime + LookInterval;
                Look();
            }
            //반복: 보스가 쉬는 중이 되면 같은 패턴을 다시
            if (_repeat && _repeatId != 0 && _boss != null && _boss.IsEngaged && Time.unscaledTime >= _repeatReadyAt
                && _boss.TestStateName == IdleStateName && _boss.CurrentPatternId == 0)
            {
                Run(_repeatId);
            }
        }

        public override void OnClosed() => ResetSpeed();
        public override void OnOverlayHidden() => ResetSpeed();
        #endregion

        #region Event Handlers
        private int CurrentSpeedIndex()
        {
            float current = BattleToolLink.TimeScale;
            for (int i = 0; i < Speeds.Length; i++) if (Mathf.Approximately(Speeds[i], current)) return i;
            return Speeds.Length - 1;
        }

        private void ToggleRepeat()
        {
            _repeat = !_repeat;
            _repeatButton.text = _repeat ? "반복 켜짐" : "반복 꺼짐";
            _repeatButton.EnableInClassList("mo-btn--on", _repeat);
        }
        #endregion

        #region Private
        private void ResetSpeed()
        {
            if (BattleToolLink.TimeScale < 1f) BattleToolLink.TimeScale = 1f;
            OverlayUi.RefreshChoice(_speed);
        }

        //보스를 찾고 상태와 목록을 갱신한다
        private void Look()
        {
            if (_boss == null) _boss = Object.FindAnyObjectByType<ControllerBossAI>();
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
                + $"지금 패턴: {(_boss.CurrentPatternId != 0 ? $"{_boss.CurrentPatternId} " : "")}{patternName} · 박 {_boss.Battle.Beat.Now:0.0}"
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
                //앞 10개는 ` + 1 ~ 0 테스트 키로도 실행된다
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
            _repeatReadyAt = Time.unscaledTime + RepeatStartDelay;
            _boss.RunTestPattern(id);
        }
        #endregion
    }
}
#endif
