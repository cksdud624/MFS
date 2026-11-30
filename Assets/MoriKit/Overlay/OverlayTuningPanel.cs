#if UNITY_EDITOR || MFS_DEVTOOLS
using System.Collections.Generic;
using System.Reflection;
using Common;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Overlay
{
    /// <summary>
    /// 수치 조절 창 (2026/11/30, 킷 재정비 5단계): 메인의 전투 수치 에셋(CombatTuning)을 실시간으로 바꾼다.
    /// [Tuning] 표시가 붙은 칸을 저절로 찾아 묶음별 슬라이더로 만든다(메인에 칸을 더하면 창에도 저절로 생긴다).
    /// 바꾸면 바로 게임에 반영되고, 에디터에서는 0.5초 뒤 에셋에 저장된다(플레이를 끝내도 남는다). 위 찾기 칸으로 이름을 걸러 본다
    /// </summary>
    public sealed class OverlayTuningPanel : OverlayPanel
    {
        public override string Id => "tuning";
        public override string Title => "수치 조절";
        public override int Order => 40;
        public override Rect DefaultRect => new Rect(520f, 120f, 520f, 640f);

        private readonly List<(VisualElement row, string label, VisualElement group)> _rows = new();
        private readonly List<OverlaySlider> _sliders = new();
        private readonly Dictionary<string, VisualElement> _groups = new();
        private float _saveAt = -1f;
        private Label _status;

        public override void Build(VisualElement body)
        {
            var search = OverlayUi.TextField("", false, Filter);
            search.AddToClassList("mo-search");
            body.Add(OverlayUi.Label("찾기 (이름 일부)", "mo-text mo-text--quiet"));
            body.Add(search);

            var tuning = CombatTuning.Current;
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
            UnityEngine.Object.Destroy(defaults);

            _status = OverlayUi.Label(Application.isEditor ? "바꾼 값은 에셋(Resources/Tuning/CombatTuning)에 저장돼요." : "개발용 빌드에서는 이번 실행에만 남아요.", "mo-text mo-text--quiet mo-text--wrap");
            body.Add(_status);
            body.Add(OverlayUi.Label("일부 값은 그 동작이 다음에 일어날 때부터 적용돼요 (예: 넉백은 다음 카운터부터).", "mo-text mo-text--quiet mo-text--wrap"));
        }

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

        private void MarkDirty(CombatTuning tuning)
        {
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(tuning);
            _saveAt = Time.unscaledTime + 0.5f;
#endif
        }

        private void SaveNow()
        {
            if (_saveAt < 0f) return;
            _saveAt = -1f;
#if UNITY_EDITOR
            var tuning = CombatTuning.Current;
            if (tuning != null && UnityEditor.AssetDatabase.Contains(tuning)) UnityEditor.AssetDatabase.SaveAssetIfDirty(tuning);
#endif
        }
    }
}
#endif
