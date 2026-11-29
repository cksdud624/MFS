using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle
{
    /// <summary>
    /// 공격 범위 예고 (2026/11/28 보스 전투 패턴 명세서: 시전 예정 · 피격 예정 시점을 눈으로 알 수 있게).
    /// 맞을 자리에 옅은 사각형을 깔고, 칠 시각이 다가올수록 깜빡임이 빨라진다(BattleCues.WarningBlink). 치는 순간 하얗게 번쩍이고 사라진다.
    /// follow를 주면 lockTime까지 그 몸(바라보는 쪽 기준)을 따라가다가 그 뒤로는 그 자리에 굳는다 (방향 고정)
    /// </summary>
    public class BossAreaWarning : MonoBehaviour
    {
        #region Fields
        private static Sprite _whiteSprite;
        private ObjectContext _owner;
        private Transform _follow;
        private Vector2 _local, _size;
        private float _angle;
        private float _lockTime, _strikeTime;
        private Color _color;
        private SpriteRenderer _fill, _edge;
        #endregion

        #region Public
        /// <summary>local.x는 바라보는 쪽으로 잰 거리(앞 = +), local.y는 발에서 위로 잰 높이(사각형 가운데)</summary>
        public static BossAreaWarning Spawn(ObjectContext owner, Transform follow, Vector2 local, Vector2 size, float lockTime, float strikeTime, Color color)
        {
            var go = new GameObject("BossAreaWarning");
            var warning = go.AddComponent<BossAreaWarning>();
            warning._owner = owner;
            warning._follow = follow;
            warning._local = local;
            warning._size = size;
            warning._lockTime = lockTime;
            warning._strikeTime = strikeTime;
            warning._color = color;
            warning._fill = warning.CreateRenderer("Fill", SortingOrderObject + 880);
            warning._edge = warning.CreateRenderer("Edge", SortingOrderObject + 881);
            warning.Place();
            warning.Draw();
            return warning;
        }

        /// <summary>범위를 바꾼다 (차징 단계마다 커지는 연출)</summary>
        public void SetShape(Vector2 local, Vector2 size)
        {
            _local = local;
            _size = size;
            Place();
        }

        /// <summary>세계 좌표에 놓는다 (돌린 사각형: 8방향 베기 · 돌진). 몸을 따라가지 않는다</summary>
        public void SetPose(Vector2 center, Vector2 size, float angle)
        {
            _follow = null;
            _size = size;
            _angle = angle;
            transform.position = center;
        }

        /// <summary>세계 좌표 사각형에 고정된 예고</summary>
        public static BossAreaWarning SpawnFixed(Vector2 center, Vector2 size, float strikeTime, Color color)
        {
            var warning = Spawn(null, null, Vector2.zero, size, 0f, strikeTime, color);
            warning.transform.position = center;
            return warning;
        }
        #endregion

        #region LifeCycle
        private void LateUpdate()
        {
            if (Time.time >= _strikeTime + 0.12f)
            {
                Destroy(gameObject);
                return;
            }
            if (Time.time < _lockTime) Place();
            Draw();
        }
        #endregion

        #region Private
        private void Place()
        {
            if (_follow == null || _owner == null) return;
            float facing = _owner.Direction == Direction.Right ? 1f : -1f;
            transform.position = _follow.position + new Vector3(facing * _local.x, _local.y, 0f);
        }

        private void Draw()
        {
            float left = _strikeTime - Time.time;
            bool flash = left <= 0f;
            var center = transform.position;
            var rotation = Quaternion.Euler(0f, 0f, _angle);
            _fill.transform.SetPositionAndRotation(center, rotation);
            _fill.transform.localScale = new Vector3(_size.x, _size.y, 1f);
            _edge.transform.SetPositionAndRotation(center + rotation * new Vector3(0f, -_size.y * 0.5f + 0.06f, 0f), rotation);
            _edge.transform.localScale = new Vector3(_size.x, 0.12f, 1f);
            var color = flash ? Color.white : _color;
            float blink = flash ? 1f : BattleCues.WarningBlink(left);
            _fill.color = new Color(color.r, color.g, color.b, (flash ? 0.45f : 0.12f + 0.16f * blink));
            _edge.color = new Color(color.r, color.g, color.b, flash ? 1f : 0.45f + 0.5f * blink);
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
