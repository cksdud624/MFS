using InGame.Battle;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component
{
    /// <summary>
    /// 카운터를 눌렀을 때 나가는 카운터 공격 (mori-kit 카운터 공격). 받아내기(카운터 성공 → 반격)와 따로, 누르고 CounterPressStrikeDelay초 뒤
    /// 몸 둘레(양옆)를 한 번 친다. 공격하지 않는 상대에게 쓴 카운터도 데미지를 준다 — 굳히지는 않는다.
    ///  · 마법 · 기계 두 종류로 한 번씩 친다 (킷: 검기 · 기계 각각)
    ///  · 상대가 카운터 자세면 받아내지 못하고 서로 부딪쳐 튕겨 나간다 (카운터 크래시. 반격과 같은 규칙)
    ///  · 그 사이에 카운터가 성공했거나(반격이 나감) 자세가 풀렸으면 치지 않는다
    /// 플레이어에게 붙는다
    /// </summary>
    public class CounterPressStrike : MonoBehaviour
    {
        #region Fields
        private ObjectContext _objectContext;
        //치는 시각 (음수면 없음)과 누른 시각 (정박 판정)
        private float _strikeAt = -1f;
        private float _pressTime;
        #endregion

        #region Init
        public void Init(ObjectContext objectContext)
        {
            _objectContext = objectContext;
            _objectContext.OnCounterPressed += HandleCounterPressed;
        }
        #endregion

        #region LifeCycle
        private void OnDestroy()
        {
            if (_objectContext != null) _objectContext.OnCounterPressed -= HandleCounterPressed;
        }

        private void FixedUpdate()
        {
            //물리 주기(20ms) 반 칸 앞당겨서 정한 시각 앞뒤로 고르게 친다
            if (_strikeAt < 0f || Time.time < _strikeAt - Time.fixedDeltaTime * 0.5f) return;
            _strikeAt = -1f;
            //반격으로 이어졌거나 자세가 풀렸으면(대시 · 피격 · 크래시) 치지 않는다
            if (_objectContext == null || _objectContext.IsDead || !_objectContext.IsCountering || _objectContext.ActionType != ActionType.Counter) return;
            Strike();
        }
        #endregion

        #region Private
        private void HandleCounterPressed()
        {
            _pressTime = Time.time;
            float natural = Time.time + CounterPressStrikeDelay;
            _strikeAt = natural;
            //박 맞추기: 치는 순간을 박 격자에 살짝 붙인다 (플레이어만)
            if (_objectContext.Team != Team.Player || !_objectContext.Battle.BeatSync.Enabled) return;
            float closeness = _objectContext.Battle.BeatSync.Closeness(_pressTime);
            bool snapped = _objectContext.Battle.BeatSync.TryPlan(natural, out float delay, out float gridTime);
            _strikeAt = natural + delay;
            _objectContext.SetBeatHit(snapped ? gridTime : -1f, closeness);
            _objectContext.Battle.BeatSync.Report("카운터 공격", _pressTime, delay, 1f, closeness, snapped);
        }

        private void Strike()
        {
            Vector2 center = (Vector2)transform.position + _objectContext.ColliderOffset;
            //작업 오버레이의 판정 보기가 그린다. 에디터에서 기록을 켰을 때만 남는다
            HitShapeLog.Box(center, new Vector2(CounterPressStrikeHalfWidth * 2f, CounterPressStrikeHalfHeight * 2f), 0f, "카운터 공격");
            int power = CounterPressStrikePower;
            //정박에 누른 카운터는 위력이 오른다 (플레이어만)
            //박 맞추기가 켜져 있으면 정박에 가까운 만큼 부드럽게 오른다
            if (_objectContext.Team == Team.Player && _objectContext.Battle.BeatSync.Enabled)
                power = Mathf.RoundToInt(power * _objectContext.Battle.BeatSync.PowerMultiplier(_objectContext.BeatCloseness));
            else if (_objectContext.Team == Team.Player && _objectContext.Battle.Beat.IsOnBeat(_pressTime))
                power = Mathf.RoundToInt(power * OnBeatPowerMultiplier);

            var fighters = _objectContext.Battle.Fighters;
            for (int i = 0; i < fighters.Count; i++)
            {
                var target = fighters[i].Context;
                var targetTransform = fighters[i].Transform;
                if (target == null || targetTransform == null || target == _objectContext || target.IsDead || !_objectContext.IsHostileTo(target)) continue;
                Vector2 targetCenter = (Vector2)targetTransform.position + target.ColliderOffset;
                Vector2 half = target.HurtBoxSize * 0.5f;
                if (Mathf.Abs(targetCenter.x - center.x) > CounterPressStrikeHalfWidth + half.x) continue;
                if (Mathf.Abs(targetCenter.y - center.y) > CounterPressStrikeHalfHeight + half.y) continue;

                //결투자 카운터 자세에 닿았다: 판정 창 안이면 크래시, 아니면 튕김 (mori-kit)
                if (target.IsCountering)
                {
                    CounterRules.Clash(_objectContext, target);
                    return;
                }
                var side = _objectContext.ResolveAttackerSide(center, targetCenter);
                bool crashed = false;
                foreach (var type in new[] { AttackType.Magic, AttackType.Machine })
                {
                    target.SetIncomingAttacker(center);
                    //반격처럼 카운터로 받아낼 수 없다 (상대가 자세면 크래시). 굳히지는 않는다
                    var result = target.RequestDamage(side, new AttackHit(type, power + _objectContext.GetAttack(type), 0f, true));
                    _objectContext.NotifyAttackLanded(target, result, targetCenter);
                    if (result != DamageResult.Crashed) continue;
                    crashed = true;
                    break;
                }
                if (!crashed) continue;
                //카운터 크래시: 나도 반대쪽으로 튕겨 나간다
                //넉백 방향(mori-kit)은 상대 몸 가운데에서 내 쪽으로
                _objectContext.SetIncomingAttacker(targetCenter);
                _objectContext.RequestCrash(side == Direction.Left ? Direction.Right : Direction.Left);
                return;
            }
        }
        #endregion
    }
}
