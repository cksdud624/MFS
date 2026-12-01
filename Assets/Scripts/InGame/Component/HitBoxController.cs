using System.Collections.Generic;
using Generated.Table;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component
{
    /// <summary>
    /// 이펙트를 쓰지 않는 공격의 판정 전용.
    /// 이펙트가 있는 공격은 그 이펙트가 판정을 들고 다니므로(AttackHitBox) 여기서는 보지 않는다.
    /// 판정 박스마다 사각형 트리거 콜라이더를 자식으로 하나씩 만들어두고, 켜야 하는 동안만 켠다.
    /// 콜라이더는 캐릭터 본체의 Rigidbody에 딸려가므로 트리거 콜백은 이 오브젝트로 들어온다.
    /// </summary>
    public class HitBoxController : MonoBehaviour
    {
        #region Fields
        //맞은 콜라이더로 대상을 찾는다
        private InGameContext _inGameContext;
        private ObjectContext _objectContext;
        //판정 박스를 둘 레이어. 맞출 대상(HurtBox)도 같은 레이어에 있다
        private int _hitBoxLayer;
        //맞출 수 있는 대상이 있는 레이어
        private int _targetLayerMask;

        //판정 박스마다 만들어둔 콜라이더. 한 번 만들면 켜고 끄면서 계속 재사용한다
        private readonly Dictionary<AttackHitBoxData, BoxCollider2D> _colliders = new();
        //지금 켜져 있는 판정과 그 타입. 콜백이 어느 판정에서 났는지는 겹침을 다시 확인해서 가린다
        private readonly List<BoxCollider2D> _activeColliders = new();
        private readonly List<AttackType> _activeTypes = new();
        //같은 공격에서 같은 대상을 여러 번 때리지 않도록 기록한다.
        //마법과 기계는 각자 한 번씩 때려야 하므로 타입별로 따로 센다
        private readonly Dictionary<AttackType, HashSet<ObjectContext>> _hitTargets = new();
        //이번 단계에서 먼저 거둔 타입. 반격이 맞히면 여기에 남기고, 같은 타입의 늦게 켜지는 판정도 더 켜지 않는다
        private readonly HashSet<AttackType> _closedTypes = new();
        #endregion

        #region Init
        public void Init(InGameContext inGameContext, ObjectContext objectContext)
        {
            _inGameContext = inGameContext;
            _objectContext = objectContext;

            //레이어가 없으면 기본 레이어에 둔다. 에러는 TryGetLayer가 남긴다
            _hitBoxLayer = TryGetLayer(LayerHitBox, out int hitBoxLayer) ? hitBoxLayer : 0;
            _targetLayerMask = 1 << _hitBoxLayer;

            _objectContext.OnAttackStart += BeginAttack;
            _objectContext.OnAttackHitBoxActiveChanged += SetHitBoxActive;
        }
        #endregion

        #region LifeCycle
        private void OnDestroy()
        {
            if (_objectContext == null) return;

            _objectContext.OnAttackStart -= BeginAttack;
            _objectContext.OnAttackHitBoxActiveChanged -= SetHitBoxActive;
        }
        #endregion

        #region Event Handlers
        /// <summary>공격(또는 콤보 한 단계)의 시작. 중복 히트 기록을 비우고 남은 판정을 끈다</summary>
        public void BeginAttack()
        {
            //타입별 기록만 비우고 집합 자체는 다음 공격에 다시 쓴다
            foreach (var targets in _hitTargets.Values)
                targets.Clear();
            _closedTypes.Clear();

            //단계가 끝나기 전에 대시로 끊기는 등, 켜둔 채로 넘어온 판정이 있으면 여기서 확실히 끈다
            for (int i = 0; i < _activeColliders.Count; i++)
                _activeColliders[i].enabled = false;
            _activeColliders.Clear();
            _activeTypes.Clear();
        }

        /// <summary>
        /// 판정을 켜고 끈다. 켜는 시점과 유지시간은 커맨드를 굴리는 쪽이 정하고,
        /// 여기서는 그 시간 동안 콜라이더를 살려두기만 한다
        /// </summary>
        private void SetHitBoxActive(AttackHitBoxData hitBox, AttackType attackType, bool active, bool ownedByEffect)
        {
            //이펙트가 맡은 판정은 이펙트 쪽에서 켜고 끈다
            if (hitBox == null || ownedByEffect) return;

            var collider = GetCollider(hitBox);
            int index = _activeColliders.IndexOf(collider);

            //먼저 거둔 타입은 켜라는 신호가 와도 꺼진 채로 둔다
            if (!active || _closedTypes.Contains(attackType))
            {
                collider.enabled = false;
                if (index < 0) return;

                _activeColliders.RemoveAt(index);
                _activeTypes.RemoveAt(index);
                return;
            }

            //판정 오브젝트는 본체 콜라이더 중점에 두고, 테이블의 오프셋은 콜라이더 offset으로 준다.
            //x는 캐릭터가 보는 방향 기준이라 왼쪽을 볼 때 뒤집는다.
            //공격 중에는 방향이 잠기므로 켜는 시점에 한 번만 맞춰두면 된다
            collider.transform.localPosition = _objectContext.ColliderOffset;
            collider.offset = _objectContext.GetDirectionalOffset(hitBox.HitBoxOffset);
            collider.size = hitBox.HitBoxSize;
            collider.enabled = true;

            if (index >= 0)
            {
                _activeTypes[index] = attackType;
                return;
            }

            _activeColliders.Add(collider);
            _activeTypes.Add(attackType);
        }

        //켜지는 순간 이미 겹쳐 있던 대상은 Enter가 오지 않을 수 있으므로 Stay도 같이 받는다
        private void OnTriggerEnter2D(Collider2D other) => DetectAttack(other);
        private void OnTriggerStay2D(Collider2D other) => DetectAttack(other);
        #endregion

        #region Private
        /// <summary>판정 박스의 콜라이더. 처음 쓰는 박스면 자식으로 만들어둔다</summary>
        private BoxCollider2D GetCollider(AttackHitBoxData hitBox)
        {
            if (_colliders.TryGetValue(hitBox, out var collider))
                return collider;

            //Rigidbody는 본체 것을 그대로 쓰므로 붙이지 않는다. 붙이면 판정이 본체와 따로 놀게 된다
            var hitBoxObject = new GameObject($"HitBox_{hitBox.Id}");
            hitBoxObject.transform.SetParent(transform, false);
            hitBoxObject.layer = _hitBoxLayer;

            collider = hitBoxObject.AddComponent<BoxCollider2D>();
            collider.isTrigger = true;
            collider.enabled = false;

            _colliders[hitBox] = collider;
            return collider;
        }

        /// <summary>
        /// 트리거에 걸린 대상을 판정으로 처리한다.
        /// 콜백은 본체 콜라이더가 받은 접촉까지 같이 들어오므로 실제로 판정 박스와 겹칠 때만 본다.
        /// 맞은 쪽에 위력을 넘기고, Hp를 얼마나 깎을지는 맞은 쪽이 자기 방어력으로 정한다
        /// </summary>
        private void DetectAttack(Collider2D other)
        {
            if (other == null || _activeColliders.Count == 0) return;
            //맞출 수 있는 대상만 본다
            if (((1 << other.gameObject.layer) & _targetLayerMask) == 0) return;
            //공격 판정끼리도 같은 레이어라 겹치면 콜백이 오므로 등록된 피격 판정만 본다
            if (!_inGameContext.TryGetHurtBoxOwner(other, out var target)) return;
            //같은 진영과 중립(NPC)은 때리지 않는다. 자기 자신도 여기서 걸러진다
            if (!_objectContext.IsHostileTo(target)) return;

            //맞은 쪽이 카운터로 돌아설 방향. 내 콜라이더 중점과 맞은 피격 판정의 중점으로 좌우를 가린다
            var attackerSide = _objectContext.ResolveAttackerSide(
                (Vector2)transform.position + _objectContext.ColliderOffset, other.bounds.center);
            //이 판정은 단계가 끝나면 같이 꺼지므로 지금 하고 있는 행동이 곧 판정을 낸 공격이다
            bool isCounterAttack = _objectContext.ActionType is ActionType.CounterAttack;
            //mori-kit: 카운터 성공 · 크래시는 결과가 정해지는 순간 CounterRules가 바로 적용한다. 반격 휘두르기는 연출이라 다시 때리지 않는다
            if (isCounterAttack) return;

            for (int i = 0; i < _activeColliders.Count; i++)
            {
                if (!_activeColliders[i].IsTouching(other)) continue;

                var attackType = _activeTypes[i];
                if (!_hitTargets.TryGetValue(attackType, out var hitTargets))
                {
                    hitTargets = new HashSet<ObjectContext>();
                    _hitTargets[attackType] = hitTargets;
                }
                //한 단계에서 같은 대상을 여러 번 때리지 않는다
                if (!hitTargets.Add(target)) continue;

                //이 판정은 지금 나가는 공격의 것이라 위력과 경직 시간, 카운터로 받아낼 수 있는지(반격은 받아낼 수 없다)를 지금 공격에서 읽는다
                int hpBefore = target.Hp;
                target.SetIncomingAttacker((Vector2)transform.position + _objectContext.ColliderOffset);
                var damageResult = target.RequestDamage(attackerSide, _objectContext.GetAttackHit(attackType));
                Debug.Log($"[{_objectContext.Team}] {name} hit [{target.Team}] {other.transform.root.name} "
                          + $"({attackType}, {damageResult}, 피해 {hpBefore - target.Hp}, Hp {target.Hp}/{target.MaxHp}, 경직 {target.StaggerDuration:0.##}초)");
                _objectContext.NotifyAttackLanded(target, damageResult, other.bounds.center);
                //상대가 카운터로 받아냈다: 카운터 성공의 결과(경직 · 넉백 · 데미지)를 바로 받는다 (mori-kit)
                if (damageResult == DamageResult.Countered) InGame.Battle.CounterRules.OnCountered(_objectContext, target);
                //카운터 크래시: 내 반격이 상대의 카운터 대기와 부딪쳤다. 나도 반대쪽으로 튕겨 나가고 이 판정은 거둔다
                if (damageResult == DamageResult.Crashed)
                {
                    _objectContext.RequestCrash(attackerSide == Direction.Left ? Direction.Right : Direction.Left);
                    CloseHitBoxes(attackType);
                    i = -1;
                    continue;
                }
                //카운터에 받아내졌거나 무적이라 맞지 않았으면 히트로 세지 않는다
                if (damageResult != DamageResult.Hit) continue;

                //다음 커맨드가 히트를 요구할 수 있으므로 맞았다는 것을 남겨둔다.
                //타입을 가리지 않고 하나라도 맞으면 히트로 본다
                _objectContext.ReportAttackHit();
                if (!isCounterAttack) continue;

                //반격은 한 번 맞히면 그 타입의 판정을 바로 거둔다. 남겨두면 주변의 다른 대상까지 계속 때린다.
                //거둔 만큼 목록이 줄었으므로 처음부터 다시 본다. 이미 맞힌 판정은 위의 기록에 걸려 넘어간다
                CloseHitBoxes(attackType);
                i = -1;
            }
        }

        /// <summary>
        /// 한 타입의 판정을 이번 단계에서 먼저 거둔다.
        /// 나중에 커맨드를 굴리는 쪽이 끄라고 알려와도 이미 목록에서 빠져 있으므로 콜라이더만 다시 끄고 끝난다
        /// </summary>
        private void CloseHitBoxes(AttackType attackType)
        {
            _closedTypes.Add(attackType);
            for (int i = _activeColliders.Count - 1; i >= 0; i--)
            {
                if (_activeTypes[i] != attackType) continue;

                _activeColliders[i].enabled = false;
                _activeColliders.RemoveAt(i);
                _activeTypes.RemoveAt(i);
            }
        }
        #endregion

        #region Editor
#if UNITY_EDITOR
        //판정 범위를 눈으로 맞추기 위한 디버그 표시. 켜져 있는 동안만 그린다
        private void OnDrawGizmos()
        {
            Gizmos.color = Color.yellow;
            for (int i = 0; i < _activeColliders.Count; i++)
            {
                var collider = _activeColliders[i];
                if (collider == null) continue;

                Gizmos.DrawWireCube(collider.bounds.center, collider.bounds.size);
            }
        }
#endif
        #endregion
    }
}
