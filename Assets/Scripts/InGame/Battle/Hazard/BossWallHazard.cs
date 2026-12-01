using InGame.Battle.Feel;
using InGame.Battle.View;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle.Hazard
{
    /// <summary>
    /// 가로로 날아가는 데미지 벽 (mori-kit 보스 1장 움직이는 데미지 기둥 · 맵 뽑아 던지기).
    ///  · armTime 전까지는 제자리에서 옅게 예고하고, 그 뒤로 velocityX로 날아간다. 결투장(arena)을 벗어나면 사라진다
    ///  · 닿으면 데미지. 카운터 자세로 막을 수 없다(자세가 풀리고 맞는다). 대시 무적은 그대로 피한다
    ///  · breakable(던진 맵)이면 닿기 직전 ThrowBreakWindow 안에 카운터를 눌렀을 때 부서진다(카운터 성공은 아님)
    /// </summary>
    public class BossWallHazard : MonoBehaviour
    {
        #region Fields
        private InGameContext _inGameContext;
        private ObjectContext _owner;
        private Vector2 _size;
        //판정 자리 (물리 스텝마다 움직인다). 그림은 화면 프레임마다 이 자리에서 지금 시각만큼 더 간 곳에 그린다
        private Vector2 _position;
        private float _velocityX, _armTime;
        private Rect _arena;
        private bool _breakable, _hit;
        private int _power;
        private SpriteRenderer _renderer;
        private readonly Collider2D[] _overlaps = new Collider2D[8];
        #endregion

        #region Init
        private void Init(InGameContext inGameContext, ObjectContext owner, Vector2 center, Vector2 size, float velocityX, float armTime, Rect arena, bool breakable, int power)
        {
            _inGameContext = inGameContext;
            _owner = owner;
            _size = size;
            _velocityX = velocityX;
            _position = center;
            _armTime = armTime;
            _arena = arena;
            _breakable = breakable;
            _power = power;
            _renderer = gameObject.AddComponent<SpriteRenderer>();
            _renderer.sprite = BattleSprite.White;
            _renderer.sortingOrder = SortingOrderPlayer + 5;
            transform.localScale = new Vector3(size.x, size.y, 1f);
            _renderer.color = BossSpikeWarningColor;
        }
        #endregion

        #region Public
        /// <summary>center · size의 벽을 세운다. armTime(Time.time)부터 velocityX로 날아간다</summary>
        public static BossWallHazard Spawn(InGameContext inGameContext, ObjectContext owner, Vector2 center, Vector2 size, float velocityX, float armTime, Rect arena, bool breakable, int power)
        {
            var go = new GameObject(breakable ? "BossThrownMap" : "BossSweepWall");
            go.transform.position = center;
            var hazard = go.AddComponent<BossWallHazard>();
            hazard.Init(inGameContext, owner, center, size, velocityX, armTime, arena, breakable, power);
            return hazard;
        }
        #endregion

        #region LifeCycle
        private void FixedUpdate()
        {
            if (_owner == null) { Destroy(gameObject); return; }
            float time = Time.time;
            if (time < _armTime)
            {
                _renderer.color = BossSpikeWarningColor;
                return;
            }
            _renderer.color = _breakable ? BossTerrainColor : BossSpikeColor;
            _position += new Vector2(_velocityX * Time.fixedDeltaTime, 0f);
            var position = _position;
            if (_arena.width > 1f && (position.x < _arena.xMin - _size.x || position.x > _arena.xMax + _size.x))
            {
                Destroy(gameObject);
                return;
            }
            if (_hit) return;

            //던진 맵: 닿기 직전(이만큼 앞)에 카운터 자세면 부서진다
            if (_breakable && TryBreak(position)) return;

            //작업 오버레이의 판정 보기가 그린다. 에디터에서 기록을 켰을 때만 남는다
            HitShapeLog.Box(position, _size, 0f, "벽 위험물");
            int count = Physics2D.OverlapBoxNonAlloc(position, _size, 0f, _overlaps);
            for (int i = 0; i < count; i++)
            {
                var other = _overlaps[i];
                if (other == null || _inGameContext == null || !_inGameContext.TryGetHurtBoxOwner(other, out var target)) continue;
                if (target == _owner || !_owner.IsHostileTo(target)) continue;
                _hit = true;
                if (target.IsCountering) target.SetCountering(false);
                var attackerSide = _velocityX > 0f ? Direction.Left : Direction.Right;
                target.SetIncomingAttacker(position);
                var result = target.RequestDamage(attackerSide, new AttackHit(AttackType.Machine, _power, BossSpikeStagger, false));
                _owner.NotifyAttackLanded(target, result, other.bounds.center);
                if (result == DamageResult.Hit)
                    _inGameContext.Battle.ShowCue(other.bounds.center + Vector3.up * 1.5f, _breakable ? "닿기 직전 카운터로 부수기!" : _size.y > 2.5f ? "아래로!" : "점프로 넘기!", CueTipColor);
                return;
            }
        }
        #endregion

        //그림은 화면 프레임마다 판정 자리에서 지난 물리 스텝 뒤로 흐른 시간만큼 더 간 곳에 그린다 (뚝뚝 끊기지 않게)
        private void LateUpdate()
        {
            float ahead = Time.time >= _armTime ? Mathf.Max(0f, Time.time - Time.fixedTime) : 0f;
            transform.position = new Vector3(_position.x + _velocityX * ahead, _position.y, transform.position.z);
        }

        #region Private
        private bool TryBreak(Vector2 position)
        {
            //앞쪽으로 ThrowBreakWindow 동안 갈 거리만큼 늘린 상자에 카운터 자세인 적이 있으면 부순다
            float reach = Mathf.Abs(_velocityX) * ThrowBreakWindow;
            var center = position + new Vector2(Mathf.Sign(_velocityX) * reach * 0.5f, 0f);
            int count = Physics2D.OverlapBoxNonAlloc(center, _size + new Vector2(reach, 0f), 0f, _overlaps);
            for (int i = 0; i < count; i++)
            {
                var other = _overlaps[i];
                if (other == null || _inGameContext == null || !_inGameContext.TryGetHurtBoxOwner(other, out var target)) continue;
                if (target == _owner || !_owner.IsHostileTo(target) || !target.IsCountering) continue;
                _inGameContext.Battle.PlaySound(BattleSynth.SfxD, 0.8f, 1.3f);
                _inGameContext.Battle.ShowCue(_position, "부숨!", CueGoodColor);
                _inGameContext.Battle.RequestFeel(0.06f, 12f);
                Debug.Log("[결투자] 던진 맵 파괴");
                Destroy(gameObject);
                return true;
            }
            return false;
        }
        #endregion
    }
}
