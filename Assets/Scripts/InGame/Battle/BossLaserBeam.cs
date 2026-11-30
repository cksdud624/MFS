using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle
{
    /// <summary>
    /// 결투장을 가로지르는 레이저 (mori-kit 맵 패턴 가로 레이저). 바닥에서 bottom 높이부터 thickness 두께로 x0 ~ x1을 덮는다.
    ///  · 쏘기 전까지 옅은 예고 띠를 그린다
    ///  · strikeTime부터 BossMapLaserActive초 동안 켜져 있고, 닿으면 데미지 (한 대상은 한 번)
    ///  · 카운터 자세로 막을 수 없다 (닿으면 자세가 풀리고 맞는다). 대시 무적은 그대로 피한다
    /// 그림이 없어서 띠로 그린다
    /// </summary>
    public class BossLaserBeam : MonoBehaviour
    {
        #region Fields
        private static Sprite _whiteSprite;
        private InGameContext _inGameContext;
        private ObjectContext _owner;
        private float _x0, _x1, _bottom, _thickness, _strikeTime;
        private bool _hit, _struck;
        //맞았을 때 띄울 피하는 법 (낮은 레이저 = 점프! · 높은 레이저 = 바닥에!)
        private string _tip;
        private SpriteRenderer _renderer;
        private readonly Collider2D[] _overlaps = new Collider2D[16];
        #endregion

        #region Public
        public static BossLaserBeam Spawn(InGameContext inGameContext, ObjectContext owner, float x0, float x1, float bottom, float thickness, float strikeTime, string tip = null)
        {
            var go = new GameObject("BossLaserBeam");
            var beam = go.AddComponent<BossLaserBeam>();
            beam._inGameContext = inGameContext;
            beam._owner = owner;
            beam._x0 = Mathf.Min(x0, x1);
            beam._x1 = Mathf.Max(x0, x1);
            beam._bottom = bottom;
            beam._thickness = Mathf.Max(0.1f, thickness);
            beam._strikeTime = strikeTime;
            beam._tip = tip;
            beam._renderer = go.AddComponent<SpriteRenderer>();
            beam._renderer.sprite = GetWhiteSprite();
            beam._renderer.sortingOrder = SortingOrderPlayer + 5;
            go.transform.position = new Vector3((beam._x0 + beam._x1) * 0.5f, bottom + beam._thickness * 0.5f, 0f);
            beam.Draw(false);
            return beam;
        }
        #endregion

        #region LifeCycle
        private void FixedUpdate()
        {
            float time = Time.time;
            if (_owner == null || time > _strikeTime + BossMapLaserActive + 0.25f)
            {
                Destroy(gameObject);
                return;
            }
            bool active = time >= _strikeTime && time <= _strikeTime + BossMapLaserActive;
            if (time >= _strikeTime && !_struck)
            {
                _struck = true;
                BattleSfx.Play(BattleSynth.DrumCrash, 0.35f, 1.4f);
                BattleFeel.Feel(0f, 6f);
            }
            if (!active || _hit) return;

            var center = new Vector2((_x0 + _x1) * 0.5f, _bottom + _thickness * 0.5f);
            //작업 도구 판정 보기 (2026/11/30): 에디터 · 개발용 빌드에서 켜져 있을 때만 기록한다
            HitShapeLog.Box(center, new Vector2(_x1 - _x0, _thickness), 0f, "가로 레이저");
            int count = Physics2D.OverlapBoxNonAlloc(center, new Vector2(_x1 - _x0, _thickness), 0f, _overlaps);
            for (int i = 0; i < count; i++)
            {
                var other = _overlaps[i];
                if (other == null || _inGameContext == null || !_inGameContext.TryGetHurtBoxOwner(other, out var target)) continue;
                if (target == _owner || !_owner.IsHostileTo(target)) continue;
                _hit = true;
                //카운터로 막을 수 없다: 자세를 풀고 맞힌다
                if (target.IsCountering) target.SetCountering(false);
                Vector2 point = other.bounds.center;
                var attackerSide = _owner.ResolveAttackerSide(new Vector2(_owner.Position.x, point.y), point);
                target.SetIncomingAttacker(point);
                var result = target.RequestDamage(attackerSide, new AttackHit(AttackType.Machine, BossMapPower, BossSpikeStagger, false));
                _owner.NotifyAttackLanded(target, result, point);
                if (result == DamageResult.Hit && !string.IsNullOrEmpty(_tip)) BattleCues.Show(point + Vector2.up * 1.5f, _tip, CueTipColor);
                return;
            }
        }
        #endregion

        //그림은 화면 프레임마다 그린다
        private void LateUpdate() => Draw(Time.time >= _strikeTime);

        #region Private
        //예고(옅고 가는 띠) · 켜짐(진한 띠)
        private void Draw(bool fired)
        {
            float thickness = fired ? _thickness : _thickness * 0.35f;
            transform.position = new Vector3((_x0 + _x1) * 0.5f, _bottom + _thickness * 0.5f, 0f);
            transform.localScale = new Vector3(_x1 - _x0, thickness, 1f);
            //예고는 깜빡인다 (반박마다, 마지막 한 박은 빠르게) — 바닥 패턴 예고와 같은 규칙
            if (fired) _renderer.color = BossMapLaserColor;
            else
            {
                var warning = BossMapLaserWarningColor;
                warning.a = Mathf.Clamp01(warning.a * 2.4f * BattleCues.WarningBlink(_strikeTime - Time.time));
                _renderer.color = warning;
            }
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
        #endregion
    }
}
