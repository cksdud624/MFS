using System.Threading;
using Cysharp.Threading.Tasks;
using Generated.Table;
using InGame.Context;
using R3;
using UnityEngine;
using ObjectType = Common.GameDefine.ObjectType;
using ObjectState  = Common.GameDefine.ObjectState;
using Team = Common.GameDefine.Team;
using Direction = Common.GameDefine.Direction;
using EffectType = Common.GameDefine.EffectType;
using InGame.Component;
using InGame.Component.Controller;
#if UNITY_EDITOR
using Common.Test;
#endif

namespace InGame.Object
{
    public class ObjectBase : MonoBehaviour
    {
        #region Fields
        protected readonly ReactiveProperty<ObjectState> State = new (ObjectState.Raw);
        public ObjectState ObjectState => State.Value;

        protected InGameContext InGameContext;
        protected InputContext InputContext;
        protected ObjectContext ObjectContext;

        protected ControllerBase Controller;
        protected AnimationPlayer AnimationPlayer;
        protected EffectPlayer EffectPlayer;
        protected CameraController CameraController;
        protected PhysicsController PhysicsController;
        protected ObjectStateController ObjectStateController;
        protected HurtBox HurtBox;
        //플레이어만 가진다. 다른 오브젝트는 null
        protected PlayerUltimate PlayerUltimate;
        protected CounterPressStrike CounterPressStrike;

#if UNITY_EDITOR
        //AI 캐릭터 공격 테스트용. 플레이 중 인스펙터에서 체크한 AI만 테스트 키(EditorTestKeys)로 공격한다
        [Header("Test : AI 캐릭터 공격 테스트용")]
        [Tooltip("체크하면 테스트 키(1번)로 이 AI가 공격한다. 플레이어나 컨트롤러가 AI가 아니면 무시된다")]
        [SerializeField] private bool _aiAttackTestTarget;
#endif

        public bool IsPlayer {get; protected set;}
        //Object 테이블 번호. 시나리오가 게임에 있는 대상을 넘겨받을 때 이 번호로 찾는다
        public long ObjectId => ObjectContext.ObjectData.Id;
        //다른 오브젝트가 이 오브젝트의 상태를 볼 때 쓴다 (결투자가 플레이어의 빈틈을 본다)
        public ObjectContext Context => ObjectContext;
        //이 오브젝트의 입력 통로. 플레이어, AI와 같은 경로로 동작을 내야 하는 작업 도구가 쓴다
        public InputContext ActionInput => InputContext;
        //진영. 생성할 때 스포너가 정한다
        public Team Team => ObjectContext.Team;
        //몸통 중심(콜라이더 중점). 원점은 발밑이라 카메라가 바라볼 곳처럼 몸을 가리킬 때는 이쪽을 쓴다
        public Vector2 Center => (Vector2)transform.position + ObjectContext.ColliderOffset;
        //머리 위(콜라이더 윗변의 가운데). 말풍선이 이 위에 뜬다
        public Vector2 Top => Center + new Vector2(0f, ObjectContext.ObjectData.ColliderSize.y * 0.5f);
        public ObjectType ObjectType => ObjectContext?.ObjectType ?? ObjectType.Object;
        //지금 Hp와 체력바. 화면의 보스 체력바가 읽는다. 체력바(Phase)는 보스만 여러 개다
        public int Hp => ObjectContext.Hp;
        public int MaxHp => ObjectContext.MaxHp;
        public int Phase => ObjectContext.Phase;
        public int PhaseCount => ObjectContext.PhaseCount;
        //보스가 지금 하고 있는 것의 이름 (패턴 이름 등). 보스 체력바 아래에 띄운다. 하는 것이 없으면 비어 있다
        public string PatternName => ObjectContext.PatternName;
        //보스 이름 (Character 표의 Boss 칸). 보스전이 이 이름으로 Boss 표들에서 보스의 설계(BossDefinition)를 만든다. 보스가 아니면 비어 있다
        public string BossName => ObjectContext.BossName;
        #endregion

