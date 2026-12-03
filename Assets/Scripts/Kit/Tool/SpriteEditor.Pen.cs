#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UIElements;

namespace Kit.Tool
{
    //SpriteEditor의 펜 입력을 촘촘히 받는다.
    //화면 이벤트(PointerMove)는 한 화면에 한 번, 마지막 위치만 온다. 펜은 그 사이에도 위치를 여러 번 보내므로(와콤은 1초에 200번 넘게)
    //입력 시스템에서 그 위치를 모두 받아 차례로 잇는다. 화면이 잠깐 멈췄다 풀려도 멈춘 동안의 위치가 다 들어와서 곧은 줄로 튀지 않는다.
    //마우스나 느린 화면처럼 점 사이가 벌어지면 앞뒤 점을 보고 곡선(캣멀-롬)으로 잇는다. 펜과 지우개를 누르는 동안만 입력 시스템에 붙는다
    public sealed partial class SpriteEditor
    {
        #region Fields
        //쌓아 둘 펜 위치의 최대 수. 넘으면 앞의 PenQueueTrim개를 버린다 (화면 이벤트가 오래 오지 않아도 쌓인 것이 끝없이 늘지 않게)
        private const int PenQueueMax = 8192;
        private const int PenQueueTrim = 4096;
        //이보다 가까운 점(그림 px)은 잇지 않는다
        private const float PenMinStep = 0.05f;
        //이보다 먼 점(그림 px)은 곧은 줄 대신 곡선으로 잇는다
        private const float PenCurveDistance = 3f;
        //곡선을 나눌 간격(그림 px)과 나누는 수의 범위
        private const float PenCurveStep = 1.5f;
        private const int PenCurveMinSteps = 2;
        private const int PenCurveMaxSteps = 512;

        //아직 그리지 않은 펜 위치 (화면 좌표, 왼쪽 아래 기준)
        private readonly List<Vector2> _penQueue = new();
        //이번에 이을 점 (그림 좌표). PenStrokeTo가 채워 쓴다
        private readonly List<Vector2> _penPoints = new();
        //마지막으로 이은 점과 그 앞 점 (그림 좌표, 실수)
        private Vector2 _penLast, _penPrev;
        //_penPrev가 유효한지 (획의 첫 구간에는 앞 점이 없다)
        private bool _penHasPrev;
        //받는 장치. 윈도우가 펜을 마우스로도 보낼 때 두 줄이 섞이지 않게, 펜이 있으면 펜만 받는다
        private InputDevice _penDevice;
        //InputSystem.onEvent에 붙어 있는지
        private bool _penHooked;
        #endregion

        #region Event Handlers
        //입력 시스템이 받은 펜(없으면 마우스) 위치를 모두 쌓는다
        private void HandlePenEvent(InputEventPtr eventPtr, InputDevice device)
        {
            //획이 끝났으면 떨어진다 (손을 떼는 이벤트를 놓친 경우에도)
            if (!_drawing || !(_tool == Tool.Pen || _tool == Tool.Eraser)) { PenEnd(); return; }
            if (device is not UnityEngine.InputSystem.Pen && device is not UnityEngine.InputSystem.Mouse) return;
            if (!eventPtr.IsA<StateEvent>() && !eventPtr.IsA<DeltaStateEvent>()) return;
            if (_penDevice == null || (_penDevice is UnityEngine.InputSystem.Mouse && device is UnityEngine.InputSystem.Pen))
            {
                if (_penDevice != device) _penQueue.Clear();
                _penDevice = device;
            }
            if (device != _penDevice) return;
            if (((UnityEngine.InputSystem.Pointer)device).position.ReadValueFromEvent(eventPtr, out Vector2 position)) _penQueue.Add(position);
            if (_penQueue.Count > PenQueueMax) _penQueue.RemoveRange(0, PenQueueTrim);
        }
        #endregion

        #region Private - Pen
        //펜이나 지우개 획을 시작한다 (at은 누른 자리의 그림 좌표)
        private void PenBegin(Vector2 at)
        {
            _penQueue.Clear();
            _penLast = at;
            _penPrev = at;
            _penHasPrev = false;
            _penDevice = null;
            if (_penHooked) return;
            InputSystem.onEvent += HandlePenEvent;
            _penHooked = true;
        }

        //획을 끝내고 입력 시스템에서 떨어진다
        private void PenEnd()
        {
            _penQueue.Clear();
            _penDevice = null;
            if (!_penHooked) return;
            InputSystem.onEvent -= HandlePenEvent;
            _penHooked = false;
        }

        //쌓인 펜 위치를 다 잇고, 마지막에 end(지금 화면 이벤트 자리, 그림 좌표)까지 잇는다
        private void PenStrokeTo(Vector2 end)
        {
            _penPoints.Clear();
            if (_penQueue.Count > 0 && _view.panel != null)
            {
                foreach (var screen in _penQueue)
                {
                    var panelPosition = RuntimePanelUtils.ScreenToPanel(_view.panel, new Vector2(screen.x, Screen.height - screen.y));
                    _penPoints.Add(PxAtF(ViewLocal(panelPosition)));
                }
            }
            _penQueue.Clear();
            _penPoints.Add(end);
            foreach (var point in _penPoints) PenSegment(point);
        }

        //실수 그림 좌표가 들어 있는 픽셀
        private static Vector2Int PenPixel(Vector2 f) => new(Mathf.FloorToInt(f.x), Mathf.FloorToInt(f.y));

        //마지막으로 이은 점에서 to까지 잇는다. 가까우면 곧은 줄, 멀면 곡선이다
        private void PenSegment(Vector2 to)
        {
            var from = _penLast;
            float distance = (to - from).magnitude;
            if (distance < PenMinStep) return;
            var current = PenPixel(from);
            if (distance <= PenCurveDistance || !_penHasPrev)
            {
                foreach (var q in LinePts(current, PenPixel(to))) Stamp(q);
            }
            else
            {
                //벌어진 사이는 앞 점과 진행 방향을 보고 곡선으로 잇는다
                var p0 = _penPrev;
                var p3 = to + (to - from);
                int steps = Mathf.Clamp(Mathf.CeilToInt(distance / PenCurveStep), PenCurveMinSteps, PenCurveMaxSteps);
                for (int i = 1; i <= steps; i++)
                {
                    var c = i == steps ? to : CatmullRom(p0, from, to, p3, (float)i / steps);
                    var pixel = PenPixel(c);
                    if (pixel == current) continue;
                    foreach (var q in LinePts(current, pixel)) Stamp(q);
                    current = pixel;
                }
            }
            _penPrev = from;
            _penHasPrev = true;
            _penLast = to;
        }

        //p1과 p2 사이를 t(0~1)로 나눈 캣멀-롬 곡선 위의 점
        private static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }
        #endregion
    }
}
#endif
