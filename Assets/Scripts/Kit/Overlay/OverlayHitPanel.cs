#if UNITY_EDITOR
using System.Collections.Generic;
using InGame.Battle;
using InGame.Component;
using InGame.Context;
using UnityEngine;
using UnityEngine.UIElements;
using static Common.GameDefine;

namespace Kit.Overlay
{
    /// <summary>
    /// 판정 보기 창 (2026/11/30): 게임 화면 위에 판정을 겹쳐 그린다. 창이 열려 있는 동안만 그린다.
    ///  · 몸(피격 상자): 플레이어 청록, 적 자홍 (ObjectContext.Position + ColliderOffset, HurtBoxSize)
    ///  · 공격 판정(표): HitBox 레이어의 켜진 트리거 콜라이더 (HurtBox는 빼고) 주황
    ///  · 패턴 판정: 패턴과 위험물이 직접 맞히는 상자, 원 (메인의 HitShapeLog 기록) 빨강, 0.35초 동안 흐려진다
    ///  · 카운터 거리: 적 몸에서 근접 카운터 거리(NearCounterDistance)만큼 넓힌 테두리 + 지금 거리
    ///  · 넉백 예측: 플레이어 → 적 중심 직선, 지금 카운터하면 날아갈 거리(Knock*)와 근접 월바운스 기준(NearWallBounceDistance), 처음 닿는 지형
    /// 거리는 메인과 같은 식으로 센다(ObjectStateController.GetCounterDistance, PhysicsController 넉백)
    /// </summary>
    public sealed class OverlayHitPanel : OverlayPanel
    {
        #region Types
        /// <summary>게임 화면 전체를 덮는 그림 칸 (마우스는 통과)</summary>
        private sealed class HitView : VisualElement
        {
            #region Fields
            private static readonly Color PlayerColor = new(0.25f, 0.88f, 1f, 1f);
            private static readonly Color EnemyColor = new(1f, 0.32f, 0.86f, 1f);
            private static readonly Color TableColor = new(1f, 0.6f, 0.15f, 1f);
            private static readonly Color PatternColor = new(1f, 0.25f, 0.25f, 1f);
            private static readonly Color CounterColor = new(0.99f, 0.84f, 0.21f, 1f);
            private static readonly Color KnockColor = new(0.45f, 0.75f, 1f, 1f);
            //원을 그리는 꼭짓점 수
            private const int CircleSteps = 24;

            //보일 것을 고르는 창
            private readonly OverlayHitPanel _panel;
            //이번에 그릴 패턴 판정 기록
            private readonly List<HitShapeLog.Shape> _shapes = new();
            //화면 안의 공격 판정 콜라이더
            private readonly List<Collider2D> _colliders = new();
            //넉백 길에서 지형을 찾는 광선 결과
            private readonly List<RaycastHit2D> _rays = new();
            //넉백 길에서 볼 것: 기본 광선 레이어의 트리거가 아닌 콜라이더
            private readonly ContactFilter2D _rayFilter = new() { useLayerMask = true, layerMask = Physics2D.DefaultRaycastLayers, useTriggers = false };
            //이번에 그릴 적 (그릴 때마다 비워서 다시 쓴다)
            private readonly List<ObjectContext> _enemies = new();
            /// <summary>창에 띄울 지금 거리와 넉백 예측</summary>
            public string Readout { get; private set; } = "";
            #endregion

            #region Init
            public HitView(OverlayHitPanel panel)
            {
                _panel = panel;
                pickingMode = PickingMode.Ignore;
                style.position = Position.Absolute;
                style.left = 0;
                style.top = 0;
                style.right = 0;
                style.bottom = 0;
                generateVisualContent += Draw;
            }
            #endregion

