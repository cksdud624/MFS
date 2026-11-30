using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle
{
    /// <summary>
    /// 회전 레이저 (2026/11/28 명세서 P2-03). 공중의 결투자 몸에서 맵 끝까지 닿는 일자 레이저.
    ///  · 예고 : 플레이어 쪽으로 정한 첫 방향에 가는 선이 깜빡이고, 돌 방향을 몸 둘레의 화살 점들이 돌며 보여준다
    ///  · 발사 : 시계 방향으로 한 바퀴, 잠깐 멈춰 반대 방향을 예고한 뒤 반시계 방향으로 한 바퀴 돈다. 한 바퀴에 한 번만 맞는다
    ///  · 카운터로 막을 수 없다. 대시(무적)로 지나가며 피한다
    /// 결투자 몸(origin)을 따라 붙는다. 끝나면 스스로 사라진다
    /// </summary>
    public class BossSweepLaser : MonoBehaviour
    {
        #region Fields
        private static Sprite _whiteSprite;
        private ObjectContext _player;
        private Transform _origin, _playerTransform;
        private Vector2 _originOffset;
        private float _startAngle, _fireTime, _sweepSeconds, _gapSeconds;
        private bool _hitThisTurn;
        private int _turn = -1;
        //지난 물리 스텝의 레이저 방향 (그 사이 쓸고 지나간 부채꼴도 맞힌다)
        private float _lastAngle;
        private bool _hasLastAngle;
        private SpriteRenderer _beam;
        private readonly SpriteRenderer[] _chevrons = new SpriteRenderer[6];
        #endregion

        #region Properties
        /// <summary>다 돌고 끝나는 시각</summary>
        public float EndTime => _fireTime + _sweepSeconds * 2f + _gapSeconds;
        #endregion

        #region Public
        public static BossSweepLaser Spawn(InGameContext inGameContext, ObjectContext owner, Transform origin, Vector2 originOffset,
            ObjectContext player, Transform playerTransform, float startAngle, float fireTime, float sweepSeconds, float gapSeconds)
        {
            var go = new GameObject("BossSweepLaser");
            var laser = go.AddComponent<BossSweepLaser>();
            laser._origin = origin;
            laser._originOffset = originOffset;
            laser._player = player;
            laser._playerTransform = playerTransform;
            laser._startAngle = startAngle;
            laser._fireTime = fireTime;
            laser._sweepSeconds = sweepSeconds;
            laser._gapSeconds = gapSeconds;
            laser._beam = laser.CreateRenderer("Beam", SortingOrderObject + 900);
            for (int i = 0; i < laser._chevrons.Length; i++) laser._chevrons[i] = laser.CreateRenderer("Arrow", SortingOrderObject + 901);
            laser.LateUpdate();
            return laser;
        }
        #endregion

        #region LifeCycle
        private void FixedUpdate()
        {
            float time = Time.time;
            int turn = GetTurn(time, out float angle, out bool firing);
            if (turn != _turn)
            {
                _turn = turn;
                _hitThisTurn = false;
                _hasLastAngle = false;
            }
            if (!firing)
            {
                _hasLastAngle = false;
                return;
            }
            float lastAngle = _hasLastAngle ? _lastAngle : angle;
            _lastAngle = angle;
            _hasLastAngle = true;
            //작업 도구 판정 보기 (2026/11/30): 에디터 · 개발용 빌드에서 켜져 있을 때만 기록한다
            if (HitShapeLog.Enabled)
            {
                Vector2 dir = new(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                HitShapeLog.Box(Origin() + dir * (BossSweepLaserLength * 0.5f), new Vector2(BossSweepLaserLength, BossSweepLaserThickness), angle, "회전 레이저");
            }
            if (_hitThisTurn || _player == null || _playerTransform == null || _player.IsDead) return;
            Vector2 from = Origin();
            Vector2 center = (Vector2)_playerTransform.position + _player.ColliderOffset;
            if (!Touches(from, lastAngle, angle, center)) return;
            if (_player.IsCountering) _player.SetCountering(false);
            var side = center.x < from.x ? Direction.Right : Direction.Left;
            _player.SetIncomingAttacker(from);
            var result = _player.RequestDamage(side, new AttackHit(AttackType.Machine, BossSweepLaserPower, 0.3f, false));
            //대시 · 무적으로 흘려보낸 스텝은 이번 바퀴를 쓰지 않는다 (아직 레이저 안에 남아 있으면 그 뒤에 맞는다)
            if (result != DamageResult.Ignored) _hitThisTurn = true;
        }

        /// <summary>
        /// 2026/11/29 : 레이저에 맞았는데 데미지가 안 들어가던 것 고침.
        ///  · 몸 가운데 한 점이 아니라 몸 상자 전체(발끝 · 머리까지)로 본다 (낮게 · 비스듬히 지나가는 레이저가 다리만 스치면 빠지던 것)
        ///  · 한 스텝 사이에 쓸고 지나간 부채꼴도 맞힌다 (멀리 있으면 한 스텝에 레이저 끝이 몸보다 크게 건너뛰어 빠지던 것)
        /// </summary>
        private bool Touches(Vector2 from, float lastAngle, float angle, Vector2 center)
        {
            var size = _player.ObjectData != null ? _player.HurtBoxSize : new Vector2(1f, 2.4f);
            float half = BossSweepLaserThickness * 0.5f;
            Vector2 direction = new(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
            float sweep = Mathf.DeltaAngle(lastAngle, angle);
            //몸 상자 위 점들 (가로 3 · 세로 5, 간격이 레이저 두께보다 좁다)
            for (int ix = 0; ix < 3; ix++)
            for (int iy = 0; iy < 5; iy++)
            {
                var point = center + new Vector2((ix / 2f - 0.5f) * size.x, (iy / 4f - 0.5f) * size.y);
                Vector2 to = point - from;
                float along = Vector2.Dot(to, direction);
                if (along >= 0f && along <= BossSweepLaserLength && Mathf.Abs(to.x * direction.y - to.y * direction.x) <= half) return true;
                //지난 스텝 방향에서 지금 방향까지 쓸고 지나간 부채꼴 안인지
                if (Mathf.Abs(sweep) < 0.001f || to.sqrMagnitude > BossSweepLaserLength * BossSweepLaserLength) continue;
                float pointAngle = Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg;
                float fromLast = Mathf.DeltaAngle(lastAngle, pointAngle);
                if (sweep > 0f ? fromLast >= 0f && fromLast <= sweep : fromLast <= 0f && fromLast >= sweep) return true;
            }
            return false;
        }

        private void LateUpdate()
        {
            float time = Time.time;
            if (time >= EndTime)
            {
                Destroy(gameObject);
                return;
            }
            GetTurn(time, out float angle, out bool firing);
            Vector2 from = Origin();
            float length = BossSweepLaserLength;
            var direction = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
            _beam.transform.SetPositionAndRotation(from + direction * length * 0.5f, Quaternion.Euler(0f, 0f, angle));
            var color = BossMapLaserColor;
            if (firing)
            {
                _beam.transform.localScale = new Vector3(length, BossSweepLaserThickness, 1f);
                _beam.color = color;
            }
            else
            {
                //예고: 가는 선이 깜빡인다
                float left = (time < _fireTime ? _fireTime : _fireTime + _sweepSeconds + _gapSeconds) - time;
                _beam.transform.localScale = new Vector3(length, 0.12f, 1f);
                _beam.color = new Color(color.r, color.g, color.b, 0.25f + 0.6f * BattleCues.WarningBlink(left));
            }

            //돌 방향: 몸 둘레를 도는 점 (시계 = 첫 바퀴, 반시계 = 둘째 바퀴)
            bool clockwise = time < _fireTime + _sweepSeconds + _gapSeconds * 0.5f;
            float spin = (clockwise ? -1f : 1f) * time * 240f;
            for (int i = 0; i < _chevrons.Length; i++)
            {
                float a = (angle + spin + i * 18f) * Mathf.Deg2Rad;
                var at = from + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 2.4f;
                _chevrons[i].transform.position = at;
                _chevrons[i].transform.localScale = Vector3.one * (0.32f - i * 0.04f);
                _chevrons[i].color = new Color(1f, 1f, 1f, 0.9f - i * 0.12f);
            }
        }
        #endregion

        #region Private
        private Vector2 Origin() => _origin != null ? (Vector2)_origin.position + _originOffset : (Vector2)transform.position;

        //지금 레이저 방향(도)과 쏘는 중인지. 0 = 예고, 1 = 시계, 2 = 멈춤(반대 예고), 3 = 반시계
        private int GetTurn(float time, out float angle, out bool firing)
        {
            float first = _fireTime + _sweepSeconds;
            float second = first + _gapSeconds;
            if (time < _fireTime)
            {
                angle = _startAngle;
                firing = false;
                return 0;
            }
            if (time < first)
            {
                angle = _startAngle - 360f * (time - _fireTime) / _sweepSeconds;
                firing = true;
                return 1;
            }
            if (time < second)
            {
                angle = _startAngle;
                firing = false;
                return 2;
            }
            angle = _startAngle + 360f * Mathf.Clamp01((time - second) / _sweepSeconds);
            firing = true;
            return 3;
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
