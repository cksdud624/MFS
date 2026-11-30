using System.Collections.Generic;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle
{
    /// <summary>
    /// 움직이는 지형 덩어리 (mori-kit 보스 1장 대지 올리기 · 팅겨내기 · 좁히기). 단단한 발판이라 위에 서고 부딪힌다.
    ///  · 바닥 덩어리: 바닥(floorY) 아래에 숨어 있다가 솟아(riseEnd까지) 유지(holdEnd까지)하고 다시 들어간다(lowerEnd까지)
    ///  · 천장 덩어리: 천장(ceilingY)에서 내려와 유지하고 다시 올라간다
    ///  · 다 솟은 순간 위에 선 몸을 위로 튕겨 올리고(launchSpeed), 솟는 동안 그 위 공중에 있는 몸은 아래로 끌어당긴다(pull)
    /// 움직이지 않는 맵처럼 Map 태그를 단다. 움직임은 Kinematic Rigidbody로 해서 위에 선 몸을 같이 밀어 올린다
    /// </summary>
    public class BossTerrainBlock : MonoBehaviour
    {
        #region Fields
        private static Sprite _whiteSprite;
        private Rigidbody2D _body;
        private SpriteRenderer _renderer;
        private float _x0, _x1, _anchorY, _height;
        private bool _fromCeiling;
        private float _spawnTime, _riseEnd, _holdEnd, _lowerEnd;
        private float _launchSpeed;
        private bool _pull, _launched;
        //그림 색 (솟는 중 · 다 솟음). 피아노 건반처럼 덩어리마다 바꿀 수 있다
        private Color _risingColor = BossTerrainRisingColor, _color = BossTerrainColor;
        private readonly Collider2D[] _overlaps = new Collider2D[16];
        //솟기 전 예고 (WithWarning): 이 시각까지 바닥(천장) 표면에 깜빡이는 띠와 솟을 자리의 옅은 그림자를 그린다
        private float _warnUntil = -1f;
        private SpriteRenderer _warningStrip, _warningGhost;
        private readonly HashSet<Rigidbody2D> _bodies = new();
        //바운드: 몸마다 마지막으로 튕긴 시각 (같은 몸을 연달아 튕기지 않게)
        private readonly Dictionary<Rigidbody2D, float> _lastBounce = new();
        //지금 결투장에 있는 덩어리들. 다른 패턴이 바뀐 바닥 · 천장 높이를 물을 때 쓴다
        private static readonly List<BossTerrainBlock> Active = new();
        #endregion

        #region Public
        /// <summary>바닥 덩어리. x0 ~ x1 폭으로 floorY에서 height만큼 솟는다</summary>
        public static BossTerrainBlock SpawnFloor(float x0, float x1, float floorY, float height, float riseEnd, float holdEnd, float lowerEnd, float launchSpeed, bool pull)
            => Spawn(x0, x1, floorY, height, false, riseEnd, holdEnd, lowerEnd, launchSpeed, pull);

        /// <summary>천장 덩어리. ceilingY에서 drop만큼 내려온다</summary>
        public static BossTerrainBlock SpawnCeiling(float x0, float x1, float ceilingY, float drop, float riseEnd, float holdEnd, float lowerEnd)
            => Spawn(x0, x1, ceilingY, drop, true, riseEnd, holdEnd, lowerEnd, 0f, false);

        /// <summary>
        /// 솟기 시작하는 시각(riseStart)까지 예고를 띄운다: 바닥(천장) 표면에 깜빡이는 띠 + 다 솟을 자리의 옅은 그림자. 그때까지 덩어리는 숨어 있다.
        /// 솟는 끝 시각(riseEnd 등)은 부른 쪽이 riseStart 뒤로 잡는다
        /// </summary>
        public BossTerrainBlock WithWarning(float riseStart)
        {
            if (riseStart <= Time.time) return this;
            _warnUntil = riseStart;
            _spawnTime = riseStart;
            _warningGhost = CreateWarningRenderer("Warning Ghost", SortingOrderObject + 898);
            _warningStrip = CreateWarningRenderer("Warning Strip", SortingOrderObject + 899);
            return this;
        }

        /// <summary>그림 색을 바꾼다</summary>
        public BossTerrainBlock WithColor(Color rising, Color color)
        {
            _risingColor = rising;
            _color = color;
            return this;
        }

        /// <summary>
        /// 유지 끝 시각을 뒤로 늘린다 (2026/11/30, 압축 패턴의 고화질 그림이 길게 지나가 사이클이 밀릴 때 좁힌 맵이 먼저 풀리지 않게).
        /// 이미 내려가는 중이거나 더 짧게 줄이는 값이면 아무것도 하지 않는다. 늘렸으면 true
        /// </summary>
        public bool ExtendHold(float holdEnd)
        {
            if (Time.time > _holdEnd || holdEnd <= _holdEnd) return false;
            float lowerTime = _lowerEnd - _holdEnd;
            _holdEnd = holdEnd;
            _lowerEnd = holdEnd + lowerTime;
            return true;
        }

        /// <summary>
        /// 그 x에서 지금 밟을 바닥 높이: 원래 바닥(baseFloorY)과 그 위로 솟아 있는 바닥 덩어리(좁히기 · 대지 올리기)의 윗면 중 높은 쪽.
        /// 맵이 바뀐 동안 다른 패턴(피아노 · 기둥 · 쓸기 등)이 바뀐 크기에 맞춰 나오게 한다
        /// </summary>
        public static float GetFloorTop(float x, float baseFloorY)
        {
            float floor = baseFloorY;
            foreach (var block in Active)
                if (block != null && block.TryGetTop(x, out float top) && top > floor) floor = top;
            return floor;
        }

        /// <summary>그 x에서 지금 천장 높이: 원래 천장(baseCeilingY)과 내려와 있는 천장 덩어리의 아랫면 중 낮은 쪽</summary>
        public static float GetCeilingBottom(float x, float baseCeilingY)
        {
            float ceiling = baseCeilingY;
            foreach (var block in Active)
            {
                if (block == null || !block._fromCeiling || x < block._x0 || x > block._x1) continue;
                float bottom = block._anchorY - block._height * block.GetAmount(Time.time);
                if (bottom < ceiling) ceiling = bottom;
            }
            return ceiling;
        }

        /// <summary>지금 그 x에서 이 덩어리의 윗면 높이 (솟아 있지 않거나 범위 밖이면 false)</summary>
        public bool TryGetTop(float x, out float top)
        {
            top = 0f;
            if (_fromCeiling || x < _x0 || x > _x1) return false;
            top = _anchorY + _height * GetAmount(Time.time);
            return true;
        }
        #endregion

        #region LifeCycle
        private void OnEnable() => Active.Add(this);

        private void OnDisable() => Active.Remove(this);

        private void FixedUpdate()
        {
            float time = Time.time;
            if (time >= _lowerEnd)
            {
                Destroy(gameObject);
                return;
            }
            float amount = GetAmount(time);
            //덩어리는 늘 같은 크기이고, 얼마나 나와 있는지는 위치로 정한다 (바닥 아래 · 천장 위에 숨은 부분은 맵과 겹쳐 보이지 않는다)
            float centerY = _fromCeiling
                ? _anchorY - _height * amount + _height * 0.5f
                : _anchorY + _height * amount - _height * 0.5f;
            _body.MovePosition(new Vector2((_x0 + _x1) * 0.5f, centerY));

            if (_fromCeiling) return;
            float top = _anchorY + _height * amount;
            //솟는 동안: 그 위 공중의 플레이어를 아래로 끌어당긴다 (점프로 피하기 어렵게).
            //대시 중인 몸 · 방금 튕겨 오른 몸은 당기지 않는다 (대시 속도에 당김이 더해져 엉뚱하게 튀지 않게)
            if (_pull && time >= _spawnTime && time < _riseEnd)
                foreach (var body in FindBodies(top, BossTerrainPullRange))
                {
                    if (!TryGetPlayer(body, out var context) || context.IsDashing || JustBounced(body, time)) continue;
                    if (body.linearVelocity.y > -BossLiftPullSpeed && body.position.y > top + 0.05f)
                        body.linearVelocity = new Vector2(body.linearVelocity.x, -BossLiftPullSpeed);
                }
            //바운드 (트램펄린): 솟기 시작해서 유지가 끝날 때까지 윗면에 닿은 플레이어를 위로 튕긴다.
            //솟는 동안 위에 서 있으면 같이 밀려 올라가다 멈추는 순간(다 솟음) 튕기고, 떨어져 다시 닿아도 튕긴다
            if (_launchSpeed > 0f && time >= _spawnTime && time <= _holdEnd)
            {
                bool bounced = false;
                foreach (var body in FindBodies(top, 0.25f))
                {
                    if (!TryGetPlayer(body, out var context) || context.IsDashing || JustBounced(body, time)) continue;
                    //솟는 동안 위에 실려 밀려 올라가는 몸은 아직 튕기지 않는다. 다 솟는 순간에는 밀려 오르던 속도와 상관없이 늘 같은 높이로 튕긴다
                    //(밀린 속도가 그대로 남으면 솟는 높이 · 타이밍에 따라 들쭉날쭉 ‘통’ 튀어 오른다)
                    bool riseMoment = !_launched && time >= _riseEnd;
                    if (time < _riseEnd) continue;
                    if (!riseMoment && body.linearVelocity.y > 1f) continue;
                    body.linearVelocity = new Vector2(body.linearVelocity.x, _launchSpeed);
                    _lastBounce[body] = time;
                    bounced = true;
                }
                if (bounced)
                {
                    BattleSfx.Play(BattleSynth.DrumKick, 0.8f, 0.8f);
                    BattleFeel.Feel(0f, 10f);
                }
                if (time >= _riseEnd) _launched = true;
            }
        }
        #endregion

        //그림은 화면 프레임마다 바닥 위(천장 아래)로 나온 부분만 그린다 (물리 스텝에만 그리면 뚝뚝 끊겨 보인다)
        private void LateUpdate()
        {
            if (_renderer == null) return;
            float time = Time.time;
            DrawWarning(time);
            float shown = Mathf.Max(0.001f, _height * GetAmount(time));
            _renderer.transform.position = new Vector3((_x0 + _x1) * 0.5f, _fromCeiling ? _anchorY - shown * 0.5f : _anchorY + shown * 0.5f, 0f);
            _renderer.transform.localScale = new Vector3(_x1 - _x0, shown, 1f);
            _renderer.color = time < _riseEnd ? _risingColor : _color;
        }

        #region Private
        private static BossTerrainBlock Spawn(float x0, float x1, float anchorY, float height, bool fromCeiling, float riseEnd, float holdEnd, float lowerEnd, float launchSpeed, bool pull)
        {
            var go = new GameObject(fromCeiling ? "BossTerrain Ceiling" : "BossTerrain Floor");
            go.tag = TagMap;
            var block = go.AddComponent<BossTerrainBlock>();
            block._x0 = Mathf.Min(x0, x1);
            block._x1 = Mathf.Max(x0, x1);
            block._anchorY = anchorY;
            block._height = Mathf.Max(0.2f, height);
            block._fromCeiling = fromCeiling;
            block._spawnTime = Time.time;
            block._riseEnd = Mathf.Max(Time.time + 0.02f, riseEnd);
            block._holdEnd = Mathf.Max(block._riseEnd, holdEnd);
            block._lowerEnd = Mathf.Max(block._holdEnd + 0.05f, lowerEnd);
            block._launchSpeed = launchSpeed;
            block._pull = pull;

            block._body = go.AddComponent<Rigidbody2D>();
            block._body.bodyType = RigidbodyType2D.Kinematic;
            block._body.interpolation = RigidbodyInterpolation2D.Interpolate;
            go.AddComponent<BoxCollider2D>().size = new Vector2(block._x1 - block._x0, block._height);
            var view = new GameObject("View");
            block._renderer = view.AddComponent<SpriteRenderer>();
            block._renderer.sprite = GetWhiteSprite();
            block._renderer.sortingOrder = SortingOrderObject + 900;

            float amount = 0f;
            float centerY = fromCeiling ? anchorY + block._height * 0.5f - block._height * amount : anchorY - block._height * 0.5f;
            go.transform.position = new Vector3((block._x0 + block._x1) * 0.5f, centerY, 0f);
            block._body.position = go.transform.position;
            //그림은 자식으로 두되 위치 · 크기는 매 스텝 월드 기준으로 다시 잡아 나온 부분만 그린다
            view.transform.SetParent(go.transform, true);
            view.transform.localScale = Vector3.zero;
            return block;
        }

        //지금 얼마나 나와 있는지 (0 ~ 1)
        private float GetAmount(float time)
        {
            if (time <= _spawnTime) return 0f;
            if (time < _riseEnd) return Mathf.Clamp01((time - _spawnTime) / (_riseEnd - _spawnTime));
            if (time <= _holdEnd) return 1f;
            return Mathf.Clamp01(1f - (time - _holdEnd) / (_lowerEnd - _holdEnd));
        }

        //몸이 플레이어인지 (결투자는 튕기지 · 당기지 않는다)
        private static bool TryGetPlayer(Rigidbody2D body, out InGame.Context.ObjectContext context)
        {
            context = null;
            if (body == null || !body.TryGetComponent<InGame.Object.ObjectBase>(out var owner) || owner.Context == null) return false;
            context = owner.Context;
            return context.Team == Team.Player;
        }

        private bool JustBounced(Rigidbody2D body, float time)
            => _lastBounce.TryGetValue(body, out float last) && time - last < BossTerrainBounceCooldown;

        //윗면(top) 위 range 안에 있는 움직이는 몸들 (덩어리 가로 범위 안)
        private HashSet<Rigidbody2D> FindBodies(float top, float range)
        {
            _bodies.Clear();
            var center = new Vector2((_x0 + _x1) * 0.5f, top + range * 0.5f + 0.05f);
            int count = Physics2D.OverlapBoxNonAlloc(center, new Vector2(_x1 - _x0, range + 0.1f), 0f, _overlaps);
            for (int i = 0; i < count; i++)
            {
                var body = _overlaps[i] != null ? _overlaps[i].attachedRigidbody : null;
                if (body != null && body.bodyType == RigidbodyType2D.Dynamic) _bodies.Add(body);
            }
            return _bodies;
        }

        private SpriteRenderer CreateWarningRenderer(string name, int sortingOrder)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, true);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = GetWhiteSprite();
            renderer.sortingOrder = sortingOrder;
            renderer.enabled = false;
            return renderer;
        }

        //예고: 표면 띠는 깜빡이고(반박마다, 마지막 한 박은 빠르게), 솟을 자리 전체는 옅은 그림자로 보인다
        private void DrawWarning(float time)
        {
            if (_warningStrip == null) return;
            float left = _warnUntil - time;
            bool show = left > 0f;
            _warningStrip.enabled = show;
            _warningGhost.enabled = show;
            if (!show) return;
            float width = _x1 - _x0;
            float centerX = (_x0 + _x1) * 0.5f;
            float strip = BossFloorWarningStripHeight;
            _warningStrip.transform.position = new Vector3(centerX, _fromCeiling ? _anchorY - strip * 0.5f : _anchorY + strip * 0.5f, 0f);
            _warningStrip.transform.localScale = new Vector3(width, strip, 1f);
            var color = BossFloorWarningColor;
            color.a *= BattleCues.WarningBlink(left);
            _warningStrip.color = color;
            _warningGhost.transform.position = new Vector3(centerX, _fromCeiling ? _anchorY - _height * 0.5f : _anchorY + _height * 0.5f, 0f);
            _warningGhost.transform.localScale = new Vector3(width, _height, 1f);
            _warningGhost.color = BossFloorWarningGhostColor;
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
