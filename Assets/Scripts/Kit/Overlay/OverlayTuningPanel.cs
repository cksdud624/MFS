#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using Common;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Overlay
{
    /// <summary>
    /// 수치 조절 창 (2026/11/30): 메인의 전투 수치 에셋(CombatTuning)을 실시간으로 바꾼다.
    /// [Tuning] 표시가 붙은 칸을 저절로 찾아 묶음별 슬라이더로 만든다(메인에 칸을 더하면 창에도 저절로 생긴다).
    /// 바꾸면 바로 게임에 반영되고, 0.5초 뒤 에셋에 저장된다(플레이를 끝내도 남는다). 위 찾기 칸으로 이름을 걸러 본다
    /// </summary>
    public sealed class OverlayTuningPanel : OverlayPanel
    {
        #region Fields
        //고친 뒤 에셋에 저장하기까지 기다리는 시간(초). 슬라이더를 끄는 동안 매번 저장하지 않게 한다
        private const float SaveDelay = 0.5f;

        public override string Id => "tuning";
        public override string Title => "수치 조절";
        public override int Order => 40;
        public override Rect DefaultRect => new(520f, 120f, 520f, 640f);

        //찾기로 거를 줄: 슬라이더, 이름, 속한 묶음
        private readonly List<(VisualElement row, string label, VisualElement group)> _rows = new();
        private readonly List<OverlaySlider> _sliders = new();
        //묶음 이름마다 상자
        private readonly Dictionary<string, VisualElement> _groups = new();
        //에셋에 저장할 시각(실제 시간). 0보다 작으면 예약 없음
        private float _saveAt = -1f;
        private Label _status;
        #endregion

        #region Init
        public override void Build(VisualElement body)
        {
            var search = OverlayUi.TextField("", false, Filter);
            search.AddToClassList("mo-search");
            body.Add(OverlayUi.Label("찾기 (이름 일부)", "mo-text mo-text--quiet"));
            body.Add(search);

            var tuning = CombatTuning.Current;
            //기본값 버튼에 쓸 값은 새로 만든 에셋의 초기값에서 읽는다
            var defaults = ScriptableObject.CreateInstance<CombatTuning>();
            foreach (var field in typeof(CombatTuning).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var info = field.GetCustomAttribute<TuningAttribute>();
                if (info == null) continue;
                if (!_groups.TryGetValue(info.Group, out var group))
                {
                    group = OverlayUi.Section(body, info.Group);
                    _groups[info.Group] = group;
                }
                var slider = MakeSlider(field, info, tuning, defaults);
                if (slider == null) continue;
                _sliders.Add(slider);
                group.Add(slider);
                _rows.Add((slider, info.Label, group));
            }
            Object.Destroy(defaults);

            _status = OverlayUi.Label("바꾼 값은 에셋(AddressableAssets/Setting/CombatTuning)에 저장돼요.", "mo-text mo-text--quiet mo-text--wrap");
            body.Add(_status);
            body.Add(OverlayUi.Label("일부 값은 그 동작이 다음에 일어날 때부터 적용돼요 (예: 넉백은 다음 카운터부터).", "mo-text mo-text--quiet mo-text--wrap"));
        }
        #endregion

        #region LifeCycle
        public override void OnOpened()
        {
            foreach (var slider in _sliders) slider.Refresh();
        }

        public override void Tick(float dt)
        {
            if (_saveAt > 0f && Time.unscaledTime >= _saveAt) SaveNow();
        }

        public override void OnClosed() => SaveNow();
        public override void OnOverlayHidden() => SaveNow();
        #endregion

        #region Event Handlers
        private void Filter(string text)
        {
            text = (text ?? "").Trim();
            var visibleGroups = new HashSet<VisualElement>();
            foreach (var (row, label, group) in _rows)
            {
                bool show = text.Length == 0 || label.Contains(text);
                row.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (show) visibleGroups.Add(group);
            }
            foreach (var group in _groups.Values) group.style.display = visibleGroups.Contains(group) ? DisplayStyle.Flex : DisplayStyle.None;
        }
        #endregion

        #region Private
        //float, int 칸만 슬라이더로 만든다. 다른 형식이면 null
        private OverlaySlider MakeSlider(FieldInfo field, TuningAttribute info, CombatTuning tuning, CombatTuning defaults)
        {
            if (field.FieldType == typeof(float))
            {
                float fallback = (float)field.GetValue(defaults);
                return OverlayUi.Slider(info.Label, () => (float)field.GetValue(tuning), v => { field.SetValue(tuning, v); MarkDirty(tuning); },
                    info.Min, info.Max, info.Step >= 1f ? "0" : info.Step >= 0.1f ? "0.0" : "0.00", info.Step, fallback);
            }
            if (field.FieldType == typeof(int))
            {
                float fallback = (int)field.GetValue(defaults);
                return OverlayUi.Slider(info.Label, () => (int)field.GetValue(tuning), v => { field.SetValue(tuning, Mathf.RoundToInt(v)); MarkDirty(tuning); },
                    info.Min, info.Max, "0", Mathf.Max(1f, info.Step), fallback);
            }
            return null;
        }

        private void MarkDirty(CombatTuning tuning)
        {
            EditorUtility.SetDirty(tuning);
            _saveAt = Time.unscaledTime + SaveDelay;
        }

        private void SaveNow()
        {
            if (_saveAt < 0f) return;
            _saveAt = -1f;
            var tuning = CombatTuning.Current;
            if (tuning != null && AssetDatabase.Contains(tuning)) AssetDatabase.SaveAssetIfDirty(tuning);
        }
        #endregion
    }
}
#endif
