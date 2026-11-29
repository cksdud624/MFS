using InGame.Battle;
using InGame.Context;
using UnityEngine;
using UnityEngine.InputSystem;
using static Common.GameDefine;

namespace InGame.Component
{
    /// <summary>
    /// 플레이어 궁극기 (mori-kit). 게이지는 맞히고 · 받아내고 · 맞으면서 찬다. UltCost 이상이면 C로 쓴다.
    /// 쓰면 UltDuration 동안 그 자리에 고정되고 무적이다(연출 상태). 앞의 UltCutscene 동안은 화면이 어두워지고(조준),
    /// 그 뒤로는 하늘에서 레이저가 결투자를 늦게 따라가며 UltTickBeats 박마다 때린다. 끝난 뒤 UltAfterInvincible 동안 더 무적이다.
    /// 키는 입력 설정(PlayerInputAction)에 아직 칸이 없어서 키보드를 바로 읽는다 — 입력 설정에 Ult를 만들면 그쪽으로 옮긴다
    /// </summary>
    public class PlayerUltimate : MonoBehaviour
    {
        #region Fields
        private ObjectContext _objectContext;
        private int _lastHp;
        private float _castTime = -1f;
        private int _ticks;
        private float _beamX;
        //레이저를 처음 놓았는지 (컷씬이 끝나는 순간 결투자 자리에 정확히 놓고, 그 뒤로 늦게 따라간다)
        private bool _beamPlaced;
        private SpriteRenderer _beam;
        private static Sprite _whiteSprite;

        //지금 게이지 (0 ~ UltMax)
        public float Gauge { get; private set; }
        //시전 중인지 · 컷씬 중인지
        public bool IsCasting => _castTime >= 0f;
        public bool IsCutscene => IsCasting && Time.time - _castTime < UltCutscene;
        public static PlayerUltimate Current { get; private set; }
        #endregion

        #region Init
        public void Init(ObjectContext objectContext)
        {
            _objectContext = objectContext;
            _lastHp = objectContext.Hp;
            Current = this;
            _objectContext.OnAttackLanded += OnAttackLanded;
            _objectContext.OnCounterSuccess += OnCounterSuccess;
            _objectContext.OnHpChanged += OnHpChanged;
            BattleHud.Ensure();
        }

        private void OnDestroy()
        {
            if (Current == this) Current = null;
            if (_beam != null) Destroy(_beam.gameObject);
            if (_objectContext == null) return;
            _objectContext.OnAttackLanded -= OnAttackLanded;
            _objectContext.OnCounterSuccess -= OnCounterSuccess;
            _objectContext.OnHpChanged -= OnHpChanged;
        }
        #endregion

        #region LifeCycle
        private void Update()
        {
            if (_objectContext == null) return;
            if (IsCasting)
            {
                UpdateCast();
                return;
            }
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.cKey.wasPressedThisFrame) return;
            if (Gauge < UltCost || _objectContext.IsDead || _objectContext.IsInEvent) return;
            StartCast();
        }
        #endregion

        #region Event Handlers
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
        private void Add(float amount) => Gauge = Mathf.Clamp(Gauge + amount, 0f, UltMax);

        private void StartCast()
        {
            Gauge -= Mathf.Min(UltCost, UltMax);
            _castTime = Time.time;
            _ticks = 0;
            _beamX = transform.position.x;
            _beamPlaced = false;
            //연출 상태로 고정 · 무적. 공중이면 공중에 멈춘다
            _objectContext.SetInEvent(true);
            _objectContext.SetInvincible(true);
            _objectContext.BeginScriptedMotion(0f);
            _objectContext.SetScriptedVelocity(Vector2.zero);
            BattleSfx.Play(BattleSynth.SfxGate, 0.8f, 0.7f);
            BattleSfx.Play(BattleSynth.DrumCrash, 0.6f, 0.6f);
            Debug.Log("[궁극기] 시작");
        }

