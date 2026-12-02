using System;
using System.Collections.Generic;
using Common;
using Generated.Table;
using UnityEngine;
using AttackType = Common.GameDefine.AttackType;
using ObjectType = Common.GameDefine.ObjectType;
using Direction = Common.GameDefine.Direction;
using AnimationType = Common.GameDefine.AnimationType;
using EffectType = Common.GameDefine.EffectType;
using ActionType = Common.GameDefine.ActionType;
using Team = Common.GameDefine.Team;
using DamageResult = Common.GameDefine.DamageResult;
using StatType = Common.GameDefine.StatType;
using StatusTrait = Common.GameDefine.StatusTrait;
using AttackTelegraph = Common.GameDefine.AttackTelegraph;


namespace InGame.Context
{
    public class ObjectContext
    {
        #region Init
        public ObjectContext(ObjectData objectData, Team team, BattleContext battle)
        {
            Battle = battle;
            //오브젝트 타입은 테이블 데이터에서 결정한다
            ObjectType = objectData.IsCharacter ? ObjectType.Character : ObjectType.Object;
            ObjectData = objectData;
            Team = team;
            //하이어라키의 오브젝트 이름과 같게 지어서 로그에서 같은 대상으로 읽히게 한다
            StatusEffects = new StatusEffects(Global.Instance.TableManager, $"{team}_{objectData.Id}");
            if (ObjectType is ObjectType.Character)
            {
                var character = Global.Instance.TableManager.CharacterRecord.GetRecord(objectData.Id);
                if (character == null)
                {
                    Debug.LogError($"Object {objectData.Id} has no character record");
                    return;
                }
                CharacterData = character;
                //Hp가 0이면 등장하자마자 쓰러진 캐릭터가 된다. 표의 칸을 비워둔 경우다
                if (character.Hp <= 0)
                    Debug.LogError($"Character {objectData.Id} : Hp must be greater than 0.");
                //전투는 Hp를 가득 채운 채로 시작한다
                Hp = character.Hp;

                //타고난 상태 효과(늘 경직 면역인 보스 등). 빈칸은 0 하나로 읽히므로 건너뛴다
                foreach (long effectId in character.StatusEffects)
                {
                    if (effectId != 0)
                        StatusEffects.Add(effectId);
                }
            }
        }
        #endregion

        #region Data
        //전투 전체가 같이 쓰는 상태와 이벤트. 이 오브젝트의 컴포넌트가 박자, 타격감, 소리, 화면에 닿을 때 거친다
        public BattleContext Battle { get; }
        public ObjectType ObjectType { get; private set; }
        public Team Team { get; private set; }

        public ObjectData ObjectData {get; private set;}
        public CharacterData CharacterData {get; private set;}

        //보스 이름 (Character 표의 Boss 칸). 보스가 아니면 비어 있다. 이 이름으로 Boss 표에서 보스의 설계를 찾는다
        public string BossName => CharacterData?.Boss ?? string.Empty;
        public bool IsBoss => !string.IsNullOrEmpty(BossName);
        #endregion

        #region Status
        //전투 수치는 캐릭터만 가진다 (Character 표). 캐릭터가 아닌 오브젝트는 모두 0이다.
        //공격력과 방어력은 표의 값에 걸려 있는 상태 효과를 반영해서 읽는다. 최대 Hp는 표의 값 그대로다
        public int MaxHp => CharacterData?.Hp ?? 0;
        public int Hp { get; private set; }
        //Hp가 바뀌었다 (지금 Hp, 최대 Hp)
        public event Action<int, int> OnHpChanged;
        //Hp가 0이 되었다. 0이 되는 순간에 한 번만 알린다. 그 뒤에 무엇을 할지(쓰러짐)는 오브젝트가 정한다
        public event Action OnHpDepleted;
        public void SetHp(int hp)
        {
            hp = Mathf.Clamp(hp, 0, MaxHp);
            if (Hp == hp) return;

            //체력바가 남아 있으면 쓰러지지 않고 다음 체력바를 가득 채워서 이어간다. 넘친 피해는 다음 체력바로 넘기지 않는다
            if (hp == 0 && Phase < PhaseCount - 1)
            {
                Phase++;
                Hp = MaxHp;
                OnHpChanged?.Invoke(Hp, MaxHp);
                OnPhaseChanged?.Invoke(Phase);
                return;
            }

            Hp = hp;
            OnHpChanged?.Invoke(Hp, MaxHp);
            if (Hp == 0)
                OnHpDepleted?.Invoke();
        }

        //체력바의 수. 보스는 체력바 하나가 페이즈 하나라서, 마지막 체력바까지 다 깎여야 쓰러진다. 보스가 아니면 하나다
        public int PhaseCount { get; private set; } = 1;
        //지금 체력바가 몇 번째인지 (0부터)
        public int Phase { get; private set; }
        //체력바 하나가 다 깎여서 다음 체력바로 넘어갔다 (새 페이즈 번호). Hp는 이미 가득 찬 뒤에 알린다
        public event Action<int> OnPhaseChanged;
        public void SetPhaseCount(int phaseCount) => PhaseCount = Mathf.Max(1, phaseCount);

        /// <summary>
        /// 공격 종류에 맞는 공격력. 공격이 마법과 기계로 나뉘어 나가므로(AttackCommand 표의 Type) 수치도 종류마다 따로 둔다.
        /// 종류가 없으면(None) 0이다
        /// </summary>
        public int GetAttack(AttackType attackType) => attackType switch
        {
            AttackType.Magic => GetStat(StatType.MagicAttack, CharacterData?.MagicAttack ?? 0),
            AttackType.Machine => GetStat(StatType.MachineAttack, CharacterData?.MachineAttack ?? 0),
            _ => 0,
        };