            #region Event Handlers
            private void Draw(MeshGenerationContext context)
            {
                var camera = Camera.main;
                if (camera == null || panel == null)
                {
                    Readout = "카메라가 없어요.";
                    return;
                }
                var painter = context.painter2D;
                ObjectContext player = null;
                _enemies.Clear();
                var fighters = OverlayFighters.All;
                for (int i = 0; i < fighters.Count; i++)
                {
                    var target = fighters[i].Transform != null ? fighters[i].Context : null;
                    if (target == null || target.IsDead) continue;
                    if (target.Team == Team.Player) player ??= target;
                    else _enemies.Add(target);
                }

                if (_panel._show[LayerBody])
                {
                    if (player != null) DrawBody(painter, camera, player, PlayerColor);
                    foreach (var enemy in _enemies) DrawBody(painter, camera, enemy, EnemyColor);
                }
                if (_panel._show[LayerTable]) DrawTableHits(painter, camera);
                if (_panel._show[LayerPattern]) DrawPatternHits(painter, camera);

                var nearest = Nearest(player, _enemies, out float edgeDistance);
                var lines = new List<string>();
                if (player == null) lines.Add("플레이어가 없어요.");
                else if (nearest == null) lines.Add("적이 없어요.");
                else
                {
                    bool near = edgeDistance <= NearCounterDistance;
                    lines.Add($"몸 사이 거리 {edgeDistance:0.0}칸 · 근접 카운터 {(near ? "됨" : "안 됨")} (기준 {NearCounterDistance:0}칸 이하)");
                    if (_panel._show[LayerCounter]) DrawCounterRange(painter, camera, nearest);
                    lines.Add(Knock(painter, camera, player, nearest, _panel._show[LayerKnock]));
                }
                Readout = string.Join("\n", lines);
            }
            #endregion

            #region Private
            private void DrawBody(Painter2D painter, Camera camera, ObjectContext target, Color color)
            {
                Vector2 center = target.Position + target.ColliderOffset;
                Box(painter, camera, center, target.HurtBoxSize, 0f, color, 2f);
            }

            private void DrawTableHits(Painter2D painter, Camera camera)
            {
                if (!TryGetLayer(LayerHitBox, out int layer)) return;
                var view = ViewRect(camera);
                var filter = new ContactFilter2D { useTriggers = true, useLayerMask = true, layerMask = 1 << layer };
                _colliders.Clear();
                Physics2D.OverlapArea(view.min, view.max, filter, _colliders);
                foreach (var collider in _colliders)
                {
                    if (collider == null || !collider.enabled || collider.GetComponent<HurtBox>() != null) continue;
                    var bounds = collider.bounds;
                    Box(painter, camera, bounds.center, bounds.size, 0f, TableColor, 2f);
                }
            }

            private void DrawPatternHits(Painter2D painter, Camera camera)
            {
                HitShapeLog.CopyRecent(_shapes, LogAge);
                float now = Time.unscaledTime;
                foreach (var shape in _shapes)
                {
                    var color = PatternColor;
                    color.a = Mathf.Lerp(1f, 0.15f, (now - shape.Time) / LogAge);
                    if (shape.Circle) Circle(painter, camera, shape.Center, shape.Size.x, color);
                    else Box(painter, camera, shape.Center, shape.Size, shape.Angle, color, 1.5f);
                }
            }

            private void DrawCounterRange(Painter2D painter, Camera camera, ObjectContext enemy)
            {
                Vector2 center = enemy.Position + enemy.ColliderOffset;
                Vector2 size = enemy.HurtBoxSize + Vector2.one * (NearCounterDistance * 2f);
                Box(painter, camera, center, size, 0f, CounterColor, 1.5f);
            }

            //지금 카운터하면 적이 날아갈 직선 (메인 넉백: 중심 → 중심, 거리 = 중심 거리 × 배율, 최소 ~ 최대, 처음 닿는 지형에서 튕김)
            private string Knock(Painter2D painter, Camera camera, ObjectContext player, ObjectContext enemy, bool draw)
            {
                Vector2 from = player.Position + player.ColliderOffset;
                Vector2 start = enemy.Position + enemy.ColliderOffset;
                Vector2 delta = start - from;
                if (delta.sqrMagnitude < 0.0001f) return "넉백 예측: 몸이 겹쳐 있어요.";
                Vector2 direction = delta.normalized;
                //메인 넉백(PhysicsController)과 같이 위로 KnockLift만큼 띄우고 세로 성분을 묶는다
                direction.y = Mathf.Clamp(direction.y + KnockLift, -KnockLiftCap, KnockLiftCap);
                direction.Normalize();
                float distance = Mathf.Clamp(delta.magnitude * KnockDistanceMultiplier, KnockMinDistance, KnockMaxDistance);
                float wall = WallDistance(start, direction, distance);
                bool hitsWall = wall < distance;
                bool nearWall = hitsWall && wall <= NearWallBounceDistance;
                if (draw)
                {
                    var end = start + direction * (hitsWall ? wall : distance);
                    Line(painter, camera, start, end, KnockColor, 2.5f);
                    Mark(painter, camera, start + direction * Mathf.Min(NearWallBounceDistance, distance), KnockColor, 5f);
                    if (hitsWall) Cross(painter, camera, end, PatternColor);
                }
                string result = hitsWall ? $"벽까지 {wall:0.0}칸 → {(nearWall ? "근접 월바운스" : "월바운스")}" : "벽에 안 닿음";
                return $"넉백 예측 {distance:0.0}칸 (최소 {KnockMinDistance:0} · 최대 {KnockMaxDistance:0}) · {result} (근접 기준 {NearWallBounceDistance:0}칸)";
            }

