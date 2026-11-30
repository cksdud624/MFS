using System.Collections.Generic;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle
{
    /// <summary>
    /// 하늘에서 떨어지는 큰 기둥 (결투장 맵 기믹). 보스전 동안 결투장 아무 곳에 하나씩 떨어진다.
    ///  · 예고 : 떨어질 자리 바닥에 깜빡이는 띠와 기둥 그림자를 FallingPillarWarnBeats 동안 띄운다
    ///  · 낙하 : 천장에서 정박에 맞춰 내리꽂힌다. 밑에 깔린 몸은 데미지를 입고 기둥 옆으로 밀려난다 (카운터 자세로 막을 수 없다)
    ///  · 박힘 : FallingPillarLifeTime 동안 단단한 벽(Map 태그)으로 남는다. 카운터로 날아간 몸이 부딪혀 월 바운스한다. 위에 설 수도 있다
    ///  · 폭발 : 마지막 FallingPillarFuseWarnBeats 동안 기둥이 깜빡이고 폭발 범위를 바닥에 그린 뒤, 터지며 범위 안의 몸에 데미지를 준다
    /// 결투자도 깔리고 휘말린다 (FallingPillarHurtsBoss). 떨어뜨리는 것은 BossFallingPillarField가 맡는다
    /// </summary>
    public class BossFallingPillar : MonoBehaviour
    {
        #region Fields
        private static Sprite _whiteSprite, _circleSprite;
        private InGameContext _inGameContext;
        private float _x, _landY, _startY;
        private float _warnStart, _fallStart, _landTime, _blastTime;
        private bool _landed, _exploded;
        private float _lastBottom;
        private SpriteRenderer _view, _warningStrip, _warningGhost, _blastZone;
        private BoxCollider2D _collider;
        private readonly HashSet<ObjectContext> _crushed = new();
        private readonly Collider2D[] _overlaps = new Collider2D[16];
        //지금 결투장에 있는 기둥들 (다음 기둥 자리를 고를 때 겹치지 않게)
        public static readonly List<BossFallingPillar> Active = new();
        #endregion

        #region Properties
        public float X => _x;
        /// <summary>박혀서 벽이 되었는지 (아직 떨어지는 중 · 이미 터졌으면 false)</summary>
        public bool IsStanding => _landed && !_exploded;
        /// <summary>기둥 윗면 높이</summary>
        public float TopY => _landY + FallingPillarHeight;
        /// <summary>박힌 뒤의 벽 (결투자가 패턴으로 움직이는 동안 잠깐 통과하게 할 때 쓴다)</summary>
        public Collider2D Wall => _collider;

        /// <summary>발이 어느 박힌 기둥 윗면 위에 있는지</summary>
        public static bool IsStandingOn(Vector2 feet)
        {
            foreach (var pillar in Active)
            {
                if (pillar == null || !pillar.IsStanding) continue;
                if (Mathf.Abs(feet.x - pillar.X) <= FallingPillarWidth * 0.5f + 0.3f && Mathf.Abs(feet.y - pillar.TopY) <= 0.4f) return true;
            }
            return false;
        }
        #endregion

        #region Public
        /// <summary>
        /// 기둥을 세운다. x 자리의 바닥(landY)에 landTime(Time.time)에 박힌다. 천장(ceilingY)에서 떨어지기 시작하고, 그 전 FallingPillarWarnBeats 동안 예고한다
        /// </summary>
        public static BossFallingPillar Spawn(InGameContext inGameContext, Transform parent, float x, float landY, float ceilingY, float landTime)
        {
            var go = new GameObject("BossFallingPillar");
            go.tag = TagMap;
            go.transform.SetParent(parent, false);
            var pillar = go.AddComponent<BossFallingPillar>();
            pillar._inGameContext = inGameContext;
            pillar._x = x;
            pillar._landY = landY;
            pillar._startY = Mathf.Max(landY + FallingPillarHeight, ceilingY);
            pillar._landTime = landTime;
            pillar._fallStart = landTime - FallingPillarFallTime;
            pillar._warnStart = landTime - FallingPillarWarnBeats * BattleBeat.BeatSeconds;
            pillar._blastTime = landTime + FallingPillarLifeTime;
            pillar._lastBottom = pillar._startY;
            go.transform.position = new Vector3(x, landY + FallingPillarHeight * 0.5f, 0f);

            pillar._blastZone = pillar.CreateRenderer("Blast Zone", GetCircleSprite(), SortingOrderObject + 896);
            pillar._warningGhost = pillar.CreateRenderer("Warning Ghost", GetWhiteSprite(), SortingOrderObject + 897);
            pillar._warningStrip = pillar.CreateRenderer("Warning Strip", GetWhiteSprite(), SortingOrderObject + 899);
            pillar._view = pillar.CreateRenderer("View", GetWhiteSprite(), SortingOrderObject + 898);
            pillar.Draw(Time.time);
            return pillar;
        }

        /// <summary>그 자리에서 바로 터뜨린다 (결투자의 돌진이 들이받아 부쉈을 때). 박혀 있을 때만</summary>
        public void Detonate()
        {
            if (!IsStanding) return;
            //벽을 바로 치운다 (Destroy는 프레임 끝이라 그 사이 돌진이 막히지 않게)
            if (_collider != null) _collider.enabled = false;
            Explode();
        }
        #endregion

        #region LifeCycle
        private void OnEnable() => Active.Add(this);

        private void OnDisable() => Active.Remove(this);

        private void FixedUpdate()
        {
            float time = Time.time;
            if (_exploded) return;
            if (time >= _blastTime)
            {
                Explode();
                return;
            }
            if (_landed || time < _fallStart) return;

            //떨어지는 동안: 지난 스텝 밑면부터 지금 밑면까지 쓸고 지나간 자리에 있는 몸을 깔아뭉갠다
            float bottom = GetBottom(time);
            float top = Mathf.Max(_lastBottom, bottom) + FallingPillarHeight;
            Crush(bottom, top);
            _lastBottom = bottom;
            if (time >= _landTime) Land();
        }

        //그림은 화면 프레임마다 그린다 (물리 스텝에만 그리면 뚝뚝 끊겨 보인다)
        private void LateUpdate() => Draw(Time.time);
        #endregion

        #region Private
        //지금 기둥 밑면 높이. 천장에서 점점 빨라지며 떨어져 landTime에 바닥에 닿는다
        private float GetBottom(float time)
        {
            if (time <= _fallStart) return _startY;
            if (time >= _landTime) return _landY;
            float p = (time - _fallStart) / Mathf.Max(0.01f, _landTime - _fallStart);
            return Mathf.Lerp(_startY, _landY, p * p);
        }

        //bottom ~ top 사이(기둥 폭)에 걸친 몸을 한 번씩 깔아뭉갠다
        private void Crush(float bottom, float top)
        {
            var center = new Vector2(_x, (bottom + top) * 0.5f);
            //작업 도구 판정 보기 (2026/11/30): 에디터 · 개발용 빌드에서 켜져 있을 때만 기록한다
            HitShapeLog.Box(center, new Vector2(FallingPillarWidth, Mathf.Max(0.1f, top - bottom)), 0f, "떨어지는 기둥");
            int count = Physics2D.OverlapBoxNonAlloc(center, new Vector2(FallingPillarWidth, Mathf.Max(0.1f, top - bottom)), 0f, _overlaps);
            for (int i = 0; i < count; i++)
            {
                var other = _overlaps[i];
                if (other == null || _inGameContext == null || !_inGameContext.TryGetHurtBoxOwner(other, out var target)) continue;
                if (target.IsDead || !_crushed.Add(target)) continue;
                bool boss = target.Team != Team.Player;
                if (boss && !FallingPillarHurtsBoss) continue;
                var result = HitTarget(target, other.bounds.center, center, boss ? FallingPillarCrushBossPower : FallingPillarCrushPower, FallingPillarCrushStagger);
                //명세서 2-1: 깔리면 기둥 범위보다 조금 더 밀려나고 짧게 굳는다 (플레이어)
                if (!boss && result == DamageResult.Hit)
                {
                    var pillarSide = _x < other.bounds.center.x ? Direction.Left : Direction.Right;
                    target.SetIncomingAttacker(new Vector2(_x, other.bounds.center.y));
                    target.RequestKnock(pillarSide, FallingPillarCrushStun, FallingPillarCrushKnock, CrashKnockbackLift);
                }
            }
        }

        //박힌다: 단단한 벽이 되고, 기둥 자리에 겹친 몸은 가까운 옆으로 밀어낸다
        private void Land()
        {
            _landed = true;
            transform.position = new Vector3(_x, _landY + FallingPillarHeight * 0.5f, 0f);
            PushOut();
            _collider = gameObject.AddComponent<BoxCollider2D>();
            _collider.size = new Vector2(FallingPillarWidth, FallingPillarHeight);

            var foot = new Vector3(_x, _landY, 0f);
            BattleSfx.Play(BattleSynth.DrumKick, 0.9f, 0.7f);
            BattleSfx.Play(BattleSynth.DrumCrash, 0.35f, 0.8f);
            BattleFeel.Feel(0.04f, 16f);
            BattleStageView.HLine(foot, FallingPillarColor, FallingPillarWidth * 0.5f, FallingPillarWidth * 2.2f, 0.35f, 3f);
            BattleStageView.Sparks(foot, FallingPillarColor, 14, -90f, 70f, 160f, 420f, 0.45f, 3f, false);
        }

        //기둥 자리에 겹친 움직이는 몸을 기둥 옆(가까운 쪽)으로 옮긴다 (벽 안에 끼지 않게)
        private void PushOut()
        {
            var center = new Vector2(_x, _landY + FallingPillarHeight * 0.5f);
            //작업 도구 판정 보기 (2026/11/30): 에디터 · 개발용 빌드에서 켜져 있을 때만 기록한다
            HitShapeLog.Box(center, new Vector2(FallingPillarWidth, FallingPillarHeight), 0f, "기둥 착지");
            int count = Physics2D.OverlapBoxNonAlloc(center, new Vector2(FallingPillarWidth, FallingPillarHeight), 0f, _overlaps);
            for (int i = 0; i < count; i++)
            {
                var body = _overlaps[i] != null ? _overlaps[i].attachedRigidbody : null;
                if (body == null || body.bodyType != RigidbodyType2D.Dynamic) continue;
                var bounds = _overlaps[i].bounds;
                float side = bounds.center.x >= _x ? 1f : -1f;
                float offset = body.position.x - bounds.center.x;
                float x = _x + side * (FallingPillarWidth * 0.5f + bounds.extents.x + 0.05f) + offset;
                body.position = new Vector2(x, body.position.y);
            }
        }

        //터진다: 범위 안의 몸에 데미지를 주고 사라진다
        private void Explode()
        {
            _exploded = true;
            var center = new Vector2(_x, _landY + FallingPillarHeight * 0.5f);
            var hit = new HashSet<ObjectContext>();
            //작업 도구 판정 보기 (2026/11/30): 에디터 · 개발용 빌드에서 켜져 있을 때만 기록한다
            HitShapeLog.Circle(center, FallingPillarBlastRadius, "기둥 폭발");
            int count = Physics2D.OverlapCircleNonAlloc(center, FallingPillarBlastRadius, _overlaps);
            for (int i = 0; i < count; i++)
            {
                var other = _overlaps[i];
                if (other == null || _inGameContext == null || !_inGameContext.TryGetHurtBoxOwner(other, out var target)) continue;
                if (target.IsDead || !hit.Add(target)) continue;
                bool boss = target.Team != Team.Player;
                if (boss && !FallingPillarHurtsBoss) continue;
                HitTarget(target, other.bounds.center, center, boss ? FallingPillarBlastBossPower : FallingPillarBlastPower, FallingPillarBlastStagger);
            }

            BattleSfx.Play(BattleSynth.DrumCrash, 0.8f, 0.6f);
            BattleSfx.Play(BattleSynth.DrumKick, 1f, 0.6f);
            BattleFeel.Feel(0.06f, 24f);
            BattleStageView.Ring(center, FallingPillarFuseColor, 0.5f, FallingPillarBlastRadius, 0.4f, 6f);
            BattleStageView.Ring(center, Color.white, 0.2f, FallingPillarBlastRadius * 0.7f, 0.25f, 3f);
            BattleStageView.Rays(center, FallingPillarFuseColor, 12, 0.5f, FallingPillarBlastRadius * 1.1f, 0.35f, 3f, 0f);
            BattleStageView.Sparks(center, FallingPillarColor, 28, 90f, 360f, 220f, 620f, 0.7f, 4f, false);
            Destroy(gameObject);
        }

        //카운터 자세로 막을 수 없다: 자세를 풀고 맞힌다
        private static DamageResult HitTarget(ObjectContext target, Vector2 targetCenter, Vector2 from, int power, float stagger)
        {
            if (target.IsCountering) target.SetCountering(false);
            var attackerSide = target.ResolveAttackerSide(from, targetCenter);
            target.SetIncomingAttacker(from);
            return target.RequestDamage(attackerSide, new AttackHit(AttackType.Machine, power, stagger, false));
        }

        //예고 띠 · 그림자 → 떨어지는 기둥 → 박힌 기둥 (마지막엔 깜빡임과 폭발 범위)
        private void Draw(float time)
        {
            float width = FallingPillarWidth;
            float height = FallingPillarHeight;

            //떨어지기 전: 바닥 띠가 깜빡이고 박힐 자리에 기둥 그림자가 보인다
            bool warn = time >= _warnStart && time < _landTime;
            _warningStrip.enabled = warn;
            _warningGhost.enabled = warn;
            if (warn)
            {
                float strip = BossFloorWarningStripHeight;
                _warningStrip.transform.position = new Vector3(_x, _landY + strip * 0.5f, 0f);
                _warningStrip.transform.localScale = new Vector3(width + 0.6f, strip, 1f);
                var color = BossFloorWarningColor;
                color.a *= BattleCues.WarningBlink(_landTime - time);
                _warningStrip.color = color;
                _warningGhost.transform.position = new Vector3(_x, _landY + height * 0.5f, 0f);
                _warningGhost.transform.localScale = new Vector3(width, height, 1f);
                _warningGhost.color = BossFloorWarningGhostColor;
            }

            //기둥: 떨어지기 시작하면 보인다
            _view.enabled = time >= _fallStart;
            if (_view.enabled)
            {
                float bottom = _landed ? _landY : GetBottom(time);
                _view.transform.position = new Vector3(_x, bottom + height * 0.5f, 0f);
                _view.transform.localScale = new Vector3(width, height, 1f);
                float fuseLeft = _blastTime - time;
                float fuse = FallingPillarFuseWarnBeats * BattleBeat.BeatSeconds;
                _view.color = _landed && fuseLeft < fuse
                    ? Color.Lerp(FallingPillarColor, FallingPillarFuseColor, BattleCues.WarningBlink(fuseLeft))
                    : FallingPillarColor;
            }

            //폭발 범위: 터지기 전 마지막 박들 동안 둥글게 깔린다 (남은 시간이 줄수록 진해진다)
            float left = _blastTime - time;
            float fuseSeconds = FallingPillarFuseWarnBeats * BattleBeat.BeatSeconds;
            bool zone = _landed && left < fuseSeconds;
            _blastZone.enabled = zone;
            if (zone)
            {
                _blastZone.transform.position = new Vector3(_x, _landY + height * 0.5f, 0f);
                _blastZone.transform.localScale = new Vector3(FallingPillarBlastRadius * 2f, FallingPillarBlastRadius * 2f, 1f);
                var color = FallingPillarBlastZoneColor;
                color.a *= Mathf.Lerp(0.5f, 1f, 1f - left / fuseSeconds) * Mathf.Lerp(0.6f, 1f, BattleCues.WarningBlink(left));
                _blastZone.color = color;
            }
        }

        private SpriteRenderer CreateRenderer(string name, Sprite sprite, int sortingOrder)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, true);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = sortingOrder;
            renderer.enabled = false;
            return renderer;
        }

        private static Sprite GetWhiteSprite()
        {
            if (_whiteSprite != null) return _whiteSprite;
            var texture = new Texture2D(1, 1) { filterMode = FilterMode.Point };
            texture.SetPixel(0, 0, Color.white);
            texture.Apply();
            _whiteSprite = Sprite.Create(texture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
            return _whiteSprite;
        }

        //지름 1칸짜리 원 (가장자리를 조금 진하게)
        private static Sprite GetCircleSprite()
        {
            if (_circleSprite != null) return _circleSprite;
            const int size = 64;
            var texture = new Texture2D(size, size) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r)) / r;
                float a = d > 1f ? 0f : (d > 0.9f ? 1f : 0.45f);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            texture.Apply();
            _circleSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            return _circleSprite;
        }
        #endregion
    }
}
