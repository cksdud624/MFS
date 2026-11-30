#if UNITY_EDITOR || MFS_DEVTOOLS
using System;
using UnityEngine.UIElements;

namespace Mori.Overlay
{
    /// <summary>
    /// 오버레이 창들이 같이 쓰는 UI 부품 (2026/11/30). 색 · 크기는 Resources/MfsOverlay.uss 한 곳에서 정한다.
    /// 규칙: 버튼 높이 30px 이상, 어두운 바탕 위 흰 글씨, 입력 칸은 #1C2333 바탕 · #7C8AA8 테두리 · 포커스 노란 테두리.
    /// </summary>
    public static class OverlayUi
    {
        public static Button Button(string text, Action onClick, string cls = null)
        {
            var button = new Button(onClick) { text = text };
            button.AddToClassList("mo-btn");
            AddClasses(button, cls);
            return button;
        }

        public static Label Label(string text, string cls = "mo-text")
        {
            var label = new Label(text);
            AddClasses(label, cls);
            return label;
        }

        /// <summary>공백으로 나눈 클래스 여러 개를 붙인다</summary>
        public static void AddClasses(VisualElement element, string classes)
        {
            if (string.IsNullOrEmpty(classes)) return;
            foreach (var name in classes.Split(' '))
                if (name.Length > 0) element.AddToClassList(name);
        }

        /// <summary>제목이 붙은 묶음 상자. 돌려준 상자에 내용을 넣는다</summary>
        public static VisualElement Section(VisualElement parent, string title)
        {
            var box = new VisualElement();
            box.AddToClassList("mo-section");
            box.Add(Label(title, "mo-section__title"));
            parent.Add(box);
            return box;
        }

        /// <summary>왼쪽 이름 · 오른쪽 설명 한 줄 (단축키 안내 등)</summary>
        public static VisualElement Row(string name, string value)
        {
            var row = new VisualElement();
            row.AddToClassList("mo-row");
            row.Add(Label(name, "mo-row__name"));
            row.Add(Label(value, "mo-row__value"));
            return row;
        }

        /// <summary>글 입력 칸. 입력하는 동안 오버레이가 게임 조작 · 테스트 키를 멈춘다(DevOverlay)</summary>
        public static TextField TextField(string value, bool multiline, Action<string> onChanged)
        {
            var field = new TextField { value = value ?? "", multiline = multiline };
            field.AddToClassList("mo-field");
            if (multiline) field.AddToClassList("mo-field--multi");
            if (onChanged != null) field.RegisterValueChangedCallback(e => onChanged(e.newValue));
            return field;
        }

        public static ScrollView Scroll()
        {
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("mo-scroll");
            scroll.mouseWheelScrollSize = 60f;
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            return scroll;
        }

        /// <summary>
        /// 이름 · 값 · −/+ 버튼 · 슬라이더 한 묶음. get 으로 값을 읽고 set 으로 쓴다(바뀔 때마다). step 이 0보다 크면 그 간격으로 맞춘다.
        /// Refresh() 로 지금 값을 다시 읽어 보인다(대상이 바뀌었을 때)
        /// </summary>
        public static OverlaySlider Slider(string title, Func<float> get, Action<float> set, float min, float max, string format, float step = 0f, float? defaultValue = null)
            => new OverlaySlider(title, get, set, min, max, format, step, defaultValue);

        /// <summary>버튼 여러 개 중 하나를 고르는 줄. 고른 버튼은 노랗게 보인다</summary>
        public static VisualElement Choice(string[] labels, Func<int> get, Action<int> set)
        {
            var row = new VisualElement();
            row.AddToClassList("mo-choice");
            var buttons = new Button[labels.Length];
            void Refresh()
            {
                int current = get();
                for (int i = 0; i < buttons.Length; i++) buttons[i].EnableInClassList("mo-btn--on", i == current);
            }
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                buttons[i] = Button(labels[i], () => { set(index); Refresh(); }, "mo-choice__btn");
                row.Add(buttons[i]);
            }
            row.userData = (Action)Refresh;
            Refresh();
            return row;
        }

        /// <summary>Choice 줄의 표시를 지금 값으로 다시 맞춘다</summary>
        public static void RefreshChoice(VisualElement choice)
        {
            (choice?.userData as Action)?.Invoke();
        }

        /// <summary>글을 적는 칸(또는 그 안쪽)인지</summary>
        public static bool IsTyping(VisualElement element)
        {
            for (var x = element; x != null; x = x.parent)
            {
                if (x is TextField || x is IntegerField || x is FloatField || x is DoubleField || x is LongField) return true;
                if (x.ClassListContains("unity-base-text-field") || x.ClassListContains("unity-text-input") || x.ClassListContains("unity-base-text-field__input")) return true;
            }
            return false;
        }
    }
}
#endif
