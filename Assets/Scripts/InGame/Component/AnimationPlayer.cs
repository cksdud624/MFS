using Common;
using Cysharp.Threading.Tasks;
using InGame.Context;
using System;
using System.Collections.Generic;
using System.Threading;
using Generated.Table;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using static Common.GameDefine;
using static Common.AssetKeys;

namespace InGame.Component
{
    public class AnimationPlayer : MonoBehaviour
    {
        #region Fields
        private Animator _animator;
        private SpriteRenderer _spriteRenderer;
        private PlayableGraph _graph;
        private AnimationPlayableOutput _output;
        private AnimationClipPlayable _currentPlayable;
        //에셋 이름(1001/idle, 1001/attack1 …)으로 들고 있는다. 공격은 커맨드 단계마다 클립이 달라진다
        private readonly Dictionary<string, AnimationClip> _clips = new();
        private AnimationType _current;
        private CancellationTokenSource _animationEndCts;
        private ObjectContext _objectContext;
        private ObjectData _objectData;
        //공격 예고가 없을 때의 스프라이트 색 (Object 표의 Tint, 없으면 흰색). 예고가 끝나면 이 색으로 돌아간다
        private Color _baseColor = Color.white;
        //공중 몸통(Fly)을 세로 속도로 고르는 중 마지막 프레임에 머문 시간(초)
        private float _flyLastFrameTime;
        //이번 모션의 재생 속도 (공중 점프 모션을 솟는 시간에 맞출 때. 다음 모션을 틀면 다시 정한다)
        private float _playSpeed = 1f;
        #endregion

        #region Init
        public async UniTask Init(ObjectContext objectContext, ObjectData objectData)
        {
            _objectContext = objectContext;
            _objectData = objectData;

            if (!TryGetComponent(out _animator))
                _animator = gameObject.AddComponent<Animator>();
            _animator.applyRootMotion = false;

            if (!TryGetComponent(out _spriteRenderer))
                _spriteRenderer = gameObject.AddComponent<SpriteRenderer>();
            _spriteRenderer.flipX = _objectContext.Direction == Direction.Left;
            //같은 그림을 쓰는 오브젝트를 색으로 구분한다 (Object 표의 Tint, r,g,b 0~1). 빈칸(0,0,0)이면 원래 색 그대로 둔다
            if (objectData.Tint != Vector3.zero)
                _baseColor = new Color(objectData.Tint.x, objectData.Tint.y, objectData.Tint.z);
            _spriteRenderer.color = _baseColor;

            _graph = PlayableGraph.Create($"AnimGraph_{objectData.Id}");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            _output = AnimationPlayableOutput.Create(_graph, "Animation", _animator);

            await LoadClips(objectData);
            //상태들이 mori-kit 모션을 쓸지 고를 수 있게 어떤 클립이 있는지 알려준다
            _objectContext.SetAnimationLookup((animType, variant) => _clips.ContainsKey(GetAssetName(animType, variant)));

            _graph.Play();
            Play(AnimationType.Idle);

            //그래프와 클립이 준비된 뒤에 구독한다. 먼저 구독하면 로드를 기다리는 동안 들어온 요청이 빈 그래프로 들어간다
            _objectContext.OnDirectionChanged += OnDirectionChanged;
            _objectContext.OnAnimationChanged += Play;
            _objectContext.OnTelegraphChanged += OnTelegraphChanged;
        }
        #endregion

        #region LifeCycle
        //공중 몸통(Fly)은 시간이 아니라 세로 속도로 프레임을 고른다 (mori-kit hero-air)
        private void LateUpdate()
        {
            //재생 속도 배율 (박 맞추기가 휘두르기를 아주 조금 늦출 때 × 이번 모션에 맞춘 속도). 공중 몸통은 아래에서 프레임을 직접 고른다
            if (_current != AnimationType.Fly && _currentPlayable.IsValid())
            {
                double speed = _objectContext.AnimationSpeed * _playSpeed;
                if (Math.Abs(_currentPlayable.GetSpeed() - speed) > 0.0001) _currentPlayable.SetSpeed(speed);
            }
            if (_current != AnimationType.Fly || !_currentPlayable.IsValid()) return;

            var clip = _currentPlayable.GetAnimationClip();
            int frameCount = Mathf.Max(1, Mathf.RoundToInt(clip.length / FlyFrameStep));
            float velocityY = _objectContext.VelocityY;
            int index = GetFlyFrameIndex(frameCount, velocityY);
            _currentPlayable.SetSpeed(0);
            _currentPlayable.SetTime((index + 0.5f) * FlyFrameStep);

            //오래 떨어지면 긴 낙하 루프(Fall)로. Fall 클립이 없으면 마지막 프레임에 그대로 둔다
            if (index >= frameCount - 1 && velocityY < FallAnimationSpeed && _clips.ContainsKey(GetAssetName(AnimationType.Fall, 0)))
            {
                _flyLastFrameTime += Time.deltaTime;
                if (_flyLastFrameTime >= FallLoopDelay)
                    _objectContext.SetAnimation(AnimationType.Fall);
            }
            else _flyLastFrameTime = 0f;
        }