        #region Init
        public virtual async UniTask Init(InGameContext inGameContext, ObjectData objectData, Team team, bool isPlayer = false)
        {
            InGameContext = inGameContext;
            IsPlayer = isPlayer;
            InputContext = new ();
            ObjectContext = new(objectData, team, InGameContext.Battle);
            //같은 ID가 진영만 달리해서 나올 수 있으므로 하이어라키와 로그에서 구분되게 진영을 붙인다.
            //진영이 정해지는 곳이 여기라 스포너가 아니라 여기서 붙이고, 뒤이은 컴포넌트 Init 로그에도 반영되게 먼저 바꾼다
            name = $"{ObjectContext.Team}_{objectData.Id}";

            //애니메이션과 이펙트는 에셋을 미리 받아두느라 비동기다
            AnimationPlayer = gameObject.AddComponent<AnimationPlayer>();
            await AnimationPlayer.Init(ObjectContext, objectData);
            //레이어 프리팹: AnimationPlayer가 붙인 SpriteRenderer의 그림을 보고 따로 그릴 레이어를 띄운다. 레이어 프리팹이 없으면 아무것도 안 한다 (2026/12/02 킷 레이어 프리팹 · 프로그래머 확인 전)
            gameObject.AddComponent<SpriteLayerFollower>().Init();
            EffectPlayer = gameObject.AddComponent<EffectPlayer>();
            await EffectPlayer.Init(InGameContext, ObjectContext, objectData);
            //카메라는 플레이어만 따라간다
            if (isPlayer)
            {
                CameraController = gameObject.AddComponent<CameraController>();
                CameraController.Init();
            }
            PhysicsController = gameObject.AddComponent<PhysicsController>();
            PhysicsController.Init(ObjectContext);
            //상태 컨트롤러는 첫 상태에 들어가면서 애니메이션과 이동 속도를 바로 바꾼다.
            //그 요청을 받을 AnimationPlayer와 PhysicsController가 먼저 붙어 있어야 한다
            ObjectStateController = gameObject.AddComponent<ObjectStateController>();
            ObjectStateController.Init(InputContext, ObjectContext);

            //맞는 판정은 캐릭터가 아닌 오브젝트도 가진다. 본체와 레이어가 달라야 하므로 자식으로 둔다.
            //Rigidbody는 PhysicsController가 붙인 본체 것을 쓰므로 그 뒤에 만든다
            var hurtBoxObject = new GameObject("HurtBox");
            hurtBoxObject.transform.SetParent(transform, false);
            HurtBox = hurtBoxObject.AddComponent<HurtBox>();
            HurtBox.Init(InGameContext, ObjectContext);

            //전투에 나온 오브젝트로 등록한다. 궁극기나 카운터 공격이 범위 안의 상대를 여기서 찾고, 연출이 따라갈 대상의 번호도 여기서 받는다.
            //그래서 연출(FxBridge)보다 먼저 등록한다
            InGameContext.Battle.RegisterFighter(ObjectContext, transform);
            //mori-kit 연출(연출 카드 · 히트스톱 · 흔들림)을 이 오브젝트의 사건에 잇는다
            gameObject.AddComponent<FxBridge>().Init(ObjectContext);
            //플레이어만 가지는 전투 기능이다 (mori-kit 궁극기, 카운터를 누르면 받아내기와 따로 둘레를 한 번 치는 카운터 공격).
            //내 공격이 닿은 사건(OnAttackLanded)을 연출도 같이 받는다. 연출이 먼저 받던 순서가 바뀌지 않게 연출 뒤에 붙인다
            if (isPlayer)
            {
                PlayerUltimate = gameObject.AddComponent<PlayerUltimate>();
                PlayerUltimate.Init(InputContext, ObjectContext);
                CounterPressStrike = gameObject.AddComponent<CounterPressStrike>();
                CounterPressStrike.Init(ObjectContext);
            }

            ObjectContext.OnHpDepleted += HandleHpDepleted;
            ObjectContext.OnDeathEnd += HandleDeathEnd;
        }
        #endregion

        #region LifeCycle
        protected virtual void OnDestroy()
        {
#if UNITY_EDITOR
            EditorTestKeys.OnAIAttack -= OnTestAIAttack;
#endif
            //Init이 끝나기 전에(에셋을 받는 중에) 파괴되면 아직 만들어지지 않았을 수 있다
            if (ObjectContext != null)
            {
                ObjectContext.OnHpDepleted -= HandleHpDepleted;
                ObjectContext.OnDeathEnd -= HandleDeathEnd;
                InGameContext.Battle.UnregisterFighter(ObjectContext);
            }
            State.Value = ObjectState.Destroyed;
            //R3의 ReactiveProperty는 Dispose해야 구독자에게 완료가 전달되고 구독이 정리된다.
            //파괴 상태를 먼저 알린 뒤 닫는다. 순서가 바뀌면 구독자가 Destroyed를 받지 못한다
            State.Dispose();
        }
        #endregion

        #region Public
        /// <summary>Order in Layer. 구간이 겹치지 않도록 스포너가 정해서 넘겨준다</summary>
        public void SetSortingOrder(int sortingOrder) => AnimationPlayer.SetSortingOrder(sortingOrder);

