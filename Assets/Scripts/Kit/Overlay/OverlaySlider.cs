#if UNITY_EDITOR
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Overlay
{
    /// <summary>
    /// 오버레이 슬라이더 줄 (2026/11/30): 이름, 값, −/+ 버튼(30px), 슬라이더. 값은 get/set으로 대상에 바로 읽고 쓴다
    /// </summary>
    public sealed class OverlaySlider : VisualElement
    {
        #region Fields
        //대상 값을 읽는 곳과 쓰는 곳
        private readonly Func<float> _get;
        private readonly Action<float> _set;
        //값 범위
        private readonly float _min;
        private readonly float _max;
        //값을 맞출 간격 (0이면 맞추지 않는다)
        private readonly float _step;
        //값 글자 형식
        private readonly string _format;
        private readonly Label _value;
        private readonly Slider _slider;
        //값을 다시 읽어 보이는 중인지. 그동안은 슬라이더가 바뀌었다는 알림을 무시한다
        private bool _refreshing;
        #endregion

        #region Init
        public OverlaySlider(string title, Func<float> get, Action<float> set, float min, float max, string format, float step, float? defaultValue = null)
        {
            _get = get;
            _set = set;
            _min = min;
            _max = max;
            _step = step;
            _format = format;
            AddToClassList("mo-slider");

            var head = new VisualElement();
            head.AddToClassList("mo-slider__head");
            head.Add(OverlayUi.Label(title, "mo-slider__title"));
            _value = OverlayUi.Label("", "mo-slider__value");
            head.Add(_value);
            //간격이 없으면 −/+ 한 번에 범위의 1%씩 움직인다
            float delta = step > 0f ? step : (max - min) * 0.01f;
            head.Add(OverlayUi.Button("−", () => Change(_get() - delta), "mo-btn--small"));
            head.Add(OverlayUi.Button("+", () => Change(_get() + delta), "mo-btn--small"));
            //기본값 되돌리기 (기본값을 준 줄만)
            if (defaultValue.HasValue)
            {
                float reset = defaultValue.Value;
                var button = OverlayUi.Button("기본", () => Change(reset), "mo-btn--small");
                button.tooltip = $"기본값 {reset.ToString(format)} 으로";
                head.Add(button);
            }
            Add(head);

            _slider = new Slider(min, max);
            _slider.AddToClassList("mo-slider__bar");
            Add(_slider);
            Refresh();
            _slider.RegisterValueChangedCallback(HandleSliderChanged);
        }
        #endregion

        #region Public
        /// <summary>지금 값을 다시 읽어 보인다</summary>
        public void Refresh()
        {
            _refreshing = true;
            float value = _get();
            _slider.SetValueWithoutNotify(value);
            _value.text = value.ToString(_format);
            _refreshing = false;
        }
        #endregion

        #region Event Handlers
        private void HandleSliderChanged(ChangeEvent<float> e)
        {
            if (_refreshing) return;
            Change(e.newValue);
        }
        #endregion

        #region Private
        private void Change(float value)
        {
            if (_step > 0f) value = Mathf.Round(value / _step) * _step;
            value = Mathf.Clamp(value, _min, _max);
            _set(value);
            Refresh();
        }
        #endregion
    }
}
#endif