        private void OnDestroy()
        {
            if (_objectContext != null)
            {
                _objectContext.OnDirectionChanged -= OnDirectionChanged;
                _objectContext.OnAnimationChanged -= Play;
                _objectContext.OnTelegraphChanged -= OnTelegraphChanged;
            }

            _animationEndCts?.Cancel();
            _animationEndCts?.Dispose();

            if (_graph.IsValid())
                _graph.Destroy();
        }
        #endregion

        #region Public
        /// <summary>Order in Layer</summary>
        public void SetSortingOrder(int sortingOrder) => _spriteRenderer.sortingOrder = sortingOrder;
        #endregion

        #region Event Handlers
        private void OnDirectionChanged(Direction direction)
        {
            _spriteRenderer.flipX = direction == Direction.Left;
        }

        /// <summary>
        /// 공격 예고를 색으로 알린다. 예고 모션이 따로 없어서, 예고하는 동안 스프라이트에 공격 종류의 색을 섞어 둔다.
        /// 원래 색을 조금 남겨서 같은 그림을 쓰는 오브젝트끼리의 구분(Tint)이 예고 중에도 보이게 한다
        /// </summary>
        private void OnTelegraphChanged(AttackTelegraph telegraph)
        {
            _spriteRenderer.color = telegraph == AttackTelegraph.None
                ? _baseColor
                : Color.Lerp(_baseColor, GetTelegraphColor(telegraph), TelegraphTintStrength);
        }

        public void Play(AnimationType animType, int variant = 0, Action notifyAnimationEnd = null)
        {
            //이번 모션을 맞출 시간 (공중 점프 모션). 클립이 없어도 한 번 쓰고 지운다
            float fitDuration = _objectContext.ConsumeAnimationFit();
            string assetName = GetAssetName(animType, variant);
            if (!_clips.TryGetValue(assetName, out var clip))
            {
                //번호가 붙은 클립은 테이블이 쓰겠다고 지정한 것이므로 조용히 넘기지 않는다
                if (variant > 0)
                    Debug.LogError($"Animation {AssetPathAnimation}{assetName}{AssetExtensionAnimation} not found");
                //클립이 없으면 기다릴 것이 없으므로 바로 끝난 것으로 알린다.
                //알리지 않으면 끝나기를 기다리는 쪽이 멈춘다 (쓰러지는 모션이 없는 오브젝트가 사라지지 않는다)
                notifyAnimationEnd?.Invoke();
                return;
            }

            if (_currentPlayable.IsValid())
                _currentPlayable.Destroy();

            _animationEndCts?.Cancel();
            _animationEndCts?.Dispose();
            _animationEndCts = null;

            //맞출 시간이 있으면 그 시간에 끝나게 빠르게 튼다 (원래보다 느리게는 틀지 않는다)
            _playSpeed = fitDuration > 0f ? Mathf.Clamp(clip.length / fitDuration, 1f, AirJumpAnimationMaxSpeed) : 1f;
            if (!clip.isLooping && notifyAnimationEnd != null)
            {
                _animationEndCts = new CancellationTokenSource();
                //빨라진 만큼 끝났다는 알림도 빨리 온다 (박 맞추기 속도도 함께)
                float playSpeed = Mathf.Max(0.05f, _playSpeed * _objectContext.AnimationSpeed);
                WaitForAnimationEnd(clip.length / playSpeed, notifyAnimationEnd, _animationEndCts.Token).Forget();
            }

            _current = animType;
            _flyLastFrameTime = 0f;
            _currentPlayable = AnimationClipPlayable.Create(_graph, clip);
            _currentPlayable.SetSpeed(_playSpeed * _objectContext.AnimationSpeed);
            _output.SetSourcePlayable(_currentPlayable);
        }
        #endregion