        /// <summary>대화 같은 연출을 시작하거나 끝낸다. 연출 중에는 입력과 피격을 받지 않는다</summary>
        public void SetInEvent(bool inEvent) => ObjectContext.SetInEvent(inEvent);

        /// <summary>대상이 있는 쪽으로 돌아선다. 공격이나 피격으로 방향이 잠겨 있으면 돌지 않는다</summary>
        public void Face(Vector3 position)
        {
            float diffX = position.x - transform.position.x;
            //거의 겹쳐 있으면 좌우를 가릴 수 없으므로 보던 방향을 그대로 둔다
            if (Mathf.Abs(diffX) < Common.GameDefine.TargetDirectionDeadZone) return;
            ObjectContext.SetDirection(diffX > 0f ? Direction.Right : Direction.Left);
        }

        /// <summary>
        /// 발밑을 position으로 바로 옮긴다 (걷지 않는다). 시나리오가 연출을 시작할 자리에 세울 때 쓴다.
        /// 떨어지던 속도가 남아 있으면 옮긴 자리에서 이어서 떨어지므로 속도도 지운다
        /// </summary>
        public void Place(Vector2 position)
        {
            //Transform만 바꾸면 물리 쪽 위치는 다음 물리 스텝에야 따라오고, Rigidbody만 바꾸면 그때까지 화면과 카메라가 옛 자리를 본다
            transform.position = position;
            PhysicsController.Rigidbody.position = position;
            PhysicsController.Rigidbody.linearVelocity = Vector2.zero;
        }

        /// <summary>
        /// targetX까지 강제로 걸어가게 한다. 플레이어와 AI가 쓰는 입력 경로(InputContext)를 그대로 타므로 이동, 방향, 애니메이션이 같이 따라온다.
        /// seconds가 0보다 크면 그 시간에 도착하도록 속도를 맞추고, 0이면 자기 걸음 속도(MoveSpeed)로 간다.
        /// 컨트롤러(플레이어 입력, AI)가 붙어 있으면 도착할 때까지 멈춰둔다. 같은 InputContext에 쓰면 서로 덮어써서 도착하지 못한다
        /// </summary>
        public async UniTask MoveTo(float targetX, float seconds, CancellationToken cancellationToken)
        {
            float startDiffX = targetX - transform.position.x;
            if (Mathf.Abs(startDiffX) <= Common.GameDefine.ScenarioArriveDistance) return;

            SuspendControl();
            //속도는 이동 입력이 들어올 때 정해지므로 첫 입력을 내기 전에 바꿔둔다
            if (seconds > 0f)
                ObjectContext.SetMoveSpeedOverride(Mathf.Abs(startDiffX) / seconds);
            try
            {
                while (true)
                {
                    float diffX = targetX - transform.position.x;
                    //빠르게 걸으면 한 물리 스텝에 목표를 지나칠 수 있다. 지나친 것도 도착으로 봐야 앞뒤로 흔들리지 않는다
                    bool passed = Mathf.Sign(diffX) != Mathf.Sign(startDiffX);
                    if (passed || Mathf.Abs(diffX) <= Common.GameDefine.ScenarioArriveDistance) return;

                    //방향이 바뀔 때만 알린다. 매 스텝 알리면 같은 입력이 반복돼서 이동 애니메이션이 처음부터 다시 돈다
                    float directionX = Mathf.Sign(diffX);
                    if (!Mathf.Approximately(InputContext.MoveDirection.x, directionX))
                    {
                        InputContext.NotifyMove(new Vector2(directionX, 0f));
                        ObjectContext.SetDirection(directionX > 0f ? Direction.Right : Direction.Left);
                    }

                    await UniTask.WaitForFixedUpdate(cancellationToken);
                }
            }
            finally
            {
                //도착하거나 취소되면 멈추고 조작을 돌려준다. 씬이 내려가며 취소된 경우에는 이미 파괴되어 있을 수 있다.
                //시나리오가 따로 멈춰둔 것은 멈춘 횟수가 따로 세어지므로 그대로 남는다
                if (this != null)
                {
                    InputContext.NotifyMove(Vector2.zero);
                    //입력을 비우기만 하면 감속하는 동안 더 걸어가서 정한 자리를 지나친다. 연출의 자리는 정확해야 하므로 바로 세운다
                    PhysicsController.StopHorizontal();
                    ObjectContext.SetMoveSpeedOverride(0f);
                    ResumeControl();
                }
            }
        }