        /// <summary>공격 종류에 맞는 방어력. 마법 공격은 마법 방어력으로, 기계 공격은 기계 방어력으로 받는다</summary>
        public int GetDefense(AttackType attackType) => attackType switch
        {
            AttackType.Magic => GetStat(StatType.MagicDefense, CharacterData?.MagicDefense ?? 0),
            AttackType.Machine => GetStat(StatType.MachineDefense, CharacterData?.MachineDefense ?? 0),
            _ => 0,
        };

        //표의 기본값에 걸려 있는 상태 효과를 반영한다. 곱하기 보정으로 소수가 나오면 반올림한다
        private int GetStat(StatType stat, int baseValue) => Mathf.RoundToInt(StatusEffects.Apply(stat, baseValue));
        #endregion

        #region Status Effect
        //걸려 있는 상태 효과(버프, 디버프, 타고난 특성). 걸고 푸는 것도 이쪽으로 한다
        public StatusEffects StatusEffects { get; }
        #endregion

        #region Direction
        //캐릭터가 보고 있는 방향
        public Direction Direction { get; private set; } = Direction.Right;
        public event Action<Direction> OnDirectionChanged;
        public void SetDirection(Direction direction)
        {
            //공격 중에는 몸이 묶여 있으므로 보는 방향도 돌리지 않는다.
            //이 잠금은 대시로 캔슬해야만 풀린다. 피격 중에도 입력이 막히므로 돌리지 않는다
            if (IsAttacking || IsDamaged) return;
            if (Direction == direction) return;
            Direction = direction;
            OnDirectionChanged?.Invoke(direction);
        }

        /// <summary>
        /// 공격 한 타가 시작될 때 방향을 다시 잡는다 (mori-kit: 콤보 도중에도 다음 타는 누르고 있는 방향으로 휘두른다).
        /// 공격 중 잠금을 이때만 건너뛴다. 피격 중에는 돌리지 않는다
        /// </summary>
        public void AimAttack(Direction direction)
        {
            if (IsDamaged || Direction == direction) return;
            Direction = direction;
            OnDirectionChanged?.Invoke(direction);
        }

        /// <summary>
        /// 오른쪽을 보는 기준으로 적은 오프셋을 지금 보는 방향에 맞춰 뒤집는다.
        /// 테이블 값은 전부 오른쪽 기준으로 적으므로 쓰는 쪽에서 부호를 따지지 않는다
        /// </summary>
        public Vector2 GetDirectionalOffset(Vector2 offset)
        {
            if (Direction == Direction.Left)
                offset.x = -offset.x;
            return offset;
        }
        #endregion

        #region Collider
        //오브젝트 원점(발밑)에서 콜라이더 중점까지의 오프셋
        public Vector2 ColliderOffset => GetDirectionalOffset(ObjectData.ColliderOffset);

        //피격 판정의 크기와 오프셋. 지금은 본체 콜라이더와 같은 값을 쓴다.
        //본체와 따로 맞춰야 하는 캐릭터가 생기면 Object 테이블에 컬럼을 추가하고 여기만 바꾼다
        public Vector2 HurtBoxSize => ObjectData.ColliderSize;
        public Vector2 HurtBoxOffset => ColliderOffset;
        #endregion

        #region Move
        //시나리오가 정한 시간에 맞춰 걷게 할 때 쓰는 속도. 0이면 테이블의 MoveSpeed를 쓴다.
        //이동 입력이 들어올 때 속도를 정하므로, 이동 입력을 내기 전에 바꿔야 적용된다
        public float MoveSpeedOverride { get; private set; }
        //테이블 걸음 속도에 곱하는 배율 (이동 속도 테스트 키 등). 시나리오가 시간을 정한 이동(Override)에는 곱하지 않는다. 그 시간에 도착해야 하기 때문이다
        public float MoveSpeedMultiplier { get; private set; } = 1f;
        public float MoveSpeed => MoveSpeedOverride > 0f ? MoveSpeedOverride : ObjectData.MoveSpeed * MoveSpeedMultiplier;
        //걸음 속도가 느려졌다 (새 걸음 속도). 빠르게 걷던 속도가 남아 있으면 걸음 속도를 넘어선 채로 한참 미끄러지므로, 몸을 움직이는 쪽이 받아서 맞춘다
        public event Action<float> OnMoveSpeedLowered;
        public void SetMoveSpeedOverride(float speed)
        {
            float previous = MoveSpeed;
            MoveSpeedOverride = Mathf.Max(0f, speed);
            NotifyIfMoveSpeedLowered(previous);
        }

        public void SetMoveSpeedMultiplier(float multiplier)
        {
            float previous = MoveSpeed;
            MoveSpeedMultiplier = Mathf.Max(0f, multiplier);
            NotifyIfMoveSpeedLowered(previous);
        }

        private void NotifyIfMoveSpeedLowered(float previous)
        {
            if (MoveSpeed < previous)
                OnMoveSpeedLowered?.Invoke(MoveSpeed);
        }

        //이동
        public event Action<float> OnMoveVelocityChanged;
        public void SetMoveVelocity(float velocityX) => OnMoveVelocityChanged?.Invoke(velocityX);

        //점프
        public event Action<float> OnJumpVelocityChanged;
        public void SetJumpVelocity(float velocityY) => OnJumpVelocityChanged?.Invoke(velocityY);

        //공중 점프. 지상 점프와 달리 directionX 쪽(-1 / 1)으로 밀어주면서 뛰고, 잠깐 중력을 덜 받는다
        public event Action<float> OnAirJump;
        public void RequestAirJump(float directionX) => OnAirJump?.Invoke(directionX);

