using System.Collections.Generic;
using InGame.Component.Controller;
using InGame.Context;
using InGame.Object;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle
{
    /// <summary>
    /// 큰 스킬 게이지 (보스전 타임아웃 퀘스트). BossBattleController가 시작할 때 만들고 끝날 때 없앤다.
    ///  · 게이지 : 보스전 동안 결투자의 큰 스킬 게이지가 차오른다 (페이즈마다 OverdriveFillSeconds에 걸쳐 0 → 1). 결투자가 무적(등장 · 페이즈 전환)인 동안은 멈춘다
    ///  · 결정 : OverdriveShardInterval마다 결투장 아무 곳(되도록 플레이어에게서 먼 곳)에 결정이 뜬다. 부수면 게이지가 깎이고, 그냥 두면 사라지며 게이지를 조금 더 채운다
    ///  · 큰 스킬 : 게이지가 다 차면 결투자가 큰 스킬 패턴(OverdrivePatternId)을 낸다 (하던 패턴이 OverdriveWaitForIdle 안에 끝나지 않으면 끊고).
    ///    결투자가 결투장 가운데 위로 떠올라 모으는 동안(Overdrive 커맨드) 핵이 뜨고 바닥에 안전지대가 표시된다.
    ///    핵을 모두 부수면 스킬이 끊기고 결투자가 크게 굳는다. 못 막으면 결투장 전체가 터지고, 안전지대 안에 있으면 맞지 않는다
    /// 게이지와 화면 밖 결정 방향은 BattleStageView가 그린다
    /// </summary>
    public class BossOverdriveQuest : MonoBehaviour
    {
        #region Fields
        private static BossOverdriveQuest _instance;
        private InGameContext _inGameContext;
        private Rect _arena;
        private ObjectBase _player, _boss;
        private ControllerBossAI _bossAI;
        private float _activeFrom, _nextWave;
        private float _fullSince = -1f, _requestedAt = -1f;
        private bool _castBroken;
        private float _safeX;
        private SpriteRenderer _safeFill, _safeEdgeL, _safeEdgeR, _safeFloor;
        private static Sprite _whiteSprite;
        private readonly List<BossOverdriveShard> _shards = new();
        #endregion

        #region Properties
        /// <summary>지금 보스전의 큰 스킬 게이지 (없으면 null)</summary>
        public static BossOverdriveQuest Instance => _instance;
        /// <summary>게이지 (0 ~ 1)</summary>
        public float Gauge { get; private set; }
        /// <summary>큰 스킬을 모으는 중인지</summary>
        public bool IsCasting { get; private set; }
        /// <summary>모으기가 끝나는(터지는) 시각</summary>
        public float CastEnd { get; private set; }
        /// <summary>모으는 동안 핵을 모두 부쉈는지 (Overdrive 커맨드가 보고 끊는다)</summary>
        public bool IsCastBroken => _castBroken;
        /// <summary>게이지가 다 차서 큰 스킬을 낼 수 있는지 (결투자 마디가 마디 처음에 본다)</summary>
        public bool IsReady => Gauge >= 1f && !IsCasting && _boss != null && _boss.Phase >= OverdriveFromPhase;
        /// <summary>떠 있는 결정 · 핵 (화면 밖 방향 표시)</summary>
        public IReadOnlyList<BossOverdriveShard> Shards => _shards;
        #endregion

        #region Public
        public static BossOverdriveQuest Create(InGameContext inGameContext, Rect arena, ObjectBase player, ObjectBase boss, ControllerBossAI bossAI)
        {
            var go = new GameObject("BossOverdriveQuest");
            var quest = go.AddComponent<BossOverdriveQuest>();
            quest._inGameContext = inGameContext;
            quest._arena = arena;
            quest._player = player;
            quest._boss = boss;
            quest._bossAI = bossAI;
            quest._activeFrom = Time.time + OverdriveStartDelay;
            quest._nextWave = quest._activeFrom;
            _instance = quest;
            return quest;
        }

        /// <summary>큰 스킬 모으기를 시작한다 (Overdrive 커맨드). 떠 있던 결정을 치우고 핵을 띄우고 안전지대를 정한다</summary>
        public void BeginCast(float strikeTime)
        {
            IsCasting = true;
            CastEnd = strikeTime;
            _castBroken = false;
            Gauge = 1f;
            ClearShards();
            int phase = _boss != null ? Mathf.Clamp(_boss.Phase, 0, OverdriveCoresPerPhase.Length - 1) : 0;
            _safeX = PickSafeX();
            for (int i = 0; i < OverdriveCoresPerPhase[phase]; i++)
                if (TryPickPosition(true, out var position)) SpawnShard(position, true);
            ShowSafeZone(true);
            BattleSfx.Play(BattleSynth.SfxGate, 0.8f, 0.5f);
            BattleFeel.Flash(new Color(1f, 0.4f, 0.25f, 0.25f));
        }

        /// <summary>핵을 모두 부숴 큰 스킬을 막았다: 결투자를 크게 굳히고 게이지를 비운다</summary>
        public void ApplyBreak(ControllerBossAI boss)
        {
            EndCast();
            Gauge = 0f;
            var context = boss.Context;
            context.EndScriptedMotion();
            context.SetMovePhase(BossMovePhase.None, Time.time, Time.time, BattleCues.ThreatKind.None);
            Vector2 center = (Vector2)boss.transform.position + context.ColliderOffset;
            var side = context.Direction == Direction.Right ? Direction.Left : Direction.Right;
            //반격처럼 경직 면역을 뚫고 굳힌다 (피해는 없다)
            context.RequestDamage(side, new AttackHit(AttackType.Machine, 0, OverdriveBreakStagger, true));
            BattleSfx.Play(BattleSynth.DrumCrash, 0.9f, 1.2f);
            BattleFeel.Feel(0.08f, 20f);
            BattleFeel.Flash(new Color(1f, 0.85f, 0.4f, 0.55f));
            BattleStageView.Ring(center, OverdriveCoreColor, 0.5f, 6f, 0.5f, 6f);
            BattleStageView.Rays(center, OverdriveCoreColor, 14, 0.5f, 5f, 0.45f, 3f, 30f);
        }

        /// <summary>막지 못했다: 결투장 전체가 터진다. 안전지대 밖의 플레이어가 맞는다</summary>
        public void Blast(ControllerBossAI boss)
        {
            Vector2 from = boss.transform.position;
            bool safe = false;
            if (_player != null && _player.Context != null && !_player.Context.IsDead)
            {
                var target = _player.Context;
                safe = Mathf.Abs(_player.transform.position.x - _safeX) <= OverdriveSafeWidth * 0.5f;
                if (!safe)
                {
                    if (target.IsCountering) target.SetCountering(false);
                    Vector2 targetCenter = (Vector2)_player.transform.position + target.ColliderOffset;
                    var side = target.ResolveAttackerSide(from, targetCenter);
                    target.SetIncomingAttacker(from);
                    target.RequestDamage(side, new AttackHit(AttackType.Machine, OverdriveBlastPower, OverdriveBlastStagger, false));
                }
            }
            EndCast();
            Gauge = 0f;
            BattleSfx.Play(BattleSynth.DrumCrash, 1f, 0.5f);
            BattleSfx.Play(BattleSynth.DrumKick, 1f, 0.5f);
            BattleFeel.Feel(0.1f, 30f);
            BattleFeel.Flash(new Color(1f, 0.35f, 0.25f, safe ? 0.3f : 0.7f));
            BattleStageView.Ring(from, new Color(1f, 0.45f, 0.3f), 0.5f, 30f, 0.6f, 10f);
            BattleStageView.Rays(from, new Color(1f, 0.6f, 0.35f), 18, 1f, 25f, 0.5f, 5f, 0f);
            if (safe && _player != null) BattleStageView.Ring(_player.transform.position, OverdriveSafeEdgeColor, 0.3f, 2.5f, 0.4f, 4f);
        }

        /// <summary>모으기가 다른 이유(페이즈 전환 · 쓰러짐 등)로 끊겼다. 게이지를 조금 남긴다</summary>
        public void AbortCast()
        {
            if (!IsCasting) return;
            EndCast();
            Gauge = OverdriveAbortGauge;
        }

        public void OnShardBroken(BossOverdriveShard shard)
        {
            _shards.Remove(shard);
            if (shard.IsCore)
            {
                if (IsCasting && !HasCores()) _castBroken = true;
                return;
            }
            Gauge = Mathf.Max(0f, Gauge - OverdriveShardDrain);
        }

        public void OnShardExpired(BossOverdriveShard shard)
        {
            _shards.Remove(shard);
            if (!IsCasting) Gauge = Mathf.Min(1f, Gauge + OverdriveShardExpirePenalty);
        }

        /// <summary>결정이 사라질 때 목록에서 뺀다</summary>
        public void Forget(BossOverdriveShard shard) => _shards.Remove(shard);
        #endregion

        #region LifeCycle
        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }

        private void FixedUpdate()
        {
            float time = Time.time;
            if (time < _activeFrom || IsCasting) return;
            if (_boss == null || _boss.Context == null || _boss.Context.IsDead) return;

            var bossContext = _boss.Context;
            //게이지는 정한 페이즈부터 (1페이즈는 결투 자체를 익히는 구간)
            if (_boss.Phase < OverdriveFromPhase)
            {
                _nextWave = time + 3f;
                return;
            }
            int phase = Mathf.Clamp(_boss.Phase, 0, OverdriveFillSeconds.Length - 1);
            if (!bossContext.IsInvincible) Gauge = Mathf.Min(1f, Gauge + Time.fixedDeltaTime / Mathf.Max(1f, OverdriveFillSeconds[phase]));

            //결정 띄우기 (맵 패턴이 도는 동안은 미룬다: 한 번에 주인공 하나)
            bool mapPlaying = InGame.Component.Controller.Boss.BossBarPlanner.MapPlaying || BossMapEvent.IsActive;
            if (mapPlaying && time >= _nextWave) _nextWave = time + 1f;
            if (time >= _nextWave)
            {
                _nextWave = time + OverdriveShardInterval;
                int wave = OverdriveShardsPerWave[Mathf.Clamp(phase, 0, OverdriveShardsPerWave.Length - 1)];
                for (int i = 0; i < wave && _shards.Count < OverdriveShardMaxAlive; i++)
                    if (TryPickPosition(false, out var position)) SpawnShard(position, false);
            }

            //게이지가 다 찼다: 큰 스킬을 낸다 (잠깐은 하던 패턴이 끝나길 기다린다)
            if (Gauge < 1f)
            {
                _fullSince = -1f;
                return;
            }
            if (_fullSince < 0f) _fullSince = time;
            //결투자 마디가 켜져 있으면 마디가 마디 처음에 큰 스킬을 낸다 (하던 패턴을 끊지 않는다)
            if (BossBarEnabled) return;
            if (_requestedAt >= 0f && time - _requestedAt < 3f) return;
            if (_bossAI == null || bossContext.IsInvincible) return;
            bool interrupt = time - _fullSince >= OverdriveWaitForIdle;
            if (_bossAI.StartReaction(OverdrivePatternId, interrupt)) _requestedAt = time;
        }

        private void LateUpdate()
        {
            if (!IsCasting || _safeFill == null) return;
            float left = CastEnd - Time.time;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 8f);
            var fill = OverdriveSafeColor;
            fill.a *= 0.8f + 0.6f * pulse;
            _safeFill.color = fill;
            var edge = OverdriveSafeEdgeColor;
            edge.a *= left < BattleBeat.BeatSeconds * 2f ? BattleCues.WarningBlink(left) : 1f;
            _safeEdgeL.color = edge;
            _safeEdgeR.color = edge;
            _safeFloor.color = edge;
        }
        #endregion

        #region Private
        private void EndCast()
        {
            IsCasting = false;
            _castBroken = false;
            _requestedAt = -1f;
            _fullSince = -1f;
            ClearShards();
            ShowSafeZone(false);
            _nextWave = Time.time + OverdriveShardInterval * 0.5f;
        }

        private bool HasCores()
        {
            foreach (var shard in _shards)
                if (shard != null && shard.IsCore) return true;
            return false;
        }

        private void ClearShards()
        {
            var list = new List<BossOverdriveShard>(_shards);
            _shards.Clear();
            foreach (var shard in list)
                if (shard != null) shard.Vanish();
        }

        private void SpawnShard(Vector2 position, bool core)
        {
            var playerContext = _player != null ? _player.Context : null;
            var shard = BossOverdriveShard.Spawn(this, _inGameContext, playerContext, _player != null ? _player.transform : null,
                _boss != null ? _boss.Context : null, _boss != null ? _boss.transform : null, position, core);
            _shards.Add(shard);
        }

        //결정 · 핵 자리: 결투장 안, 바닥에서 떠 있는 높이, 벽 속이 아닌 곳. 되도록 플레이어에게서 멀리(핵은 안전지대에서도 멀리), 다른 결정과 겹치지 않게
        private bool TryPickPosition(bool core, out Vector2 position)
        {
            position = default;
            if (_arena.width < OverdriveShardEdgeMargin * 2f + 1f) return false;
            float playerX = _player != null ? _player.transform.position.x : _arena.center.x;
            bool wantFar = core || Random.value < OverdriveShardFarChance;
            for (int attempt = 0; attempt < 24; attempt++)
            {
                bool strict = attempt < 16;
                float x = Random.Range(_arena.xMin + OverdriveShardEdgeMargin, _arena.xMax - OverdriveShardEdgeMargin);
                if (strict && wantFar && Mathf.Abs(x - playerX) < OverdriveShardFarDistance) continue;
                if (strict && core && Mathf.Abs(x - _safeX) < OverdriveCoreSafeGap) continue;
                if (!TryFindGround(x, out float groundY)) continue;
                float y = groundY + Random.Range(OverdriveShardMinHeight, OverdriveShardMaxHeight);
                y = Mathf.Min(y, _arena.yMax - 1.2f);
                var candidate = new Vector2(x, y);
                if (IsInsideSolid(candidate) || IsNearShard(candidate)) continue;
                position = candidate;
                return true;
            }
            return false;
        }

        private bool IsNearShard(Vector2 position)
        {
            foreach (var shard in _shards)
                if (shard != null && Vector2.Distance(shard.Position, position) < 4f) return true;
            return false;
        }

        //안전지대 가운데: 되도록 플레이어에게서 OverdriveSafeFarDistance 이상 떨어진 곳
        private float PickSafeX()
        {
            float half = OverdriveSafeWidth * 0.5f + 1f;
            float min = _arena.xMin + half, max = _arena.xMax - half;
            if (max <= min) return _arena.center.x;
            float playerX = _player != null ? _player.transform.position.x : _arena.center.x;
            for (int attempt = 0; attempt < 16; attempt++)
            {
                float x = Random.Range(min, max);
                if (Mathf.Abs(x - playerX) >= OverdriveSafeFarDistance) return x;
            }
            return Mathf.Abs(min - playerX) > Mathf.Abs(max - playerX) ? min : max;
        }

        //천장에서 아래로 내려가며 처음 만나는 단단한 땅 (한쪽 발판은 지나친다)
        private bool TryFindGround(float x, out float y)
        {
            y = 0f;
            var hits = Physics2D.RaycastAll(new Vector2(x, _arena.yMax - 0.05f), Vector2.down, _arena.height + 2f);
            foreach (var hit in hits)
            {
                var collider = hit.collider;
                if (collider == null || collider.isTrigger || hit.distance < 0.01f || hit.normal.y < 0.5f || !collider.CompareTag(TagMap)) continue;
                if (collider.TryGetComponent<InGame.World.OneWayPlatform>(out _)) continue;
                var body = collider.attachedRigidbody;
                if (body != null && body.bodyType != RigidbodyType2D.Static) continue;
                y = hit.point.y;
                return true;
            }
            return false;
        }

        private static bool IsInsideSolid(Vector2 position)
        {
            var hits = Physics2D.OverlapCircleAll(position, 0.8f);
            foreach (var hit in hits)
                if (hit != null && !hit.isTrigger && hit.CompareTag(TagMap) && !hit.TryGetComponent<InGame.World.OneWayPlatform>(out _)) return true;
            return false;
        }

        //안전지대: 결투장 높이 전체에 옅은 기둥 + 양쪽 테두리 + 바닥 띠
        private void ShowSafeZone(bool show)
        {
            if (!show)
            {
                if (_safeFill != null) Destroy(_safeFill.transform.parent.gameObject);
                _safeFill = _safeEdgeL = _safeEdgeR = _safeFloor = null;
                return;
            }
            var root = new GameObject("Overdrive Safe Zone").transform;
            root.SetParent(transform, false);
            float height = _arena.height;
            float centerY = _arena.center.y;
            float half = OverdriveSafeWidth * 0.5f;
            _safeFill = CreateRenderer(root, new Vector3(_safeX, centerY, 0f), new Vector3(OverdriveSafeWidth, height, 1f), SortingOrderObject + 890);
            _safeEdgeL = CreateRenderer(root, new Vector3(_safeX - half, centerY, 0f), new Vector3(0.12f, height, 1f), SortingOrderObject + 891);
            _safeEdgeR = CreateRenderer(root, new Vector3(_safeX + half, centerY, 0f), new Vector3(0.12f, height, 1f), SortingOrderObject + 891);
            float floorY = TryFindGround(_safeX, out float ground) ? ground : _arena.yMin;
            _safeFloor = CreateRenderer(root, new Vector3(_safeX, floorY + 0.1f, 0f), new Vector3(OverdriveSafeWidth, 0.2f, 1f), SortingOrderObject + 892);
            BattleStageView.Ring(new Vector3(_safeX, floorY + 1f, 0f), OverdriveSafeEdgeColor, 0.5f, half + 1f, 0.5f, 3f);
        }

        private static SpriteRenderer CreateRenderer(Transform parent, Vector3 position, Vector3 scale, int sortingOrder)
        {
            var go = new GameObject("Part");
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = scale;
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
