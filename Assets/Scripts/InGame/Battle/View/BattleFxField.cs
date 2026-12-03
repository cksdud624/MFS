using System.Collections.Generic;
using UnityEngine;

namespace InGame.Battle.View
{
    /// <summary>
    /// 전투의 코드 이펙트 층 (mori-kit 결투 미리보기의 FxField를 메인으로 옮긴 것).
    /// 화면 전체에 불꽃, 줄기, 고리, 마름모, 가로 충격파, 빛줄기, X를 그린다. 위치는 화면 좌표(왼쪽 위 0, 아래로 +y, px)이고,
    /// BattleStageView가 매 프레임 Tick한 뒤 Draw로 그래픽(UIVectorGraphic)에 그린다. 맞음, 카운터, 크래시, 월 바운스 같은 순간에 BattleStageView가 부른다
    /// </summary>
    public sealed class BattleFxField
    {
        #region Types
        public enum Kind { Dot, Streak, Ring, Diamond, HLine, Ray, Cross }

        //떠 있는 이펙트 하나. 많이 만들고 없애므로 다 쓴 것은 모아 두었다가 다시 쓴다
        private sealed class Particle
        {
            public Kind Kind;
            public Vector2 Position, Velocity;
            public float Life, MaxLife, Size, EndSize, Width, Rotation, Spin, Gravity, Drag, Delay;
            public Color Color;
        }
        #endregion

        #region Fields
        //한꺼번에 떠 있을 수 있는 수. 너무 많으면 그리기가 무거워진다
        private const int MaxParticles = 650;
        //불꽃 줄기의 꼬리 길이(초). 속도에 곱해 지나온 쪽으로 늘인다
        private const float StreakTailSeconds = 0.045f;
        //이보다 작은 불꽃은 원 대신 마름모로 그린다. 원은 조각이 많아서 수백 개면 프레임이 떨어진다
        private const float SmallDotRadius = 3.5f;
        //불꽃이 느려지는 정도(초당)
        private const float SparkDrag = 1.6f;
        //불꽃마다 시작을 살짝 흩뜨리는 최대 지연(초)
        private const float SparkMaxJitterDelay = 0.05f;

        //지금 떠 있는 이펙트
        private readonly List<Particle> _particles = new();
        //다 쓰고 돌려받은 이펙트
        private readonly Stack<Particle> _pool = new();
        private static readonly System.Random Random = new();

        public int Count => _particles.Count;
        #endregion

        #region Public
        public void Ring(Vector2 at, Color color, float startRadius, float endRadius, float duration, float width, float delay = 0f)
        {
            var particle = Add(Kind.Ring, at, color, duration);
            if (particle == null) return;
            particle.Size = startRadius;
            particle.EndSize = endRadius;
            particle.Width = width;
            particle.Delay = delay;
        }

        public void Diamond(Vector2 at, Color color, float startSize, float endSize, float duration, float width, float rotation = 45f)
        {
            var particle = Add(Kind.Diamond, at, color, duration);
            if (particle == null) return;
            particle.Size = startSize;
            particle.EndSize = endSize;
            particle.Width = width;
            particle.Rotation = rotation;
            particle.Spin = 90f;
        }

        public void HLine(Vector2 at, Color color, float startHalf, float endHalf, float duration, float width)
        {
            var particle = Add(Kind.HLine, at, color, duration);
            if (particle == null) return;
            particle.Size = startHalf;
            particle.EndSize = endHalf;
            particle.Width = width;
        }

        public void Cross(Vector2 at, Color color, float size, float duration)
        {
            var particle = Add(Kind.Cross, at, color, duration);
            if (particle == null) return;
            particle.Size = size;
            particle.EndSize = size * 1.3f;
            particle.Width = 4f;
        }

