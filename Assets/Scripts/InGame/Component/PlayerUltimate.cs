using InGame.Battle.Feel;
using InGame.Battle.View;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component
{
    /// <summary>
    /// 플레이어 궁극기 (mori-kit). 게이지는 맞히고 · 받아내고 · 맞으면서 찬다. UltCost 이상이면 C로 쓴다.
    /// 쓰면 UltDuration 동안 그 자리에 고정되고 무적이다(연출 상태). 앞의 UltCutscene 동안은 화면이 어두워지고(조준),
    /// 그 뒤로는 하늘에서 레이저가 결투자를 늦게 따라가며 UltTickBeats 박마다 때린다. 끝난 뒤 UltAfterInvincible 동안 더 무적이다.
    /// 입력은 다른 조작처럼 InputContext로 받는다 (OnUltimate). 플레이어에게만 붙는다
    /// </summary>
    public class PlayerUltimate : MonoBehaviour
    {
        #region Fields
        private InputContext _inputContext;
        private ObjectContext _objectContext;
        //게이지와 시전 상태는 전투(BattleContext의 Ultimate)에 둔다. 화면(BattleHud, BattleStageView)이 거기서 읽는다
        private BattleContext _battle;
        private int _lastHp;
        private int _ticks;
        private float _beamX;
        //레이저를 처음 놓았는지 (컷씬이 끝나는 순간 결투자 자리에 정확히 놓고, 그 뒤로 늦게 따라간다)
        private bool _beamPlaced;
        private SpriteRenderer _beam;

        //지금 게이지 (0 ~ UltMax)와 시전 중인지
        private float Gauge => _battle.UltimateGauge;
        private bool IsCasting => _battle.IsUltimateCasting;
        #endregion

        #region Init
        public void Init(InputContext inputContext, ObjectContext objectContext)
        {
            _inputContext = inputContext;
            _objectContext = objectContext;
            _battle = objectContext.Battle;
            _lastHp = objectContext.Hp;
            _battle.SetHasUltimate(true);
            _objectContext.OnAttackLanded += OnAttackLanded;
            _objectContext.OnCounterSuccess += OnCounterSuccess;
            _objectContext.OnHpChanged += OnHpChanged;
            _inputContext.OnUltimate += HandleUltimate;
        }

        private void OnDestroy()
        {
            if (_beam != null) Destroy(_beam.gameObject);
            if (_objectContext == null) return;
            //화면이 사라진 궁극기의 게이지를 계속 보여주지 않게 비운다
            _battle.SetUltimateGauge(0f);
            _battle.SetUltimateCastTime(-1f);
            _battle.SetHasUltimate(false);
            _objectContext.OnAttackLanded -= OnAttackLanded;
            _objectContext.OnCounterSuccess -= OnCounterSuccess;
            _objectContext.OnHpChanged -= OnHpChanged;
            _inputContext.OnUltimate -= HandleUltimate;
        }
        #endregion

        #region LifeCycle
        private void Update()
        {
            if (_objectContext == null) return;
            if (IsCasting) UpdateCast();
        }
        #endregion

        #region Event Handlers
        //궁극기 버튼. 게이지가 UltCost 이상이고 시전 중이 아닐 때만 쓴다
        private void HandleUltimate()
        {
            if (IsCasting) return;
            if (Gauge < UltCost || _objectContext.IsDead || _objectContext.IsInEvent) return;
            StartCast();
        }

        private void OnAttackLanded(ObjectContext target, DamageResult result, Vector2 hitPoint)
        {
            if (IsCasting) return;
            if (result == DamageResult.Hit)
                Add(_objectContext.ActionType == ActionType.CounterAttack ? UltGainCounterAttack : UltGainHit);
            else if (result == DamageResult.Crashed)
                Add(UltGainCrash);
        }

        private void OnCounterSuccess()
        {
            Add(UltGainCounter + (_objectContext.IsNearCounter ? UltGainNear : 0f));
        }

        private void OnHpChanged(int hp, int maxHp)
        {
            if (hp < _lastHp && !IsCasting) Add(UltGainHurt);
            _lastHp = hp;
        }
        #endregion

        #region Private
        private void Add(float amount) => _battle.SetUltimateGauge(Gauge + amount);

        private void StartCast()
        {
            _battle.SetUltimateGauge(Gauge - Mathf.Min(UltCost, UltMax));
            _battle.SetUltimateCastTime(Time.time);
            _ticks = 0;
            _beamX = transform.position.x;
            _beamPlaced = false;
            //연출 상태로 고정 · 무적. 공중이면 공중에 멈춘다
            _objectContext.SetInEvent(true);
            _objectContext.SetInvincible(true);
            _objectContext.BeginScriptedMotion(0f);
            _objectContext.SetScriptedVelocity(Vector2.zero);
            _objectContext.Battle.PlaySound(BattleSynth.SfxGate, 0.8f, 0.7f);
            _objectContext.Battle.PlaySound(BattleSynth.DrumCrash, 0.6f, 0.6f);
            Debug.Log("[궁극기] 시작");
        }

        private void UpdateCast()
        {
            float elapsed = Time.time - _battle.UltimateCastTime;
            if (elapsed >= UltDuration)
            {
                EndCast();
                return;
            }
            if (elapsed < UltCutscene) return;

            //레이저: 결투자를 늦게 따라간다
            var target = FindTarget();
            //2026/11/29 : 처음에는 결투자 자리에 정확히 시작한다 (플레이어 자리에서 끌려가며 시작하지 않는다)
            if (target != null && !_beamPlaced)
            {
                _beamX = target.position.x;
                _beamPlaced = true;
            }
            else if (target != null)
                _beamX = Mathf.Lerp(_beamX, target.position.x, 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.02f, UltFollow)));
            DrawBeam(elapsed);

            int tick = Mathf.FloorToInt((elapsed - UltCutscene) / (UltTickBeats * BeatSeconds));
            if (tick < _ticks) return;
            _ticks = tick + 1;
            Strike();
        }

        //레이저 한 번: 반폭 안에 몸이 걸친 적을 모두 때린다
        private void Strike()
        {
            _objectContext.Battle.PlaySound(BattleSynth.DrumKick, 0.9f, 0.7f);
            _objectContext.Battle.PlaySound(BattleSynth.DrumCrash, 0.4f, 0.75f);
            _objectContext.Battle.RequestFeel(0.04f, 12f);
            var fighters = _battle.Fighters;
            for (int i = 0; i < fighters.Count; i++)
            {
                var target = fighters[i].Context;
                var targetTransform = fighters[i].Transform;
                if (target == null || targetTransform == null || target.IsDead || !_objectContext.IsHostileTo(target)) continue;
                float halfBody = target.ObjectData.ColliderSize.x * 0.5f;
                if (Mathf.Abs(targetTransform.position.x - _beamX) > UltHalfWidth + halfBody) continue;
                Vector2 point = new(_beamX, targetTransform.position.y + target.ColliderOffset.y);
                if (target.IsCountering) target.SetCountering(false);
                var side = _objectContext.ResolveAttackerSide(point + Vector2.up, point);
                target.SetIncomingAttacker(point);
                var result = target.RequestDamage(side, new AttackHit(AttackType.Machine, UltPower, 0f, false));
                _objectContext.NotifyAttackLanded(target, result, point);
            }
        }

        private void EndCast()
        {
            _battle.SetUltimateCastTime(-1f);
            if (_beam != null) _beam.enabled = false;
            _objectContext.EndScriptedMotion();
            _objectContext.SetInEvent(false);
            _objectContext.Battle.PlaySound(BattleSynth.SfxFinish, 0.6f, 0.8f);
            Invoke(nameof(EndInvincible), UltAfterInvincible);
            Debug.Log("[궁극기] 끝");
        }

        private void EndInvincible()
        {
            if (!IsCasting && _objectContext != null) _objectContext.SetInvincible(false);
        }

        //가장 가까운(가로) 살아 있는 적의 몸. 없으면 null
        private Transform FindTarget()
        {
            Transform best = null;
            float bestDistance = float.MaxValue;
            var fighters = _battle.Fighters;
            for (int i = 0; i < fighters.Count; i++)
            {
                var target = fighters[i].Context;
                var targetTransform = fighters[i].Transform;
                if (target == null || targetTransform == null || target.IsDead || !_objectContext.IsHostileTo(target)) continue;
                float distance = Mathf.Abs(targetTransform.position.x - transform.position.x);
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                best = targetTransform;
            }
            return best;
        }

        private void DrawBeam(float elapsed)
        {
            if (_beam == null)
            {
                var go = new GameObject("UltBeam");
                _beam = go.AddComponent<SpriteRenderer>();
                _beam.sprite = BattleSprite.White;
                _beam.sortingOrder = SortingOrderPlayer + 20;
            }
            _beam.enabled = true;
            float beat = (elapsed - UltCutscene) / (UltTickBeats * BeatSeconds);
            float pulse = 1f - (beat - Mathf.Floor(beat));
            var camera = Camera.main;
            float height = camera != null && camera.orthographic ? camera.orthographicSize * 2.4f : 40f;
            float centerY = camera != null ? camera.transform.position.y : transform.position.y;
            _beam.transform.position = new Vector3(_beamX, centerY, 0f);
            _beam.transform.localScale = new Vector3(UltHalfWidth * 2f * (0.7f + 0.5f * pulse), height, 1f);
            _beam.color = new Color(UltBeamColor.r, UltBeamColor.g, UltBeamColor.b, UltBeamColor.a * (0.5f + 0.5f * pulse));
        }
        #endregion
    }
}
