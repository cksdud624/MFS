using System.Collections.Generic;
using InGame.Battle.Feel;
using InGame.Battle.View;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle.Hazard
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
        private InGameContext _inGameContext;
        private float _x, _landY, _startY;
        private float _warnStart, _fallStart, _landTime, _blastTime;
        private bool _landed, _exploded;
        private float _lastBottom;
        private SpriteRenderer _view, _warningStrip, _warningGhost, _blastZone;
        private BoxCollider2D _collider;
        private readonly HashSet<ObjectContext> _crushed = new();
        private readonly Collider2D[] _overlaps = new Collider2D[16];
        #endregion

        #region Properties
        public float X => _x;
        /// <summary>박혀서 벽이 되었는지 (아직 떨어지는 중 · 이미 터졌으면 false)</summary>
        public bool IsStanding => _landed && !_exploded;
        /// <summary>기둥 윗면 높이</summary>
        public float TopY => _landY + FallingPillarHeight;
        /// <summary>박힌 뒤의 벽 (결투자가 패턴으로 움직이는 동안 잠깐 통과하게 할 때 쓴다)</summary>
        public Collider2D Wall => _collider;

        /// <summary>발이 이 기둥(박혀 있을 때만)의 윗면 위에 있는지</summary>
        public bool IsTopUnder(Vector2 feet)
            => IsStanding && Mathf.Abs(feet.x - X) <= FallingPillarWidth * 0.5f + 0.3f && Mathf.Abs(feet.y - TopY) <= 0.4f;
        #endregion

        #region Init
        private void Init(InGameContext inGameContext, float x, float landY, float ceilingY, float landTime)
        {
            _inGameContext = inGameContext;
            _x = x;
            _landY = landY;
            _startY = Mathf.Max(landY + FallingPillarHeight, ceilingY);
            _landTime = landTime;
            _fallStart = landTime - FallingPillarFallTime;
            _warnStart = landTime - FallingPillarWarnBeats * BeatSeconds;
            _blastTime = landTime + FallingPillarLifeTime;
            _lastBottom = _startY;
            transform.position = new Vector3(x, landY + FallingPillarHeight * 0.5f, 0f);

            _blastZone = CreateRenderer("Blast Zone", BattleSprite.Circle, SortingOrderObject + 896);
            _warningGhost = CreateRenderer("Warning Ghost", BattleSprite.White, SortingOrderObject + 897);
            _warningStrip = CreateRenderer("Warning Strip", BattleSprite.White, SortingOrderObject + 899);
            _view = CreateRenderer("View", BattleSprite.White, SortingOrderObject + 898);
            Draw(Time.time);

            //다음 기둥 자리를 고르거나 결투자가 통과하고 부술 때 찾을 수 있게 전투에 등록한다
            _inGameContext.Battle.RegisterFallingPillar(this);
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
            pillar.Init(inGameContext, x, landY, ceilingY, landTime);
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
        private void OnDestroy()
        {
            if (_inGameContext != null) _inGameContext.Battle.UnregisterFallingPillar(this);
        }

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
            //작업 오버레이의 판정 보기가 그린다. 에디터에서 기록을 켰을 때만 남는다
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
            _inGameContext.Battle.PlaySound(BattleSynth.DrumKick, 0.9f, 0.7f);
            _inGameContext.Battle.PlaySound(BattleSynth.DrumCrash, 0.35f, 0.8f);
            _inGameContext.Battle.RequestFeel(0.04f, 16f);
            _inGameContext.Battle.RequestHLine(foot, FallingPillarColor, FallingPillarWidth * 0.5f, FallingPillarWidth * 2.2f, 0.35f, 3f);
            _inGameContext.Battle.RequestSparks(foot, FallingPillarColor, 14, -90f, 70f, 160f, 420f, 0.45f, 3f, false);
        }

        //기둥 자리에 겹친 움직이는 몸을 기둥 옆(가까운 쪽)으로 옮긴다 (벽 안에 끼지 않게)
        private void PushOut()
        {
            var center = new Vector2(_x, _landY + FallingPillarHeight * 0.5f);
            //작업 오버레이의 판정 보기가 그린다. 에디터에서 기록을 켰을 때만 남는다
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
            //작업 오버레이의 판정 보기가 그린다. 에디터에서 기록을 켰을 때만 남는다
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

            _inGameContext.Battle.PlaySound(BattleSynth.DrumCrash, 0.8f, 0.6f);
            _inGameContext.Battle.PlaySound(BattleSynth.DrumKick, 1f, 0.6f);
            _inGameContext.Battle.RequestFeel(0.06f, 24f);
            _inGameContext.Battle.RequestRing(center, FallingPillarFuseColor, 0.5f, FallingPillarBlastRadius, 0.4f, 6f);
            _inGameContext.Battle.RequestRing(center, Color.white, 0.2f, FallingPillarBlastRadius * 0.7f, 0.25f, 3f);
            _inGameContext.Battle.RequestRays(center, FallingPillarFuseColor, 12, 0.5f, FallingPillarBlastRadius * 1.1f, 0.35f, 3f, 0f);
            _inGameContext.Battle.RequestSparks(center, FallingPillarColor, 28, 90f, 360f, 220f, 620f, 0.7f, 4f, false);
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
                color.a *= GetWarningBlink(_landTime - time);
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
                float fuse = FallingPillarFuseWarnBeats * BeatSeconds;
                _view.color = _landed && fuseLeft < fuse
                    ? Color.Lerp(FallingPillarColor, FallingPillarFuseColor, GetWarningBlink(fuseLeft))
                    : FallingPillarColor;
            }

            //폭발 범위: 터지기 전 마지막 박들 동안 둥글게 깔린다 (남은 시간이 줄수록 진해진다)
            float left = _blastTime - time;
            float fuseSeconds = FallingPillarFuseWarnBeats * BeatSeconds;
            bool zone = _landed && left < fuseSeconds;
            _blastZone.enabled = zone;
            if (zone)
            {
                _blastZone.transform.position = new Vector3(_x, _landY + height * 0.5f, 0f);
                _blastZone.transform.localScale = new Vector3(FallingPillarBlastRadius * 2f, FallingPillarBlastRadius * 2f, 1f);
                var color = FallingPillarBlastZoneColor;
                color.a *= Mathf.Lerp(0.5f, 1f, 1f - left / fuseSeconds) * Mathf.Lerp(0.6f, 1f, GetWarningBlink(left));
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
        #endregion
    }
}
