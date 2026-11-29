using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Hover : 떠올라 플레이어 쪽 위(플레이어에서 BossHoverOffset만큼 떨어진 자리)를 따라다닌다 (mori-kit 폭격의 체공).
    /// Perch로 등록하면 대신 가까운 결투장 끝 위로 비켜서 체공한다 (맵 패턴: 기둥 · 지형이 지나갈 길을 비운다).
    /// 높이는 이 커맨드를 시작한 자리의 발 높이부터 잰다. 가로는 결투장 가장자리 안쪽까지, 가로 속도는 BossAirMaxSpeedX까지다.
    /// 정한 박 길이가 지나면 끝나고, 떠 있는 채로 다음 커맨드(대개 Dive)로 넘어간다. 패턴이 끊기면 떨어진다.
    /// Param1 = 높이(칸), Param2 = 시간(박)
    /// </summary>
    public class BossHoverCommand : BossCommand
    {
        #region Fields
        private float _height;
        private float _beats;
        //가까운 결투장 끝 위로 비켜서 체공하는지 (Perch)
        private readonly bool _perch;
        #endregion

        #region Init
        public BossHoverCommand(bool perch = false) => _perch = perch;
        #endregion

        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            var context = boss.Context;
            //이미 떠 있으면(앞 Hover에 이어서) 처음 뜬 자리를 기준으로 같은 높이를 지킨다
            if (!context.IsScriptedMotion) boss.HoverGroundY = boss.transform.position.y;
            float hoverY = boss.HoverGroundY + _height;
            float duration = _beats * BattleBeat.BeatSeconds;

            boss.StopMove();
            if (!context.IsScriptedMotion) context.BeginScriptedMotion(0f);
            bool finished = false;
            try
            {
                float elapsed = 0f;
                while (elapsed < duration)
                {
                    Vector2 position = boss.transform.position;
                    float targetX = position.x;
                    var arena = boss.Arena;
                    if (_perch && arena.width > BossPerchEdgeMargin * 2f)
                    {
                        //처음 고른 끝을 패턴 내내 지킨다 (맵을 가로질러 날아가지 않게)
                        if (elapsed <= 0f && !boss.HasPerchSide)
                            boss.PerchSide = position.x >= arena.center.x ? 1 : -1;
                        targetX = boss.PerchSide > 0 ? arena.xMax - BossPerchEdgeMargin : arena.xMin + BossPerchEdgeMargin;
                    }
                    else if (boss.Target != null)
                    {
                        float side = boss.Target.position.x < position.x ? -1f : 1f;
                        targetX = boss.Target.position.x - side * BossHoverOffset;
                    }
                    if (!_perch && arena.width > BossHoverArenaMargin * 2f)
                        targetX = Mathf.Clamp(targetX, arena.xMin + BossHoverArenaMargin, arena.xMax - BossHoverArenaMargin);

                    float velocityX = Mathf.Clamp((targetX - position.x) * (_perch ? BossPerchFollow : BossHoverFollow), -BossAirMaxSpeedX, BossAirMaxSpeedX);
                    //천장이 내려와 있으면 그 아래에 뜬다
                    float ceilingY = BossAirMotion.GetCeiling(boss, boss.HoverGroundY, position.x);
                    float bodyHeight = context.ObjectData.ColliderSize.y;
                    float clampedY = Mathf.Min(hoverY, ceilingY - bodyHeight - BossHoverCeilingMargin);
                    float velocityY = (clampedY - position.y) * BossHoverRise;
                    context.SetScriptedVelocity(new Vector2(velocityX, velocityY));
                    boss.FaceTarget();

                    await UniTask.WaitForFixedUpdate(cancellationToken);
                    elapsed += Time.fixedDeltaTime;
                }
                finished = true;
            }
            finally
            {
                //끝까지 떠 있었으면 다음 커맨드(Dive)가 이어서 날도록 궤도를 그대로 두고 멈춰 세운다. 끊겼으면 떨어진다
                if (finished) context.SetScriptedVelocity(Vector2.zero);
                else context.EndScriptedMotion();
            }
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader)
            => reader.ReadPositiveFloat(1, "Height", out _height) & reader.ReadPositiveFloat(2, "Beats", out _beats);
        #endregion
    }
}
