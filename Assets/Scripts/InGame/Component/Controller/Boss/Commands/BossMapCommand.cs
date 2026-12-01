using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle.Hazard;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Map : 맵 패턴(mori-kit 전역 공격)을 시작한다. 위험물은 BossMapEvent가 박에 맞춰 혼자 내보낸다.
    ///  · 유도 미사일 · 충격파 장벽: 결투자는 무적이 아니다. 시작하고 바로 끝나서 결투자는 쉬기로 돌아가 걸으며 거리를 잰다 (맵 패턴이 도는 동안은 다른 패턴을 시작하지 않는다)
    ///  · 낙뢰 기둥 · 가로 레이저: 결투자는 무적으로 떠올라 플레이어 쪽 위를 따라다니다가 맵 패턴이 끝나면 내려온다
    /// BossBrain이 정한 마디에 끼워 넣는다 (스스로 고르지 않는 패턴).
    /// Param1 = Missiles · Columns · Lasers · Walls
    /// </summary>
    public class BossMapCommand : BossCommand
    {
        #region Fields
        private BossMapEvent.Kind _kind;
        #endregion

        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            BossMapEvent.Begin(boss, _kind);
            //배경으로 돌린다: 위험물은 저절로 나오고 결투자는 바로 다음 패턴(붙어 치기)으로 간다
            if (BossMapPatternsInBackground || !BossMapEvent.IsInvulnerable(_kind)) return;

            var context = boss.Context;
            boss.StopMove();
            if (!context.IsScriptedMotion) boss.HoverGroundY = boss.transform.position.y;
            if (!context.IsScriptedMotion) context.BeginScriptedMotion(0f);
            context.SetInvincible(true);
            //떠 있는 쪽 (플레이어에서 결투자 쪽으로 BossMapHoverOffset 떨어진 위)
            float side = boss.Target != null && boss.Target.position.x > boss.transform.position.x ? -1f : 1f;
            try
            {
                while (boss.Battle.IsMapEventActive)
                {
                    Vector2 position = boss.transform.position;
                    float targetX = boss.Target != null ? boss.Target.position.x + side * BossMapHoverOffset : position.x;
                    var arena = boss.Arena;
                    if (arena.width > BossHoverArenaMargin * 2f)
                        targetX = Mathf.Clamp(targetX, arena.xMin + BossHoverArenaMargin, arena.xMax - BossHoverArenaMargin);
                    float ceilingY = BossAirMotion.GetCeiling(boss, boss.HoverGroundY, position.x);
                    float hoverY = Mathf.Min(boss.HoverGroundY + BossMapHoverHeight, ceilingY - context.ObjectData.ColliderSize.y - BossHoverCeilingMargin);
                    float velocityX = Mathf.Clamp((targetX - position.x) * BossHoverFollow, -BossAirMaxSpeedX, BossAirMaxSpeedX);
                    context.SetScriptedVelocity(new Vector2(velocityX, (hoverY - position.y) * BossHoverRise));
                    boss.FaceTarget();
                    await UniTask.WaitForFixedUpdate(cancellationToken);
                }
            }
            finally
            {
                //내려온다 (떠 있던 몸은 패턴 상태가 끝날 때 내려놓는다)
                context.SetInvincible(false);
                context.EndScriptedMotion();
            }
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader) => reader.ReadEnum(1, "Kind", out _kind);
        #endregion
    }
}
