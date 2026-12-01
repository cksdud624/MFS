using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// 도약 · 체공 · 내리꽂기 커맨드가 같이 쓰는 계산
    /// </summary>
    public static class BossAirMotion
    {
        #region Public
        /// <summary>지금 플레이어 자리를 굳힌다 (Windup이 예고를 시작할 때 부른다)</summary>
        public static void LockTarget(ControllerBossAI boss)
        {
            if (boss == null || boss.Target == null) return;
            boss.LockTarget(boss.Target.position.x);
        }

        /// <summary>
        /// 도약 · 내리꽂기가 갈 가로 위치: 방금(BossLockedTargetLifetime 안) 굳힌 자리가 있으면 그 자리를, 없으면 지금 플레이어 자리를 쓴다.
        /// 시작 자리에서 BossLeapMaxDistance 안으로, 결투장 안으로 자른다. 굳힌 자리는 한 번 쓰면 지운다
        /// </summary>
        public static float GetLockedX(ControllerBossAI boss, float startX)
        {
            if (!boss.TryConsumeLockedTarget(BossLockedTargetLifetime, out float lockedX)) return GetChaseX(boss, startX);
            float x = Mathf.Clamp(lockedX, startX - BossLeapMaxDistance, startX + BossLeapMaxDistance);
            var arena = boss.Arena;
            if (arena.width > 1f) x = Mathf.Clamp(x, arena.xMin + 0.5f, arena.xMax - 0.5f);
            return x;
        }

        /// <summary>따라갈 가로 위치: 플레이어 자리를 시작 자리에서 BossLeapMaxDistance 안으로, 결투장 안으로 자른다</summary>
        public static float GetChaseX(ControllerBossAI boss, float startX)
        {
            float x = boss.Target != null ? boss.Target.position.x : boss.transform.position.x;
            x = Mathf.Clamp(x, startX - BossLeapMaxDistance, startX + BossLeapMaxDistance);
            var arena = boss.Arena;
            if (arena.width > 1f) x = Mathf.Clamp(x, arena.xMin + 0.5f, arena.xMax - 0.5f);
            return x;
        }

        /// <summary>그 자리 발밑의 바닥 높이. 솟아 있는 지형 덩어리(좁히기 · 대지 올리기)가 있으면 그 윗면이다. 못 찾으면 y</summary>
        public static float FindFloor(ControllerBossAI boss, float x, float y)
            => boss.Battle.GetFloorTop(x, FindStaticFloor(x, y));

        /// <summary>그 자리 발밑의 원래 바닥(움직이지 않는 단단한 맵) 높이. 못 찾으면 y</summary>
        public static float FindStaticFloor(float x, float y)
        {
            var hits = Physics2D.RaycastAll(new Vector2(x, y + 0.5f), Vector2.down, 30f);
            foreach (var hit in hits)
            {
                var collider = hit.collider;
                if (collider == null || collider.isTrigger) continue;
                var body = collider.attachedRigidbody;
                if (body != null && body.bodyType != RigidbodyType2D.Static) continue;
                return hit.point.y;
            }
            return y;
        }

        /// <summary>결투장 천장 높이. 결투장이 없으면 바닥 + BossSpikeCeilingFallback</summary>
        public static float GetCeiling(ControllerBossAI boss, float floorY)
            => boss.Arena.height > 1f ? boss.Arena.yMax : floorY + BossSpikeCeilingFallback;

        /// <summary>그 x의 지금 천장 높이. 내려와 있는 천장 덩어리(천장 좁히기)가 있으면 그 아랫면이다</summary>
        public static float GetCeiling(ControllerBossAI boss, float floorY, float x)
            => boss.Battle.GetCeilingBottom(x, GetCeiling(boss, floorY));

        /// <summary>박 수를 초로</summary>
        public static float Beats(float beats) => beats * BeatSeconds;
        #endregion
    }
}
