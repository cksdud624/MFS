using InGame.Component;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle
{
    /// <summary>
    /// 큰 스킬 게이지의 결정 · 핵 (BossOverdriveQuest). 결투장에 떠 있고, 플레이어의 공격으로 정한 수만큼 때리면 부서진다.
    ///  · 공격 한 번(콤보 한 단계)에 한 대만 들어간다. 피격 판정이 없는 물건이라 플레이어의 공격 판정(HitBox 레이어)과 겹치는지를 직접 본다
    ///  · 카운터로 날아간 결투자가 부딪히면 한 번에 부서진다 (카운터 · 월 바운스와 엮인다)
    ///  · 결정은 OverdriveShardLifeTime이 지나면 사라진다(마지막 2초는 깜빡임). 핵은 큰 스킬이 끝날 때까지 남는다
    /// </summary>
    public class BossOverdriveShard : MonoBehaviour
    {
        #region Fields
        private static Sprite _whiteSprite;
        private BossOverdriveQuest _quest;
        private InGameContext _inGameContext;
        private ObjectContext _player, _boss;
        private Transform _playerTransform, _bossTransform;
        private int _hitsLeft, _hitsMax;
        private float _spawnTime, _expireTime, _flashUntil;
        private int _swing, _lastHitSwing = -1;
        private bool _done;
        private int _hitBoxMask;
        private Vector2 _position;
        private SpriteRenderer _glow, _core;
        private readonly SpriteRenderer[] _pips = new SpriteRenderer[4];
        private readonly Collider2D[] _overlaps = new Collider2D[16];
        #endregion

        #region Properties
        public bool IsCore { get; private set; }
        public Vector2 Position => _position;
        #endregion

        #region Public
        public static BossOverdriveShard Spawn(BossOverdriveQuest quest, InGameContext inGameContext, ObjectContext player, Transform playerTransform,
            ObjectContext boss, Transform bossTransform, Vector2 position, bool core)
        {
            var go = new GameObject(core ? "BossOverdriveCore" : "BossOverdriveShard");
            go.transform.SetParent(quest.transform, false);
            go.transform.position = position;
            var shard = go.AddComponent<BossOverdriveShard>();
            shard._quest = quest;
            shard._inGameContext = inGameContext;
            shard._player = player;
            shard._playerTransform = playerTransform;
            shard._boss = boss;
            shard._bossTransform = bossTransform;
            shard._position = position;
            shard.IsCore = core;
            shard._hitsMax = shard._hitsLeft = core ? OverdriveCoreHits : OverdriveShardHits;
            shard._spawnTime = Time.time;
            shard._expireTime = core ? float.MaxValue : Time.time + OverdriveShardLifeTime;
            shard._hitBoxMask = TryGetLayer(LayerHitBox, out int layer) ? 1 << layer : Physics2D.DefaultRaycastLayers;
            if (player != null) player.OnAttackStart += shard.HandleAttackStart;

            var color = core ? OverdriveCoreColor : OverdriveShardColor;
            shard._glow = shard.CreateRenderer("Glow", SortingOrderPlayer + 7);
            shard._core = shard.CreateRenderer("Core", SortingOrderPlayer + 8);
            shard._glow.color = new Color(color.r, color.g, color.b, 0.28f);
            shard._core.color = color;
            for (int i = 0; i < shard._hitsMax && i < shard._pips.Length; i++)
                shard._pips[i] = shard.CreateRenderer("Pip", SortingOrderPlayer + 8);

            BattleStageView.Ring(position, color, 0.2f, 1.6f, 0.35f, 3f);
            BattleSfx.Play(BattleSynth.SfxGate, 0.4f, 1.6f);
            return shard;
        }

        /// <summary>소리 없이 치운다 (큰 스킬이 시작되거나 끝날 때)</summary>
        public void Vanish()
        {
            _done = true;
            Destroy(gameObject);
        }
        #endregion

        #region LifeCycle
        private void OnDestroy()
        {
            if (_player != null) _player.OnAttackStart -= HandleAttackStart;
            if (_quest != null) _quest.Forget(this);
        }

        private void FixedUpdate()
        {
            if (_done) return;
            float time = Time.time;
            if (time >= _expireTime)
            {
                _done = true;
                if (_quest != null) _quest.OnShardExpired(this);
                BattleStageView.Ring(_position, OverdriveShardColor, 1f, 0.1f, 0.3f, 2f);
                Destroy(gameObject);
                return;
            }

            //카운터로 날아간 결투자가 부딪히면 한 번에 부서진다
            if (_boss != null && _bossTransform != null && _boss.IsKnockReacting)
            {
                Vector2 bossCenter = (Vector2)_bossTransform.position + _boss.ColliderOffset;
                if (Mathf.Abs(bossCenter.x - _position.x) < 1.6f && Mathf.Abs(bossCenter.y - _position.y) < 2.2f)
                {
                    Break(true);
                    return;
                }
            }

            //플레이어의 공격 판정이 닿았는지 (공격 한 번에 한 대)
            if (_player == null || _swing == _lastHitSwing) return;
            int count = Physics2D.OverlapBoxNonAlloc(_position, Vector2.one * OverdriveShardHitSize, 0f, _overlaps, _hitBoxMask);
            for (int i = 0; i < count; i++)
            {
                var other = _overlaps[i];
                if (other == null || !other.enabled) continue;
                //피격 판정(몸)은 공격이 아니다
                if (_inGameContext != null && _inGameContext.TryGetHurtBoxOwner(other, out _)) continue;
                if (!IsPlayerAttack(other)) continue;
                _lastHitSwing = _swing;
                Hit();
                return;
            }
        }

        //그림은 화면 프레임마다 (떠 있는 결정이 위아래로 일렁이고 천천히 돈다)
        private void LateUpdate()
        {
            float time = Time.time;
            float age = time - _spawnTime;
            float appear = Mathf.Clamp01(age / 0.25f);
            float bob = Mathf.Sin(time * 3f) * 0.12f;
            float size = OverdriveShardSize * (IsCore ? 1.35f : 1f) * appear;
            var center = new Vector3(_position.x, _position.y + bob, 0f);
            float pulse = 0.5f + 0.5f * Mathf.Sin(time * 6f);

            _core.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, 0f, 45f + Mathf.Sin(time * 1.5f) * 12f));
            _core.transform.localScale = new Vector3(size * 0.7f, size * 0.7f, 1f);
            _glow.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, 0f, 45f));
            _glow.transform.localScale = Vector3.one * size * (1.25f + 0.15f * pulse);

            var color = IsCore ? OverdriveCoreColor : OverdriveShardColor;
            bool flash = time < _flashUntil;
            float left = _expireTime - time;
            float alpha = left < 2f ? BattleCues.WarningBlink(left) : 1f;
            _core.color = flash ? Color.white : new Color(color.r, color.g, color.b, Mathf.Lerp(0.35f, 1f, alpha));
            _glow.color = new Color(color.r, color.g, color.b, (0.18f + 0.14f * pulse) * Mathf.Lerp(0.4f, 1f, alpha));

            //남은 타수: 결정 아래 작은 점
            for (int i = 0; i < _pips.Length; i++)
            {
                if (_pips[i] == null) continue;
                float x = center.x + (i - (_hitsMax - 1) * 0.5f) * 0.32f;
                _pips[i].transform.position = new Vector3(x, center.y - size * 0.75f - 0.2f, 0f);
                _pips[i].transform.localScale = Vector3.one * 0.16f * appear;
                _pips[i].color = i < _hitsLeft ? color : new Color(0f, 0f, 0f, 0.55f);
            }
        }
        #endregion

        #region Private
        private void HandleAttackStart() => _swing++;

        //플레이어 몸에 딸린 판정(HitBoxController) 또는 플레이어가 낸 이펙트 판정(AttackHitBox)
        private bool IsPlayerAttack(Collider2D other)
        {
            if (_playerTransform != null && other.transform.IsChildOf(_playerTransform)) return true;
            var hitBox = other.GetComponentInParent<AttackHitBox>();
            return hitBox != null && hitBox.Owner == _player;
        }

        private void Hit()
        {
            _hitsLeft--;
            _flashUntil = Time.time + 0.08f;
            var color = IsCore ? OverdriveCoreColor : OverdriveShardColor;
            BattleSfx.Play(BattleSynth.DrumKick, 0.5f, 1.8f);
            BattleStageView.Sparks(_position, color, 8, 90f, 360f, 120f, 300f, 0.35f, 2.5f, false);
            if (_hitsLeft <= 0) Break(false);
        }

        private void Break(bool byBoss)
        {
            if (_done) return;
            _done = true;
            var color = IsCore ? OverdriveCoreColor : OverdriveShardColor;
            BattleSfx.Play(BattleSynth.DrumCrash, 0.45f, 1.5f);
            BattleFeel.Feel(0.03f, 8f);
            BattleStageView.Ring(_position, color, 0.3f, byBoss ? 3f : 2.2f, 0.35f, 4f);
            BattleStageView.Rays(_position, color, 8, 0.3f, 2f, 0.3f, 3f, 20f);
            BattleStageView.Sparks(_position, color, 18, 90f, 360f, 200f, 520f, 0.55f, 3f, false);
            if (_quest != null) _quest.OnShardBroken(this);
            Destroy(gameObject);
        }

        private SpriteRenderer CreateRenderer(string name, int sortingOrder)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = GetWhiteSprite();
            renderer.sortingOrder = sortingOrder;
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
        #endregion
    }
}