        //땅에 있는지
        //지금 세로 속도. 몸(PhysicsController)이 매 물리 스텝 남긴다. 공중 모션(Fly → Fall)을 고를 때 본다
        public float VelocityY { get; private set; }
        //지금 발 위치. 몸(PhysicsController)이 매 물리 스텝 남긴다 (근접 카운터 거리를 잴 때 쓴다)
        public Vector2 Position { get; private set; }
        public void SetPosition(Vector2 position) => Position = position;
        //지금 들어오는 공격을 낸 쪽의 몸 가운데. 판정이 RequestDamage 바로 전에 알려준다
        public Vector2 IncomingAttackerPosition { get; private set; }
        public void SetIncomingAttacker(Vector2 position)
        {
            IncomingAttackerPosition = position;
            IncomingAttackerTime = Time.time;
        }
        //IncomingAttackerPosition을 받은 시각 (넉백 방향을 정할 때 오래된 위치는 쓰지 않는다)
        public float IncomingAttackerTime { get; private set; } = float.NegativeInfinity;
        //이번 카운터가 근접 카운터였는지 (받아낼 때 상대가 NearCounterDistance 안). 반격의 경직을 늘린다
        public bool IsNearCounter { get; private set; }
        public void SetNearCounter(bool near) => IsNearCounter = near;
        //굳는 시간을 직접 정한다 (카운터 크래시처럼 맞지 않고 굳을 때)
        public void SetStaggerDuration(float seconds) => StaggerDuration = Mathf.Max(0f, seconds);
        public void SetVelocityY(float velocityY) => VelocityY = velocityY;

        public bool IsGrounded { get; private set; } = true;
        public event Action<bool> OnGroundedChanged;
        public void SetGrounded(bool grounded)
        {
            if (IsGrounded == grounded) return;
            IsGrounded = grounded;
            OnGroundedChanged?.Invoke(grounded);
        }

        //가능한 점프 횟수
        public int JumpCount { get; private set; }
        public event Action<int> OnJumpCountChanged;

        public bool SetJumpCount(int jumpCount)
        {
            if (JumpCount == jumpCount || jumpCount < 0)
                return false;
            JumpCount = jumpCount;
            OnJumpCountChanged?.Invoke(JumpCount);
            return true;
        }
        #endregion

        #region Dash
        //대시 중인지
        public bool IsDashing { get; private set; }
        public event Action<bool> OnDashingChanged;
        public void SetDashing(bool dashing)
        {
            if (IsDashing == dashing) return;
            IsDashing = dashing;
            OnDashingChanged?.Invoke(dashing);
        }

        //대시
        public event Action<Vector2> OnDashVelocityChanged;
        public void SetDashVelocity(Vector2 velocity) => OnDashVelocityChanged?.Invoke(velocity);

        //대시 중 대시 재입력 (연속 대시)
        public event Action OnDashRestart;
        public void RequestDashRestart() => OnDashRestart?.Invoke();
        #endregion

        #region Action
        //Action 상태에서 무엇을 할지. 상태를 바꾸기 전에 정해둔다
        public ActionType ActionType { get; private set; }
        public void SetActionType(ActionType actionType) => ActionType = actionType;
        #endregion

        #region Attack
        //공격 중인지. 공격이 끝날 때까지 제자리에 묶어둔다
        public bool IsAttacking { get; private set; }
        public event Action<bool> OnAttackingChanged;
        public void SetAttacking(bool attacking)
        {
            if (IsAttacking == attacking) return;
            IsAttacking = attacking;
            OnAttackingChanged?.Invoke(attacking);
        }

        //지금 나갈 공격. 어떤 애니메이션을 얼마나, 어떤 판정 박스로 휘두를지는 전부 여기 들어있다.
        //한 번의 커맨드에 마법과 기계가 같이 나가므로 타입별로 한 줄씩 들어온다.
        //Action 상태로 들어가기 전에 정해둔다
        public IReadOnlyList<AttackCommandData> AttackCommands { get; private set; }
        public void SetAttackCommands(IReadOnlyList<AttackCommandData> attackCommands) => AttackCommands = attackCommands;

        /// <summary>
        /// 지금 나가는 공격이 맞았을 때 맞은 쪽에 넘길 것을 만든다. 위력은 그 종류의 공격 줄에 적힌 Damage(AttackCommand 표)에
        /// 공격력을 더한 값이고, 경직 시간은 그 줄의 Stagger다. 반격은 카운터로 받아낼 수 없다.
        /// 지금 공격에 그 종류의 줄이 없으면 공격력만 있고 굳히지 않는 공격이 된다
        /// </summary>
        public AttackHit GetAttackHit(AttackType attackType)
        {
            int damage = 0;
            float stagger = 0f;
            if (AttackCommands != null)
            {
                for (int i = 0; i < AttackCommands.Count; i++)
                {
                    if ((AttackType)AttackCommands[i].Type != attackType) continue;
                    damage = AttackCommands[i].Damage;
                    stagger = AttackCommands[i].Stagger;
                    break;
                }
            }
            bool counterAttack = ActionType is ActionType.CounterAttack;
            //카운터 성공 보상 (mori-kit): 플레이어의 반격은 최소 CounterSuccessStun만큼 굳히고, 근접 카운터면 더 굳힌다
            if (counterAttack && Team == Team.Player)
                stagger = Mathf.Max(stagger, GameDefine.CounterSuccessStun + (IsNearCounter ? GameDefine.NearCounterStunBonus : 0f));
            //정박 공격(박에 맞춰 시작한 공격)은 위력이 오른다. 플레이어만 (보스는 늘 박에 맞춰 치므로 따로 올리지 않는다)
            //박 맞추기(BeatSync)가 켜져 있으면 정박에 가까운 만큼 부드럽게 오른다
            if (Team == Team.Player && Battle.BeatSync.Enabled)
                damage = Mathf.RoundToInt(damage * Battle.BeatSync.PowerMultiplier(BeatCloseness));
            else if (Team == Team.Player && IsOnBeatAttack)
                damage = Mathf.RoundToInt(damage * GameDefine.OnBeatPowerMultiplier);
            //반격은 맞은 쪽을 날려 보낸다 (넉백. 벽에 부딪히면 월 바운스)
            return new AttackHit(attackType, damage + GetAttack(attackType), stagger, counterAttack, counterAttack ? GameDefine.CounterKnockbackSpeed : 0f);
        }