        private void UpdateCast()
        {
            float elapsed = Time.time - _castTime;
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
                _beamX = target.transform.position.x;
                _beamPlaced = true;
            }
            else if (target != null)
                _beamX = Mathf.Lerp(_beamX, target.transform.position.x, 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.02f, UltFollow)));
            DrawBeam(elapsed);

            int tick = Mathf.FloorToInt((elapsed - UltCutscene) / (UltTickBeats * BattleBeat.BeatSeconds));
            if (tick < _ticks) return;
            _ticks = tick + 1;
            Strike();
        }

        //레이저 한 번: 반폭 안에 몸이 걸친 적을 모두 때린다
        private void Strike()
        {
            BattleSfx.Play(BattleSynth.DrumKick, 0.9f, 0.7f);
            BattleSfx.Play(BattleSynth.DrumCrash, 0.4f, 0.75f);
            BattleFeel.Feel(0.04f, 12f);
            foreach (var bridge in KitFxBridge.All)
            {
                var target = bridge != null ? bridge.Context : null;
                if (target == null || target.IsDead || !_objectContext.IsHostileTo(target)) continue;
                float halfBody = target.ObjectData.ColliderSize.x * 0.5f;
                if (Mathf.Abs(bridge.transform.position.x - _beamX) > UltHalfWidth + halfBody) continue;
                Vector2 point = new(_beamX, bridge.transform.position.y + target.ColliderOffset.y);
                if (target.IsCountering) target.SetCountering(false);
                var side = _objectContext.ResolveAttackerSide(point + Vector2.up, point);
                target.SetIncomingAttacker(point);
                var result = target.RequestDamage(side, new AttackHit(AttackType.Machine, UltPower, 0f, false));
                _objectContext.NotifyAttackLanded(target, result, point);
            }
        }

        private void EndCast()
        {
            _castTime = -1f;
            if (_beam != null) _beam.enabled = false;
            _objectContext.EndScriptedMotion();
            _objectContext.SetInEvent(false);
            BattleSfx.Play(BattleSynth.SfxFinish, 0.6f, 0.8f);
            Invoke(nameof(EndInvincible), UltAfterInvincible);
            Debug.Log("[궁극기] 끝");
        }

        private void EndInvincible()
        {
            if (!IsCasting && _objectContext != null) _objectContext.SetInvincible(false);
        }

        private KitFxBridge FindTarget()
        {
            KitFxBridge best = null;
            float bestDistance = float.MaxValue;
            foreach (var bridge in KitFxBridge.All)
            {
                if (bridge == null || bridge.Context == null || bridge.Context.IsDead || !_objectContext.IsHostileTo(bridge.Context)) continue;
                float distance = Mathf.Abs(bridge.transform.position.x - transform.position.x);
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                best = bridge;
            }
            return best;
        }

        private void DrawBeam(float elapsed)
        {
            if (_beam == null)
            {
                var go = new GameObject("UltBeam");
                _beam = go.AddComponent<SpriteRenderer>();
                _beam.sprite = GetWhiteSprite();
                _beam.sortingOrder = SortingOrderPlayer + 20;
            }
            _beam.enabled = true;
            float beat = (elapsed - UltCutscene) / (UltTickBeats * BattleBeat.BeatSeconds);
            float pulse = 1f - (beat - Mathf.Floor(beat));
            var camera = Camera.main;
            float height = camera != null && camera.orthographic ? camera.orthographicSize * 2.4f : 40f;
            float centerY = camera != null ? camera.transform.position.y : transform.position.y;
            _beam.transform.position = new Vector3(_beamX, centerY, 0f);
            _beam.transform.localScale = new Vector3(UltHalfWidth * 2f * (0.7f + 0.5f * pulse), height, 1f);
            _beam.color = new Color(UltBeamColor.r, UltBeamColor.g, UltBeamColor.b, UltBeamColor.a * (0.5f + 0.5f * pulse));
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
