using System.Collections.Generic;
using Common;
using Common.Template.Interface;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component
{
    /// <summary>
    /// 오브젝트의 몸을 움직인다. 이동 입력, 점프, 대시, 공격의 전진을 받아서 매 물리 스텝의 속도와 중력을 정한다.
    /// 가로 속도는 입력이 원하는 속도에 바로 맞추지 않고 가속과 감속을 거쳐 다가간다.
    /// 중력은 세로 속도에 따라 배율을 바꿔서, 빠르게 뛰어올라 천천히 내려오게 한다
    /// </summary>
    public class PhysicsController : MonoBehaviour, IFixedUpdateable
    {
        #region Fields
        public Rigidbody2D Rigidbody { get; private set; }
        private BoxCollider2D _collider;
        private ObjectContext _objectContext;
        //이동 입력이 원하는 가로 속도 (입력 방향 × 걸음 속도). 실제 속도는 가속과 감속을 거쳐 여기에 다가간다
        private float _velocityX;
        //가던 방향과 반대로 누르고 있던 시간(초). MoveTurnHoldTime을 넘겨야 방향 전환으로 본다
        private float _turnHoldTimer;
        private bool _isDashing;
        private Vector2 _dashVelocity;
        private bool _isAttacking;
        //공격의 전진. 이 속도로 남은 물리 스텝 수만큼 나아간다. 스텝 수가 0이면 제자리에 묶여 있다
        private Vector2 _advanceVelocity;
        private int _advanceSteps;
        //넉백. 남은 물리 스텝 수만큼 이 가로 속도로 날아간다(세로는 중력). 날아가다 벽에 부딪히면 한 번 튕겨 나온다(월 바운스)
        private float _knockbackVelocityX;
        private int _knockbackSteps;
        private bool _wallBounced;
        //mori-kit 넉백 (UseKitKnockback): 방향(단위), 남은 거리, 다음 스텝에 튕길 면의 법선(없으면 0)
        private bool _kitKnock;
        private Vector2 _kitKnockDirection;
        private float _kitKnockLeft;
        private Vector2 _kitPendingBounceNormal;
        //mori-kit 월 바운스 뒤 반동 중인지와 지난 시간(초)
        private bool _kitBouncing;
        private float _kitBounceTime;
        private readonly RaycastHit2D[] _kitCastHits = new RaycastHit2D[8];
        //낭떠러지 · 벽 확인용 (HitsMap)
        private readonly RaycastHit2D[] _probeHits = new RaycastHit2D[16];
        //넉백 확인 기록: 시작 자리, 목표 거리, 넉백 중에 다른 코드가 속도를 건드리려 해서 막은 횟수
        private Vector2 _kitKnockStart;
        private float _kitKnockTarget;
        private int _kitKnockBlocked;
        //넉백 · 반동 중인지 (이 동안은 공격 종료 · 대시 종료 · 연출 멈춤이 몸의 속도를 건드리지 못한다)
        private bool IsKitReacting => _kitKnock || _kitBouncing;
        //정해진 궤도로 나는 중 (보스 도약 · 체공). 커맨드가 매 스텝 속도를 준다. 중력이 0이면 세로 속도도 커맨드가 정한다
        private bool _isScripted;
        private float _scriptedGravity;
        private Vector2 _scriptedVelocity;
        //착지 감속 (플레이어). 공중에서 가장 높았던 자리, 착지 감속 비율과 남은/전체 시간(초)
        private float _airApexY;
        private bool _wasGrounded = true;
        private float _landSlowRatio, _landSlowTimer, _landSlowDuration;
        //공중 점프의 추진이 남은 시간(초). 이 동안 중력을 덜 받고 걸음 속도 초과분을 깎지 않는다
        private float _airJumpTimer;
        //공중 대시가 끝난 뒤 떠 있는 시간(초). 이 동안 중력을 덜 받는다
        private float _dashHangTimer;
        //중력 배율이 1일 때의 gravityScale. 프로젝트의 중력에 곱해서 Gravity가 되게 맞춘 값이다
        private float _gravityScale;
        //낭떠러지/벽 감지 레이캐스트가 볼 레이어.
        //레이캐스트가 트리거까지 맞추도록 설정돼 있어서 판정 박스(HitBox)를 빼두지 않으면 지형보다 먼저 걸린다
        private int _probeLayerMask;

        private readonly HashSet<Collider2D> _groundContacts = new();
        //아래 + 점프로 한쪽 발판을 통과하는 남은 시간(초)
        private float _dropThroughTimer;

        //캐릭터가 같이 쓰는 마찰 0 머티리얼. 처음 쓸 때 하나만 만들어 공유한다
        private static PhysicsMaterial2D _frictionless;
        #endregion

        #region Init
        public void Init(ObjectContext objectContext)
        {
            _objectContext = objectContext;

            if (!TryGetComponent(out Rigidbody2D body))
                body = gameObject.AddComponent<Rigidbody2D>();
            Rigidbody = body;
            //프로젝트의 중력이 0이면 나눌 수 없으므로 배율을 그대로 둔다. 그 설정에서는 어차피 떨어지지 않는다
            float projectGravity = Mathf.Abs(Physics2D.gravity.y);
            _gravityScale = projectGravity > 0f ? Gravity / projectGravity : 1f;
            Rigidbody.gravityScale = _gravityScale;
            Rigidbody.freezeRotation = true;
            //물리는 0.02초(50번/초)마다 움직이지만 화면은 그보다 자주 그린다. 보간을 켜야 그 사이 프레임에서 몸과 카메라가 끊겨 보이지 않는다 (mori-kit은 매 화면 프레임 이동)
            Rigidbody.interpolation = RigidbodyInterpolation2D.Interpolate;
            Rigidbody.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

            if (!TryGetComponent(out _collider))
                _collider = gameObject.AddComponent<BoxCollider2D>();
            //콜라이더 크기와 위치는 오브젝트마다 다르므로 테이블 값을 쓴다
            _collider.size = _objectContext.ObjectData.ColliderSize;
            ApplyColliderOffset();
            //이동은 마찰이 아니라 매 물리 스텝 넣는 속도로 정한다(가속과 감속도 코드가 한다). 기본 마찰이 남아 있으면
            //공중에서 벽 쪽으로 미는 동안 벽과의 마찰이 낙하 속도를 깎아서 벽에 붙어 천천히 떨어진다
            _collider.sharedMaterial = GetFrictionlessMaterial();

            _probeLayerMask = Physics2D.DefaultRaycastLayers;
            if (TryGetLayer(LayerHitBox, out int hitBoxLayer))
                _probeLayerMask &= ~(1 << hitBoxLayer);

            //핸들러가 Rigidbody와 콜라이더를 바로 건드리므로 둘을 만든 뒤에 구독한다
            _objectContext.OnMoveVelocityChanged += OnMoveVelocityChanged;
            _objectContext.OnMoveSpeedLowered += OnMoveSpeedLowered;
            _objectContext.OnJumpVelocityChanged += OnJumpVelocityChanged;
            _objectContext.OnAirJump += OnAirJump;
            _objectContext.OnDashingChanged += OnDashingChanged;
            _objectContext.OnDashVelocityChanged += OnDashVelocityChanged;
            _objectContext.OnAttackingChanged += OnAttackingChanged;
            _objectContext.OnAttackAdvance += OnAttackAdvance;
            _objectContext.OnDirectionChanged += OnDirectionChanged;
            _objectContext.OnKnockback += OnKnockback;
            _objectContext.OnScriptedMotionChanged += OnScriptedMotionChanged;
            _objectContext.OnScriptedVelocity += OnScriptedVelocity;
            _objectContext.OnDropThrough += OnDropThrough;
            Global.Instance.BindFixedUpdate(this);
        }
        #endregion

        #region LifeCycle
        public void OnFixedUpdate()
        {
            if (_kitKnock) TickKitKnock();
            else if (_kitBouncing) TickKitBounce();
            else if (_knockbackSteps > 0)
            {
                //넉백 중에는 입력과 감속 대신 넉백 속도로 날아간다. 벽에 닿으면 한 번 튕겨 나온다
                _knockbackSteps--;
                if (!_wallBounced && IsWallAhead(_knockbackVelocityX))
                {
                    _wallBounced = true;
                    _knockbackVelocityX = -_knockbackVelocityX * WallBounceRestitution;
                    Rigidbody.linearVelocity = new Vector2(_knockbackVelocityX, WallBounceLift);
                    _knockbackSteps = Mathf.Max(_knockbackSteps, Mathf.RoundToInt(KnockbackDuration / Time.fixedDeltaTime));
                    _objectContext.NotifyWallBounce();
                }
                else
                    Rigidbody.linearVelocity = new Vector2(_knockbackVelocityX, Rigidbody.linearVelocity.y);
            }
            else if (_isScripted && !_isAttacking)
            {
                //정해진 궤도: 벽에 막히면 가로만 멈춘다. 중력이 없으면 세로도 커맨드가 정한다
                float scriptedX = IsWallAhead(_scriptedVelocity.x) ? 0f : _scriptedVelocity.x;
                float scriptedY = _scriptedGravity > 0f ? Rigidbody.linearVelocity.y : _scriptedVelocity.y;
                Rigidbody.linearVelocity = new Vector2(scriptedX, scriptedY);
            }
            else if (_isAttacking)
            {
                //공격 중에는 제자리에 묶는다. 전진이 적힌 공격만 정해진 스텝 수만큼 나아간다
                Rigidbody.linearVelocity = ResolveAdvanceVelocity();
            }
            else if (_isDashing)
            {
                //지상 대시 중 낭떠러지 끝에 닿으면 전진만 차단. 플레이어는 막지 않고 그대로 날아 나간다 (mori-kit)
                //결투자도 발판 위에서는 끝에서 멈추지 않는다 (발판에 갇히지 않게). 바닥의 구멍 앞에서만 멈춘다
                bool stopAtLedge = _objectContext.Team != Team.Player && !_objectContext.IsOnOneWayPlatform && IsLedgeAhead(_dashVelocity.x)
                                   && !IsSafeDropAhead(_dashVelocity.x, BossSafeDropHeight);
                float dashVelocityX = stopAtLedge ? 0f : _dashVelocity.x;
                //세로는 대시를 시작할 때 넣은 속도에 중력이 쌓이게 둔다. 매 스텝 덮어쓰면 대시 중의 중력이 사라진다
                Rigidbody.linearVelocity = new Vector2(dashVelocityX, Rigidbody.linearVelocity.y);
            }
            else
            {
                Rigidbody.linearVelocity = new Vector2(ResolveVelocityX(), Rigidbody.linearVelocity.y);
            }

            UpdateGravity();
            UpdateOneWayPlatforms();
            bool grounded = _groundContacts.Count > 0;
            UpdateLandSlow(grounded);
            _objectContext.SetGrounded(grounded);
            _objectContext.SetVelocityY(Rigidbody.linearVelocity.y);
            _objectContext.SetPosition(Rigidbody.position);
        }

        private void OnDestroy()
        {
            Global.Instance?.UnBindFixedUpdate(this);
            if (_objectContext != null)
            {
                _objectContext.OnMoveVelocityChanged -= OnMoveVelocityChanged;
                _objectContext.OnMoveSpeedLowered -= OnMoveSpeedLowered;
                _objectContext.OnJumpVelocityChanged -= OnJumpVelocityChanged;
                _objectContext.OnAirJump -= OnAirJump;
                _objectContext.OnDashingChanged -= OnDashingChanged;
                _objectContext.OnDashVelocityChanged -= OnDashVelocityChanged;
                _objectContext.OnAttackingChanged -= OnAttackingChanged;
                _objectContext.OnAttackAdvance -= OnAttackAdvance;
                _objectContext.OnDirectionChanged -= OnDirectionChanged;
                _objectContext.OnKnockback -= OnKnockback;
                _objectContext.OnScriptedMotionChanged -= OnScriptedMotionChanged;
                _objectContext.OnScriptedVelocity -= OnScriptedVelocity;
                _objectContext.OnDropThrough -= OnDropThrough;
            }
        }
        #endregion

        #region Public
        /// <summary>진행 방향 바로 앞이 낭떠러지인지. 지상에서만 판정한다</summary>
        public bool IsLedgeAhead(float velocityX)
        {
            if (velocityX == 0f) return false;
            if (!_objectContext.IsGrounded) return false;

            var bounds = _collider.bounds;
            float direction = Mathf.Sign(velocityX);
            //이번 프레임에 이동할 거리만큼 미리 내다봐서 끝을 넘어가는 것을 막는다
            float probeDistance = Mathf.Abs(velocityX) * Time.fixedDeltaTime + LedgeProbeMargin;
            var origin = new Vector2(
                direction > 0f ? bounds.max.x + probeDistance : bounds.min.x - probeDistance,
                bounds.min.y + LedgeProbeMargin);

            return !HitsMap(origin, Vector2.down, LedgeProbeDepth + LedgeProbeMargin);
        }

        /// <summary>진행 방향 바로 앞의 낭떠러지가 maxDrop 이내의 얕은 단차인지 (아래에 바닥이 있는지). 계단 끝처럼 내려가도 되는 곳을 가린다</summary>
        public bool IsSafeDropAhead(float velocityX, float maxDrop)
        {
            if (velocityX == 0f) return true;

            var bounds = _collider.bounds;
            float direction = Mathf.Sign(velocityX);
            float probeDistance = Mathf.Abs(velocityX) * Time.fixedDeltaTime + LedgeProbeMargin;
            var origin = new Vector2(
                direction > 0f ? bounds.max.x + probeDistance : bounds.min.x - probeDistance,
                bounds.min.y + LedgeProbeMargin);

            return HitsMap(origin, Vector2.down, maxDrop + LedgeProbeMargin);
        }

        /// <summary>진행 방향 바로 앞이 벽인지</summary>
        public bool IsWallAhead(float directionX)
        {
            if (directionX == 0f) return false;

            var bounds = _collider.bounds;
            float direction = Mathf.Sign(directionX);
            //자기 콜라이더에 맞지 않도록 바깥에서 쏜다
            var origin = new Vector2(
                direction > 0f ? bounds.max.x + LedgeProbeMargin : bounds.min.x - LedgeProbeMargin,
                bounds.center.y);

            return HitsMap(origin, new Vector2(direction, 0f), WallProbeDistance);
        }

        /// <summary>
        /// 그 방향 거리 안에 지형(Map)이 있는지. 2026/11/29 : 처음 닿은 것 하나만 보던 것을 지형이 아닌 것(적 몸 · 트리거)은 건너뛰고 본다.
        /// 예전에는 바로 앞에 적이 서 있으면 적 몸이 먼저 걸려 "낭떠러지"로 잘못 보고, 공격 전진이 막혀 제자리에서 휘둘렀다
        /// </summary>
        private bool HitsMap(Vector2 origin, Vector2 direction, float distance)
        {
            int count = Physics2D.RaycastNonAlloc(origin, direction, _probeHits, distance, _probeLayerMask);
            for (int i = 0; i < count; i++)
            {
                var collider = _probeHits[i].collider;
                if (collider != null && collider != _collider && collider.CompareTag(TagMap)) return true;
            }
            return false;
        }

        /// <summary>
        /// 가로로 가던 속도를 지운다. 연출이 정한 자리에 세울 때 쓴다.
        /// 입력을 비우기만 하면 감속하는 동안 그 자리를 지나쳐서 멈춘다
        /// </summary>
        public void StopHorizontal()
        {
            if (IsKitReacting)
            {
                _kitKnockBlocked++;
                return;
            }
            Rigidbody.linearVelocity = new Vector2(0f, Rigidbody.linearVelocity.y);
        }
        #endregion

        #region Event Handlers
        private void OnMoveVelocityChanged(float velocityX)
        {
            _velocityX = velocityX;
        }

        /// <summary>
        /// 걸음 속도가 느려지면 가던 속도도 그만큼 바로 줄인다. 걸음 속도를 넘어선 속도는 대시가 남긴 것으로 보고 서서히 풀기 때문에,
        /// 줄이지 않으면 빠르게 걷다가 느려졌을 때(테스트 키를 뗐을 때, 보스가 걷는 배율을 낮췄을 때)도 한참 미끄러진다
        /// </summary>
        private void OnMoveSpeedLowered(float moveSpeed)
        {
            //공격과 대시는 걸음 속도와 상관없이 자기 속도로 움직인다
            if (_isAttacking || _isDashing) return;

            var velocity = Rigidbody.linearVelocity;
            velocity.x = Mathf.Clamp(velocity.x, -moveSpeed, moveSpeed);
            Rigidbody.linearVelocity = velocity;
        }

        private void OnJumpVelocityChanged(float velocityY)
        {
            Rigidbody.linearVelocity = new Vector2(Rigidbody.linearVelocity.x, velocityY);
        }

        /// <summary>
        /// 공중 점프. 가던 속도에 누른 쪽의 가로 속도를 더하고, 떨어지던 속도는 지운 뒤 위로 뛴다.
        /// 걸음 속도를 넘어선 만큼은 추진 시간이 끝난 뒤부터 서서히 풀린다
        /// </summary>
        private void OnAirJump(float directionX)
        {
            var velocity = Rigidbody.linearVelocity;
            velocity.x += directionX * AirJumpHorizontalSpeed;
            velocity.y = Mathf.Max(velocity.y, 0f) + AirJumpVerticalSpeed;
            Rigidbody.linearVelocity = velocity;
            _airJumpTimer = AirJumpDuration;
        }

        private void OnDashingChanged(bool dashing)
        {
            _isDashing = dashing;
            if (dashing) return;
            if (IsKitReacting)
            {
                _kitKnockBlocked++;
                return;
            }

            //대시가 끝나면 속도를 조금만 남긴다. 가로는 걸음 속도보다 조금 빠르게 남아서 이어 달리는 느낌을 주고,
            //세로는 위로 솟구치거나 바닥으로 꽂히지 않게 자른다
            var velocity = Rigidbody.linearVelocity;
            float carrySpeed = _objectContext.MoveSpeed * DashCarryMultiplier;
            velocity.x = Mathf.Clamp(velocity.x, -carrySpeed, carrySpeed);
            velocity.y = Mathf.Clamp(velocity.y, -DashEndFallSpeed, JumpPower * DashEndUpMultiplier);
            Rigidbody.linearVelocity = velocity;

            //공중에서 끝났으면 바로 떨어지지 않고 잠깐 떠 있는다. 공중 대시 뒤에 다음 행동을 이을 틈이다
            if (!_objectContext.IsGrounded)
                _dashHangTimer = DashHangDuration;
        }

        private void OnDashVelocityChanged(Vector2 velocity)
        {
            _dashVelocity = velocity;
            Rigidbody.linearVelocity = velocity;
        }

        /// <summary>
        /// 공격 중에는 속도를 0으로 묶어둔다. 중력까지 꺼야 프레임 사이에 밀려 내려가지 않는다.
        /// 공격이 끝나면 중력을 바로 돌려놓는다. 세로 속도에 맞는 배율은 다음 물리 스텝에서 다시 정해진다.
        /// 끝날 때도 속도를 지운다. 전진이 공격과 같이 끝나는 돌진은 전진하던 속도가 남아 있어서, 지우지 않으면 끝난 뒤에도 한참 미끄러진다
        /// </summary>
        private void OnAttackingChanged(bool attacking)
        {
            _isAttacking = attacking;
            _advanceSteps = 0;
            //넉백 · 반동 중이면 공격이 끝나며 속도를 지우지 않는다 (카운터당한 결투자의 공격 정리가 넉백을 자르지 않게)
            if (IsKitReacting)
            {
                _kitKnockBlocked++;
                return;
            }
            Rigidbody.gravityScale = attacking ? 0f : _gravityScale;
            Rigidbody.linearVelocity = Vector2.zero;
        }

        /// <summary>
        /// 공격의 전진을 시작한다. 몸은 물리 스텝 단위로만 움직이므로 시간을 스텝 수로 바꾸고, 그 스텝 수에 offset을 다 가도록 속도를 맞춘다.
        /// 시간이 0이면 한 스텝에 간다 (한 걸음 내딛는 베기). 공격 단계가 시작될 때마다 불리고, 전진이 없는 단계는 0이 온다
        /// </summary>
        private void OnAttackAdvance(Vector2 offset, float duration)
        {
            _advanceSteps = 0;
            if (offset == Vector2.zero) return;

            _advanceSteps = Mathf.Max(1, Mathf.RoundToInt(duration / Time.fixedDeltaTime));
            _advanceVelocity = offset / (_advanceSteps * Time.fixedDeltaTime);
        }

        private void OnDirectionChanged(Direction direction) => ApplyColliderOffset();

        /// <summary>
        /// 착지 감속 (mori-kit). 공중에서 가장 높았던 자리부터 떨어진 높이가 클수록 땅에 닿은 순간 걸음이 더 느려졌다가 회복된다. 플레이어만 받는다
        /// </summary>
        private void UpdateLandSlow(bool grounded)
        {
            float y = Rigidbody.position.y;
            if (!grounded)
            {
                //떨어지기 시작한 지점부터 잰다: 위로 올라가는 동안(더블 점프 · 위쪽 대시 등)은 지금 자리를 최고점으로 다시 잡는다.
                //그래서 떨어지다 더블 점프를 섞으면 그 뒤의 정점부터 다시 재서 착지가 가벼워진다 (mori-kit은 공중 전체의 최고점)
                if (_wasGrounded || y > _airApexY || Rigidbody.linearVelocity.y > 0f) _airApexY = y;
            }
            else if (!_wasGrounded && _objectContext.Team == Team.Player)
            {
                float drop = _airApexY - y;
                for (int i = LandSlowHeights.Length - 1; i >= 0; i--)
                {
                    if (drop < LandSlowHeights[i]) continue;
                    _landSlowRatio = LandSlowRatios[i];
                    _landSlowDuration = _landSlowTimer = LandSlowDurations[i];
                    //착지 순간 가로 속도도 줄어든 걸음 속도로 바로 자른다. 자르지 않으면 걸음 속도를 넘은 만큼이 천천히 깎여서 감속이 거의 느껴지지 않는다.
                    //대시 · 공격 중에는 그쪽이 속도를 정하므로 건드리지 않는다
                    if (!_isDashing && !_isAttacking && !_kitKnock && !_kitBouncing)
                    {
                        float cap = _objectContext.MoveSpeed * (1f - _landSlowRatio);
                        var velocity = Rigidbody.linearVelocity;
                        velocity.x = Mathf.Clamp(velocity.x, -cap, cap);
                        Rigidbody.linearVelocity = velocity;
                    }
                    break;
                }
            }
            _wasGrounded = grounded;
            if (_landSlowTimer > 0f) _landSlowTimer = Mathf.Max(0f, _landSlowTimer - Time.fixedDeltaTime);
        }

        /// <summary>정해진 궤도로 날기 시작 · 끝. 끝나면 보통 중력으로 돌아온다</summary>
        private void OnScriptedMotionChanged(bool active, float gravity)
        {
            _isScripted = active;
            _scriptedGravity = Mathf.Max(0f, gravity);
            _scriptedVelocity = Vector2.zero;
            if (!active) Rigidbody.gravityScale = _gravityScale;
        }

        private void OnScriptedVelocity(Vector2 velocity)
        {
            _scriptedVelocity = velocity;
        }

        /// <summary>넉백을 시작한다. 공격 중에 맞았어도 공격의 묶임보다 먼저 날아간다</summary>
        private void OnKnockback(Vector2 velocity, float duration)
        {
            if (UseKitKnockback)
            {
                StartKitKnock(velocity.x);
                return;
            }
            _knockbackVelocityX = velocity.x;
            _knockbackSteps = Mathf.Max(1, Mathf.RoundToInt(duration / Time.fixedDeltaTime));
            _wallBounced = false;
            Rigidbody.gravityScale = _gravityScale;
            Rigidbody.linearVelocity = velocity;
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (IsGroundContact(collision))
                _groundContacts.Add(collision.collider);
        }

        private void OnCollisionExit2D(Collision2D collision) => _groundContacts.Remove(collision.collider);

        /// <summary>
        /// 닿아 있는 동안에도 발밑인지 다시 본다. 뛰어오르며 턱 옆면에 먼저 닿은 채로 윗면에 올라서면 닿기 시작(Enter)이 다시 오지 않아서,
        /// 다시 보지 않으면 올라서고도 공중으로 남는다 (점프 · 이동 중 발판에 처박혀 막히는 문제)
        /// </summary>
        private void OnCollisionStay2D(Collision2D collision)
        {
            if (IsGroundContact(collision)) _groundContacts.Add(collision.collider);
            else _groundContacts.Remove(collision.collider);
        }

        //아래 + 점프: 잠깐 한쪽 발판을 통과하며 아래로 떨어진다
        private void OnDropThrough()
        {
            _dropThroughTimer = DropThroughTime;
            var velocity = Rigidbody.linearVelocity;
            velocity.y = Mathf.Min(velocity.y, -DropThroughSpeed);
            Rigidbody.linearVelocity = velocity;
        }

        /// <summary>
        /// 한쪽 발판(mori-kit 발판): 발이 윗면보다 아래에 있으면(아래에서 뛰어오름 · 옆으로 지나감) 통과하고, 위에서 내려오면 올라선다.
        /// 아래 + 점프로 내려가는 동안은 모두 통과한다. 근처 발판만 본다
        /// </summary>
        private void UpdateOneWayPlatforms()
        {
            if (_dropThroughTimer > 0f) _dropThroughTimer -= Time.fixedDeltaTime;
            var bounds = _collider.bounds;
            bool onOneWay = false;
            foreach (var platform in InGame.World.OneWayPlatform.All)
            {
                if (platform == null || platform.Collider == null) continue;
                var platformBounds = platform.Collider.bounds;
                if (platformBounds.max.x < bounds.min.x - 3f || platformBounds.min.x > bounds.max.x + 3f) continue;
                bool pass = _dropThroughTimer > 0f || bounds.min.y < platformBounds.max.y - OneWayPassTolerance;
                Physics2D.IgnoreCollision(_collider, platform.Collider, pass);
                if (pass) _groundContacts.Remove(platform.Collider);
                else if (_groundContacts.Contains(platform.Collider)) onOneWay = true;
            }
            _objectContext.SetOnOneWayPlatform(onOneWay);
        }
        #endregion

        #region Private
        private void ApplyColliderOffset() => _collider.offset = _objectContext.ColliderOffset;

        /// <summary>
        /// 마찰 0 머티리얼. 섞는 방식을 Minimum으로 둬서 상대 콜라이더(벽, 바닥)의 마찰과 상관없이 늘 0이 되게 한다.
        /// 런타임에 만든 에셋은 씬이 내려가며 정리될 수 있어서 파괴되었으면 다시 만든다
        /// </summary>
        private static PhysicsMaterial2D GetFrictionlessMaterial()
        {
            if (_frictionless != null) return _frictionless;

            _frictionless = new PhysicsMaterial2D("Character Frictionless")
            {
                friction = 0f,
                frictionCombine = PhysicsMaterialCombine2D.Minimum,
            };
            return _frictionless;
        }

        private bool IsGroundContact(Collision2D collision)
        {
            if (!collision.collider.CompareTag(TagMap)) return false;

            foreach (var contact in collision.contacts)
            {
                if (contact.normal.y > GroundNormalThreshold)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// 이번 스텝의 가로 속도. 지금 속도에서 입력이 원하는 속도로 가속과 감속을 거쳐 다가간다.
        /// 가속과 감속은 걸음 속도에 붙는 시간으로 정해서, 시나리오가 빠르게 걷게 하거나 테스트 키로 속도를 올려도 같은 박자로 붙고 멈춘다
        /// </summary>
        private float ResolveVelocityX()
        {
            float deltaTime = Time.fixedDeltaTime;
            float currentX = Rigidbody.linearVelocity.x;
            float moveSpeed = _objectContext.MoveSpeed;
            //착지 감속 중이면 걸음 속도가 줄었다가 회복 시간에 걸쳐 돌아온다
            if (_landSlowTimer > 0f && _landSlowDuration > 0f)
                moveSpeed *= 1f - _landSlowRatio * (_landSlowTimer / _landSlowDuration);

            if (_velocityX == 0f)
            {
                //입력을 떼면 멈춰간다. 공중과 피격 중에는 덜 깎아서 가던 쪽으로 더 미끄러진다
                _turnHoldTimer = 0f;
                bool onGround = _objectContext.IsGrounded && !_objectContext.IsDamaged;
                float deceleration = moveSpeed / MoveDecelerationTime * (onGround ? 1f : AirDecelerationMultiplier);
                currentX = Mathf.MoveTowards(currentX, 0f, deceleration * deltaTime);
            }
            else if (currentX * _velocityX < 0f && Mathf.Abs(currentX) > MoveTurnSpeedThreshold)
            {
                //가던 방향과 반대로 눌렀다. 잠깐 누른 것은 보는 방향만 바꾼 것으로 보고 속도를 그대로 두고,
                //계속 누르고 있으면 방향 전환으로 보고 빠르게 돌려세운다
                _turnHoldTimer += deltaTime;
                if (_turnHoldTimer >= MoveTurnHoldTime)
                    currentX = Mathf.MoveTowards(currentX, _velocityX, moveSpeed / MoveTurnTime * deltaTime);
            }
            else
            {
                _turnHoldTimer = 0f;
                //걸음 속도를 넘어서 있으면(대시 직후) 더 밀지 않고 아래에서 깎는다
                if (Mathf.Abs(currentX) <= moveSpeed)
                    currentX = Mathf.MoveTowards(currentX, _velocityX, moveSpeed / MoveAccelerationTime * deltaTime);
            }

            //대시나 공중 점프로 걸음 속도를 넘어선 만큼은 서서히 푼다. 공중 점프가 밀어주는 동안에는 깎지 않는다
            if (Mathf.Abs(currentX) > moveSpeed && _airJumpTimer <= 0f)
            {
                float overSpeedDeceleration = moveSpeed / MoveDecelerationTime * OverSpeedDecelerationMultiplier;
                currentX = Mathf.MoveTowards(currentX, Mathf.Sign(currentX) * moveSpeed, overSpeedDeceleration * deltaTime);
            }
            return currentX;
        }

        //전진할 스텝이 남아 있으면 그 속도, 아니면 제자리. 지상에서 낭떠러지 끝에 닿으면 대시와 같이 전진만 막는다
        private Vector2 ResolveAdvanceVelocity()
        {
            if (_advanceSteps <= 0) return Vector2.zero;

            _advanceSteps--;
            var velocity = _advanceVelocity;
            //2026/11/29 : 플레이어는 낭떠러지 끝에서도 공격 전진을 막지 않는다 (대시와 같다: 그대로 나아가 떨어진다). 결투자만 끝에서 멈춘다
            if (_objectContext.Team != Team.Player && IsLedgeAhead(velocity.x))
                velocity.x = 0f;
            return velocity;
        }

        #region Kit Knockback (mori-kit)
        /// <summary>
        /// 넉백 시작 (mori-kit CombatRules.Start): 방향 = 때린 쪽 중심 → 내 중심 + 위로 KitKnockLift, 거리 = 중심 거리 × 배율(최소 · 최대).
        /// 때린 쪽 위치가 오래됐으면 awayX 쪽 가로로 난다
        /// </summary>
        private void StartKitKnock(float awayX)
        {
            Vector2 center = _collider.bounds.center;
            Vector2 source = _objectContext.IncomingAttackerPosition;
            bool fresh = Time.time - _objectContext.IncomingAttackerTime <= KitKnockSourceFreshTime;
            Vector2 diff = fresh ? center - source : new Vector2(awayX >= 0f ? 1f : -1f, 0f);
            float distance = fresh ? diff.magnitude : 0f;
            Vector2 unit = Mathf.Abs(diff.x) < 1e-4f || diff.sqrMagnitude < 1e-8f
                ? new Vector2(awayX >= 0f ? 1f : -1f, 0.2f)
                : diff.normalized;
            unit.y = Mathf.Clamp(unit.y + KitKnockLift, -KitKnockLiftCap, KitKnockLiftCap);
            _kitKnockDirection = unit.normalized;
            _kitKnockLeft = Mathf.Clamp(distance * KitKnockDistanceMultiplier, KitKnockMinDistance, KitKnockMaxDistance);
            _kitKnockStart = Rigidbody.position;
            _kitKnockTarget = _kitKnockLeft;
            _kitKnockBlocked = 0;
            _kitPendingBounceNormal = Vector2.zero;
            _kitKnock = true;
            _kitBouncing = false;
            _knockbackSteps = 0;
            _objectContext.SetKnockReacting(true);
            Rigidbody.gravityScale = 0f;
            Rigidbody.linearVelocity = Vector2.zero;
        }

        /// <summary>
        /// 넉백 한 걸음 (mori-kit CombatRules.Step): 일정 속도로 곧게 나아가다 처음 부딪힌 곳에서 튕긴다.
        /// 이번 걸음 안에 부딪히면 그 면까지만 가고, 다음 걸음에 반사 방향 × KitBounceSpeed로 튕긴다 (부딪히기 전에 튕겨 보이지 않게)
        /// </summary>
        private void TickKitKnock()
        {
            float deltaTime = Time.fixedDeltaTime;
            if (_kitPendingBounceNormal != Vector2.zero)
            {
                StartKitBounce(_kitPendingBounceNormal);
                return;
            }
            float step = Mathf.Min(_kitKnockLeft, KitKnockSpeed * deltaTime);
            if (step <= 1e-5f)
            {
                EndKitKnock();
                return;
            }
            if (TryCastKnock(_kitKnockDirection, step, out float hitDistance, out Vector2 normal))
            {
                float move = Mathf.Max(0f, hitDistance - 0.01f);
                Rigidbody.linearVelocity = _kitKnockDirection * (move / deltaTime);
                _kitKnockLeft = 0f;
                _kitPendingBounceNormal = normal;
                return;
            }
            Rigidbody.linearVelocity = _kitKnockDirection * (step / deltaTime);
            _kitKnockLeft -= step;
        }

        //거리를 다 갔다: 멈춘다 (mori-kit: 속도 0, 그 뒤 경직은 평소 중력)
        private void EndKitKnock()
        {
            ReportKitKnock(false);
            _kitKnock = false;
            _objectContext.SetKnockReacting(false);
            Rigidbody.linearVelocity = Vector2.zero;
            Rigidbody.gravityScale = _gravityScale;
        }

        //처음 부딪힌 면에서 튕긴다: 벽(좌우 면)이면 가로를, 바닥 · 천장(위아래 면)이면 세로를 뒤집는다. 속도는 늘 KitBounceSpeed
        private void StartKitBounce(Vector2 normal)
        {
            Vector2 direction = _kitKnockDirection;
            if (Mathf.Abs(normal.x) >= Mathf.Abs(normal.y)) direction.x = -direction.x;
            else direction.y = -direction.y;
            ReportKitKnock(true);
            _kitKnock = false;
            _kitPendingBounceNormal = Vector2.zero;
            _kitBouncing = true;
            _kitBounceTime = 0f;
            Rigidbody.gravityScale = _gravityScale;
            Rigidbody.linearVelocity = direction * KitBounceSpeed;
            _groundContacts.Clear();
            //근접 월 바운스: 넉백을 시작한 자리 가까이에서 부딪혔다 (mori-kit NearWallDist)
            _objectContext.SetNearWallBounce(Vector2.Distance(_kitKnockStart, Rigidbody.position) <= KitNearWallBounceDistance);
            _objectContext.NotifyWallBounce();
        }

        //튕긴 뒤 반동 (mori-kit Bouncing): 평소 중력, 바닥에서는 마찰로 서서히 멈춘다
        private void TickKitBounce()
        {
            _kitBounceTime += Time.fixedDeltaTime;
            var velocity = Rigidbody.linearVelocity;
            bool grounded = _groundContacts.Count > 0;
            if (grounded) velocity.x = Mathf.MoveTowards(velocity.x, 0f, KitBounceFriction * Time.fixedDeltaTime);
            if ((grounded && Mathf.Abs(velocity.x) < KitBounceStopSpeed) || _kitBounceTime > KitBounceMaxTime)
            {
                _kitBouncing = false;
                velocity.x = 0f;
                _objectContext.SetKnockReacting(false);
            }
            Rigidbody.linearVelocity = velocity;
        }

        //넉백 확인 기록 (F9 수치 표시): 누가, 목표 몇 칸 중 몇 칸 날았는지, 튕겼는지, 속도를 건드리려던 것을 몇 번 막았는지
        private void ReportKitKnock(bool bounced)
        {
            float moved = Vector2.Distance(_kitKnockStart, Rigidbody.position);
            string who = _objectContext.Team == Team.Player ? "플레이어" : "결투자";
            InGame.Battle.BattleStageView.KnockReport =
                $"넉백({who}) · 목표 {_kitKnockTarget:0.0}칸 · 실제 {moved:0.0}칸 · {(bounced ? "월 바운스!" : "튕김 없음")} · 막은 간섭 {_kitKnockBlocked}회";
        }

        /// <summary>
        /// 넉백 방향으로 몸을 밀어 보아 처음 닿는 지형(Map)을 찾는다. 한쪽 발판은 위에서 내려오며 윗면에 닿을 때만, 바닥은 내려가는 중일 때만 친다 (mori-kit).
        /// 부딪히면 그 거리와 면의 법선
        /// </summary>
        private bool TryCastKnock(Vector2 direction, float distance, out float hitDistance, out Vector2 normal)
        {
            hitDistance = 0f;
            normal = Vector2.zero;
            var filter = new ContactFilter2D { useTriggers = false, useLayerMask = true, layerMask = _probeLayerMask };
            int count = _collider.Cast(direction, filter, _kitCastHits, distance + 0.01f);
            float best = float.MaxValue;
            float bottom = _collider.bounds.min.y;
            for (int i = 0; i < count; i++)
            {
                var hit = _kitCastHits[i];
                if (hit.collider == null || !hit.collider.CompareTag(TagMap)) continue;
                bool wall = Mathf.Abs(hit.normal.x) >= Mathf.Abs(hit.normal.y);
                //한쪽 발판: 위에서 내려오다 윗면에 닿을 때만 (옆 · 아래에서는 통과)
                if (hit.collider.TryGetComponent<InGame.World.OneWayPlatform>(out _))
                {
                    if (wall || hit.normal.y <= 0f || direction.y >= 0f || bottom < hit.collider.bounds.max.y - OneWayPassTolerance) continue;
                }
                //바닥 · 윗면은 내려가는 중일 때만 친다 (위로 뜨며 바닥을 스치는 것은 부딪힘이 아니다)
                if (!wall && hit.normal.y > 0f && direction.y >= 0f) continue;
                if (hit.distance >= best) continue;
                best = hit.distance;
                normal = hit.normal;
            }
            if (best == float.MaxValue) return false;
            hitDistance = best;
            return true;
        }
        #endregion

        /// <summary>
        /// 이번 스텝에 받을 중력을 정한다. 올라갈 때는 그대로, 정점 근처에서는 조금 가볍게, 떨어질 때는 훨씬 가볍게 받는다.
        /// 대시 중과 공중 점프 직후, 공중 대시 직후에는 거기에 더 가볍게 받는다. 공격 중에는 중력을 꺼둔 채로 둔다
        /// </summary>
        private void UpdateGravity()
        {
            float deltaTime = Time.fixedDeltaTime;
            if (_airJumpTimer > 0f)
                _airJumpTimer -= deltaTime;
            if (_dashHangTimer > 0f)
                _dashHangTimer -= deltaTime;
            //mori-kit 넉백은 중력 없이 곧게 난다 (튕긴 뒤 반동은 평소 중력)
            if (_kitKnock)
            {
                Rigidbody.gravityScale = 0f;
                return;
            }
            if (_isAttacking) return;
            if (_isScripted)
            {
                //궤도는 커맨드가 정한 중력 하나로만 떨어진다 (정점 · 낙하 배율, 낙하 속도 상한 없음 — 착지 박을 맞추기 위해)
                float projectGravity = Mathf.Abs(Physics2D.gravity.y);
                Rigidbody.gravityScale = projectGravity > 0f ? _scriptedGravity / projectGravity : 0f;
                return;
            }

            float velocityY = Rigidbody.linearVelocity.y;
            float multiplier;
            if (_isDashing)
            {
                multiplier = DashGravityMultiplier;
            }
            else
            {
                multiplier = velocityY > ApexSpeedBand ? 1f
                    : velocityY > -ApexSpeedBand ? ApexGravityMultiplier
                    : FallGravityMultiplier;
                if (_airJumpTimer > 0f)
                    multiplier *= AirJumpGravityMultiplier;
                else if (_dashHangTimer > 0f)
                    multiplier *= DashHangGravityMultiplier;
            }
            Rigidbody.gravityScale = _gravityScale * multiplier;

            if (velocityY < -MaxFallSpeed)
                Rigidbody.linearVelocity = new Vector2(Rigidbody.linearVelocity.x, -MaxFallSpeed);
        }
        #endregion
    }
}