        //공격의 전진. 공격은 제자리에 묶어두지만, 전진이 적힌 공격(AttackCommand 표의 AdvanceDistance)은 그 단계가 시작될 때
        //offset만큼을 duration(초)에 걸쳐 나아간다. 한 걸음 내딛는 베기부터 몸으로 밀고 가는 돌진까지 같은 방식이다.
        //offset은 보는 방향에 맞춰 뒤집은 값으로 넘긴다. 전진이 없는 단계는 0을 넘겨서 앞 단계의 전진이 남지 않게 한다
        public event Action<Vector2, float> OnAttackAdvance;
        public void StartAttackAdvance(Vector2 offset, float duration) => OnAttackAdvance?.Invoke(offset, duration);

        //공격 한 단계의 시작. 여기서 중복 히트 기록을 비운다
        public event Action OnAttackStart;
        public void StartAttack()
        {
            IsAttackHit = false;
            _attackStartTime = Time.time;
            OnAttackStart?.Invoke();
        }

        //지금 공격 단계가 시작된 시각(초). 정박 공격인지 볼 때 쓴다
        private float _attackStartTime = float.NegativeInfinity;
        //지금 공격 단계가 정박에 시작했는지 (mori-kit 결투의 박 판정). 플레이어의 정박 공격은 위력이 오른다
        public bool IsOnBeatAttack => Battle.Beat.IsOnBeat(_attackStartTime);

        //박 맞추기 (BeatSync): 이번 타격이 붙은 격자 시각(Time.time, 음수면 붙지 않음)과 누른 시각의 정확도(0 ~ 1).
        //맞는 소리를 격자 시각에 예약하고, 데미지 · 히트스톱 진하기를 정확도로 정한다
        public float BeatHitTime { get; private set; } = -1f;
        public float BeatCloseness { get; private set; }
        public void SetBeatHit(float hitTime, float closeness)
        {
            BeatHitTime = hitTime;
            BeatCloseness = closeness;
        }

        //애니메이션 재생 속도 배율 (1 = 그대로). 박 맞추기가 휘두르기를 아주 조금 늦출 때 쓴다
        public float AnimationSpeed { get; private set; } = 1f;
        public void SetAnimationSpeed(float speed) => AnimationSpeed = speed;

        //다음에 트는 모션 하나를 이 시간(초)에 맞춰 빠르게 재생한다 (공중 점프 모션). 0이면 원래 속도. AnimationPlayer가 한 번 쓰고 지운다
        public float AnimationFitDuration { get; private set; }
        public void SetAnimationFit(float duration) => AnimationFitDuration = duration;

        //이번 체공에서 더블 점프 도약 모션을 이미 틀었는지 (mori-kit: 공중에서 한 번만). 땅에 서면 지운다
        public bool IsDoubleJumpShown { get; private set; }
        public void SetDoubleJumpShown(bool shown) => IsDoubleJumpShown = shown;
        public float ConsumeAnimationFit()
        {
            float duration = AnimationFitDuration;
            AnimationFitDuration = 0f;
            return duration;
        }

        //이번 단계가 무언가를 맞췄는지. 다음 커맨드가 히트를 요구할 때 본다
        public bool IsAttackHit { get; private set; }

        //결투자 기술의 단계와 그 시작 · 끝 시각, 대응법 (애니메이션 대신 BattleStageView가 몸 표시로 보여 준다)
        public GameDefine.BossMovePhase MovePhase { get; private set; }
        public float MovePhaseStart { get; private set; }
        public float MovePhaseEnd { get; private set; }
        public GameDefine.ThreatKind MoveKind { get; private set; }
        //후딜(틈) 중인지. 이때 맞으면 데미지가 더 들어간다
        public bool IsOpen => MovePhase == GameDefine.BossMovePhase.Recovery && Time.time < MovePhaseEnd;
        public void SetMovePhase(GameDefine.BossMovePhase phase, float start, float end, GameDefine.ThreatKind kind)
        {
            MovePhase = phase;
            MovePhaseStart = start;
            MovePhaseEnd = end;
            MoveKind = kind;
        }
        public void ReportAttackHit() => IsAttackHit = true;
        //공격 버튼이 아닌 몸으로 치는 동작(보스 왕복 돌진 등)이 시작할 때 맞힘 기록을 비운다 (갈림길 Branch가 읽는다)
        public void ClearAttackHit() => IsAttackHit = false;

        //내 공격 판정이 대상에 닿아 결과가 났다 (맞힘 · 받아내짐 · 크래시 …). 대상, 결과, 닿은 곳.
        //연출(mori-kit 연출 카드 · 히트스톱 · 흔들림)이 이걸 보고 튼다
        public event Action<ObjectContext, DamageResult, Vector2> OnAttackLanded;
        public void NotifyAttackLanded(ObjectContext target, DamageResult result, Vector2 hitPoint)
            => OnAttackLanded?.Invoke(target, result, hitPoint);

