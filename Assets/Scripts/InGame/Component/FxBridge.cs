using InGame.Battle.Feel;
using InGame.Context;
using InGame.Fx;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component
{
    /// <summary>
    /// mori-kit 연출을 메인 전투에 잇는다. 오브젝트마다 하나씩 붙어 ObjectContext의 사건(맞힘 · 카운터 성공 · 크래시 · 월 바운스)을 보고
    /// 킷에서 만든 연출 카드(FxPlayer)를 틀고 타격감 · 소리 · 화면 이펙트를 전투(ObjectContext.Battle)에 요청한다.
    /// 카드는 표(FxCard, FxTrack, FxTrackParam)에서 읽는다. 작업 도구가 Play 중에 고친 카드는 메모리의 카드에 바로 들어가므로 그대로 보인다.
    /// 재생기와 그 에셋(프리팹, 그림 트랙, 셰이더)은 GameController가 FxPlayerLoader로 미리 만들어 BattleContext.Fx에 넣어 둔다
    /// </summary>
    public class FxBridge : MonoBehaviour
    {
        #region Fields
        private ObjectContext _objectContext;
        //연출 재생기가 이 오브젝트를 가리키는 번호 (전투에 등록할 때 받은 번호). 0이면 따라가지 않는다
        private int _owner;
        //카운터 자세가 막 시작됐는지 보려고 지난 프레임 값을 둔다
        private bool _wasCountering;
        //결투 화면 판에 따라가게 알렸는지
        private bool _registeredStage;
        #endregion

        #region Init
        public void Init(ObjectContext objectContext)
        {
            _objectContext = objectContext;
            if (_objectContext.Battle.TryGetFighter(_objectContext, out var fighter)) _owner = fighter.Id;
            //재생기는 GameController가 오브젝트보다 먼저 만들어 전투에 넣어 둔다
            var player = _objectContext.Battle.Fx;
            if (player != null) player.Follow[_owner] = transform;

            _objectContext.OnAttackLanded += OnAttackLanded;
            _objectContext.OnCounterSuccess += OnCounterSuccess;
            _objectContext.OnWallBounce += OnWallBounce;
            _objectContext.OnAttackStart += OnAttackStart;
            _objectContext.OnDashingChanged += OnDashingChanged;
            _objectContext.OnJumpVelocityChanged += OnJumpVelocityChanged;
            _objectContext.OnAirJump += OnAirJump;
            _objectContext.OnGroundedChanged += OnGroundedChanged;
            _objectContext.OnFxCardPlay += Play;
        }

        //카운터 자세 시작은 따로 알리는 곳이 없어서 매 프레임 본다
        private void Update()
        {
            if (_objectContext == null) return;
            //전투 화면이 따라갈 플레이어 · 결투자를 알린다 (결투자 이름은 생긴 뒤에 붙으므로 매 프레임 본다)
            if (!_registeredStage)
            {
                if (IsPlayer) { _objectContext.Battle.SetStagePlayer(_objectContext, transform); _registeredStage = true; }
                else if (_objectContext.IsBoss) { _objectContext.Battle.SetStageBoss(_objectContext, transform); _registeredStage = true; }
            }
            bool countering = _objectContext.IsCountering;
            if (countering && !_wasCountering)
            {
                if (IsPlayer) _objectContext.Battle.PlayDrum(DrumAction.Counter, _objectContext.Battle.Beat.IsOnBeat(Time.time));
                else _objectContext.Battle.PlaySound(BattleSynth.SfxD, 0.5f, 0.6f);
            }
            //결투자의 카운터 자세: 머리 위에 × (때리지 말 것)
            if (!IsPlayer && countering != _wasCountering) _objectContext.Battle.SetStance(transform, countering);
            _wasCountering = countering;
        }

        private void OnDestroy()
        {
            if (_objectContext == null) return;
            _objectContext.OnAttackLanded -= OnAttackLanded;
            _objectContext.OnCounterSuccess -= OnCounterSuccess;
            _objectContext.OnWallBounce -= OnWallBounce;
            _objectContext.OnAttackStart -= OnAttackStart;
            _objectContext.OnDashingChanged -= OnDashingChanged;
            _objectContext.OnJumpVelocityChanged -= OnJumpVelocityChanged;
            _objectContext.OnAirJump -= OnAirJump;
            _objectContext.OnGroundedChanged -= OnGroundedChanged;
            _objectContext.OnFxCardPlay -= Play;
            var player = _objectContext.Battle.Fx;
            if (player != null) player.Follow.Remove(_owner);
        }
        #endregion

        #region Event Handlers
        //내 공격이 대상에 닿았다
        private void OnAttackLanded(ObjectContext target, DamageResult result, Vector2 hitPoint)
        {
            bool mine = _objectContext.Team == Team.Player;
            switch (result)
            {
                case DamageResult.Hit:
                    if (mine)
                    {
                        bool counterAttack = _objectContext.ActionType == ActionType.CounterAttack;
                        int step = Mathf.Clamp(_objectContext.AnimationVariant, 1, 3);
                        Play(counterAttack ? "hero.hit.counter" : $"hero.hit.slash{step}", target, hitPoint);
                        Play("foe.damage", target, hitPoint);
                        //박 맞추기가 켜져 있으면 정박에 가까운 만큼 히트스톱이 부드럽게 길어진다
                        float beatK = _objectContext.Battle.BeatSync.Enabled ? _objectContext.BeatCloseness : (_objectContext.IsOnBeatAttack ? 1f : 0f);
                        _objectContext.Battle.RequestFeel(Mathf.Lerp(HitStopHit, HitStopOnBeatHit, beatK), 0f);
                        //박에 맞춘 공격은 더 아프다 (mori-kit 정박 보너스)
                        if (_objectContext.IsOnBeatAttack && !counterAttack) _objectContext.Battle.ShowCue(hitPoint + Vector2.up * 1.2f, "정박!", CueGoodColor, 0.7f);
                        if (!counterAttack) PlayHitSound(beatK);
                        //킷 맞음 불꽃: 공격 방향으로 튀는 줄기 + 작은 고리 (반격은 자홍, 정박은 금빛)
                        _objectContext.Battle.NotifyComboHit();
                        var hitColor = counterAttack ? StageColorCounter : _objectContext.IsOnBeatAttack ? StageColorGold : StageColorAttack;
                        float hitDirection = _objectContext.Direction == Direction.Left ? 180f : 0f;
                        _objectContext.Battle.RequestSparks(hitPoint, Color.white, 6, hitDirection, 50f, 300f, 700f, 0.18f, 2f, true, 0f);
                        _objectContext.Battle.RequestRing(hitPoint, hitColor, 4f, counterAttack ? 60f : 34f, 0.22f, counterAttack ? 4f : 3f);
                    }
                    else if (target.Team == Team.Player)
                    {
                        Play("hero.hurt", target, hitPoint);
                        _objectContext.Battle.RequestFeel(0f, ShakePlayerHurt);
                        _objectContext.Battle.PlaySound(BattleSynth.SfxMiss, 0.9f, 0.85f);
                    }
                    break;
                case DamageResult.Crashed:
                    //내 반격이 상대의 카운터 자세에 부딪혔다 (양쪽이 튕겨 나간다. 한 번만 튼다)
                    Play("counter.crash", target, hitPoint);
                    _objectContext.Battle.RequestFeel(HitStopCrash, ShakeCrash);
                    _objectContext.Battle.RequestFlash(FlashCrash);
                    _objectContext.Battle.PlaySound(BattleSynth.SfxFinish, 0.7f, 1.2f);
                    _objectContext.Battle.ShowCue(hitPoint + Vector2.up * 1.5f, "크래시!", CueGoodColor, 1.2f);
                    //킷 크래시: 금빛 큰 고리 두 겹 · 빛줄기 · 사방 불꽃
                    _objectContext.Battle.RequestRing(hitPoint, StageColorGold, 10f, 140f, 0.45f, 6f);
                    _objectContext.Battle.RequestRing(hitPoint, Color.white, 6f, 90f, 0.3f, 3f);
                    _objectContext.Battle.RequestRays(hitPoint, StageColorGold, 12, 30f, 150f, 0.4f, 4f, 40f);
                    _objectContext.Battle.RequestSparks(hitPoint, StageColorGold, 26, 90f, 360f, 200f, 800f, 0.6f, 3f, true, 500f);
                    break;
                case DamageResult.Countered:
                    //상대가 내 공격을 받아냈다. 플레이어가 받아낸 쪽이면 카운터 성공(OnCounterSuccess)에서 튼다
                    if (mine)
                    {
                        Play("hero.countered", target, hitPoint);
                        _objectContext.Battle.ShowCue((Vector2)transform.position + Vector2.up * 3f, target.IsNearCounter ? "근접 반격당함!" : "반격당함!", CueBadColor, 1.1f);
                        _objectContext.Battle.RequestFeel(0f, ShakeCrash);
                        _objectContext.Battle.PlaySound(BattleSynth.SfxMiss, 1f, 0.6f);
                        //킷 반격당함: 내 몸에 보라 X
                        _objectContext.Battle.RequestCross((Vector2)transform.position + _objectContext.ColliderOffset, StageColorStance, 46f, 0.45f);
                        _objectContext.Battle.RequestHurt(0.5f);
                    }
                    break;
                case DamageResult.Ignored:
                    //무적인 상대를 쳤다 (맵 패턴 체공 · 페이즈 전환)
                    if (mine && target.IsInvincible)
                    {
                        _objectContext.Battle.ShowCue(hitPoint + Vector2.up * 1.2f, "무적", CueInfoColor, 0.8f);
                        //킷 무효화: 금빛 작은 고리
                        _objectContext.Battle.RequestRing(hitPoint, StageColorGold, 6f, 40f, 0.3f, 3f);
                    }
                    break;
            }
        }

        //내가 상대 공격을 받아냈다 (플레이어의 카운터 성공)
        private void OnCounterSuccess()
        {
            if (_objectContext.Team != Team.Player) return;
            //카운터 성공 도트 연출(counter.success)은 플레이어와 결투자 사이(mid)에 나와야 하므로 상대를 아는 CounterRules가 튼다
            _objectContext.Battle.RequestFeel(HitStopCounterSuccess, ShakeCounterSuccess);
            _objectContext.Battle.RequestFlash(FlashCounterSuccess);
            _objectContext.Battle.PlaySound(BattleSynth.SfxFinish, 0.6f, 1.5f);
            _objectContext.Battle.ShowCue((Vector2)transform.position + Vector2.up * 3.2f, _objectContext.IsNearCounter ? "근접 카운터!" : "카운터!", CueGoodColor, 1.3f);
            //킷 카운터 성공: 자홍 · 흰 고리가 퍼지고 빛줄기가 돌며 불꽃이 사방으로
            var chest = (Vector2)transform.position + _objectContext.ColliderOffset;
            _objectContext.Battle.RequestRing(chest, StageColorCounter, 20f, 160f, 0.45f, 7f);
            _objectContext.Battle.RequestRing(chest, Color.white, 10f, 110f, 0.3f, 3f);
            _objectContext.Battle.RequestRays(chest, StageColorCounter, 10, 40f, 170f, 0.45f, 5f, 60f);
            _objectContext.Battle.RequestSparks(chest, StageColorCounter, 22, 90f, 360f, 250f, 750f, 0.55f, 3f, true, 400f);
        }

        //벽에 부딪혀 튕겨 나왔다
        private void OnWallBounce()
        {
            Play(_objectContext.Team == Team.Player ? "hero.wallbounce" : "foe.wallbounce", null, (Vector2)transform.position + _objectContext.ColliderOffset);
            _objectContext.Battle.RequestFeel(HitStopWallBounce, ShakeWallBounce);
            _objectContext.Battle.PlaySound(BattleSynth.SfxHook, 0.8f, 0.7f);
            //킷 월 바운스: 벽 쪽으로 튀는 불꽃 + 고리
            var body = (Vector2)transform.position + _objectContext.ColliderOffset;
            var bounceColor = IsPlayer ? StageColorHurt : StageColorDash;
            _objectContext.Battle.RequestRing(body, bounceColor, 8f, 90f, 0.35f, 5f);
            _objectContext.Battle.RequestSparks(body, bounceColor, 16, 90f, 360f, 200f, 600f, 0.45f, 3f, true, 600f);
            //mori-kit 글자: 근접 월 바운스! · 월 바운스!
            bool near = _objectContext.IsNearWallBounce;
            _objectContext.Battle.ShowCue(body + Vector2.up * 1.8f, near ? "근접 월 바운스!" : "월 바운스!", IsPlayer ? CueBadColor : CueGoodColor, near ? 1.2f : 1f);
        }

        //공격 한 단계 시작. 플레이어는 공격 드럼(박에 맞으면 또렷하게)
        private void OnAttackStart()
        {
            if (!IsPlayer) return;
            _objectContext.Battle.PlayDrum(DrumAction.Attack, _objectContext.IsOnBeatAttack);
            //휘두르기 그림 (반격은 맞을 때 hero.hit.counter가 그린다)
            if (UseKitSwingFx && _objectContext.ActionType != ActionType.CounterAttack)
                Play($"hero.slash{Mathf.Clamp(_objectContext.AnimationVariant, 1, 3)}", null, (Vector2)transform.position + _objectContext.ColliderOffset);
        }

        private void OnDashingChanged(bool dashing)
        {
            if (!dashing) return;
            if (IsPlayer)
            {
                _objectContext.Battle.PlayDrum(DrumAction.Dash, _objectContext.Battle.Beat.IsOnBeat(Time.time));
                //대시 그림은 메인 대시 이펙트가 8방향으로 맡는다 (EffectPlayer)
            }
            else _objectContext.Battle.PlaySound(BattleSynth.DrumTom, 0.35f, 0.8f);
        }

        private void OnJumpVelocityChanged(float velocityY)
        {
            if (velocityY <= 0f) return;
            if (IsPlayer) _objectContext.Battle.PlayDrum(DrumAction.Jump, _objectContext.Battle.Beat.IsOnBeat(Time.time));
            else _objectContext.Battle.PlaySound(BattleSynth.DrumKick, 0.3f, 1.1f);
        }

        private void OnAirJump(float directionX)
        {
            if (IsPlayer) _objectContext.Battle.PlayDrum(DrumAction.Jump, _objectContext.Battle.Beat.IsOnBeat(Time.time));
            //mori-kit 더블 점프 · 착지 표시: 발밑에 옅은 하늘색 고리 하나
            if (IsPlayer) PlayFeetRing();
        }

        private bool IsPlayer => _objectContext.Team == Team.Player;

        //착지 (mori-kit 착지 표시: 더블 점프와 같은 발밑 고리)
        private void OnGroundedChanged(bool grounded)
        {
            if (grounded && IsPlayer) PlayFeetRing();
        }

        private void PlayFeetRing() => _objectContext.Battle.RequestRing(transform.position, new Color(0.7f, 0.8f, 1f), 6f, 40f, 0.25f, 2f);

        //맞는 소리: 정확도만큼 조금 크고 밝게. 박 격자에 붙은 타격이면 격자 시각에 정확히 울린다 (BeatSync)
        private void PlayHitSound(float closeness)
        {
            float volume = Mathf.Lerp(BeatSyncHitVolumeMin, BeatSyncHitVolumeMax, closeness);
            float pitch = Mathf.Lerp(BeatSyncHitPitchMin, BeatSyncHitPitchMax, closeness);
            float gridTime = _objectContext.BeatHitTime;
            if (_objectContext.Battle.BeatSync.Enabled && gridTime >= 0f && Mathf.Abs(Time.time - gridTime) <= BeatSyncEarlyWindow)
                _objectContext.Battle.PlaySoundAt(BattleSynth.SfxHook, volume, pitch, gridTime);
            else
                _objectContext.Battle.PlaySound(BattleSynth.SfxHook, volume, pitch);
        }
        #endregion

        #region Private
        //카드를 튼다. 위치는 카드 단위(메인 위치 ÷ FxUnitScale)로 넘긴다. 카드가 없으면 아무것도 하지 않는다.
        //CounterRules의 크래시 · 튕김처럼 이 오브젝트의 이벤트 밖에서 정해지는 연출은 ObjectContext.PlayFxCard로 들어온다
        private void Play(string key, ObjectContext target, Vector2 hitPoint)
        {
            var player = _objectContext.Battle.Fx;
            if (player == null || FxCards.Get(key) == null) return;

            float toCard = 1f / FxUnitScale;
            Vector2 self = transform.position;
            Vector2 selfBody = self + _objectContext.ColliderOffset;
            Vector2 other = self, otherBody = selfBody;
            int targetOwner = 0;
            if (target != null && _objectContext.Battle.TryGetFighter(target, out var targetFighter) && targetFighter.Transform != null)
            {
                other = targetFighter.Transform.position;
                otherBody = other + target.ColliderOffset;
                targetOwner = targetFighter.Id;
            }
            var ctx = new FxCtx
            {
                self = self * toCard, target = other * toCard, hit = hitPoint * toCard,
                selfBody = selfBody * toCard, targetBody = otherBody * toCard, hasBody = true,
                facing = _objectContext.Direction == Direction.Left ? -1 : 1,
                owner = _owner, targetOwner = targetOwner,
            };
            player.Play(key, ctx);
        }
        #endregion
    }
}
