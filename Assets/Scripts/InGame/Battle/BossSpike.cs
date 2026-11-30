using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle
{
    /// <summary>
    /// 찌르는 데미지 기둥 (mori-kit 보스 1장 폭격 · 데미지 기둥). 바닥에서 위로, 또는 천장에서 아래로 찌른다.
    ///  · 찌르기 전까지 기둥 자리에 옅은 예고를 그린다
    ///  · 찌를 때 SpikeOutTime에 걸쳐 끝까지 뻗고 SpikeActiveTime 동안 유지하다가 SpikeInTime에 걸쳐 들어간다
    ///  · 카운터 자세로 막을 수 없다 (닿으면 자세가 풀리고 맞는다). 대시 무적은 그대로 피한다. 한 대상은 한 번만 맞는다
    /// </summary>
    public class BossSpike : MonoBehaviour
    {
        #region Fields
        private static Sprite _whiteSprite;
        private InGameContext _inGameContext;
        private ObjectContext _owner;
        private float _x, _halfWidth, _baseY, _length;
        private bool _up;
        private float _strikeTime;
        private bool _hit, _struck;
        //이 기둥의 공격력 (Spawn에서 정하지 않으면 BossSpikePower)
        private int _power = BossSpikePower;
        private SpriteRenderer _renderer;
        //바닥(천장) 예고 띠: 찌르기 전까지 기둥 자리 표면에서 깜빡인다
        private SpriteRenderer _warning;
        private readonly Collider2D[] _overlaps = new Collider2D[8];
        #endregion

        #region Public
        /// <summary>기둥을 세운다. up이면 baseY(바닥)에서 위로, 아니면 baseY(천장)에서 아래로 length만큼. strikeTime(Time.time)에 찌른다. power가 0 이하면 BossSpikePower</summary>
        public static BossSpike Spawn(InGameContext inGameContext, ObjectContext owner, float x, float halfWidth, float baseY, float length, bool up, float strikeTime, int power = 0)
        {
            var go = new GameObject("BossSpike");
            var spike = go.AddComponent<BossSpike>();
            spike._inGameContext = inGameContext;
            spike._owner = owner;
            spike._x = x;
            spike._halfWidth = halfWidth;
            spike._baseY = baseY;
            spike._length = Mathf.Max(0.3f, length);
            spike._up = up;
            spike._strikeTime = strikeTime;
            if (power > 0) spike._power = power;
            spike._renderer = go.AddComponent<SpriteRenderer>();
            spike._renderer.sprite = GetWhiteSprite();
            spike._renderer.sortingOrder = SortingOrderPlayer + 5;
            var warning = new GameObject("Warning");
            spike._warning = warning.AddComponent<SpriteRenderer>();
            spike._warning.sprite = GetWhiteSprite();
            spike._warning.sortingOrder = SortingOrderPlayer + 6;
            spike.Draw(0f);
            return spike;
        }
        #endregion

        #region LifeCycle
        private void FixedUpdate()
        {
            float time = Time.time;
            float extend = GetExtend(time);
            if (time > _strikeTime + SpikeOutTime + SpikeActiveTime + SpikeInTime || _owner == null)
            {
                Destroy(gameObject);
                return;
            }
            if (time < _strikeTime) return;
            if (!_struck)
            {
                _struck = true;
                BattleSfx.Play(BattleSynth.DrumKick, 0.7f, 0.9f);
                BattleSfx.Play(BattleSynth.DrumCrash, 0.25f, 1.3f);
            }
            if (_hit || time > _strikeTime + SpikeOutTime + SpikeActiveTime || extend < 0.05f) return;

            float length = _length * extend;
            Vector2 center = new(_x, _up ? _baseY + length * 0.5f : _baseY - length * 0.5f);
            //작업 도구 판정 보기 (2026/11/30): 에디터 · 개발용 빌드에서 켜져 있을 때만 기록한다
            HitShapeLog.Box(center, new Vector2(_halfWidth * 2f, length), 0f, "낙뢰 · 가시");
            int count = Physics2D.OverlapBoxNonAlloc(center, new Vector2(_halfWidth * 2f, length), 0f, _overlaps);
            for (int i = 0; i < count; i++)
            {
                var other = _overlaps[i];
                if (other == null || _inGameContext == null || !_inGameContext.TryGetHurtBoxOwner(other, out var target)) continue;
                if (target == _owner || !_owner.IsHostileTo(target)) continue;
                //카운터로 막을 수 없다: 자세를 풀고 맞힌다
                if (target.IsCountering) target.SetCountering(false);
                var attackerSide = _owner.ResolveAttackerSide(center, other.bounds.center);
                target.SetIncomingAttacker(center);
                var result = target.RequestDamage(attackerSide, new AttackHit(AttackType.Machine, _power, BossSpikeStagger, false));
                //2026/11/29 : 대시 · 무적으로 흘려보낸 스텝은 맞힌 것으로 치지 않는다 (기둥이 남아 있는 동안 무적이 풀리면 그때 맞는다)
                if (result == DamageResult.Ignored) continue;
                _hit = true;
                _owner.NotifyAttackLanded(target, result, other.bounds.center);
                if (result == DamageResult.Hit) BattleCues.Show(other.bounds.center + Vector3.up * 1.5f, "옆으로!", CueTipColor);
                return;
            }
        }
        #endregion

        //예고 띠는 따로 둔 오브젝트라 같이 치운다
        private void OnDestroy()
        {
            if (_warning != null) Destroy(_warning.gameObject);
        }

        //그림은 화면 프레임마다 그린다 (물리 스텝에만 그리면 초당 50번으로 뚝뚝 끊겨 보인다)
        private void LateUpdate() => Draw(GetExtend(Time.time));

        #region Private
        //지금 얼마나 뻗었는지 (0 ~ 1)
        private float GetExtend(float time)
        {
            if (time < _strikeTime) return 0f;
            if (time < _strikeTime + SpikeOutTime) return (time - _strikeTime) / SpikeOutTime;
            float hold = _strikeTime + SpikeOutTime + SpikeActiveTime;
            if (time <= hold) return 1f;
            return Mathf.Max(0f, 1f - (time - hold) / SpikeInTime);
        }

        //예고(옅은 전체 기둥)와 뻗은 만큼의 기둥을 그린다
        private void Draw(float extend)
        {
            //예고 띠: 찌르기 전까지 표면(바닥 위 · 천장 아래)에 기둥 폭으로 깜빡인다
            if (_warning != null)
            {
                float left = _strikeTime - Time.time;
                _warning.enabled = left > 0f;
                if (left > 0f)
                {
                    _warning.transform.position = new Vector3(_x, _up ? _baseY + BossFloorWarningStripHeight * 0.5f : _baseY - BossFloorWarningStripHeight * 0.5f, 0f);
                    _warning.transform.localScale = new Vector3(_halfWidth * 2f, BossFloorWarningStripHeight, 1f);
                    var color = BossFloorWarningColor;
                    color.a *= BattleCues.WarningBlink(left);
                    _warning.color = color;
                }
            }
            float shown = extend > 0f ? _length * extend : _length;
            transform.position = new Vector3(_x, _up ? _baseY + shown * 0.5f : _baseY - shown * 0.5f, 0f);
            transform.localScale = new Vector3(extend > 0f ? _halfWidth * 2f : _halfWidth * 0.6f, shown, 1f);
            _renderer.color = extend > 0f ? BossSpikeColor : BossSpikeWarningColor;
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