        //판정 박스를 켜고 끄는 시점. 상태가 바뀔 때만 들어온다.
        //박스마다 어느 타입(마법/기계)의 판정인지 같이 넘긴다.
        //ownedByEffect면 그 타입의 이펙트가 판정을 들고 다니고, 아니면 캐릭터가 직접 들고 있는다
        public event Action<AttackHitBoxData, AttackType, bool, bool> OnAttackHitBoxActiveChanged;
        public void SetAttackHitBoxActive(AttackHitBoxData hitBox, AttackType attackType, bool active, bool ownedByEffect)
            => OnAttackHitBoxActiveChanged?.Invoke(hitBox, attackType, active, ownedByEffect);

        //공격 한 단계가 끝났다. 예약된 입력이 있으면 여기서 다음 단계를 이어붙인다
        public event Action OnAttackEnd;
        public void EndAttack() => OnAttackEnd?.Invoke();

        //공격 중 다음 단계로 이어붙이기 (연속 공격)
        public event Action OnAttackRestart;
        public void RequestAttackRestart() => OnAttackRestart?.Invoke();
        #endregion

        #region Counter
        //카운터 대기 중인지. 이 동안 맞으면 Damage로 가지 않고 카운터가 된다
        public bool IsCountering { get; private set; }
        public void SetCountering(bool countering)
        {
            IsCountering = countering;
            if (!countering) CounterHoldRemain = 0f;
        }
        //제자리 묶임(CounterPositionLock)이 끝난 뒤에도 카운터 자세가 남아 있는 시간(초). 움직이면서도 받아낸다 (mori-kit).
        //ObjectStateController가 줄이고 다 되면 자세를 푼다
        public float CounterHoldRemain { get; private set; }
        //반격(카운터 성공 뒤)이 치는 순간을 지나 후딜에 들어섰는지. 플레이어는 이때부터 대시로 반격을 끊을 수 있다 — 카운터 대시 캔슬 (2026/12/02 되살림, 기획 결정)
        public bool IsCounterAttackRecovering { get; private set; }
        public void SetCounterAttackRecovering(bool recovering) => IsCounterAttackRecovering = recovering;
        //남은 카운터 횟수. ObjectStateController가 매 물리 스텝 알려준다 (결투자가 플레이어 카운터가 비었는지 · 자기 카운터를 쓸 수 있는지 본다)
        public int CounterStack { get; private set; }
        //대시 충전 수 (ObjectStateController가 매 스텝 맞춘다. 화면 정보용)
        public int DashStack { get; private set; }
        public void SetDashStack(int stack) => DashStack = stack;
        //다음 1회가 차오른 정도 (0 ~ 1, 다 차 있으면 1). ObjectStateController가 매 스텝 맞춘다. 화면 정보용 (충전 게이지)
        public float DashCharge01 { get; private set; } = 1f;
        public float CounterCharge01 { get; private set; } = 1f;
        public void SetChargeProgress(float dash, float counter)
        {
            DashCharge01 = Mathf.Clamp01(dash);
            CounterCharge01 = Mathf.Clamp01(counter);
        }
        //맞은 뒤 잠깐 무적인지 (플레이어, mori-kit)
        private float _hurtInvincibleUntil;
        public bool IsHurtInvincible => Time.time < _hurtInvincibleUntil;
        public void SetCounterStack(int stack) => CounterStack = stack;
        public void HoldCountering(float seconds) => CounterHoldRemain = Mathf.Max(0f, seconds);
        public void TickCounterHold(float deltaTime)
        {
            if (CounterHoldRemain <= 0f) return;
            CounterHoldRemain -= deltaTime;
            if (CounterHoldRemain > 0f) return;
            SetCountering(false);
            OnCounterExpired?.Invoke();
        }
        //카운터 자세가 아무것도 받아내지 못하고 끝났다 (결투자가 빈틈으로 본다)
        public event Action OnCounterExpired;

        //Action 중 카운터 입력 (대시, 공격, 카운터 대기를 끊고 카운터 대기를 처음부터)
        public event Action OnCounterRestart;
        public void RequestCounterRestart() => OnCounterRestart?.Invoke();

        //카운터를 눌러 자세에 들어갔다 (처음 · 다시). 받아내기와 따로 나가는 카운터 공격(CounterPressStrike)이 듣는다
        public event Action OnCounterPressed;
        //한쪽 발판 위에 서 있는지 (PhysicsController가 매 스텝 정한다). 아래 + 점프면 내려간다 (mori-kit 발판 내려가기)
        public bool IsOnOneWayPlatform { get; private set; }
        public void SetOnOneWayPlatform(bool on) => IsOnOneWayPlatform = on;
        public event Action OnDropThrough;
        public void RequestDropThrough() => OnDropThrough?.Invoke();
        public void NotifyCounterPressed()
        {
            CounterPressTime = Time.time;
            OnCounterPressed?.Invoke();
        }
        //마지막으로 카운터를 누른 시각 (크래시 판정. mori-kit)
        public float CounterPressTime { get; private set; } = -99f;
        //결투자 카운터 공격이 나갈 시각 (카운터 자세 중일 때. 아니면 음수). 크래시 판정과 타이밍 링이 본다
        public float CounterAttackTime { get; private set; } = -1f;
        public void SetCounterAttackTime(float time) => CounterAttackTime = time;
        //카운터 자세에서 스스로 반격을 휘두른다 (결투자 카운터 공격. 연출)
        public event Action<Direction> OnCounterSwingRequested;
        public void RequestCounterSwing(Direction attackerSide) => OnCounterSwingRequested?.Invoke(attackerSide);
        //이만큼(초) 카운터를 쓰지 못하게 한다 (크래시 뒤 결투자)
        public event Action<float> OnCounterLockout;
        public void RequestCounterLockout(float seconds) => OnCounterLockout?.Invoke(seconds);

