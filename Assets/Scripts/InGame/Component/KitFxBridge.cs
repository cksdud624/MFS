using System.Collections.Generic;
using System.IO;
using InGame.Battle;
using InGame.Context;
using MoriFx;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component
{
    /// <summary>
    /// mori-kit 연출을 메인 전투에 잇는다. 오브젝트마다 하나씩 붙어 ObjectContext의 사건(맞힘 · 카운터 성공 · 크래시 · 월 바운스)을 보고
    /// 킷에서 만든 연출 카드(MoriFxPlayer)와 타격감(BattleFeel: 히트스톱 · 흔들림 · 섬광)을 튼다.
    /// 카드는 에디터에서는 킷 폴더(MoriKit/Data~/Fight/fx-cards)를 바로 읽어서 킷에서 고친 것이 바로 반영되고, 빌드에서는 StreamingAssets/fx-cards를 읽는다.
    /// 프리팹은 킷의 Resources/MoriFx, 그림 트랙은 킷이 내보낸 스프라이트(Art/Sprite/MoriKit)를 쓴다
    /// </summary>
    public class KitFxBridge : MonoBehaviour
    {
        #region Fields
        private const string KitCardFolder = "MoriKit/Data~/Fight/fx-cards";
        private const string KitPrefabResources = "MoriFx";
        private const string KitSpriteFolder = "Assets/Art/Sprite/MoriKit/";
        private const string KitClipFolder = "Assets/AddressableAssets/Animation/1001/Kit/";
        private const string KitClipResources = "MoriFxClips";

        private static readonly Dictionary<ObjectContext, KitFxBridge> Bridges = new();
        private static int _nextOwner;

        private ObjectContext _objectContext;
        private int _owner;
        //이 오브젝트의 상태 (궁극기가 맞힐 대상을 찾을 때 쓴다)
        public ObjectContext Context => _objectContext;
        //2026/11/30 : 연출 재생기에서 이 오브젝트의 번호 (따라가기 · 몸 효과 · 히트스톱 한쪽만). 작업 도구가 같은 번호로 미리보기할 때 쓴다
        public int Owner => _owner;
        //지금 살아 있는 연출 브리지들 (오브젝트마다 하나)
        public static IEnumerable<KitFxBridge> All => Bridges.Values;
        //카운터 자세가 막 시작됐는지 보려고 지난 프레임 값을 둔다
        private bool _wasCountering;
        //결투 화면 판에 따라가게 알렸는지
        private bool _registeredStage;
        #endregion

        #region Init
        public void Init(ObjectContext objectContext)
        {
            _objectContext = objectContext;
            _owner = ++_nextOwner;
            Bridges[objectContext] = this;
            var player = EnsurePlayer();
            if (player != null) player.Follow[_owner] = transform;

            _objectContext.OnAttackLanded += OnAttackLanded;
            _objectContext.OnCounterSuccess += OnCounterSuccess;
            _objectContext.OnWallBounce += OnWallBounce;
            _objectContext.OnAttackStart += OnAttackStart;
            _objectContext.OnDashingChanged += OnDashingChanged;
            _objectContext.OnJumpVelocityChanged += OnJumpVelocityChanged;
            _objectContext.OnAirJump += OnAirJump;
            _objectContext.OnGroundedChanged += OnGroundedChanged;

            //플레이어는 궁극기(mori-kit)를 가진다
            if (objectContext.Team == Team.Player)
            {
                gameObject.AddComponent<PlayerUltimate>().Init(objectContext);
                //카운터를 누르면 받아내기와 따로 둘레를 한 번 친다 (mori-kit 카운터 공격)
                gameObject.AddComponent<CounterPressStrike>().Init(objectContext);
                //전투 빠르기(BattleTimeScale)를 건다
                BattleFeel.Ensure();
                //전투 예고 · 피드백 글자 (mori-kit)
                BattleCues.Ensure();
                //결투 화면 연출 · 정보 판 (mori-kit 결투 미리보기의 표식 · 이펙트 · HUD)
                BattleStageView.Ensure();
            }
        }

        //카운터 자세 시작은 따로 알리는 곳이 없어서 매 프레임 본다
        private void Update()
        {
            if (_objectContext == null) return;
            //결투 화면 판에 플레이어 · 결투자를 알린다 (결투자 이름은 생긴 뒤에 붙으므로 매 프레임 본다)
            if (!_registeredStage && BattleStageView.Instance != null)
            {
                if (IsPlayer) { BattleStageView.RegisterPlayer(_objectContext, transform); _registeredStage = true; }
                else if (_objectContext.IsBoss) { BattleStageView.RegisterBoss(_objectContext, transform); _registeredStage = true; }
            }
            bool countering = _objectContext.IsCountering;
            if (countering && !_wasCountering)
            {
                if (IsPlayer) BattleSfx.Drum(1, BattleBeat.IsOnBeat(Time.time));
                else BattleSfx.Play(BattleSynth.SfxD, 0.5f, 0.6f);
            }
            //결투자의 카운터 자세: 머리 위에 × (때리지 말 것)
            if (!IsPlayer && countering != _wasCountering) BattleCues.SetStance(transform, countering);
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
            Bridges.Remove(_objectContext);
            var player = MoriFxPlayer.Main;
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
                        float beatK = BeatSync.Enabled ? _objectContext.BeatCloseness : (_objectContext.IsOnBeatAttack ? 1f : 0f);
                        BattleFeel.Feel(Mathf.Lerp(HitStopHit, HitStopOnBeatHit, beatK), 0f);
                        //박에 맞춘 공격은 더 아프다 (mori-kit 정박 보너스)
                        if (_objectContext.IsOnBeatAttack && !counterAttack) BattleCues.Show(hitPoint + Vector2.up * 1.2f, "정박!", CueGoodColor, 0.7f);
                        if (!counterAttack) PlayHitSound(beatK);
                        //킷 맞음 불꽃: 공격 방향으로 튀는 줄기 + 작은 고리 (반격은 자홍, 정박은 금빛)
                        BattleStageView.NoteHit();
                        var hitColor = counterAttack ? BattleStageView.ColCounter : _objectContext.IsOnBeatAttack ? BattleStageView.ColGold : BattleStageView.ColAttack;
                        float hitDirection = _objectContext.Direction == Direction.Left ? 180f : 0f;
                        BattleStageView.Sparks(hitPoint, Color.white, 6, hitDirection, 50f, 300f, 700f, 0.18f, 2f, true, 0f);
                        BattleStageView.Ring(hitPoint, hitColor, 4f, counterAttack ? 60f : 34f, 0.22f, counterAttack ? 4f : 3f);
                    }
                    else if (target.Team == Team.Player)
                    {
                        Play("hero.hurt", target, hitPoint);
                        BattleFeel.Feel(0f, ShakePlayerHurt);
                        BattleSfx.Play(BattleSynth.SfxMiss, 0.9f, 0.85f);
                    }
                    break;
                case DamageResult.Crashed:
                    //내 반격이 상대의 카운터 자세에 부딪혔다 (양쪽이 튕겨 나간다. 한 번만 튼다)
                    Play("counter.crash", target, hitPoint);
                    BattleFeel.Feel(HitStopCrash, ShakeCrash);
                    BattleFeel.Flash(FlashCrash);
                    BattleSfx.Play(BattleSynth.SfxFinish, 0.7f, 1.2f);
                    BattleCues.Show(hitPoint + Vector2.up * 1.5f, "크래시!", CueGoodColor, 1.2f);
                    //킷 크래시: 금빛 큰 고리 두 겹 · 빛줄기 · 사방 불꽃
                    BattleStageView.Ring(hitPoint, BattleStageView.ColGold, 10f, 140f, 0.45f, 6f);
                    BattleStageView.Ring(hitPoint, Color.white, 6f, 90f, 0.3f, 3f);
                    BattleStageView.Rays(hitPoint, BattleStageView.ColGold, 12, 30f, 150f, 0.4f, 4f, 40f);
                    BattleStageView.Sparks(hitPoint, BattleStageView.ColGold, 26, 90f, 360f, 200f, 800f, 0.6f, 3f, true, 500f);
                    break;
                case DamageResult.Countered:
                    //상대가 내 공격을 받아냈다. 플레이어가 받아낸 쪽이면 카운터 성공(OnCounterSuccess)에서 튼다
                    if (mine)
                    {
                        Play("hero.countered", target, hitPoint);
                        BattleCues.Show((Vector2)transform.position + Vector2.up * 3f, target.IsNearCounter ? "근접 반격당함!" : "반격당함!", CueBadColor, 1.1f);
                        BattleFeel.Feel(0f, ShakeCrash);
                        BattleSfx.Play(BattleSynth.SfxMiss, 1f, 0.6f);
                        //킷 반격당함: 내 몸에 보라 X
                        BattleStageView.Cross((Vector2)transform.position + _objectContext.ColliderOffset, BattleStageView.ColStance, 46f, 0.45f);
                        BattleStageView.Hurt(0.5f);
                    }
                    break;
                case DamageResult.Ignored:
                    //무적인 상대를 쳤다 (맵 패턴 체공 · 페이즈 전환)
                    if (mine && target.IsInvincible)
                    {
                        BattleCues.Show(hitPoint + Vector2.up * 1.2f, "무적", CueInfoColor, 0.8f);
                        //킷 무효화: 금빛 작은 고리
                        BattleStageView.Ring(hitPoint, BattleStageView.ColGold, 6f, 40f, 0.3f, 3f);
                    }
                    break;
            }
        }

        //내가 상대 공격을 받아냈다 (플레이어의 카운터 성공)
        private void OnCounterSuccess()
        {
            if (_objectContext.Team != Team.Player) return;
            //카운터 성공 도트 연출(counter.success)은 플레이어와 결투자 사이(mid)에 나와야 하므로 상대를 아는 CounterRules가 튼다
            BattleFeel.Feel(HitStopCounterSuccess, ShakeCounterSuccess);
            BattleFeel.Flash(FlashCounterSuccess);
            BattleSfx.Play(BattleSynth.SfxFinish, 0.6f, 1.5f);
            BattleCues.Show((Vector2)transform.position + Vector2.up * 3.2f, _objectContext.IsNearCounter ? "근접 카운터!" : "카운터!", CueGoodColor, 1.3f);
            //킷 카운터 성공: 자홍 · 흰 고리가 퍼지고 빛줄기가 돌며 불꽃이 사방으로
            var chest = (Vector2)transform.position + _objectContext.ColliderOffset;
            BattleStageView.Ring(chest, BattleStageView.ColCounter, 20f, 160f, 0.45f, 7f);
            BattleStageView.Ring(chest, Color.white, 10f, 110f, 0.3f, 3f);
            BattleStageView.Rays(chest, BattleStageView.ColCounter, 10, 40f, 170f, 0.45f, 5f, 60f);
            BattleStageView.Sparks(chest, BattleStageView.ColCounter, 22, 90f, 360f, 250f, 750f, 0.55f, 3f, true, 400f);
        }

        //벽에 부딪혀 튕겨 나왔다
        private void OnWallBounce()
        {
            Play(_objectContext.Team == Team.Player ? "hero.wallbounce" : "foe.wallbounce", null, (Vector2)transform.position + _objectContext.ColliderOffset);
            BattleFeel.Feel(HitStopWallBounce, ShakeWallBounce);
            BattleSfx.Play(BattleSynth.SfxHook, 0.8f, 0.7f);
            //킷 월 바운스: 벽 쪽으로 튀는 불꽃 + 고리
            var body = (Vector2)transform.position + _objectContext.ColliderOffset;
            var bounceColor = IsPlayer ? BattleStageView.ColHurt : BattleStageView.ColDash;
            BattleStageView.Ring(body, bounceColor, 8f, 90f, 0.35f, 5f);
            BattleStageView.Sparks(body, bounceColor, 16, 90f, 360f, 200f, 600f, 0.45f, 3f, true, 600f);
            //mori-kit 글자: 근접 월 바운스! · 월 바운스!
            bool near = _objectContext.IsNearWallBounce;
            BattleCues.Show(body + Vector2.up * 1.8f, near ? "근접 월 바운스!" : "월 바운스!", IsPlayer ? CueBadColor : CueGoodColor, near ? 1.2f : 1f);
        }

        //공격 한 단계 시작. 플레이어는 공격 드럼(박에 맞으면 또렷하게)
        private void OnAttackStart()
        {
            if (!IsPlayer) return;
            BattleSfx.Drum(0, _objectContext.IsOnBeatAttack);
            //휘두르기 그림 (반격은 맞을 때 hero.hit.counter가 그린다)
            if (UseKitSwingFx && _objectContext.ActionType != ActionType.CounterAttack)
                Play($"hero.slash{Mathf.Clamp(_objectContext.AnimationVariant, 1, 3)}", null, (Vector2)transform.position + _objectContext.ColliderOffset);
        }

        private void OnDashingChanged(bool dashing)
        {
            if (!dashing) return;
            if (IsPlayer)
            {
                BattleSfx.Drum(2, BattleBeat.IsOnBeat(Time.time));
                //대시 그림은 메인 대시 이펙트가 8방향으로 맡는다 (EffectPlayer)
            }
            else BattleSfx.Play(BattleSynth.DrumTom, 0.35f, 0.8f);
        }

        private void OnJumpVelocityChanged(float velocityY)
        {
            if (velocityY <= 0f) return;
            if (IsPlayer) BattleSfx.Drum(3, BattleBeat.IsOnBeat(Time.time));
            else BattleSfx.Play(BattleSynth.DrumKick, 0.3f, 1.1f);
        }

        private void OnAirJump(float directionX)
        {
            if (IsPlayer) BattleSfx.Drum(3, BattleBeat.IsOnBeat(Time.time));
            //mori-kit 더블 점프 · 착지 표시: 발밑에 옅은 하늘색 고리 하나
            if (IsPlayer) PlayFeetRing();
        }

        private bool IsPlayer => _objectContext.Team == Team.Player;

        //착지 (mori-kit 착지 표시: 더블 점프와 같은 발밑 고리)
        private void OnGroundedChanged(bool grounded)
        {
            if (grounded && IsPlayer) PlayFeetRing();
        }

        private void PlayFeetRing() => BattleStageView.Ring(transform.position, new Color(0.7f, 0.8f, 1f), 6f, 40f, 0.25f, 2f);

        //맞는 소리: 정확도만큼 조금 크고 밝게. 박 격자에 붙은 타격이면 격자 시각에 정확히 울린다 (BeatSync)
        private void PlayHitSound(float closeness)
        {
            float volume = Mathf.Lerp(BeatSyncHitVolumeMin, BeatSyncHitVolumeMax, closeness);
            float pitch = Mathf.Lerp(BeatSyncHitPitchMin, BeatSyncHitPitchMax, closeness);
            float gridTime = _objectContext.BeatHitTime;
            if (BeatSync.Enabled && gridTime >= 0f && Mathf.Abs(Time.time - gridTime) <= BeatSyncEarlyWindow)
                BattleSfx.PlayAt(BattleSynth.SfxHook, volume, pitch, gridTime);
            else
                BattleSfx.Play(BattleSynth.SfxHook, volume, pitch);
        }
        #endregion

        #region Private
        //카드를 튼다. 위치는 카드 단위(메인 위치 ÷ KitFxUnitScale)로 넘긴다. 카드가 없으면 아무것도 하지 않는다
        /// <summary>그 오브젝트의 연출 재생기로 카드를 튼다 (CounterRules의 크래시 · 튕김처럼 이벤트 밖에서 정해지는 연출)</summary>
        public static void PlayFor(ObjectContext who, string key, ObjectContext target, Vector2 point)
        {
            if (who != null && Bridges.TryGetValue(who, out var bridge) && bridge != null) bridge.Play(key, target, point);
        }

        private void Play(string key, ObjectContext target, Vector2 hitPoint)
        {
            var player = MoriFxPlayer.Main;
            if (player == null || FxCards.Get(key) == null) return;

            float toCard = 1f / KitFxUnitScale;
            Vector2 self = transform.position;
            Vector2 selfBody = self + _objectContext.ColliderOffset;
            Vector2 other = self, otherBody = selfBody;
            int targetOwner = 0;
            if (target != null && Bridges.TryGetValue(target, out var targetBridge) && targetBridge != null)
            {
                other = targetBridge.transform.position;
                otherBody = other + target.ColliderOffset;
                targetOwner = targetBridge._owner;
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

        //연출 재생기를 하나 만든다. 카메라는 메인 카메라(CameraDirector)가 쥐고 있으므로 넘기지 않고, 흔들림 · 시간 배율은 BattleFeel이 읽어서 쓴다
        private static MoriFxPlayer EnsurePlayer()
        {
            if (MoriFxPlayer.Main != null) return MoriFxPlayer.Main;

            var go = new GameObject("MoriFxPlayer");
            go.SetActive(false);
            var player = go.AddComponent<MoriFxPlayer>();
            player.cam = null;
            player.useTimeScale = false;
            player.unitScale = KitFxUnitScale;
            player.spritePpu = KitFxSpritePpu;
            player.sortingOrder = 100;
            go.transform.localScale = Vector3.one * KitFxUnitScale;
            foreach (var prefab in Resources.LoadAll<GameObject>(KitPrefabResources))
                player.prefabs.Add(new MoriFxPlayer.Prefab { name = prefab.name, prefab = prefab });
            go.SetActive(true);

#if UNITY_EDITOR
            //에디터에서는 킷 폴더의 카드를 바로 읽는다 (StreamingAssets 복사본보다 앞선다)
            FxCards.LoadDir(Path.Combine(Application.dataPath, KitCardFolder));
#endif
            LoadResourceClips(player);
#if UNITY_EDITOR
            LoadEditorClips(player);
#endif
            return player;
        }

        //빌드에서도 쓰는 그림 트랙: Resources/MoriFxClips/{이름}/ 의 스프라이트(이름 순)와 _fps(초당 장 수)
        private static void LoadResourceClips(MoriFxPlayer player)
        {
            foreach (var clipName in GetCardClipNames())
            {
                var sprites = Resources.LoadAll<Sprite>($"{KitClipResources}/{clipName}");
                if (sprites == null || sprites.Length == 0) continue;
                System.Array.Sort(sprites, (a, b) => string.CompareOrdinal(a.name, b.name));
                float fps = 12f;
                var fpsText = Resources.Load<TextAsset>($"{KitClipResources}/{clipName}/_fps");
                if (fpsText != null && float.TryParse(fpsText.text.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsed) && parsed > 0f)
                    fps = parsed;
                player.clips.Add(new MoriFxPlayer.Clip { name = clipName, frames = sprites, fps = fps });
            }
        }

        //카드의 그림 트랙이 쓰는 이름들
        private static HashSet<string> GetCardClipNames()
        {
            var names = new HashSet<string>();
            foreach (var card in FxCards.All.Values)
            foreach (var track in card.tracks)
                if (track != null && !string.IsNullOrEmpty(track.anim)) names.Add(track.anim);
            return names;
        }

#if UNITY_EDITOR
        //카드의 그림 트랙이 쓰는 스프라이트(킷이 내보낸 Art/Sprite/MoriKit/{이름}/)를 클립으로 묶는다. 속도는 킷이 내보낸 같은 이름의 클립 길이에서 구한다
        private static void LoadEditorClips(MoriFxPlayer player)
        {
            foreach (var clipName in GetCardClipNames())
            {
                //빌드용(Resources)으로 이미 받은 것은 건너뛴다
                if (player.clips.Exists(clip => clip.name == clipName)) continue;
                string folder = KitSpriteFolder + clipName;
                if (!UnityEditor.AssetDatabase.IsValidFolder(folder)) continue;
                var paths = new List<string>();
                foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:Sprite", new[] { folder }))
                    paths.Add(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                paths.Sort(System.StringComparer.Ordinal);
                var frames = new List<Sprite>();
                foreach (var path in paths)
                {
                    var sprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(path);
                    if (sprite != null) frames.Add(sprite);
                }
                if (frames.Count == 0) continue;
                float fps = 12f;
                var source = UnityEditor.AssetDatabase.LoadAssetAtPath<AnimationClip>(KitClipFolder + clipName + ".anim");
                if (source != null && source.length > 0.01f) fps = frames.Count / source.length;
                player.clips.Add(new MoriFxPlayer.Clip { name = clipName, frames = frames.ToArray(), fps = fps });
            }
        }
#endif
        #endregion
    }
}
