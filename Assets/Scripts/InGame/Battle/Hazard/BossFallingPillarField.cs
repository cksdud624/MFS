using InGame.Context;
using InGame.Object;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle.Hazard
{
    /// <summary>
    /// 보스전 동안 하늘에서 큰 기둥을 하나씩 떨어뜨린다 (BossFallingPillar). BossBattleController가 시작할 때 만들고 끝날 때 없앤다.
    ///  · FallingPillarStartDelay 뒤부터 FallingPillarIntervalMin ~ Max마다 하나씩, 정박에 박히게 떨어뜨린다
    ///  · 한 번에 FallingPillarMaxAlive개까지만 남는다. 결투자가 무적(등장 · 페이즈 전환)인 동안은 떨어뜨리지 않는다
    ///  · 자리는 결투장 끝에서 FallingPillarEdgeMargin 안쪽, 다른 기둥과 FallingPillarMinGap 떨어진 곳.
    ///    FallingPillarAimChance 확률로 플레이어 근처(±FallingPillarAimSpread)를, 아니면 아무 곳이나 고른다
    /// </summary>
    public class BossFallingPillarField : MonoBehaviour
    {
        #region Fields
        private InGameContext _inGameContext;
        private Rect _arena;
        private ObjectBase _player, _boss;
        private float _nextSpawn;
        #endregion

        #region Init
        private void Init(InGameContext inGameContext, Rect arena, ObjectBase player, ObjectBase boss)
        {
            _inGameContext = inGameContext;
            _arena = arena;
            _player = player;
            _boss = boss;
            _nextSpawn = Time.time + FallingPillarStartDelay;
        }
        #endregion

        #region Public
        public static BossFallingPillarField Create(InGameContext inGameContext, Rect arena, ObjectBase player, ObjectBase boss)
        {
            var go = new GameObject("BossFallingPillarField");
            var field = go.AddComponent<BossFallingPillarField>();
            field.Init(inGameContext, arena, player, boss);
            return field;
        }
        #endregion

        #region LifeCycle
        private void FixedUpdate()
        {
            float time = Time.time;
            if (time < _nextSpawn || _arena.width < FallingPillarEdgeMargin * 2f + 1f) return;
            if (_boss == null || _boss.Context == null || _boss.Context.IsDead) return;
            //큰 스킬을 모으는 동안은 떨어뜨리지 않는다 (핵 · 안전지대에 집중하게)
            bool casting = _inGameContext.Battle.OverdriveQuest != null && _inGameContext.Battle.OverdriveQuest.IsCasting;
            //정한 페이즈부터, 맵 패턴이 도는 동안은 쉰다 (한 번에 주인공 하나)
            bool resting = _boss.Phase < FallingPillarFromPhase || _inGameContext.Battle.IsMapPatternPlaying || _inGameContext.Battle.IsMapEventActive;
            if (_boss.Context.IsInvincible || casting || resting || _inGameContext.Battle.FallingPillars.Count >= FallingPillarMaxAlive)
            {
                _nextSpawn = time + 1f;
                return;
            }
            _nextSpawn = time + Random.Range(FallingPillarIntervalMin, FallingPillarIntervalMax);
            TrySpawn();
        }
        #endregion

        #region Private
        private void TrySpawn()
        {
            float xMin = _arena.xMin + FallingPillarEdgeMargin;
            float xMax = _arena.xMax - FallingPillarEdgeMargin;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                float x = _player != null && Random.value < FallingPillarAimChance
                    ? _player.transform.position.x + Random.Range(-FallingPillarAimSpread, FallingPillarAimSpread)
                    : Random.Range(xMin, xMax);
                x = Mathf.Clamp(x, xMin, xMax);
                if (!IsFarFromOthers(x) || !TryFindGround(x, out float landY)) continue;
                if (_arena.yMax - landY < FallingPillarHeight + 0.5f) continue;

                //예고가 끝나는 박 이후 첫 정박에 박힌다
                double beat = _inGameContext.Battle.Beat.Now + FallingPillarWarnBeats;
                float landTime = _inGameContext.Battle.Beat.TimeOf(System.Math.Ceiling(beat - 1e-6));
                BossFallingPillar.Spawn(_inGameContext, transform, x, landY, _arena.yMax, landTime);
                return;
            }
        }

        private bool IsFarFromOthers(float x)
        {
            foreach (var pillar in _inGameContext.Battle.FallingPillars)
                if (pillar != null && Mathf.Abs(pillar.X - x) < FallingPillarMinGap) return false;
            return true;
        }

        //천장에서 아래로 내려가며 처음 만나는 단단한 땅 (한쪽 발판 · 움직이는 덩어리 · 몸은 지나친다)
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
        #endregion
    }
}