        //카운터 대기 중에 공격을 받아냈다. 반격할 공격(AttackCommands)과 돌아설 방향은 알리기 전에 정해둔다
        public event Action OnCounterSuccess;
        public void NotifyCounterSuccess() => OnCounterSuccess?.Invoke();
        #endregion

        #region Damage
        //피격. 맞으면 Damage 상태로 들어가서 StaggerDuration만큼 굳는다.
        //attackerSide는 맞은 쪽에서 봤을 때 공격한 쪽이 있는 방향. 카운터에 성공하면 그쪽으로 돌아서서 반격한다.
        //counterable이 false면 카운터 대기 중이어도 받아내지 못하고 그대로 맞는다
        public event Action<Direction, bool> OnDamage;
        //이번 피격을 어떻게 받았는지. 피격을 처리하는 쪽이 이벤트 안에서 남긴다
        private DamageResult _damageResult;
        //이번 피격으로 굳는 시간(초). 피격을 알리기 전에 정해둔다.
        //0이면 굳지 않는다. 맞기는 해서 Hp는 깎이지만 Damage 상태에 들어가지 않고 하던 행동을 이어간다
        public float StaggerDuration { get; private set; }

        /// <summary>
        /// 피격을 알리고 맞은 쪽이 어떻게 받았는지 돌려준다.
        /// 아무도 결과를 남기지 않으면 받을 쪽이 없다는 뜻이므로 맞지 않은 것으로 본다.
        /// 맞았을 때(Hit)만 Hp를 깎는다. 카운터로 받아냈거나 무적이면 깎지 않는다
        /// </summary>
        public DamageResult RequestDamage(Direction attackerSide, AttackHit hit)
        {
            StaggerDuration = ResolveStagger(hit);
            _damageResult = DamageResult.Ignored;
            OnDamage?.Invoke(attackerSide, hit.Counterable);
            if (_damageResult == DamageResult.Hit)
            {
                //플레이어는 맞으면 잠깐 무적 (mori-kit Hurt I-Frames)
                if (Team == Team.Player) _hurtInvincibleUntil = Time.time + GameDefine.PlayerHurtInvincibleTime;
                //결투자 기술의 후딜(틈) 중이면 더 들어간다
                int damage = CalculateDamage(hit.Type, hit.Power);
                if (IsOpen) damage = Mathf.RoundToInt(damage * GameDefine.BossOpenDamageMultiplier);
                SetHp(Hp - damage);
                //굳는 공격만 날린다. 공격한 쪽의 반대쪽으로 날아간다
                if (hit.Knockback > 0f && StaggerDuration > 0f && Hp > 0)
                {
                    float awayX = attackerSide == Direction.Left ? 1f : -1f;
                    OnKnockback?.Invoke(new Vector2(awayX * hit.Knockback, GameDefine.CounterKnockbackLift), GameDefine.KnockbackDuration);
                }
            }
            return _damageResult;
        }

        //넉백. 몸(PhysicsController)이 이 속도로 duration(초) 동안 날아간다
        public event Action<Vector2, float> OnKnockback;

        /// <summary>
        /// 카운터 크래시로 튕겨 나간다. otherSide는 부딪친 상대가 있는 방향이고, 그 반대쪽으로 날아간다.
        /// 맞은 것이 아니라서 Hp도 경직도 없다
        /// </summary>
        public void RequestCrash(Direction otherSide)
        {
            float awayX = otherSide == Direction.Left ? 1f : -1f;
            OnKnockback?.Invoke(new Vector2(awayX * GameDefine.CrashKnockbackSpeed, GameDefine.CrashKnockbackLift), GameDefine.KnockbackDuration);
            OnCrash?.Invoke();
        }
        public event Action OnCrash;

        /// <summary>
        /// 카운터 결과로 밀려나 굳는다 (mori-kit KnockedBy · StartReaction). otherSide는 부딪친 상대가 있는 쪽이고 그 반대로 날아간다.
        /// 맞은 것(Hit)이 아니라서 카운터 · 무적과 상관없이 바로 굳는다. 데미지는 ApplyDirectDamage로 따로 준다
        /// </summary>
        public void RequestKnock(Direction otherSide, float stun, float speed, float lift)
        {
            if (IsDead) return;
            StaggerDuration = Mathf.Max(0f, stun);
            OnStunRequested?.Invoke();
            if (speed <= 0f || Hp <= 0) return;
            float awayX = otherSide == Direction.Left ? 1f : -1f;
            OnKnockback?.Invoke(new Vector2(awayX * speed, lift), GameDefine.KnockbackDuration);
        }
        public event Action OnStunRequested;

        /// <summary>카운터 결과의 데미지 (방어력을 보지 않는다. mori-kit)</summary>
        public void ApplyDirectDamage(int amount)
        {
            if (amount <= 0 || IsDead || Hp <= 0) return;
            SetHp(Mathf.Max(0, Hp - amount));
        }

        //월 바운스. 넉백으로 날아가다 벽에 부딪혔다. 몸이 알려오면 더 굳고(DamageState) 데미지를 더 받는다
        public event Action OnWallBounce;

