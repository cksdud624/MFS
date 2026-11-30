#if UNITY_EDITOR || MFS_DEVTOOLS
using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace Mori.Overlay
{
    /// <summary>
    /// 오버레이 창 틀 (2026/11/30): 제목 막대(끌어서 옮기기) · 닫기 버튼 · 오른쪽 아래 크기 조절 손잡이 · 스크롤되는 내용.
    /// 위치 · 크기 · 열림은 PlayerPrefs 에 창마다 저장해서 다음 플레이에도 그대로 연다. 화면 밖으로 사라지지 않게 늘 붙잡아 둔다.
    /// </summary>
    public sealed class OverlayWindow
    {
        private const float MinWidth = 280f;
        private const float MinHeight = 160f;
        //화면 밖으로 끌어도 이만큼은 늘 보이게 남긴다
        private const float KeepVisible = 80f;
        private const string PrefPrefix = "MFS.Overlay.Win.";

        public readonly OverlayPanel Panel;
        public readonly VisualElement Root;
        public bool IsOpen { get; private set; }
        public event Action<OverlayWindow> Closed;
        public event Action<OverlayWindow> Focused;

        private readonly VisualElement _body;
        private bool _built;
        private Rect _rect;
        //끌기 상태 (0 없음 · 1 옮기기 · 2 크기)
        private int _drag;
        private Vector2 _dragStart;
        private Rect _rectStart;

        public OverlayWindow(OverlayPanel panel)
        {
            Panel = panel;
            Root = new VisualElement();
            Root.AddToClassList("mo-window");
            Root.RegisterCallback<PointerDownEvent>(_ => Focused?.Invoke(this), TrickleDown.TrickleDown);

            var bar = new VisualElement();
            bar.AddToClassList("mo-window__bar");
            bar.Add(OverlayUi.Label(panel.Title, "mo-window__title"));
            var close = OverlayUi.Button("닫기", Close, "mo-window__close");
            bar.Add(close);
            Root.Add(bar);
            HookDrag(bar, 1);

            var scroll = OverlayUi.Scroll();
            _body = scroll.contentContainer;
            _body.AddToClassList("mo-window__body");
            Root.Add(scroll);

            var grip = new VisualElement();
            grip.AddToClassList("mo-window__grip");
            grip.Add(OverlayUi.Label("◢", "mo-window__grip-mark"));
            Root.Add(grip);
            HookDrag(grip, 2);

            _rect = LoadRect(out bool open);
            IsOpen = false;
            Root.style.display = DisplayStyle.None;
            if (open) Open();
        }

        public void Open()
        {
            if (!_built)
            {
                _built = true;
                try { Panel.Build(_body); }
                catch (Exception e) { Debug.LogException(e); _body.Add(OverlayUi.Label($"창을 만들다 오류가 났어요: {e.Message}", "mo-warn")); }
            }
            IsOpen = true;
            Root.style.display = DisplayStyle.Flex;
            Apply();
            Save();
            Panel.OnOpened();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            Root.style.display = DisplayStyle.None;
            Save();
            Panel.OnClosed();
            Closed?.Invoke(this);
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        /// <summary>처음 위치 · 크기로 되돌린다</summary>
        public void ResetRect()
        {
            _rect = Panel.DefaultRect;
            Apply();
            Save();
        }

        /// <summary>바깥 화면 크기가 바뀌면 창이 화면 안에 남게 다시 붙잡는다</summary>
        public void Clamp(Vector2 area)
        {
            if (area.x <= 0f || area.y <= 0f) return;
            _rect.width = Mathf.Clamp(_rect.width, MinWidth, Mathf.Max(MinWidth, area.x));
            _rect.height = Mathf.Clamp(_rect.height, MinHeight, Mathf.Max(MinHeight, area.y));
            _rect.x = Mathf.Clamp(_rect.x, KeepVisible - _rect.width, area.x - KeepVisible);
            _rect.y = Mathf.Clamp(_rect.y, 56f, Mathf.Max(56f, area.y - 40f));
            Apply();
        }

        private void Apply()
        {
            Root.style.left = _rect.x;
            Root.style.top = _rect.y;
            Root.style.width = _rect.width;
            Root.style.height = _rect.height;
        }

        private void HookDrag(VisualElement handle, int mode)
        {
            handle.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                //닫기 버튼을 누른 것은 끌기가 아니다
                if (e.target is Button) return;
                _drag = mode;
                _dragStart = e.position;
                _rectStart = _rect;
                handle.CapturePointer(e.pointerId);
                e.StopPropagation();
            });
            handle.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_drag != mode || !handle.HasPointerCapture(e.pointerId)) return;
                Vector2 delta = (Vector2)e.position - _dragStart;
                if (mode == 1)
                {
                    _rect.x = _rectStart.x + delta.x;
                    _rect.y = _rectStart.y + delta.y;
                }
                else
                {
                    _rect.width = Mathf.Max(MinWidth, _rectStart.width + delta.x);
                    _rect.height = Mathf.Max(MinHeight, _rectStart.height + delta.y);
                }
                var parent = Root.parent;
                if (parent != null) Clamp(parent.layout.size);
                else Apply();
            });
            handle.RegisterCallback<PointerUpEvent>(e =>
            {
                if (_drag != mode) return;
                _drag = 0;
                if (handle.HasPointerCapture(e.pointerId)) handle.ReleasePointer(e.pointerId);
                Save();
            });
            handle.RegisterCallback<PointerCaptureOutEvent>(_ =>
            {
                if (_drag != mode) return;
                _drag = 0;
                Save();
            });
        }

        private Rect LoadRect(out bool open)
        {
            open = false;
            string saved = PlayerPrefs.GetString(PrefPrefix + Panel.Id, "");
            var parts = saved.Split(',');
            if (parts.Length == 5
                && float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float w)
                && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float h))
            {
                open = parts[4] == "1";
                return new Rect(x, y, Mathf.Max(MinWidth, w), Mathf.Max(MinHeight, h));
            }
            return Panel.DefaultRect;
        }

        private void Save()
        {
            string value = string.Join(",",
                _rect.x.ToString("0.#", CultureInfo.InvariantCulture), _rect.y.ToString("0.#", CultureInfo.InvariantCulture),
                _rect.width.ToString("0.#", CultureInfo.InvariantCulture), _rect.height.ToString("0.#", CultureInfo.InvariantCulture),
                IsOpen ? "1" : "0");
            PlayerPrefs.SetString(PrefPrefix + Panel.Id, value);
        }
    }
}
#endif