        /// <summary>불꽃: direction(도, 화면 위쪽이 +) 쪽으로 spread만큼 퍼진다. streak이면 꼬리 있는 줄기다</summary>
        public void Sparks(Vector2 at, Color color, int count, float direction, float spread, float minSpeed, float maxSpeed, float life, float size, bool streak,
            float gravity = 600f, float delay = 0f)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = (direction + Range(-spread, spread)) * Mathf.Deg2Rad;
                var particle = Add(streak ? Kind.Streak : Kind.Dot, at, color, life * Range(0.7f, 1.2f));
                if (particle == null) return;
                particle.Velocity = new Vector2(Mathf.Cos(angle), -Mathf.Sin(angle)) * Range(minSpeed, maxSpeed);
                particle.Size = size * Range(0.6f, 1.3f);
                particle.Gravity = gravity;
                particle.Drag = SparkDrag;
                particle.Delay = delay + Range(0f, SparkMaxJitterDelay);
            }
        }

        public void Rays(Vector2 at, Color color, int count, float startLength, float endLength, float duration, float width, float spin)
        {
            float offset = Range(0f, 360f);
            for (int i = 0; i < count; i++)
            {
                var particle = Add(Kind.Ray, at, color, duration);
                if (particle == null) return;
                particle.Size = startLength;
                particle.EndSize = endLength * Range(0.7f, 1.15f);
                particle.Width = width * Range(0.6f, 1.3f);
                particle.Rotation = offset + i * 360f / count;
                particle.Spin = spin;
            }
        }

        /// <summary>떠 있는 것을 모두 지운다</summary>
        public void Reset()
        {
            for (int i = 0; i < _particles.Count; i++) _pool.Push(_particles[i]);
            _particles.Clear();
        }

        public void Tick(float deltaTime)
        {
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var particle = _particles[i];
                if (particle.Delay > 0f)
                {
                    particle.Delay -= deltaTime;
                    continue;
                }
                particle.Life += deltaTime;
                if (particle.Life >= particle.MaxLife)
                {
                    _particles.RemoveAt(i);
                    _pool.Push(particle);
                    continue;
                }
                particle.Velocity *= Mathf.Max(0f, 1f - particle.Drag * deltaTime);
                particle.Velocity.y += particle.Gravity * deltaTime;
                particle.Position += particle.Velocity * deltaTime;
                particle.Rotation += particle.Spin * deltaTime;
            }
        }

        /// <summary>떠 있는 것을 그래픽에 그린다. 비우고 내보내는 것은 그래픽을 가진 쪽이 한다</summary>
        public void Draw(UIVectorGraphic graphic)
        {
            for (int i = 0; i < _particles.Count; i++)
            {
                var particle = _particles[i];
                if (particle.Delay > 0f) continue;
                float t = particle.Life / particle.MaxLife;
                float alpha = 1f - t;
                switch (particle.Kind)
                {
                    case Kind.Dot:
                        DrawDot(graphic, particle, t, alpha);
                        break;
                    case Kind.Streak:
                        graphic.Line(particle.Position, particle.Position - particle.Velocity * StreakTailSeconds,
                            Mathf.Max(0.5f, particle.Size * (1f - t * 0.5f)), WithAlpha(particle.Color, alpha));
                        break;
                    case Kind.Ring:
                        graphic.Ring(particle.Position, Mathf.Lerp(particle.Size, particle.EndSize, EaseOut(t)),
                            Mathf.Max(0.5f, particle.Width * (1f - t)), WithAlpha(particle.Color, alpha * 0.95f));
                        break;
                    case Kind.Diamond:
                        DrawDiamond(graphic, particle, t, alpha);
                        break;
                    case Kind.HLine:
                    {
                        float half = Mathf.Lerp(particle.Size, particle.EndSize, EaseOut(t));
                        var side = new Vector2(half, 0f);
                        graphic.Line(particle.Position - side, particle.Position + side, Mathf.Max(0.5f, particle.Width * (1f - t)), WithAlpha(particle.Color, alpha));
                        //가운데의 흰 심
                        graphic.Line(particle.Position - side * 0.8f, particle.Position + side * 0.8f,
                            Mathf.Max(0.5f, particle.Width * 0.35f * (1f - t)), WithAlpha(Color.white, alpha * 0.8f));
                        break;
                    }
                    case Kind.Ray:
                    {
                        float angle = particle.Rotation * Mathf.Deg2Rad;
                        var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                        float near = Mathf.Lerp(particle.Size, particle.EndSize * 0.4f, EaseOut(t));
                        float far = Mathf.Lerp(particle.Size * 1.5f, particle.EndSize, EaseOut(t));
                        graphic.Line(particle.Position + direction * near, particle.Position + direction * far,
                            Mathf.Max(0.5f, particle.Width * (1f - t * 0.7f)), WithAlpha(particle.Color, alpha * 0.9f));
                        break;
                    }
                    case Kind.Cross:
                    {
                        float size = Mathf.Lerp(particle.Size, particle.EndSize, EaseOut(t));
                        var color = WithAlpha(particle.Color, alpha);
                        graphic.Line(particle.Position + new Vector2(-size, -size), particle.Position + new Vector2(size, size), particle.Width, color);
                        graphic.Line(particle.Position + new Vector2(size, -size), particle.Position + new Vector2(-size, size), particle.Width, color);
                        break;
                    }
                }
            }
        }
        #endregion

        #region Private
        //다 쓴 것을 꺼내 처음 값으로 채운다. 너무 많으면 null
        private Particle Add(Kind kind, Vector2 at, Color color, float duration)
        {
            if (_particles.Count >= MaxParticles) return null;
            var particle = _pool.Count > 0 ? _pool.Pop() : new Particle();
            particle.Kind = kind;
            particle.Position = at;
            particle.Velocity = Vector2.zero;
            particle.Color = color;
            particle.Life = 0f;
            particle.MaxLife = duration;
            particle.Size = particle.EndSize = particle.Width = 0f;
            particle.Rotation = particle.Spin = particle.Gravity = particle.Drag = particle.Delay = 0f;
            _particles.Add(particle);
            return particle;
        }

        private static void DrawDot(UIVectorGraphic graphic, Particle particle, float t, float alpha)
        {
            var color = WithAlpha(particle.Color, alpha);
            float radius = Mathf.Max(0.5f, particle.Size * (1f - t * 0.6f));
            if (radius >= SmallDotRadius)
            {
                graphic.FillCircle(particle.Position, radius, color);
                return;
            }
            var p = particle.Position;
            graphic.FillQuad(p + new Vector2(0f, -radius), p + new Vector2(radius, 0f), p + new Vector2(0f, radius), p + new Vector2(-radius, 0f), color);
        }

        private static void DrawDiamond(UIVectorGraphic graphic, Particle particle, float t, float alpha)
        {
            float size = Mathf.Lerp(particle.Size, particle.EndSize, EaseOut(t));
            graphic.BeginPath();
            for (int k = 0; k < 4; k++)
            {
                float angle = (particle.Rotation + k * 90f) * Mathf.Deg2Rad;
                graphic.AddPoint(particle.Position + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * size);
            }
            graphic.StrokePath(Mathf.Max(0.5f, particle.Width * (1f - t)), WithAlpha(particle.Color, alpha), true);
        }

        private static float Range(float min, float max) => min + (float)Random.NextDouble() * (max - min);

        private static float EaseOut(float t) => 1f - (1f - t) * (1f - t) * (1f - t);

        //원래 색의 투명도를 버리고 alpha로 둔다
        private static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
        #endregion
    }
}