        //정해진 궤도로 나는 중 (보스의 도약 · 체공 · 내리꽂기, mori-kit). 걸음 입력 대신 커맨드가 준 속도로 움직인다.
        //gravity > 0 이면 그 중력으로 떨어지며 가로 속도만 받고, 0 이면 세로 속도까지 받는다(떠 있음)
        public bool IsScriptedMotion { get; private set; }
        public event Action<bool, float> OnScriptedMotionChanged;
        public event Action<Vector2> OnScriptedVelocity;
        public void BeginScriptedMotion(float gravity)
        {
            IsScriptedMotion = true;
            OnScriptedMotionChanged?.Invoke(true, gravity);
        }
        public void SetScriptedVelocity(Vector2 velocity)
        {
            if (IsScriptedMotion) OnScriptedVelocity?.Invoke(velocity);
        }
        public void EndScriptedMotion()
        {
            if (!IsScriptedMotion) return;
            IsScriptedMotion = false;
            OnScriptedMotionChanged?.Invoke(false, 0f);
        }
        //넉백 · 반동 중인지 (mori-kit: 이 동안은 경직 시간이 흐르지 않고, 몸이 멈춘 뒤부터 센다). PhysicsController가 정한다
        public bool IsKnockReacting { get; private set; }
        public void SetKnockReacting(bool reacting) => IsKnockReacting = reacting;
        //이번 월 바운스가 근접 월 바운스인지 (넉백을 시작한 자리 가까이에서 부딪힘. 경직을 더 준다)
        public bool IsNearWallBounce { get; private set; }
        public void SetNearWallBounce(bool near) => IsNearWallBounce = near;

        public void NotifyWallBounce()
        {
            if (Hp > 0) SetHp(Mathf.Max(1, Hp - GameDefine.WallBounceDamage));
            Debug.Log($"[월 바운스] {ObjectData.Id} : 데미지 {GameDefine.WallBounceDamage}, 경직 +{GameDefine.WallBounceStagger}초");
            OnWallBounce?.Invoke();
        }

        /// <summary>
        /// 공격의 경직 시간을 맞은 쪽의 상태 효과로 고친다. 경직 면역이면 공격이 얼마나 굳히든 0이고,
        /// 아니면 받는 경직 배율(StaggerTaken)을 곱한다.
        /// 반격은 경직 면역을 뚫는다. 늘 면역인 보스를 굳힐 수 있는 것은 보스의 공격을 받아낸 반격뿐이고, 그렇게 굳은 동안이 공격 기회다
        /// </summary>
        private float ResolveStagger(AttackHit hit)
        {
            //mori-kit 결투 규칙: 반격이 아닌 보통 공격으로는 보스도 플레이어도 굳지 않는다 (보스는 패턴을 이어가고, 플레이어는 잠깐 무적).
            //굳히는 것은 반격 · 카운터 크래시 · 월 바운스뿐이다
            if (!hit.IsCounterAttack && (IsBoss || Team == Team.Player)) return 0f;
            if (!hit.IsCounterAttack && StatusEffects.HasTrait(StatusTrait.StaggerImmune)) return 0f;
            return Mathf.Max(0f, hit.Stagger * StatusEffects.Apply(StatType.StaggerTaken, 1f));
        }

        /// <summary>
        /// 맞았을 때 깎이는 Hp. 공격한 쪽의 위력에서 맞은 쪽의 방어력을 뺀다 (마법은 마법 방어력, 기계는 기계 방어력).
        /// 방어력이 더 높으면 0이다. 음수가 되면 맞을수록 Hp가 차오른다
        /// </summary>
        public int CalculateDamage(AttackType attackType, int attackPower)
            => Mathf.Max(0, attackPower - GetDefense(attackType));

        public void ReportDamageResult(DamageResult damageResult) => _damageResult = damageResult;

        //무적인지. 무적인 동안에는 공격이 닿아도 맞지 않는다 (보스의 전투 시작 전과 페이즈 전환 중).
        //연출 중(Event)과 대시 중에도 맞지 않지만, 그쪽은 각자의 상태로 따로 본다
        public bool IsInvincible { get; private set; }
        public void SetInvincible(bool invincible) => IsInvincible = invincible;

        /// <summary>
        /// 이 오브젝트가 때린 대상에서 봤을 때 이 오브젝트가 있는 쪽. 맞은 쪽이 반격할 때 돌아설 방향이다.
        /// 거의 겹쳐서 좌우를 가릴 수 없으면 앞에 있는 대상을 때렸다고 보고 이 오브젝트가 보는 방향의 반대를 준다
        /// </summary>
        public Direction ResolveAttackerSide(Vector2 attackerPosition, Vector2 targetPosition)
        {
            float diffX = attackerPosition.x - targetPosition.x;
            if (Mathf.Abs(diffX) < GameDefine.TargetDirectionDeadZone)
                return Direction == Direction.Right ? Direction.Left : Direction.Right;
            return diffX > 0f ? Direction.Right : Direction.Left;
        }

        //피격 중인지. 피격 중에는 일반 입력이 막히고 땅에서도 공중처럼 관성을 받는다
        public bool IsDamaged { get; private set; }
        public event Action<bool> OnDamagedChanged;
        public void SetDamaged(bool damaged)
        {
            if (IsDamaged == damaged) return;
            IsDamaged = damaged;
            OnDamagedChanged?.Invoke(damaged);
        }

        /// <summary>
        /// 이 오브젝트의 공격이 대상을 맞출 수 있는지. 같은 진영은 때리지 않고, 중립(NPC)은 때리지도 맞지도 않는다.
        /// 자기 자신도 같은 진영이라 여기서 걸러진다
        /// </summary>
        public bool IsHostileTo(ObjectContext target) => IsHostileTo(target.Team);

        /// <summary>그 진영과 적대인지. 공격 판정과 AI의 추격 대상 고르기가 같은 기준을 쓴다</summary>
        public bool IsHostileTo(Team targetTeam)
            => Team != targetTeam && Team != Team.Neutral && targetTeam != Team.Neutral;
        #endregion