            //그 방향으로 처음 닿는 지형까지의 거리 (메인 HitsMap과 같이 Map 태그만 본다. 몸 한가운데 한 줄이라 대략값)
            private float WallDistance(Vector2 origin, Vector2 direction, float distance)
            {
                int count = Physics2D.Raycast(origin, direction, _rayFilter, _rays, distance);
                float best = float.MaxValue;
                for (int i = 0; i < count; i++)
                {
                    var collider = _rays[i].collider;
                    if (collider == null || collider.isTrigger || !collider.CompareTag(TagMap)) continue;
                    best = Mathf.Min(best, _rays[i].distance);
                }
                return best;
            }

            //몸 상자끼리의 가장자리 거리로 가장 가까운 적 (ObjectStateController.GetCounterDistance와 같은 식)
            private static ObjectContext Nearest(ObjectContext player, List<ObjectContext> enemies, out float best)
            {
                best = float.MaxValue;
                ObjectContext nearest = null;
                if (player == null) return null;
                Vector2 myCenter = player.Position + player.ColliderOffset;
                Vector2 myHalf = player.HurtBoxSize * 0.5f;
                foreach (var other in enemies)
                {
                    if (!player.IsHostileTo(other)) continue;
                    Vector2 center = other.Position + other.ColliderOffset;
                    Vector2 half = other.HurtBoxSize * 0.5f;
                    float dx = Mathf.Max(0f, Mathf.Abs(center.x - myCenter.x) - myHalf.x - half.x);
                    float dy = Mathf.Max(0f, Mathf.Abs(center.y - myCenter.y) - myHalf.y - half.y);
                    float distance = Mathf.Sqrt(dx * dx + dy * dy);
                    if (distance >= best) continue;
                    best = distance;
                    nearest = other;
                }
                return nearest;
            }
            #endregion

            #region Private - Draw
            private Vector2 ToPanel(Camera camera, Vector2 world) => RuntimePanelUtils.CameraTransformWorldToPanel(panel, new Vector3(world.x, world.y, 0f), camera);

            private void Box(Painter2D painter, Camera camera, Vector2 center, Vector2 size, float angle, Color color, float width)
            {
                var rotation = Quaternion.Euler(0f, 0f, angle);
                Vector2 half = size * 0.5f;
                Vector2 a = center + (Vector2)(rotation * new Vector2(-half.x, -half.y));
                Vector2 b = center + (Vector2)(rotation * new Vector2(half.x, -half.y));
                Vector2 c = center + (Vector2)(rotation * new Vector2(half.x, half.y));
                Vector2 d = center + (Vector2)(rotation * new Vector2(-half.x, half.y));
                painter.lineWidth = width;
                painter.strokeColor = color;
                painter.BeginPath();
                painter.MoveTo(ToPanel(camera, a));
                painter.LineTo(ToPanel(camera, b));
                painter.LineTo(ToPanel(camera, c));
                painter.LineTo(ToPanel(camera, d));
                painter.ClosePath();
                painter.Stroke();
            }

            private void Circle(Painter2D painter, Camera camera, Vector2 center, float radius, Color color)
            {
                painter.lineWidth = 1.5f;
                painter.strokeColor = color;
                painter.BeginPath();
                for (int i = 0; i <= CircleSteps; i++)
                {
                    float t = i / (float)CircleSteps * Mathf.PI * 2f;
                    var point = ToPanel(camera, center + new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * radius);
                    if (i == 0) painter.MoveTo(point);
                    else painter.LineTo(point);
                }
                painter.Stroke();
            }

            private void Line(Painter2D painter, Camera camera, Vector2 from, Vector2 to, Color color, float width)
            {
                painter.lineWidth = width;
                painter.strokeColor = color;
                painter.BeginPath();
                painter.MoveTo(ToPanel(camera, from));
                painter.LineTo(ToPanel(camera, to));
                painter.Stroke();
            }

