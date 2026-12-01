using InGame.Battle.Feel;
using InGame.Component.Controller;
using InGame.Component.Controller.Boss.Commands;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle.Hazard
{
    /// <summary>
    /// 맵 패턴 (mori-kit 전역 공격). 결투자가 정한 마디마다 넷 중 하나를 낸다 (BossBrain → Map 커맨드).
    ///  · 유도 미사일: 결투자 자리에서 위로 퍼지듯 쏘아 올린 탄이 플레이어를 쫓는다 — 계속 움직이기, 카운터로 무효화
    ///  · 낙뢰 기둥: 예고 순간의 플레이어 발밑(조금 흔들어서)에 바닥부터 천장까지 떨어진다 — 박마다 옆으로
    ///  · 가로 레이저: 낮은 것(점프)과 높은 것(바닥에 서 있기)이 번갈아 결투장을 가로지른다
    ///  · 충격파 장벽: 양 끝에서 번갈아 밀려온다 — 점프로 넘기
    /// 위험물은 박에 맞춰 내보낸다(시작 뒤 BossMapIntroBeats부터 간격마다, 예고 뒤 타격). 기둥 · 레이저 · 장벽은 카운터로 막을 수 없다.
    /// 한 번에 하나만 돈다. 도는 동안은 결투자가 다른 패턴을 시작하지 않는다 (IsActive)
    /// </summary>
    public class BossMapEvent : MonoBehaviour
    {
        #region Types
        //Storm : 장벽 · 낮은 레이저 · 낙뢰를 번갈아 내는 통합 맵 패턴 (2026/11/28)
        public enum Kind { Missiles, Columns, Lasers, Walls, Storm }
        #endregion

        #region Fields
        private ControllerBossAI _boss;
        private Kind _kind;
        private double _startBeat;
        private int _index;
        //충격파 장벽 · 낙뢰가 처음 나오는 쪽 (플레이어 반대쪽 끝)
        private float _side;
        private float _endTime = float.MaxValue;
        #endregion

        #region Init
        private void Init(ControllerBossAI boss, Kind kind)
        {
            _boss = boss;
            _kind = kind;
            _startBeat = boss.Battle.Beat.Now;
            var target = boss.Target;
            float playerX = target != null ? target.position.x : boss.transform.position.x;
            _side = playerX < boss.Arena.center.x ? 1f : -1f;
            boss.Battle.PlaySound(BattleSynth.SfxGate, 0.6f, 0.6f);
            //피하는 법을 머리 위에 (mori-kit 맵 패턴 설명)
            boss.Battle.ShowCueAbove(boss.transform, CueThreatHeight + 2.4f, GetHint(kind), CueTipColor, 0.75f);

            //맵 패턴은 한 번에 하나만 돈다. 도는 동안 다른 맵 패턴과 기둥이 쉬도록 전투에 건다
            boss.Battle.SetMapEvent(this);
        }
        #endregion

        #region Public
        /// <summary>그 맵 패턴에서 결투자가 무적으로 떠 있는지 (낙뢰 · 레이저)</summary>
        public static bool IsInvulnerable(Kind kind) => kind is Kind.Columns or Kind.Lasers;

        /// <summary>맵 패턴을 시작한다. 지금 박을 0박으로 센다. 이미 돌고 있으면 그것을 돌려준다</summary>
        public static BossMapEvent Begin(ControllerBossAI boss, Kind kind)
        {
            if (boss.Battle.IsMapEventActive) return boss.Battle.MapEvent;
            var go = new GameObject($"BossMapEvent {kind}");
            var mapEvent = go.AddComponent<BossMapEvent>();
            mapEvent.Init(boss, kind);
            return mapEvent;
        }
        #endregion

        #region LifeCycle
        private void FixedUpdate()
        {
            if (_boss == null || _boss.Context == null || _boss.Context.IsDead)
            {
                Destroy(gameObject);
                return;
            }

            GetSchedule(out int count, out float interval, out float lead);
            double relative = _boss.Battle.Beat.Now - _startBeat;
            while (_index < count && relative >= BossMapIntroBeats + _index * interval)
            {
                float strikeTime = _boss.Battle.Beat.TimeOf(_startBeat + BossMapIntroBeats + lead + _index * interval);
                Spawn(_index, strikeTime);
                _index++;
                //마지막 위험물이 끝날 즈음 맵 패턴을 끝낸다
                if (_index == count) _endTime = strikeTime + GetTail();
            }
            if (Time.time >= _endTime) Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_boss != null && _boss.Battle.MapEvent == this) _boss.Battle.SetMapEvent(null);
        }
        #endregion

        #region Private
        private static string GetHint(Kind kind) => kind switch
        {
            Kind.Missiles => "계속 움직이고, 대시 · 카운터로",
            Kind.Columns => "예고 줄을 보고 박마다 옆으로",
            Kind.Lasers => "낮으면 점프, 높으면 바닥에",
            Kind.Storm => "장벽 · 레이저는 점프, 낙뢰는 옆으로",
            _ => "박에 맞춰 점프로 넘기",
        };

        private void GetSchedule(out int count, out float interval, out float lead)
        {
            switch (_kind)
            {
                case Kind.Missiles: count = BossMapMissileCount; interval = BossMapMissileInterval; lead = 0f; break;
                case Kind.Columns: count = BossMapColumnCount; interval = BossMapColumnInterval; lead = BossMapColumnTelegraph; break;
                case Kind.Lasers: count = BossMapLaserCount; interval = BossMapLaserInterval; lead = BossMapLaserTelegraph; break;
                case Kind.Storm: count = BossMapStormCount; interval = BossMapStormInterval; lead = BossMapStormTelegraph; break;
                default: count = BossMapWallCount; interval = BossMapWallInterval; lead = BossMapWallTelegraph; break;
            }
        }

        //마지막 타격 뒤 위험물이 남아 있는 시간(초)
        private float GetTail()
        {
            switch (_kind)
            {
                case Kind.Missiles: return BossMissileHoming + 1f;
                case Kind.Walls:
                case Kind.Storm: return _boss.Arena.width > 1f ? _boss.Arena.width / BossMapWallSpeed + 0.3f : 3f;
                default: return 0.5f;
            }
        }

        private void Spawn(int index, float strikeTime)
        {
            //폭풍: 장벽 → 낮은 레이저 → 낙뢰 → 낮은 레이저를 되풀이한다 (레이저는 늘 낮은 줄, 장벽은 번갈아 양 끝에서)
            if (_kind == Kind.Storm)
            {
                switch (index % 4)
                {
                    case 0: SpawnKind(Kind.Walls, index / 4, strikeTime); break;
                    case 2: SpawnKind(Kind.Columns, index, strikeTime); break;
                    default: SpawnKind(Kind.Lasers, 0, strikeTime); break;
                }
                return;
            }
            SpawnKind(_kind, index, strikeTime);
        }

        private void SpawnKind(Kind kind, int index, float strikeTime)
        {
            var target = _boss.Target;
            var arena = _boss.Arena;
            Vector2 bossPosition = _boss.transform.position;
            float playerX = target != null ? target.position.x : bossPosition.x;
            float playerY = target != null ? target.position.y : bossPosition.y;
            switch (kind)
            {
                case Kind.Missiles:
                {
                    //위로 퍼지듯 쏘아 올린 뒤 쫓는다 (번갈아 좌우로, 세 발마다 조금씩 더 벌어진다)
                    float angle = Mathf.PI * 0.5f + (index % 2 == 0 ? 1f : -1f) * (BossMissileSpread + BossMapMissileSpreadStep * (index / 2 % 3));
                    var velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * BossMissileSpeed;
                    BossMissile.Spawn(_boss.GameContext, _boss.Context, target, bossPosition + new Vector2(0f, BossMissileOriginY), velocity);
                    break;
                }
                case Kind.Columns:
                {
                    float x = playerX + (Random.value - 0.5f) * BossMapColumnJitter;
                    if (arena.width > 1f) x = Mathf.Clamp(x, arena.xMin + 0.5f, arena.xMax - 0.5f);
                    float floorY = BossAirMotion.FindFloor(_boss, x, playerY);
                    float ceilingY = BossAirMotion.GetCeiling(_boss, floorY, x);
                    BossSpike.Spawn(_boss.GameContext, _boss.Context, x, BossMapColumnWidth * 0.5f, ceilingY, ceilingY - floorY, false, strikeTime);
                    break;
                }
                case Kind.Lasers:
                {
                    bool low = index % 2 == 0;
                    float floorY = BossAirMotion.FindFloor(_boss, playerX, playerY);
                    float bottom = low ? floorY : floorY + BossMapLaserHighBottom;
                    float x0 = arena.width > 1f ? arena.xMin : playerX - 20f;
                    float x1 = arena.width > 1f ? arena.xMax : playerX + 20f;
                    BossLaserBeam.Spawn(_boss.GameContext, _boss.Context, x0, x1, bottom, BossMapLaserThickness, strikeTime, low ? "점프!" : "바닥에!");
                    break;
                }
                default:
                {
                    if (arena.width <= 1f) break;
                    float side = (index % 2 == 0 ? 1f : -1f) * _side;
                    float x = side > 0f ? arena.xMax - BossMapWallThickness * 0.5f : arena.xMin + BossMapWallThickness * 0.5f;
                    float floorY = BossAirMotion.FindFloor(_boss, x, playerY + 1f);
                    BossWallHazard.Spawn(_boss.GameContext, _boss.Context, new Vector2(x, floorY + BossMapWallHeight * 0.5f),
                        new Vector2(BossMapWallThickness, BossMapWallHeight), -side * BossMapWallSpeed, strikeTime, arena, false, BossMapPower);
                    break;
                }
            }
        }
        #endregion
    }
}