        #region Private
        /// <summary>
        /// 공중 몸통 프레임 고르기 (mori-kit AirIndex). 오름 = 점프 초속 → 정점 사이를 앞쪽 프레임에, 낙하 = 정점 → 최대 낙하 속도 사이를 뒤쪽 프레임에, |세로 속도| ≤ FlyApexBand는 가운데(정점)
        /// </summary>
        private static int GetFlyFrameIndex(int frameCount, float velocityY)
        {
            if (frameCount <= 1) return 0;
            int mid = (frameCount - 1) / 2;
            if (Mathf.Abs(velocityY) <= FlyApexBand) return mid;
            if (velocityY > 0f)
            {
                if (mid <= 0) return 0;
                float rise = (JumpPower - velocityY) / Mathf.Max(0.0001f, JumpPower - FlyApexBand);
                return Mathf.Clamp(Mathf.FloorToInt(Mathf.Clamp(rise, 0f, 0.9999f) * mid), 0, mid - 1);
            }
            int low = mid + 1, count = frameCount - low;
            if (count <= 0) return frameCount - 1;
            float fall = (-FlyApexBand - velocityY) / Mathf.Max(0.0001f, MaxFallSpeed - FlyApexBand);
            return Mathf.Clamp(low + Mathf.FloorToInt(Mathf.Clamp(fall, 0f, 0.9999f) * count), low, frameCount - 1);
        }

        /// <summary>이 오브젝트가 쓸 클립을 전부 미리 받아둔다</summary>
        private async UniTask LoadClips(ObjectData objectData)
        {
            var assetManager = Global.Instance.AssetManager;
            var loadTasks = new List<UniTask>();
            //애니메이션이 없는 오브젝트도 있으므로 번호 없는 기본 클립은 없어도 에러로 보지 않는다
            foreach (AnimationType animType in Enum.GetValues(typeof(AnimationType)))
                loadTasks.Add(LoadClip(assetManager, GetAssetName(animType, 0), logOnMissing: false));

            //공격은 커맨드 단계마다 다른 클립을 쓰므로 테이블에 적힌 번호만큼 더 받아둔다.
            //테이블이 번호를 지정했는데 클립이 없으면 만들다 만 것이므로 에러로 알린다
            //공격 뒤 준비 모션은 몇 번째 타였는지에 따라 따로 그린다 (mori-kit hero-ready-attack1~3). 없으면 받지 않는다
            for (int variant = 1; variant <= ReadyAttackVariantCount; variant++)
                loadTasks.Add(LoadClip(assetManager, GetAssetName(AnimationType.ReadyAttack, variant), logOnMissing: false));

            var animations = Global.Instance.TableManager.AttackCommandRecord.GetAnimations(objectData);
            if (animations != null)
            {
                foreach (int variant in animations)
                    loadTasks.Add(LoadClip(assetManager, GetAssetName(AnimationType.Attack, variant), logOnMissing: true));
            }

            await UniTask.WhenAll(loadTasks);
        }

        private async UniTask LoadClip(AssetManager assetManager, string assetName, bool logOnMissing)
        {
            var clip = await assetManager.LoadAssetAsync<AnimationClip>(LoadTarget.Animation, assetName, logOnMissing);
            if (clip == null) return;
            _clips[assetName] = clip;
        }

        /// <summary>Attack1, Attack2처럼 번호가 붙은 클립의 에셋 이름. 번호가 0이면 번호 없는 기본 클립</summary>
        private string GetAssetName(AnimationType animType, int variant)
        {
            string name = animType.ToString().ToLower();
            return variant > 0 ? $"{_objectData.Id}/{name}{variant}" : $"{_objectData.Id}/{name}";
        }

        private async UniTaskVoid WaitForAnimationEnd(float duration, Action notifyAnimationEnd, CancellationToken cancellationToken)
        {
            await UniTask.Delay(TimeSpan.FromSeconds(duration), cancellationToken: cancellationToken);
            notifyAnimationEnd?.Invoke();
        }
        #endregion
    }
}