            private void Mark(Painter2D painter, Camera camera, Vector2 world, Color color, float radius)
            {
                var point = ToPanel(camera, world);
                painter.fillColor = color;
                painter.BeginPath();
                painter.Arc(point, radius, 0f, 360f);
                painter.Fill();
            }

            private void Cross(Painter2D painter, Camera camera, Vector2 world, Color color)
            {
                var point = ToPanel(camera, world);
                painter.lineWidth = 3f;
                painter.strokeColor = color;
                painter.BeginPath();
                painter.MoveTo(point + new Vector2(-8f, -8f));
                painter.LineTo(point + new Vector2(8f, 8f));
                painter.MoveTo(point + new Vector2(8f, -8f));
                painter.LineTo(point + new Vector2(-8f, 8f));
                painter.Stroke();
            }

            //카메라에 보이는 게임 평면(z = 0) 영역
            private static Rect ViewRect(Camera camera)
            {
                Vector3 position = camera.transform.position;
                float height = camera.orthographic
                    ? camera.orthographicSize * 2f
                    : 2f * Mathf.Max(0.1f, Mathf.Abs(position.z)) * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                float width = height * camera.aspect;
                return new Rect(position.x - width * 0.5f, position.y - height * 0.5f, width, height);
            }
            #endregion
        }
        #endregion

        #region Fields
        //패턴 판정 기록을 보여 주는 시간(초). 그동안 흐려진다
        private const float LogAge = 0.35f;
        private const string PrefPrefix = "MFS.Overlay.Hit.";
        //보일 것 버튼 이름. 번호가 아래 Layer* 상수다
        private static readonly string[] LayerNames = { "몸", "공격 판정(표)", "패턴 판정", "카운터 거리", "넉백 예측" };
        private const int LayerBody = 0;
        private const int LayerTable = 1;
        private const int LayerPattern = 2;
        private const int LayerCounter = 3;
        private const int LayerKnock = 4;

        public override string Id => "hits";
        public override string Title => "판정 보기";
        public override int Order => 20;
        public override Rect DefaultRect => new(40f, 560f, 460f, 320f);

        //보일 것마다 켜져 있는지 (LayerNames 순)
        private readonly bool[] _show = new bool[LayerNames.Length];
        //지금 거리와 넉백 예측 글
        private Label _readout;
        private HitView _view;
        #endregion

        #region Init
        public override void Build(VisualElement body)
        {
            for (int i = 0; i < _show.Length; i++) _show[i] = PlayerPrefs.GetInt(PrefPrefix + i, 1) == 1;
            var layers = OverlayUi.Section(body, "보일 것");
            var row = new VisualElement();
            row.AddToClassList("mo-wrap-row");
            for (int i = 0; i < LayerNames.Length; i++)
            {
                int index = i;
                Button button = null;
                button = OverlayUi.Button(LayerNames[i], () =>
                {
                    _show[index] = !_show[index];
                    PlayerPrefs.SetInt(PrefPrefix + index, _show[index] ? 1 : 0);
                    button.EnableInClassList("mo-btn--on", _show[index]);
                }, _show[i] ? "mo-btn--on" : null);
                row.Add(button);
            }
            layers.Add(row);
            var now = OverlayUi.Section(body, "지금");
            _readout = OverlayUi.Label("보스전에서 열어 주세요.", "mo-text mo-text--wrap");
            now.Add(_readout);
            body.Add(OverlayUi.Label("청록 = 플레이어 몸 · 자홍 = 적 몸 · 주황 = 표 공격 판정 · 빨강 = 패턴 판정 · 노랑 = 근접 카운터 범위 · 하늘 = 넉백 예측", "mo-text mo-text--quiet mo-text--wrap"));
        }
        #endregion

        #region LifeCycle
        public override void OnOpened()
        {
            var overlay = DevOverlay.Instance;
            if (overlay == null) return;
            _view ??= new HitView(this);
            if (_view.parent == null) overlay.WorldLayer.Add(_view);
        }

        public override void OnClosed() => StopDrawing();
        public override void OnOverlayHidden() => HitShapeLog.Enabled = false;

        public override void Tick(float dt)
        {
            //패턴 판정은 보일 때만 메인이 기록하게 한다
            HitShapeLog.Enabled = _show[LayerPattern];
            _view?.MarkDirtyRepaint();
            if (_readout != null) _readout.text = _view != null ? _view.Readout : "";
        }
        #endregion

        #region Private
        private void StopDrawing()
        {
            HitShapeLog.Enabled = false;
            _view?.RemoveFromHierarchy();
        }
        #endregion
    }
}
#endif