        #region Death
        //쓰러졌는지. 쓰러지면 Dead 상태에 묶여서 입력도 피격도 받지 않고, 쓰러지는 모션이 끝나면 사라진다
        public bool IsDead { get; private set; }
        public event Action OnDead;
        public void Die()
        {
            if (IsDead) return;
            IsDead = true;
            OnDead?.Invoke();
        }

        //쓰러지는 모션이 끝났다. 오브젝트를 없앨 때다
        public event Action OnDeathEnd;
        public void EndDeath() => OnDeathEnd?.Invoke();
        #endregion

        #region Event
        //대화 같은 연출 중인지. 연출 중에는 Event 상태에 묶여서 일반 입력을 받지 않고 맞지도 않는다
        public bool IsInEvent { get; private set; }
        public event Action<bool> OnInEventChanged;
        public void SetInEvent(bool inEvent)
        {
            if (IsInEvent == inEvent) return;
            IsInEvent = inEvent;
            OnInEventChanged?.Invoke(inEvent);
        }
        #endregion

        #region Telegraph
        //공격 예고. 보스가 휘두르기 전에 어떤 공격이 오는지 알린다. 예고가 없으면 None이다
        public AttackTelegraph Telegraph { get; private set; }
        public event Action<AttackTelegraph> OnTelegraphChanged;
        public void SetTelegraph(AttackTelegraph telegraph)
        {
            if (Telegraph == telegraph) return;
            Telegraph = telegraph;
            OnTelegraphChanged?.Invoke(telegraph);
        }

        //곧 나갈 공격의 범위 예고. 그 공격의 판정이 어디에 생길지 미리 보여줄 수 있게 공격 줄(AttackCommand 표)을 넘긴다.
        //예고를 거둘 때는 null을 넘긴다
        public event Action<IReadOnlyList<AttackCommandData>> OnAttackPreviewChanged;
        public void SetAttackPreview(IReadOnlyList<AttackCommandData> attackCommands) => OnAttackPreviewChanged?.Invoke(attackCommands);

        //보스가 지금 하고 있는 것의 이름 (패턴 이름, 회피, 페이즈 전환). 패턴이 제대로 나오는지 보려고 화면의 보스 체력바 아래에 띄운다.
        //패턴 사이에는 비어 있다. 확인용이라 예고 연출이 자리 잡으면 지울지 판단한다
        public string PatternName { get; private set; } = string.Empty;
        public void SetPatternName(string patternName) => PatternName = patternName ?? string.Empty;
        #endregion

        #region Effect
        //이펙트 재생.
        //variant는 같은 종류 안에서 몇 번째 프리팹인지를 가리킨다. Attack 1이면 Attack1 프리팹이고, 0이면 번호 없는 기본 프리팹.
        //offset은 콜라이더 중점에서 얼마나 띄울지. 오른쪽 기준으로 적은 값이면 GetDirectionalOffset을 거쳐서 넘긴다.
        //direction은 이펙트의 진행 방향이며 0이면 캐릭터가 보는 방향을 쓴다.
        //duration이 0 이하면 파티클 수명대로 재생한다.
        //attackType이 None이 아니면 그 타입의 공격 판정을 이 이펙트가 들고 다닌다
        public event Action<EffectType, int, Vector2, Vector2, float, AttackType> OnEffectPlay;
        public void PlayEffect(EffectType effectType, int variant, Vector2 offset, Vector2 direction = default,
            float duration = 0f, AttackType attackType = AttackType.None)
            => OnEffectPlay?.Invoke(effectType, variant, offset, direction, duration, attackType);

        //연출 카드(mori-kit) 재생. 이 오브젝트의 연출(FxBridge)이 받아서 튼다.
        //카운터 규칙처럼 이 오브젝트의 이벤트 밖에서 정해지는 연출(크래시, 튕김)을 틀 때 쓴다.
        //key는 카드 이름, target은 상대(없으면 null), point는 맞은 자리(월드)다
        public event Action<string, ObjectContext, Vector2> OnFxCardPlay;
        public void PlayFxCard(string key, ObjectContext target, Vector2 point) => OnFxCardPlay?.Invoke(key, target, point);
        #endregion

        #region Animation
        //현재 재생 중인 애니메이션.
        //variant는 같은 종류 안에서 몇 번째 클립인지를 가리킨다. Attack 1이면 Attack1 클립이고, 0이면 번호 없는 기본 클립
        public AnimationType Animation { get; private set; } = AnimationType.Idle;
        public event Action<AnimationType, int, Action> OnAnimationChanged;
        public void SetAnimation(AnimationType animationType, Action onAnimationEnd = null)
            => SetAnimation(animationType, 0, onAnimationEnd);
        public void SetAnimation(AnimationType animationType, int variant, Action onAnimationEnd = null)
        {
            Animation = animationType;
            AnimationVariant = variant;
            OnAnimationChanged?.Invoke(animationType, variant, onAnimationEnd);
        }
        //지금 재생 중인 애니메이션의 번호. 공격이 끝난 뒤 몇 번째 타의 준비 모션(ReadyAttack)을 틀지 볼 때 쓴다
        public int AnimationVariant { get; private set; }

        //이 오브젝트에 그 클립이 있는지. AnimationPlayer가 클립을 다 받은 뒤 알려준다.
        //mori-kit에서 옮긴 모션(대시 · 카운터 · 준비 · 긴 대기 …)은 클립이 있는 오브젝트만 쓰고, 없으면 예전 모션을 그대로 쓴다
        private Func<AnimationType, int, bool> _hasAnimation;
        public void SetAnimationLookup(Func<AnimationType, int, bool> hasAnimation) => _hasAnimation = hasAnimation;
        public bool HasAnimation(AnimationType animationType, int variant = 0) => _hasAnimation != null && _hasAnimation(animationType, variant);
        #endregion
    }
}
