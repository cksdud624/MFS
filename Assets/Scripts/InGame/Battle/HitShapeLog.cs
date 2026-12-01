using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace InGame.Battle
{
    /// <summary>
    /// 패턴과 위험물이 Physics2D로 직접 맞히는 판정(겹침 상자, 원)을 짧게 남겨 둔다. 작업 오버레이의 판정 보기 창이 읽어서 화면에 그린다.
    /// Enabled를 켰을 때만 기록하고, Box와 Circle은 에디터에서만 컴파일된다(빌드에서는 부르는 줄 자체가 빠진다).
    /// 표(AttackHitBox)로 켜지는 판정은 트리거 콜라이더라서 여기에 남기지 않는다. 도구가 콜라이더를 직접 읽는다.
    /// 판정을 내는 곳이 위험물, 커맨드, 컴포넌트로 흩어져 있어서 Context를 넘기지 않고 static으로 둔다
    /// </summary>
    public static class HitShapeLog
    {
        #region Types
        public struct Shape
        {
            public Vector2 Center;
            //상자 크기. 원이면 x가 반지름이다
            public Vector2 Size;
            //상자 회전(도)
            public float Angle;
            public bool Circle;
            public string Name;
            //기록한 실제 시각(Time.unscaledTime). 멈추거나 느리게 한 동안에도 사라지게 실제 시간으로 잰다
            public float Time;
        }
        #endregion

        #region Fields
        //기록할지. 판정 보기 창이 열려 있는 동안 도구가 켠다
        public static bool Enabled { get; set; }

        //돌려 쓰는 기록 칸 수. 물리 스텝마다 여러 위험물이 기록해도 0.5초 남짓은 남는다
        private const int Capacity = 512;
        //최근 기록 (돌려 쓴다)
        private static readonly Shape[] Shapes = new Shape[Capacity];
        //다음에 쓸 칸
        private static int _next;
        //채워진 칸 수
        private static int _count;
        #endregion

        #region Public
        [Conditional("UNITY_EDITOR")]
        public static void Box(Vector2 center, Vector2 size, float angle, string name)
        {
            if (!Enabled) return;
            Add(new Shape { Center = center, Size = size, Angle = angle, Circle = false, Name = name, Time = UnityEngine.Time.unscaledTime });
        }

        [Conditional("UNITY_EDITOR")]
        public static void Circle(Vector2 center, float radius, string name)
        {
            if (!Enabled) return;
            Add(new Shape { Center = center, Size = new Vector2(radius, radius), Circle = true, Name = name, Time = UnityEngine.Time.unscaledTime });
        }

        /// <summary>maxAge초 안에 남긴 기록을 into에 담는다 (오래된 것부터)</summary>
        public static void CopyRecent(List<Shape> into, float maxAge)
        {
            into.Clear();
            float now = UnityEngine.Time.unscaledTime;
            int start = (_next - _count + Capacity) % Capacity;
            for (int i = 0; i < _count; i++)
            {
                var shape = Shapes[(start + i) % Capacity];
                if (now - shape.Time <= maxAge) into.Add(shape);
            }
        }

        public static void Clear()
        {
            _count = 0;
            _next = 0;
        }
        #endregion

        #region Private
        private static void Add(Shape shape)
        {
            Shapes[_next] = shape;
            _next = (_next + 1) % Capacity;
            if (_count < Capacity) _count++;
        }
        #endregion
    }
}