        /// <summary>
        /// 조작(플레이어 입력)이나 AI를 멈춘다. 시나리오가 강제로 제어할 때 쓴다. 컨트롤러가 없으면(NPC) 할 일이 없다.
        /// 멈춘 만큼 ResumeControl을 불러야 다시 켜진다
        /// </summary>
        public void SuspendControl()
        {
            if (Controller != null)
                Controller.Suspend();
        }

        public void ResumeControl()
        {
            if (Controller != null)
                Controller.Resume();
        }

        /// <summary>
        /// 이 오브젝트가 들고 있는 이펙트를 띄운다. 판정 없이 연출로만 나간다.
        /// offset은 오른쪽을 보는 기준이고 보는 방향에 맞춰 뒤집는다. duration이 0이면 프리팹 수명대로 재생한다
        /// </summary>
        public void PlayEffect(EffectType effectType, int variant, Vector2 offset, float duration)
            => ObjectContext.PlayEffect(effectType, variant, ObjectContext.GetDirectionalOffset(offset), duration: duration);

        /// <summary>
        /// 컨트롤러를 붙인다. 플레이어는 입력, 나머지는 일반 AI다.
        /// 보스도 처음에는 일반 AI가 붙고, 보스전이 시작될 때 보스 AI로 바꾼다 (BossBattleController.Begin → ReplaceController)
        /// </summary>
        public void AttachController()
        {
            if(Controller != null)
            {
                Debug.LogWarning("Controller is already attached.");
                return;
            }

            if (IsPlayer)
                SetController(gameObject.AddComponent<ControllerPlayer>());
            else
                SetController(gameObject.AddComponent<ControllerAI>());
        }

        /// <summary>
        /// 컨트롤러를 T로 바꾼다. 이미 T면 그대로 두고, 다른 컨트롤러가 붙어 있으면 떼어내고 새로 붙인다. 붙어 있는 T를 돌려준다.
        /// 떼어낸 컨트롤러는 하던 이동 입력을 비우고 나간다(ControllerBase.Dispose). 멈춰 있던 것(시나리오의 Suspend)은 새 컨트롤러로 넘어가지 않는다
        /// </summary>
        public T ReplaceController<T>() where T : ControllerBase
        {
            if (Controller is T current) return current;

            DetachController();
            var controller = gameObject.AddComponent<T>();
            SetController(controller);
            return controller;
        }

        public void DetachController()
        {
            if(Controller == null) return;
#if UNITY_EDITOR
            EditorTestKeys.OnAIAttack -= OnTestAIAttack;
#endif
            Controller.Dispose();
            Destroy(Controller);
            Controller = null;
        }
        #endregion

        #region Event Handlers
        /// <summary>
        /// Hp가 0이 되었다. 쓰러지는 모션을 한 뒤 사라진다.
        /// 플레이어는 쓰러진 뒤의 처리(다시 시작 등)가 아직 없어서 알리기만 하고 계속 움직일 수 있게 둔다
        /// </summary>
        private void HandleHpDepleted()
        {
            if (IsPlayer)
            {
                Debug.Log("[전투] 플레이어 사망");
                return;
            }

            Debug.Log($"[전투] {name} 사망");
            //쓰러지는 동안 AI가 입력을 내지 않게 한다. 그대로 사라지므로 다시 켜지 않는다
            SuspendControl();
            ObjectContext.Die();
        }

        //쓰러지는 모션이 끝났다. 생성한 쪽(스포너)이 목록에서 빼고 없애도록 알린다
        private void HandleDeathEnd() => InGameContext.NotifyObjectDefeated(this);
        #endregion

        #region Private
        private void SetController(ControllerBase controller)
        {
            Controller = controller;
            Controller.Init(InGameContext, InputContext, ObjectContext);
#if UNITY_EDITOR
            if (Controller is ControllerAI)
                EditorTestKeys.OnAIAttack += OnTestAIAttack;
#endif
        }
        #endregion

        #region Editor
#if UNITY_EDITOR
        /// <summary>
        /// AI 캐릭터 공격 테스트용. 인스펙터에서 체크한 AI만 대상 쪽으로 돌아서서 공격을 누르고,
        /// 공격 중에 다시 누르면 다음 단계로 이어진다.
        /// AI가 직접 누르는 것과 같은 경로라 피격 중처럼 공격이 막히는 조건도 그대로 따른다
        /// </summary>
        private void OnTestAIAttack()
        {
            if (!_aiAttackTestTarget) return;
            if (Controller is not ControllerAI controllerAI) return;
            controllerAI.FaceTarget();
            controllerAI.RequestAttack();
        }
#endif
        #endregion
    }
}
