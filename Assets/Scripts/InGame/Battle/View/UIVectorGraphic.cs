using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace InGame.Battle.View
{
    /// <summary>
    /// 코드로 도형을 그리는 uGUI 그래픽. 프레임마다 Clear로 비우고 원, 다각형, 선, 호를 모은 뒤 Commit하면 그 모양이 한 메시로 나간다.
    /// 좌표는 이 그래픽 칸의 왼쪽 위가 0, 0이고 아래로 갈수록 y가 커지는 화면 좌표다(옮겨 온 UI Toolkit 그리기와 같다).
    /// 칸의 로컬 좌표(y 위로)로 바꾸는 곳은 Vertex 하나다. 각도도 이 좌표에서 잰다(0도는 오른쪽, 시계 방향으로 커진다)
    /// </summary>
    public sealed class UIVectorGraphic : MaskableGraphic
    {
        #region Fields
        //원과 호를 나누는 조각 수의 범위. 반지름(px)의 절반만큼 나누되 너무 거칠거나 잘지 않게 묶는다
        private const int MinCircleSegments = 12;
        private const int MaxCircleSegments = 64;
        private const float CircleSegmentsPerPixel = 0.5f;
        //둥근 끝을 그리는 반원 조각 수. 불꽃 줄기처럼 많이 그리는 짧은 선이라 적게 둔다
        private const int CapSegments = 6;
        //꺾이는 곳의 모서리(miter)가 선 두께의 몇 배까지 뻗을 수 있는지. 넘으면 그 배율에서 자른다
        private const float MiterLimit = 4f;

        //이번 프레임에 모은 정점과 삼각형. 프레임마다 비워서 다시 쓴다
        private readonly List<UIVertex> _vertices = new();
        private readonly List<int> _indices = new();
        //선 하나의 점을 모으는 곳(다각형 채우기, 선 긋기). 그리는 쪽이 BeginPath → AddPoint로 채운다
        private readonly List<Vector2> _path = new();
        //Clear할 때의 칸. 화면 좌표를 로컬 좌표로 바꿀 때 쓴다
        private Rect _rect;

        /// <summary>그릴 칸의 크기(px)</summary>
        public Vector2 Size => rectTransform.rect.size;
        #endregion

        #region LifeCycle
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_indices.Count > 0) vh.AddUIVertexStream(_vertices, _indices);
        }
        #endregion

        #region Public - Frame
        /// <summary>이번 프레임 그리기를 시작한다. 앞 프레임에 모은 것을 비운다</summary>
        public void Clear()
        {
            _vertices.Clear();
            _indices.Clear();
            _rect = rectTransform.rect;
        }

        /// <summary>모은 도형을 다음 그리기에 내보낸다</summary>
        public void Commit() => SetVerticesDirty();
        #endregion

        #region Public - Fill
        public void FillCircle(Vector2 center, float radius, Color color) => FillEllipse(center, radius, radius, color);

        public void FillEllipse(Vector2 center, float radiusX, float radiusY, Color color)
        {
            if (radiusX <= 0f || radiusY <= 0f || color.a <= 0f) return;
            int segments = SegmentsFor(Mathf.Max(radiusX, radiusY));
            int start = _vertices.Count;
            AddVertex(center, color);
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                AddVertex(center + new Vector2(Mathf.Cos(angle) * radiusX, Mathf.Sin(angle) * radiusY), color);
                if (i > 0) AddTriangle(start, start + i, start + i + 1);
            }
        }

        public void FillRect(Vector2 topLeft, float width, float height, Color color)
        {
            if (width <= 0f || height <= 0f || color.a <= 0f) return;
            FillQuad(topLeft, topLeft + new Vector2(width, 0f), topLeft + new Vector2(width, height), topLeft + new Vector2(0f, height), color);
        }

        public void FillQuad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
        {
            if (color.a <= 0f) return;
            int start = _vertices.Count;
            AddVertex(a, color);
            AddVertex(b, color);
            AddVertex(c, color);
            AddVertex(d, color);
            AddTriangle(start, start + 1, start + 2);
            AddTriangle(start, start + 2, start + 3);
        }

        public void FillTriangle(Vector2 a, Vector2 b, Vector2 c, Color color)
        {
            if (color.a <= 0f) return;
            int start = _vertices.Count;
            AddVertex(a, color);
            AddVertex(b, color);
            AddVertex(c, color);
            AddTriangle(start, start + 1, start + 2);
        }

        /// <summary>BeginPath로 모은 점을 볼록 다각형으로 채운다. 오목하면 모양이 틀어진다</summary>
        public void FillPath(Color color)
        {
            if (_path.Count < 3 || color.a <= 0f) return;
            int start = _vertices.Count;
            for (int i = 0; i < _path.Count; i++) AddVertex(_path[i], color);
            for (int i = 1; i < _path.Count - 1; i++) AddTriangle(start, start + i, start + i + 1);
        }
        #endregion

        #region Public - Stroke
        /// <summary>두께 있는 선. 끝은 둥글다</summary>
        public void Line(Vector2 from, Vector2 to, float width, Color color)
        {
            BeginPath();
            AddPoint(from);
            AddPoint(to);
            StrokePath(width, color, false);
        }

        /// <summary>원 둘레의 고리</summary>
        public void Ring(Vector2 center, float radius, float width, Color color) => Arc(center, radius, 0f, 360f, width, color);

        /// <summary>호. 각도는 도이고 0도가 오른쪽, 시계 방향으로 커진다. 한 바퀴면 닫힌 고리로, 아니면 끝이 둥근 호로 그린다</summary>
        public void Arc(Vector2 center, float radius, float startDegree, float endDegree, float width, Color color)
        {
            if (radius <= 0f) return;
            float sweep = endDegree - startDegree;
            bool closed = Mathf.Abs(sweep) >= 360f - 0.01f;
            int segments = Mathf.Max(2, Mathf.CeilToInt(SegmentsFor(radius) * Mathf.Min(1f, Mathf.Abs(sweep) / 360f)));
            BeginPath();
            int count = closed ? segments : segments + 1;
            for (int i = 0; i < count; i++)
            {
                float angle = (startDegree + sweep * i / segments) * Mathf.Deg2Rad;
                AddPoint(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
            }
            StrokePath(width, color, closed);
        }

        public void StrokeRect(Vector2 topLeft, float width, float height, float lineWidth, Color color)
        {
            BeginPath();
            AddPoint(topLeft);
            AddPoint(topLeft + new Vector2(width, 0f));
            AddPoint(topLeft + new Vector2(width, height));
            AddPoint(topLeft + new Vector2(0f, height));
            StrokePath(lineWidth, color, true);
        }
        #endregion

        #region Public - Path
        /// <summary>새 선(다각형)을 시작한다. AddPoint로 점을 넣고 StrokePath나 FillPath로 그린다</summary>
        public void BeginPath() => _path.Clear();

        public void AddPoint(Vector2 point) => _path.Add(point);

        /// <summary>
        /// 모은 점을 두께 있는 선으로 긋는다. 꺾이는 곳은 모서리를 맞대고(miter), 열린 선의 두 끝은 둥글게 막는다.
        /// 닫힌 선이면 마지막 점에서 첫 점으로 잇는다
        /// </summary>
        public void StrokePath(float width, Color color, bool closed)
        {
            int count = _path.Count;
            if (count < 2 || width <= 0f || color.a <= 0f) return;
            float half = width * 0.5f;
            int start = _vertices.Count;
            for (int i = 0; i < count; i++)
            {
                var offset = MiterOffset(i, count, closed) * half;
                AddVertex(_path[i] + offset, color);
                AddVertex(_path[i] - offset, color);
            }
            int segmentCount = closed ? count : count - 1;
            for (int i = 0; i < segmentCount; i++)
            {
                int a = start + i * 2;
                int b = start + (i + 1) % count * 2;
                AddTriangle(a, b, b + 1);
                AddTriangle(a, b + 1, a + 1);
            }
            if (closed) return;

            AddCap(_path[0], _path[0] - _path[1], half, color);
            AddCap(_path[count - 1], _path[count - 1] - _path[count - 2], half, color);
        }
        #endregion

        #region Private
        //i번째 점에서 선의 바깥쪽으로 뻗는 방향(길이는 반 두께에 곱할 배율). 꺾이는 곳은 두 변의 법선 사이로, 길이는 두께가 유지되게 늘린다
        private Vector2 MiterOffset(int i, int count, bool closed)
        {
            bool hasPrevious = closed || i > 0;
            bool hasNext = closed || i < count - 1;
            var previousNormal = hasPrevious ? Normal(_path[(i - 1 + count) % count], _path[i]) : Vector2.zero;
            var nextNormal = hasNext ? Normal(_path[i], _path[(i + 1) % count]) : Vector2.zero;
            if (!hasPrevious) return nextNormal;
            if (!hasNext) return previousNormal;

            var miter = previousNormal + nextNormal;
            if (miter.sqrMagnitude < 1e-6f) return nextNormal;
            miter.Normalize();
            float cos = Vector2.Dot(miter, nextNormal);
            return miter * Mathf.Min(MiterLimit, 1f / Mathf.Max(cos, 1f / MiterLimit));
        }

        private static Vector2 Normal(Vector2 from, Vector2 to)
        {
            var direction = to - from;
            if (direction.sqrMagnitude < 1e-8f) return Vector2.zero;
            direction.Normalize();
            return new Vector2(-direction.y, direction.x);
        }

        //선 끝을 바깥쪽(outward)으로 둥글게 막는 반원
        private void AddCap(Vector2 at, Vector2 outward, float radius, Color color)
        {
            if (outward.sqrMagnitude < 1e-8f) return;
            float baseAngle = Mathf.Atan2(outward.y, outward.x) - Mathf.PI * 0.5f;
            int start = _vertices.Count;
            AddVertex(at, color);
            for (int i = 0; i <= CapSegments; i++)
            {
                float angle = baseAngle + Mathf.PI * i / CapSegments;
                AddVertex(at + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, color);
                if (i > 0) AddTriangle(start, start + i, start + i + 1);
            }
        }

        private static int SegmentsFor(float radius) => Mathf.Clamp(Mathf.CeilToInt(radius * CircleSegmentsPerPixel), MinCircleSegments, MaxCircleSegments);

        //화면 좌표(왼쪽 위가 0, 아래로 +y)를 이 칸의 로컬 좌표(아래쪽이 -y)로 바꾸어 넣는다
        private void AddVertex(Vector2 point, Color color)
        {
            var vertex = UIVertex.simpleVert;
            vertex.position = new Vector3(_rect.xMin + point.x, _rect.yMax - point.y, 0f);
            vertex.color = color;
            _vertices.Add(vertex);
        }

        private void AddTriangle(int a, int b, int c)
        {
            _indices.Add(a);
            _indices.Add(b);
            _indices.Add(c);
        }
        #endregion
    }
}
