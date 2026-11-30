using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle
{
    /// <summary>
    /// 보스 유도탄 (mori-kit 보스 1장). 쏜 쪽(보스)의 ObjectContext로 대상을 가려 때린다.
    ///  · 유도 시간 동안 대상 몸 가운데로 선회력만큼 꺾이다가 그 뒤로는 곧게 날아간다
    ///  · 지형(움직이지 않는 콜라이더)에 닿으면 박혀서 잠시 남았다 사라진다. 박힌 탄은 때리지 않는다
    ///  · 대상이 카운터 자세면 무효화되어 바로 사라진다 (받아내기로 세지 않는다)
    ///  · 수명이 다하면 공중에서도 사라진다
    /// 그림이 없어서 둥근 빛 점으로 그린다
    /// </summary>
    public class BossMissile : MonoBehaviour
    {
        #region Fields
        private static Sprite _dotSprite;
        private InGameContext _inGameContext;
        private ObjectContext _owner;
        private Transform _target;
        private Vector2 _velocity;
        //판정 자리 (물리 스텝마다 움직인다). 그림은 화면 프레임마다 지금 시각만큼 더 간 곳에 그린다
        private Vector2 _position;
        private float _homingRemain;
        private float _life;
        private bool _stuck;
        private SpriteRenderer _renderer;
        private readonly Collider2D[] _overlaps = new Collider2D[8];
        #endregion

        #region Public
        public static BossMissile Spawn(InGameContext inGameContext, ObjectContext owner, Transform target, Vector2 position, Vector2 velocity)
            => Spawn(inGameContext, owner, target, position, velocity, BossMissileHoming);

        /// <summary>유도 시간(초)을 정해서 쏜다. 0이면 꺾이지 않고 곧게 날아간다 (에너지탄)</summary>
        public static BossMissile Spawn(InGameContext inGameContext, ObjectContext owner, Transform target, Vector2 position, Vector2 velocity, float homing)
        {
            var go = new GameObject("BossMissile");
            go.transform.position = position;
            var missile = go.AddComponent<BossMissile>();
            missile._inGameContext = inGameContext;
            missile._owner = owner;
            missile._target = target;
            missile._velocity = velocity;
            missile._position = position;
            missile._homingRemain = homing;
            missile._life = BossMissileLife;

            missile._renderer = go.AddComponent<SpriteRenderer>();
            missile._renderer.sprite = GetDotSprite();
            missile._renderer.color = BossMissileColor;
            missile._renderer.sortingOrder = SortingOrderPlayer + 10;
            go.transform.localScale = Vector3.one * (BossMissileRadius * 2f);
            BattleSfx.Play(BattleSynth.SfxTick, 0.4f, 1.6f);
            return missile;
        }
        #endregion

        #region LifeCycle
        private void FixedUpdate()
        {
            float deltaTime = Time.fixedDeltaTime;
            _life -= deltaTime;
            if (_life <= 0f || _owner == null)
            {
                Destroy(gameObject);
                return;
            }
            if (_stuck)
            {
                _renderer.color = new Color(BossMissileColor.r, BossMissileColor.g, BossMissileColor.b, Mathf.Clamp01(_life / BossMissileStick));
                return;
            }

            if (_homingRemain > 0f && _target != null)
            {
                _homingRemain -= deltaTime;
                Vector2 aim = (Vector2)_target.position + Vector2.up * 1.15f - _position;
                float want = Mathf.Atan2(aim.y, aim.x), current = Mathf.Atan2(_velocity.y, _velocity.x);
                float turn = Mathf.Clamp(Mathf.DeltaAngle(current * Mathf.Rad2Deg, want * Mathf.Rad2Deg) * Mathf.Deg2Rad,
                    -BossMissileTurn * deltaTime, BossMissileTurn * deltaTime);
                float speed = _velocity.magnitude;
                _velocity = new Vector2(Mathf.Cos(current + turn), Mathf.Sin(current + turn)) * speed;
            }
            _position += _velocity * deltaTime;
            transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(_velocity.y, _velocity.x) * Mathf.Rad2Deg);

            //작업 도구 판정 보기 (2026/11/30): 에디터 · 개발용 빌드에서 켜져 있을 때만 기록한다
            HitShapeLog.Circle(_position, BossMissileRadius, "유도탄");
            int count = Physics2D.OverlapCircleNonAlloc(_position, BossMissileRadius, _overlaps);
            for (int i = 0; i < count; i++)
            {
                var other = _overlaps[i];
                if (other == null) continue;
                if (_inGameContext != null && _inGameContext.TryGetHurtBoxOwner(other, out var target))
                {
                    if (target == _owner || !_owner.IsHostileTo(target)) continue;
                    HitTarget(target, other);
                    return;
                }
                if (IsTerrain(other))
                {
                    Stick();
                    return;
                }
            }
        }
        #endregion

        //그림은 화면 프레임마다 판정 자리에서 지난 물리 스텝 뒤로 흐른 시간만큼 더 간 곳에 그린다 (뚝뚝 끊기지 않게)
        private void LateUpdate()
        {
            float ahead = _stuck ? 0f : Mathf.Max(0f, Time.time - Time.fixedTime);
            transform.position = new Vector3(_position.x + _velocity.x * ahead, _position.y + _velocity.y * ahead, transform.position.z);
        }

        #region Private
        private void HitTarget(ObjectContext target, Collider2D hurtBox)
        {
            //카운터 자세에 닿으면 무효화 (mori-kit: 유도탄은 배리어에 닿으면 없어진다)
            if (!target.IsCountering)
            {
                var attackerSide = _owner.ResolveAttackerSide(_position, hurtBox.bounds.center);
                target.SetIncomingAttacker(_position);
                var result = target.RequestDamage(attackerSide, new AttackHit(AttackType.Machine, BossMissilePower, BossMissileStagger, false));
                _owner.NotifyAttackLanded(target, result, _position);
                if (result == DamageResult.Hit) BattleCues.Show(hurtBox.bounds.center + Vector3.up * 1.5f, "계속 움직이기!", CueTipColor);
            }
            else BattleCues.Show(_position, "무효화", CueInfoColor, 0.8f);
            Destroy(gameObject);
        }

        private void Stick()
        {
            _stuck = true;
            _velocity = Vector2.zero;
            _life = Mathf.Min(_life, BossMissileStick);
        }

        //움직이지 않는 단단한 콜라이더(맵)
        private static bool IsTerrain(Collider2D collider)
        {
            if (collider.isTrigger) return false;
            var body = collider.attachedRigidbody;
            return body == null || body.bodyType == RigidbodyType2D.Static;
        }

        private static Sprite GetDotSprite()
        {
            if (_dotSprite != null) return _dotSprite;
            const int size = 32;
            var texture = new Texture2D(size, size) { filterMode = FilterMode.Point };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size * 0.5f, size * 0.5f)) / (size * 0.5f);
                float a = d < 0.55f ? 1f : Mathf.Clamp01((1f - d) / 0.45f) * 0.6f;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            texture.Apply();
            _dotSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            return _dotSprite;
        }
        #endregion
    }
}
