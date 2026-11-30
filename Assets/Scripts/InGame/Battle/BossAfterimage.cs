using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle
{
    /// <summary>
    /// 잔상 참격 (명세서 P2-01). 2페이즈부터 차징 베기 · 4회 연속 베기 · 슬라이드 뒤 베기의 마지막 베기 자리에 결투자의 잔상이 남고,
    /// 다음 강박(마디 첫 박, 적어도 AfterimageMinLeadBeats 뒤)에 그 베기 방향(8방향)으로 큰 참격을 날린다.
    ///  · 쏘기 전까지 참격이 지나갈 길에 잔상들이 줄지어 깜빡인다 (2026/11/28 추가추가: 참격의 경로를 잔상으로 표시)
    ///  · 보스 패턴과 생명주기가 따로다: 결투자는 잔상을 기다리지 않고 다음 패턴으로 넘어가고, 잔상은 그동안에도 혼자 쏜다
    ///  · 참격은 카운터로 막을 수 없다 (비켜서거나 대시로 지나간다). 결투장 끝까지 날아가며 한 번만 맞는다
    /// </summary>
    public class BossAfterimage : MonoBehaviour
    {
        #region Fields
        private static Sprite _whiteSprite;
        private InGameContext _inGameContext;
        private ObjectContext _owner;
        private SpriteRenderer _ghost, _slash;
        private SpriteRenderer[] _trail = new SpriteRenderer[0];
        private Vector2 _origin, _direction;
        private float _angle, _length, _fireTime;
        private bool _fired, _hit;
        private readonly Collider2D[] _overlaps = new Collider2D[8];
        #endregion

        #region Public
        /// <summary>angle = 마지막 베기 방향(도, 0 = 오른쪽)</summary>
        public static BossAfterimage Spawn(InGameContext inGameContext, ObjectContext owner, Transform boss, float angle, Rect arena)
        {
            var go = new GameObject("BossAfterimage");
            go.transform.position = boss.position;
            var afterimage = go.AddComponent<BossAfterimage>();
            afterimage._inGameContext = inGameContext;
            afterimage._owner = owner;
            afterimage._angle = angle;
            afterimage._direction = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
            afterimage._origin = (Vector2)boss.position + (owner != null ? owner.ColliderOffset : Vector2.up);
            afterimage._length = PathLength(afterimage._origin, afterimage._direction, arena);
            double beat = System.Math.Ceiling((BattleBeat.Now + AfterimageMinLeadBeats) / 4.0 - 1e-6) * 4.0;
            afterimage._fireTime = BattleBeat.TimeOf(beat);

            //결투자 그림을 베낀 잔상 (그 자리) + 지나갈 길에 줄지은 잔상들
            var source = FindBodyRenderer(boss);
            if (source != null)
            {
                afterimage._ghost = CopyBody(go.transform, source, source.transform.position, source.sortingOrder - 1);
                int count = Mathf.Clamp(Mathf.FloorToInt(afterimage._length / AfterimageTrailSpacing), 0, 12);
                afterimage._trail = new SpriteRenderer[count];
                for (int i = 0; i < count; i++)
                {
                    var at = source.transform.position + (Vector3)(afterimage._direction * AfterimageTrailSpacing * (i + 1));
                    afterimage._trail[i] = CopyBody(go.transform, source, at, source.sortingOrder - 2);
                }
            }

            //참격 그림 (쏘기 전에는 숨김)
            var slashGo = new GameObject("Slash");
            slashGo.transform.SetParent(go.transform, false);
            afterimage._slash = slashGo.AddComponent<SpriteRenderer>();
            afterimage._slash.sprite = GetWhiteSprite();
            afterimage._slash.sortingOrder = SortingOrderObject + 902;
            afterimage._slash.enabled = false;
            return afterimage;
        }
        #endregion

        #region LifeCycle
        private void FixedUpdate()
        {
            if (!_fired || _hit || _inGameContext == null || _owner == null) return;
            float travelled = (Time.time - _fireTime) * AfterimageSlashSpeed;
            if (travelled > _length) return;
            var center = _origin + _direction * travelled;
            //작업 도구 판정 보기 (2026/11/30): 에디터 · 개발용 빌드에서 켜져 있을 때만 기록한다
            HitShapeLog.Box(center, new Vector2(AfterimageSlashThickness, AfterimageSlashLength), _angle, "잔상 참격");
            int count = Physics2D.OverlapBoxNonAlloc(center, new Vector2(AfterimageSlashThickness, AfterimageSlashLength), _angle, _overlaps);
            for (int i = 0; i < count; i++)
            {
                var other = _overlaps[i];
                if (other == null || !_inGameContext.TryGetHurtBoxOwner(other, out var target)) continue;
                if (target == _owner || target.IsDead || !_owner.IsHostileTo(target)) continue;
                _hit = true;
                if (target.IsCountering) target.SetCountering(false);
                var side = target.ResolveAttackerSide(center, other.bounds.center);
                target.SetIncomingAttacker(center);
                target.RequestDamage(side, new AttackHit(AttackType.Machine, AfterimageSlashPower, 0.4f, false));
                return;
            }
        }

        private void LateUpdate()
        {
            float time = Time.time;
            if (!_fired && time >= _fireTime)
            {
                _fired = true;
                _slash.enabled = true;
                BattleSfx.Play(BattleSynth.SfxHook, 0.8f, 1.3f);
                BattleStageView.Ring(_origin, AfterimageColor, 0.3f, 3f, 0.25f, 4f);
            }
            float flight = _length / AfterimageSlashSpeed;
            if (_fired && time >= _fireTime + flight + 0.2f)
            {
                Destroy(gameObject);
                return;
            }

            //잔상들: 쏘기 전에는 깜빡이고, 쏜 뒤에는 참격이 지나가며 하나씩 사라진다
            float blink = _fired ? 1f : Mathf.Lerp(0.45f, 1f, BattleCues.WarningBlink(_fireTime - time));
            float travelled = _fired ? (time - _fireTime) * AfterimageSlashSpeed : -1f;
            SetAlpha(_ghost, _fired ? Mathf.Clamp01(1f - (time - _fireTime) / 0.4f) * AfterimageColor.a : AfterimageColor.a * blink);
            for (int i = 0; i < _trail.Length; i++)
            {
                float at = AfterimageTrailSpacing * (i + 1);
                float fade = 1f - i / (float)Mathf.Max(1, _trail.Length) * 0.6f;
                float alpha = _fired ? (travelled < at ? AfterimageColor.a * 0.6f * fade : 0f) : AfterimageColor.a * 0.6f * fade * blink;
                SetAlpha(_trail[i], alpha);
            }

            if (_fired && travelled <= _length)
            {
                var center = _origin + _direction * travelled;
                _slash.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, 0f, _angle));
                _slash.transform.localScale = new Vector3(AfterimageSlashThickness, AfterimageSlashLength, 1f);
                _slash.color = new Color(AfterimageColor.r, AfterimageColor.g, AfterimageColor.b, 0.9f);
            }
            else if (_fired) _slash.enabled = false;
        }
        #endregion

        #region Private
        //결투장 끝까지 거리 (그 방향으로)
        private static float PathLength(Vector2 origin, Vector2 direction, Rect arena)
        {
            if (arena.width <= 1f) return 30f;
            float best = 80f;
            if (direction.x > 0.01f) best = Mathf.Min(best, (arena.xMax - origin.x) / direction.x);
            if (direction.x < -0.01f) best = Mathf.Min(best, (arena.xMin - origin.x) / direction.x);
            if (direction.y > 0.01f) best = Mathf.Min(best, (arena.yMax - origin.y) / direction.y);
            if (direction.y < -0.01f) best = Mathf.Min(best, (arena.yMin - origin.y) / direction.y);
            return Mathf.Max(2f, best);
        }

        private static void SetAlpha(SpriteRenderer renderer, float alpha)
        {
            if (renderer == null) return;
            renderer.color = new Color(AfterimageColor.r, AfterimageColor.g, AfterimageColor.b, alpha);
        }

        private static SpriteRenderer CopyBody(Transform parent, SpriteRenderer source, Vector3 position, int sortingOrder)
        {
            var go = new GameObject("Ghost");
            go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(position, source.transform.rotation);
            go.transform.localScale = source.transform.lossyScale;
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = source.sprite;
            renderer.flipX = source.flipX;
            renderer.flipY = source.flipY;
            renderer.sortingLayerID = source.sortingLayerID;
            renderer.sortingOrder = sortingOrder;
            renderer.color = AfterimageColor;
            return renderer;
        }

        //몸 그림 (가장 큰 그림을 몸으로 본다)
        private static SpriteRenderer FindBodyRenderer(Transform boss)
        {
            SpriteRenderer best = null;
            float bestArea = 0f;
            foreach (var renderer in boss.GetComponentsInChildren<SpriteRenderer>())
            {
                if (renderer.sprite == null || !renderer.enabled) continue;
                var size = renderer.bounds.size;
                float area = size.x * size.y;
                if (area <= bestArea) continue;
                bestArea = area;
                best = renderer;
            }
            return best;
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
