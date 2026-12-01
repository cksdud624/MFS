using System.Collections.Generic;
using InGame.Battle;
using InGame.Battle.Feel;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Planning
{
    /// <summary>
    /// 결투자의 머리 (mori-kit 결투자 AI를 메인 보스 구조에 옮긴 것). 보스 상태 머신이 판단을 묻는다.
    ///  · 패턴은 마디 첫 박 근처에서만 시작하고, 마디마다 쉬는 확률 · 패턴 뒤 숨 쉴 마디가 있다
    ///  · 쉬는 동안 자연 이동: 다가가기 · 물러나기 · 버티기를 몇 박씩 유지, 멀면 대시로 붙기, 구석이면 플레이어 머리 위로 넘어가기
    ///  · 빈틈 찌르기(공격이 빗나감 · 카운터 헛됨 · 방심) · 회피(맞은 뒤 · 플레이어가 대시로 붙음) · 굳음이 풀리면 물러나거나 카운터
    ///  · 카운터 심리전: 플레이어가 연타하면 반 박 단위로 카운터 자세, 같은 간격으로 계속 치면(습관) 다음 타이밍을 읽고 카운터
    /// 플레이어와 같은 입력(걷기 · 점프 · 대시 · 공격 · 카운터)만 낸다. 구석 넘어가기만 정해진 궤도를 쓴다
    /// </summary>
    public class BossBrain
    {
        #region Fields
        private readonly ControllerBossAI _boss;
        private ObjectContext _player;
        //카운터를 헛쓴 시각들 (작전이 ‘카운터 미끼’를 고를 때 본다)
        private readonly System.Collections.Generic.List<float> _counterWhiffTimes = new();
        private Transform _playerTransform;
        //발판을 뚫고 내려온 시각 (다시 내려오기까지 기다린다)
        private float _lastDropTime = -99f;
        //걷는데 제자리인 시간과 지난 위치 (낮은 턱에 걸리면 뛰어넘는다)
        private float _stuckTime;
        private float _lastWalkX;

        //자연 이동 의도 (1 다가가기 · -1 물러나기 · 0 버티기)와 유지 끝 시각
        private int _intent;
        private float _intentUntil;
        private int _lastBeat = int.MinValue;
        //미뤄 둔 반응(사람 같은 반응 늦음)
        private float _evadeAt = -1f, _punishAt = -1f, _reactCounterAt = -1f, _attackAt = -1f;
        private float _evadeCooldownUntil, _punishCooldownUntil, _whiffCooldownUntil, _habitCooldownUntil, _cornerCooldownUntil;
        private float _playerIdleTime;
        private readonly List<float> _spam = new();
        private readonly List<float> _attackTimes = new();
        //구석 넘어가기 중
        private bool _vaulting;
        private float _vaultVelocityX, _vaultStart;
        //다음 마디는 쉬는지
        private int _restBars;
        private int _lastBar = int.MinValue;
        //결투자 카운터 공격 (mori-kit): 자세를 잡은 뒤 스스로 칠 시각, 가만히 맞았는지 볼 시각(판정 창 끝), 지난 스텝의 자세
        private float _counterAttackAt = -1f, _counterHitAt = -1f;
        private bool _wasCountering, _swinging;

        #endregion

        #region Init
        public BossBrain(ControllerBossAI boss)
        {
            _boss = boss;
            _restBars = BossFirstRestBars;
            //결투자의 카운터가 성공하면 굳은 플레이어를 쫓아가 친다 (추격)
            if (_boss.Context != null) _boss.Context.OnCounterSuccess += HandleBossCounterSuccess;
        }

        public void Watch(ObjectContext player, Transform playerTransform)
        {
            Unwatch();
            _player = player;
            _playerTransform = playerTransform;
            if (_player == null) return;
            _player.OnAttackStart += HandlePlayerAttackStart;
            _player.OnAttackEnd += HandlePlayerAttackEnd;
            _player.OnCounterExpired += HandlePlayerCounterExpired;
            _player.OnDashingChanged += HandlePlayerDashing;
        }

        public void Unwatch()
        {
            if (_player == null) return;
            _player.OnAttackStart -= HandlePlayerAttackStart;
            _player.OnAttackEnd -= HandlePlayerAttackEnd;
            _player.OnCounterExpired -= HandlePlayerCounterExpired;
            _player.OnDashingChanged -= HandlePlayerDashing;
            _player = null;
        }
        #endregion

        #region Public
        /// <summary>매 물리 스텝 (상태와 상관없이). 미뤄 둔 카운터는 패턴 중이어도 끊고 낸다</summary>
        public void Tick()
        {
            TickCounterAttack();
            TickDropThrough();
            if (_player != null)
                _playerIdleTime = _player.IsAttacking || _player.IsDashing || Mathf.Abs(_player.VelocityY) > 0.1f || IsPlayerMoving() ? 0f : _playerIdleTime + Time.fixedDeltaTime;

            if (_reactCounterAt >= 0f && Time.time >= _reactCounterAt)
            {
                _reactCounterAt = -1f;
                if (_boss.Context.CounterStack > 0 && !_boss.Context.IsCountering && !_boss.IsStaggered)
                {
                    _boss.InterruptForReaction();
                    _boss.StopMove();
                    _boss.FaceTarget();
                    _boss.RequestCounter();
                    Debug.Log("[결투자] 카운터 자세 (반응)");
                    _boss.Battle.ShowCueAbove(_boss.transform, CueThreatHeight + 1.4f, "!", CueStanceColor, 1.4f);
                }
            }
        }

        /// <summary>
        /// 발판에 갇히지 않게: 발판 위에 서 있는데 플레이어가 아래에 있으면 발판을 뚫고 내려온다 (플레이어의 아래 + 점프와 같은 동작).
        /// 공격 · 카운터 자세 · 굳음 · 연출 이동 중에는 하지 않는다
        /// </summary>
        private void TickDropThrough()
        {
            var context = _boss.Context;
            if (_playerTransform == null || context == null || !context.IsOnOneWayPlatform || !context.IsGrounded) return;
            if (context.IsAttacking || context.IsCountering || _boss.IsStaggered || context.IsScriptedMotion) return;
            if (Time.time - _lastDropTime < BossDropThroughCooldown) return;
            if (_playerTransform.position.y > _boss.transform.position.y - BossDropThroughHeight) return;
            _lastDropTime = Time.time;
            context.RequestDropThrough();
        }

        /// <summary>쉬기를 마치고 패턴을 시작해도 되는지: 마디 첫 박 근처이고, 이번 마디를 쉬지 않을 때</summary>
        public bool CanStartPattern()
        {
            double beat = _boss.Battle.Beat.Now;
            int bar = (int)System.Math.Floor(beat / BossBeatsPerBar + 1e-9);
            double inBar = beat - bar * BossBeatsPerBar;
            if (inBar >= BossPatternStartWindow) return false;
            if (bar == _lastBar) return false;
            _lastBar = bar;
            if (_restBars > 0)
            {
                _restBars--;
                return false;
            }
            int phase = Mathf.Clamp(_boss.Phase, 0, BossRestChance.Length - 1);
            return Random.value >= BossRestChance[phase];
        }

        /// <summary>싸우는 플레이어 (작전이 상황을 볼 때 쓴다)</summary>
        public ObjectContext PlayerContext => _player;

        /// <summary>최근 window초 안에 플레이어가 카운터를 헛쓴 횟수</summary>
        public int CountRecentCounterWhiffs(float window)
        {
            float since = Time.time - window;
            _counterWhiffTimes.RemoveAll(time => time < since);
            return _counterWhiffTimes.Count;
        }

        /// <summary>패턴을 끝까지 했다. 단계에 따라 한 마디 숨을 쉰다 (콤보로 이으면 쉬지 않는다)</summary>
        public void OnPatternFinished(bool chained)
        {
            if (chained) return;
            int phase = Mathf.Clamp(_boss.Phase, 0, BossRestAfterChance.Length - 1);
            _restBars = Random.value < BossRestAfterChance[phase] ? 1 : 0;
        }

        /// <summary>굳음이 풀렸다: 가까우면 가끔 물러난다</summary>
        public void OnRecovered()
        {
            if (!TryGetDistance(out float distance) || distance > BossRecoverDistance) return;
            //2026/11/28 : 굳음이 풀릴 때의 반응 카운터(패턴을 끊고 엇박에 나와 대응할 수 없었다)는 없앴다. 물러나기만 남긴다
            if (Random.value < BossRecoverEvadeChance) BackDash();
        }

        /// <summary>쉬는 동안의 판단 (BossIdleState가 매 스텝 부른다). 무언가를 했으면 true(그 스텝은 걷기를 건너뛴다)</summary>
        public bool TickIdle()
        {
            if (_vaulting) return TickVault();

            float now = Time.time;
            //빈틈 찌르기: 대시로 붙은 뒤 찌른다
            if (_attackAt >= 0f)
            {
                if (now < _attackAt) return true;
                _attackAt = -1f;
                _boss.StopMove();
                _boss.FaceTarget();
                _boss.RequestAttack();
                return true;
            }
            if (_evadeAt >= 0f && now >= _evadeAt) { _evadeAt = -1f; DoEvade(); return true; }
            if (_punishAt >= 0f && now >= _punishAt) { _punishAt = -1f; if (DoPunish()) return true; }

            TryGetDistance(out float distance);
            int beat = (int)System.Math.Floor(_boss.Battle.Beat.Now);
            if (beat != _lastBeat)
            {
                _lastBeat = beat;
                //구석 탈출
                if (InCorner() && distance < BossCornerTrigger && Random.value < BossCornerChance && TryVault()) return true;
                //방심 노리기 (가만히 있음 · 카운터가 빔 · 공격 중)
                if (BossPunishOpeningsEnabled && now >= _punishCooldownUntil && _punishAt < 0f && IsPlayerOpen() && distance < BossIdlePreferredDistance + BossIdleDeadZone + BossPunishRange * 0.5f)
                {
                    _punishCooldownUntil = now + BossPunishCooldown;
                    _punishAt = now + BossReactTime;
                }
                //멀면 대시로 붙기
                else if (_boss.Context.IsGrounded && distance > BossIdlePreferredDistance + BossIdleDeadZone * BossFarDashMultiplier && Random.value < BossFarDashChance)
                {
                    DashToward(_boss.GetTargetDirectionX());
                    return true;
                }
            }
            return false;
        }

        /// <summary>자연 이동의 걸음: 몇 박씩 의도를 유지하며 다가가거나 물러나거나 버틴다. 결투장 가장자리면 가운데 쪽으로 끌린다</summary>
        public void Walk()
        {
            if (!TryGetDistance(out float distance)) { _boss.StopMove(); return; }
            float toward = _boss.GetTargetDirectionX();
            float now = Time.time;
            if (now >= _intentUntil)
            {
                float want = distance > BossFarDistance ? BossIdlePreferredDistance : BossIdlePreferredDistance;
                _intent = distance > want + BossIdleDeadZone ? 1 : distance < want - BossIdleDeadZone ? -1 : 0;
                //플레이어가 카운터 자세면 섣불리 다가가지 않는다
                if (_player != null && _player.IsCountering && distance < want + BossIdleDeadZone) _intent = -1;
                _intentUntil = now + BossCommitBeats * BeatSeconds;
            }
            float velocity = _intent > 0 ? toward : _intent < 0 ? -toward * BossRetreatSpeedRatio : 0f;
            var arena = _boss.Arena;
            if (arena.width > 1f)
            {
                float half = arena.width * 0.5f;
                float offset = _boss.transform.position.x - arena.center.x;
                velocity += -Mathf.Sign(offset) * Mathf.Min(1f, Mathf.Abs(offset) / half) * BossCenterPull;
            }
            float direction = Mathf.Abs(velocity) < 0.15f ? 0f : Mathf.Sign(velocity);
            //기둥에 막히면 뛰어넘는다 (mori-kit MoveEnemy). 낭떠러지면 선다
            if (direction != 0f && _boss.IsWallAhead(direction) && !IsNearArenaEdge(direction))
            {
                if (_boss.Context.IsGrounded || _boss.Context.VelocityY < 1f) _boss.RequestJump();
            }
            else if (direction != 0f && !_boss.CanMove(direction)) direction = 0f;
            //몸 가운데보다 낮은 턱 · 계단에 걸려 걷는데도 제자리면 뛰어넘는다 (벽 판정에 안 걸리는 낮은 단차)
            float walkX = _boss.transform.position.x;
            if (direction != 0f && _boss.Context.IsGrounded && Mathf.Abs(walkX - _lastWalkX) < 0.01f) _stuckTime += Time.deltaTime;
            else _stuckTime = 0f;
            _lastWalkX = walkX;
            if (_stuckTime > BossStuckJumpTime && !IsNearArenaEdge(direction))
            {
                _stuckTime = 0f;
                _boss.RequestJump();
            }
            if (direction == 0f) _boss.StopMove();
            else
            {
                //mori-kit 자연 이동은 결투자 이동 속도 그대로 걷는다(물러날 때 0.8배, 가운데로 끌림만큼 더하고 뺌). 걷는 배율(0.45)은 박 스텝 방식에서만 쓴다
                _boss.SetSpeedFactor(Mathf.Clamp(Mathf.Abs(velocity), 0.2f, 1.3f));
                _boss.SetMoveInput(direction);
            }
            _boss.FaceTarget();
        }

        /// <summary>구석 넘어가기 · 대시 중이라 걷지 말아야 하는지</summary>
        public bool IsBusy => _vaulting || _boss.Context.IsDashing || _attackAt >= 0f;

        /// <summary>쉬기가 끝나 다른 상태로 갈 때 하던 몸짓을 정리한다</summary>
        public void StopIdle()
        {
            if (_vaulting) EndVault();
            _evadeAt = -1f;
            _punishAt = -1f;
            _attackAt = -1f;
        }
        #endregion

        #region Event Handlers
        private void HandlePlayerAttackStart()
        {
            if (_player == null || _player.ActionType == ActionType.CounterAttack) return;
            //연타 · 리듬 읽기 반응(거의 즉시 카운터 자세 · 밀쳐내기)은 꺼 두었다 (BossInstantReactionsEnabled)
            if (!BossInstantReactionsEnabled) return;
            float now = Time.time;
            //연타 대응: SpamWindow 안에 SpamHits번 치면 반 박 단위로 카운터 자세
            _spam.Add(now);
            _spam.RemoveAll(time => time < now - BossSpamWindow);
            if (_spam.Count >= BossSpamHits)
            {
                _spam.Clear();
                if (_boss.Context.CounterStack > 0 && _reactCounterAt < 0f) ScheduleCounter(BossReactLeadBeats);
                //카운터가 없으면 밀쳐낸다 (mori-kit SHOVE)
                else if (_boss.Context.CounterStack <= 0 && _reactCounterAt < 0f && _boss.StartReaction(BossShovePatternId, false))
                {
                    Debug.Log("[결투자] 밀쳐내기");
                    _boss.Battle.ShowCueAbove(_boss.transform, CueThreatHeight + 1.4f, "밀쳐내기!", CueBadColor, 1f);
                }
            }
            //습관 읽기: 같은 간격으로 계속 치면 다음 타이밍 바로 전에 카운터 자세
            _attackTimes.Add(now);
            while (_attackTimes.Count > BossHabitCount) _attackTimes.RemoveAt(0);
            if (_attackTimes.Count < BossHabitCount || now < _habitCooldownUntil || _reactCounterAt >= 0f) return;
            float first = _attackTimes[1] - _attackTimes[0];
            if (first < 0.08f || first > 1.5f) return;
            for (int i = 2; i < _attackTimes.Count; i++)
                if (Mathf.Abs(_attackTimes[i] - _attackTimes[i - 1] - first) > BossHabitTolerance) return;
            _attackTimes.Clear();
            _habitCooldownUntil = now + BossHabitCooldown;
            _reactCounterAt = now + first - BossHabitLead;
            _boss.Battle.SetThreat(_boss.transform, _reactCounterAt, ThreatKind.Counter);
            Debug.Log("[결투자] 리듬을 읽었다!");
            _boss.Battle.ShowCueAbove(_boss.transform, CueThreatHeight + 1.4f, "리듬을 읽었다!", CueStanceColor, 1f);
        }

        //공격이 빗나갔다 = 빈틈. 1박 뒤 찌른다 (반 박 단위)
        private void HandlePlayerAttackEnd()
        {
            if (_player != null && !_player.IsAttackHit) NoteWhiff();
        }

        private void HandlePlayerCounterExpired()
        {
            _counterWhiffTimes.Add(Time.time);
            NoteWhiff();
        }

        //결투자의 카운터가 성공했다 = 프리딜 찬스. 바로 쫓아가 친다 (mori-kit PUNISH)
        private void HandleBossCounterSuccess()
        {
            //스스로 휘두른 카운터 공격(연출)은 카운터 성공이 아니다
            if (_swinging) return;
            if (_player == null || _player.IsDead) return;
            //추격(굳은 플레이어를 1박 만에 쫓아가 침)은 꺼 두었다 (BossInstantReactionsEnabled)
            if (!BossInstantReactionsEnabled) return;
            if (!_boss.StartReaction(BossPunishPatternId)) return;
            Debug.Log("[결투자] 추격");
            _boss.Battle.ShowCueAbove(_boss.transform, CueThreatHeight + 1.4f, "추격 — 경직이 풀리면 바로 빠지기!", CueBadColor, 0.8f);
        }

        //플레이어가 대시로 붙어 오면 회피를 생각한다
        private void HandlePlayerDashing(bool dashing)
        {
            if (!dashing || _playerTransform == null || !TryGetDistance(out float distance)) return;
            if (distance > BossEvadeDashRange) return;
            float playerFacing = _player.Direction == Direction.Left ? -1f : 1f;
            if (Mathf.Sign(_boss.transform.position.x - _playerTransform.position.x) != playerFacing) return;
            WantEvade();
        }
        #endregion

        #region Private
        private void NoteWhiff()
        {
            //빈틈 찌르기는 꺼 두었다 (BossPunishOpeningsEnabled)
            if (!BossPunishOpeningsEnabled) return;
            float now = Time.time;
            if (now < _whiffCooldownUntil || !TryGetDistance(out float distance) || distance > BossPunishRange) return;
            if (Random.value >= BossPunishChance) return;
            //빈틈 찌르기 (mori-kit JAB): 쉬는 중이면 반 박에 맞춰 다가가 1박 뒤 찌르는 반응 패턴을 끼워 넣는다
            if (_boss.StartReaction(BossJabPatternId, false))
            {
                _whiffCooldownUntil = now + BossWhiffCooldown;
                Debug.Log("[결투자] 빈틈 찌르기");
                _boss.Battle.ShowCueAbove(_boss.transform, CueThreatHeight + 1.4f, "빈틈!", CueBadColor, 1f);
            }
        }

        //맞은 뒤 회피도 같은 길 (BossIdleState가 아니라 굳음이 풀린 뒤 OnRecovered로 들어온다)
        private void WantEvade()
        {
            float now = Time.time;
            if (now < _evadeCooldownUntil || _evadeAt >= 0f || Random.value >= BossEvadeChance) return;
            _evadeCooldownUntil = now + BossEvadeCooldown;
            _evadeAt = now + BossReactTime;
        }

        private void DoEvade()
        {
            float away = -_boss.GetTargetDirectionX();
            if (away == 0f) return;
            bool roomBack = RoomBehind() > BossBackDashRoom;
            _boss.SetMoveInput(roomBack ? away : -away);
            if (!_boss.Context.IsGrounded || !roomBack || (_player != null && _player.IsGrounded && Random.value < 0.45f))
                _boss.RequestJump();
            else
                _boss.RequestDash();
            Debug.Log("[결투자] 회피");
        }

        private bool DoPunish()
        {
            if (!TryGetDistance(out float distance)) return false;
            float toward = _boss.GetTargetDirectionX();
            if (toward == 0f) return false;
            _boss.FaceTarget();
            if (distance > BossPunishReach && _boss.Context.IsGrounded)
            {
                _boss.SetMoveInput(toward);
                _boss.RequestDash();
                _attackAt = Time.time + DashDuration + Time.fixedDeltaTime;
            }
            else _boss.RequestAttack();
            Debug.Log("[결투자] 빈틈 찌르기");
            return true;
        }

        private void BackDash()
        {
            float away = -_boss.GetTargetDirectionX();
            if (away == 0f || RoomBehind() < BossBackDashRoom) return;
            _boss.SetMoveInput(away);
            _boss.RequestDash();
        }

        private void DashToward(float direction)
        {
            if (direction == 0f) return;
            _boss.SetMoveInput(direction);
            _boss.RequestDash();
        }

        //반 박 단위로 leadBeats 뒤에 카운터 자세
        private void ScheduleCounter(float leadBeats)
        {
            double at = _boss.Battle.Beat.Now + leadBeats;
            _reactCounterAt = (float)_boss.Battle.Beat.TimeOf(System.Math.Ceiling(at * 2 - 1e-6) / 2);
            //카운터 자세가 올 때를 머리 위 표식으로 (때리지 말 것)
            _boss.Battle.SetThreat(_boss.transform, _reactCounterAt, ThreatKind.Counter);
        }

        private bool IsPlayerOpen()
        {
            if (_player == null) return false;
            return _playerIdleTime >= BossOpenIdleTime || (_player.CounterStack <= 0 && _player.IsGrounded) || _player.IsAttacking;
        }

        private bool IsPlayerMoving()
            => _playerTransform != null && _playerTransform.TryGetComponent<Rigidbody2D>(out var body) && Mathf.Abs(body.linearVelocity.x) > 0.2f;

        private bool TryGetDistance(out float distance)
        {
            distance = float.MaxValue;
            return _boss.TryGetHorizontalDistance(out distance);
        }

        //등 뒤(플레이어 반대쪽) 결투장 끝까지 거리
        private float RoomBehind()
        {
            var arena = _boss.Arena;
            if (arena.width <= 1f) return float.MaxValue;
            float away = -_boss.GetTargetDirectionX();
            float x = _boss.transform.position.x;
            return away > 0f ? arena.xMax - x : x - arena.xMin;
        }

        private bool InCorner() => RoomBehind() < BossCornerDistance;

        //결투장 끝 벽 앞인지 (끝 벽은 뛰어넘지 않는다)
        private bool IsNearArenaEdge(float direction)
        {
            var arena = _boss.Arena;
            if (arena.width <= 1f) return false;
            float x = _boss.transform.position.x;
            return direction > 0f ? arena.xMax - x < 2.5f : x - arena.xMin < 2.5f;
        }

        /// <summary>
        /// 결투자 카운터 공격 (mori-kit): 카운터 자세를 잡으면 BossCounterAttackBeats 박 뒤(2단계부터 가끔 반 박 밀림) 스스로 친다.
        /// 그 순간 플레이어가 카운터 자세면 크래시(판정 창 안) 또는 튕김, 아니면 판정 창이 닫힐 때까지 기다렸다가
        /// 그 사이 카운터를 시작했으면 늦은 크래시, 아니면 가만히 맞는다
        /// </summary>
        private void TickCounterAttack()
        {
            var context = _boss.Context;
            float now = Time.time;
            bool countering = context.IsCountering && context.ActionType != ActionType.CounterAttack;
            if (countering && !_wasCountering && _counterAttackAt < 0f)
            {
                float delay = BossCounterAttackBeats * BeatSeconds;
                if (_boss.Phase >= BossCounterOffbeatMinPhase && Random.value < BossCounterOffbeatChance)
                    delay += BossCounterOffbeatShift * BeatSeconds;
                _counterAttackAt = now + delay;
                context.SetCounterAttackTime(_counterAttackAt);
                _boss.Battle.SetThreat(_boss.transform, _counterAttackAt, ThreatKind.Counter);
                _boss.Battle.SetCrashRing(_boss.transform, _counterAttackAt);
            }
            _wasCountering = countering;

            if (_counterAttackAt >= 0f && now >= _counterAttackAt)
            {
                _counterAttackAt = -1f;
                //그 사이 자세가 끝났으면(받아냄 · 크래시 · 튕김 · 굳음) 치지 않는다
                if (context.IsCountering && !_boss.IsStaggered) BossCounterAttack();
                else
                {
                    context.SetCounterAttackTime(-1f);
                    _boss.Battle.SetCrashRing(_boss.transform, -1f);
                }
            }
            if (_counterHitAt >= 0f && now >= _counterHitAt)
            {
                _counterHitAt = -1f;
                ResolveCounterHit();
            }
        }

        private void BossCounterAttack()
        {
            var context = _boss.Context;
            //휘두르기(연출). 자세는 여기서 끝난다
            _swinging = true;
            context.RequestCounterSwing(_boss.GetTargetDirectionX() < 0f ? Direction.Left : Direction.Right);
            _swinging = false;
            _boss.Battle.PlaySound(BattleSynth.DrumCrash, 0.5f, 1.2f);
            if (_player == null || !IsPlayerInCounterBox())
            {
                _counterHitAt = Time.time + CrashGoodBeats * BeatSeconds;
                return;
            }
            if (_player.IsCountering)
            {
                CounterRules.Clash(_player, context);
                _boss.Battle.SetCrashRing(_boss.transform, -1f);
                return;
            }
            //판정 창(늦은 쪽)이 닫힐 때 맞는다. 그 사이 카운터를 시작하면 늦었어도 크래시
            _counterHitAt = Time.time + CrashGoodBeats * BeatSeconds;
        }

        private void ResolveCounterHit()
        {
            var context = _boss.Context;
            float attackTime = context.CounterAttackTime;
            context.SetCounterAttackTime(-1f);
            _boss.Battle.SetCrashRing(_boss.transform, -1f);
            if (_player == null || attackTime < 0f || !IsPlayerInCounterBox()) return;
            bool late = _player.IsCountering && _player.CounterPressTime >= attackTime - 0.0001f && CounterRules.IsJustCrash(_player.CounterPressTime, attackTime);
            if (late)
            {
                context.SetCounterAttackTime(attackTime);
                CounterRules.Crash(_player, context, CounterRules.IsPerfectCrash(_player.CounterPressTime, attackTime));
                return;
            }
            CounterRules.BossCounterHit(_player, context);
        }

        //플레이어가 결투자 카운터 공격 범위 안인지
        private bool IsPlayerInCounterBox()
        {
            if (_player == null || _playerTransform == null) return false;
            Vector2 boss = (Vector2)_boss.transform.position + _boss.Context.ColliderOffset;
            Vector2 player = (Vector2)_playerTransform.position + _player.ColliderOffset;
            Vector2 half = _player.HurtBoxSize * 0.5f;
            return Mathf.Abs(player.x - boss.x) <= BossCounterAttackHalfWidth + half.x && Mathf.Abs(player.y - boss.y) <= BossCounterAttackHalfHeight + half.y;
        }

        //플레이어 머리 위로 넘어 반대편에 내려선다
        private bool TryVault()
        {
            float now = Time.time;
            if (now < _cornerCooldownUntil || !_boss.Context.IsGrounded || _playerTransform == null) return false;
            float toward = _boss.GetTargetDirectionX();
            if (toward == 0f) return false;
            float target = _playerTransform.position.x + toward * BossCornerLand;
            var arena = _boss.Arena;
            if (arena.width > 1f) target = Mathf.Clamp(target, arena.xMin + 1f, arena.xMax - 1f);
            if (Mathf.Sign(target - _boss.transform.position.x) != toward || Mathf.Abs(target - _playerTransform.position.x) < 1f) return false;

            float height = BossCornerJumpHeight + Mathf.Max(0f, _playerTransform.position.y - _boss.transform.position.y);
            float velocityY = Mathf.Sqrt(2f * Gravity * height);
            float airTime = 2f * velocityY / Gravity;
            _vaultVelocityX = (target - _boss.transform.position.x) / airTime;
            _vaultStart = now;
            _vaulting = true;
            _cornerCooldownUntil = now + BossCornerCooldown;
            _boss.StopMove();
            _boss.Context.BeginScriptedMotion(Gravity);
            _boss.Context.SetJumpVelocity(velocityY);
            _boss.Context.SetScriptedVelocity(new Vector2(_vaultVelocityX, 0f));
            Debug.Log("[결투자] 넘어가기");
            return true;
        }

        private bool TickVault()
        {
            _boss.Context.SetScriptedVelocity(new Vector2(_vaultVelocityX, 0f));
            if (Time.time - _vaultStart > 0.1f && _boss.Context.IsGrounded) EndVault();
            else if (Time.time - _vaultStart > 3f) EndVault();
            return true;
        }

        private void EndVault()
        {
            _vaulting = false;
            _boss.Context.EndScriptedMotion();
            _boss.FaceTarget();
        }
        #endregion
    }
}
