#if UNITY_EDITOR
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    //SpriteEditor의 떠 있는 컬러 창: 클립 스튜디오처럼 어디든 옮기고 접는다
    public sealed partial class SpriteEditor
    {
        #region LifeCycle
        //창 자리와 접힘은 이번 플레이 동안만 기억한다(정적 값). 플레이를 새로 시작하면 처음 자리로 되돌린다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetColorWindowState() { _colorPos = null; _colorMin = false; }
        #endregion

        #region Public
        /// <summary>컬러 창을 다른 칸(작업실 전체) 위로 옮겨 띄운다. home = 처음 자리(그 칸 안 좌표 · 폭).</summary>
        public void FloatColorsIn(VisualElement host, Func<Rect> home)
        {
            if (_colorWin == null || host == null) return;
            _colorHost = host;
            _colorHome = home;
            host.Add(_colorWin);
            _colorWin.BringToFront();
            host.RegisterCallback<GeometryChangedEvent>(_ => PlaceColorWindow());
            PlaceColorWindow();
        }
        #endregion

        #region Private - Color Window
        /// <summary>컬러 창을 만든다. 모양은 KitStage.uss(ae-cwin)다. 색 패널은 _colorBody 안에 생성자가 넣는다.</summary>
        private void BuildColorWindow()
        {
            _colorWin = new VisualElement { name = "color-window" };
            _colorWin.AddToClassList("ae-cwin");
            var head = new VisualElement();
            head.AddToClassList("ae-cwin-hd");
            _colorWin.Add(head);
            var grip = new Label("컬러  ·  여기를 끌어서 옮기기");
            grip.AddToClassList("ae-k"); grip.AddToClassList("ae-cwin-grip");
            head.Add(grip);
            Btn(head, "처음 자리", ResetColorPos, "처음 자리로 되돌리기");
            _colorMinBtn = Btn(head, "접기", () => SetColorMin(!_colorMin), "접기 · 펴기");
            //몸통은 스크롤 칸이다. 화면이 낮아 창이 다 들어가지 않으면 창 높이를 화면에 맞추고 안에서 굴린다(아래가 잘려 보이지 않던 것을 고쳤다).
            //ScrollView 대신 휠로만 굴린다. ScrollView면 펜으로 색 서클을 끌 때 칸이 같이 끌려간다
            _colorScroll = new VisualElement();
            _colorScroll.style.flexShrink = 1;
            _colorScroll.style.flexGrow = 0;
            _colorScroll.style.minHeight = 0;
            _colorScroll.style.overflow = Overflow.Hidden;
            _colorWin.Add(_colorScroll);
            _colorBody = new VisualElement();
            _colorBody.style.flexDirection = FlexDirection.Column;
            _colorBody.style.flexShrink = 0;
            _colorScroll.Add(_colorBody);
            _colorScroll.RegisterCallback<WheelEvent>(e =>
            {
                float max = Mathf.Max(0f, _colorBody.layout.height - _colorScroll.layout.height);
                if (max <= 0f) return;
                _colorOff = Mathf.Clamp(_colorOff + e.delta.y * ColorWheelStep, 0f, max);
                _colorBody.style.top = -_colorOff;
                e.StopPropagation();
            });
            _colorScroll.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                float max = Mathf.Max(0f, _colorBody.layout.height - _colorScroll.layout.height);
                if (_colorOff > max) { _colorOff = max; _colorBody.style.top = -_colorOff; }
            });
            //머리 줄을 끌어서 옮긴다
            head.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || e.target is Button) return;
                _colorDrag = true;
                _colorGrab = (Vector2)e.position - new Vector2(_colorWin.layout.x, _colorWin.layout.y) - _colorHost.worldBound.position;
                head.CapturePointer(e.pointerId);
                e.StopPropagation();
            });
            head.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!_colorDrag) return;
                PlaceColor((Vector2)e.position - _colorHost.worldBound.position - _colorGrab);
                //끄는 동안 바로 기억한다. 아니면 크기가 바뀔 때 처음 자리로 끌려간다
                _colorPos = new Vector2(_colorWin.style.left.value.value, _colorWin.style.top.value.value);
                e.StopPropagation();
            });
            head.RegisterCallback<PointerUpEvent>(e =>
            {
                if (!_colorDrag) return;
                _colorDrag = false;
                head.ReleasePointer(e.pointerId);
                if (_colorPos == null) _colorPos = new Vector2(_colorWin.style.left.value.value, _colorWin.style.top.value.value);
                e.StopPropagation();
            });
            _colorWin.RegisterCallback<GeometryChangedEvent>(_ => PlaceColorWindow());
            _colorHost = Root;
            Root.Add(_colorWin);
            SetColorMin(_colorMin);
        }

        //옮긴 적이 있으면 그 자리에, 없으면 처음 자리에 둔다
        private void PlaceColorWindow()
        {
            if (_colorPos == null) GoColorHome(); else PlaceColor(_colorPos.Value);
        }

        private void SetColorMin(bool min)
        {
            _colorMin = min;
            _colorScroll.style.display = min ? DisplayStyle.None : DisplayStyle.Flex;
            _colorMinBtn.text = min ? "펴기" : "접기";
            _colorMinBtn.tooltip = min ? "펴기" : "접기";
            PlaceColorWindow();
        }

        private void ResetColorPos()
        {
            _colorPos = null;
            GoColorHome();
        }

        //처음 자리: 받은 칸(작업실 오른쪽 아래)의 폭에 맞추고 아래쪽에 붙인다. 없으면 왼쪽 아래
        private void GoColorHome()
        {
            if (_colorWin == null || _colorHost == null) return;
            float hostW = _colorHost.layout.width, hostH = _colorHost.layout.height;
            if (float.IsNaN(hostW) || hostW < 10f) return;
            FitColorHeight(hostH);
            float winH = _colorWin.layout.height;
            if (float.IsNaN(winH)) winH = 0f;
            //늘 화면 아래쪽에 붙여서 창 아래가 화면 밖으로 나가지 않게 한다
            if (_colorHome != null)
            {
                var home = _colorHome();
                if (home.width > 10f && !Mathf.Approximately(_colorWin.style.width.value.value, home.width)) _colorWin.style.width = home.width;
                SetColorXY(home.x, Mathf.Max(0f, hostH - winH - 2f));
            }
            else
            {
                if (_colorWin.style.width.keyword != StyleKeyword.Undefined || _colorWin.style.width.value.value < 10f) _colorWin.style.width = 560;
                SetColorXY(4f, Mathf.Max(0f, hostH - winH - 4f));
            }
        }

        private void PlaceColor(Vector2 p)
        {
            if (_colorHost == null) return;
            float hostW = _colorHost.layout.width, hostH = _colorHost.layout.height;
            if (float.IsNaN(hostW)) return;
            FitColorHeight(hostH);
            float w = _colorWin.layout.width, h = _colorWin.layout.height;
            if (float.IsNaN(w)) w = 0f;
            if (float.IsNaN(h)) h = 0f;
            //창 전체가 화면 안에 들어오게(아래가 잘리지 않게)
            SetColorXY(Mathf.Clamp(p.x, 0f, Mathf.Max(0f, hostW - w)), Mathf.Clamp(p.y, 0f, Mathf.Max(0f, hostH - h)));
        }

        //화면보다 높으면 창 높이를 화면에 맞춘다(몸통은 안에서 굴린다)
        private void FitColorHeight(float hostH)
        {
            if (float.IsNaN(hostH) || hostH < 60f) return;
            float mh = hostH - 4f;
            if (_colorWin.style.maxHeight.keyword != StyleKeyword.Undefined || Mathf.Abs(_colorWin.style.maxHeight.value.value - mh) > 0.5f) _colorWin.style.maxHeight = mh;
        }

        //값이 실제로 바뀔 때만 스타일을 고친다(0.5px 안쪽의 차이는 무시한다)
        private void SetColorXY(float x, float y)
        {
            if (Mathf.Abs(_colorWin.style.left.value.value - x) > 0.5f || _colorWin.style.left.keyword != StyleKeyword.Undefined) _colorWin.style.left = x;
            if (Mathf.Abs(_colorWin.style.top.value.value - y) > 0.5f || _colorWin.style.top.keyword != StyleKeyword.Undefined) _colorWin.style.top = y;
        }
        #endregion
    }
}
#endif
