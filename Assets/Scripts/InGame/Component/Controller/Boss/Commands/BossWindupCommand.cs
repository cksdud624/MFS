using System.Globalization;
using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Battle;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// Windup : 기술의 예고 단계 (결투자 직접 패턴 재설계의 공통 박자 틀: 붙기 → 예고 → 타격 → 후딜).
    /// 앞의 Approach로 거리를 맞춘 뒤 부른다. 그 자리에 서서 정한 박만큼 예고하고, 예고가 끝나는 정박에 다음 줄(Attack · Counter · Shot)이 친다.
    /// 반박 격자에 맞춰 시작하므로 예고부터 타격까지는 언제나 같은 길이다 (거리와 상관없음).
    /// 칠 방향은 예고를 시작하는 순간 굳힌다 (그 뒤로 플레이어를 따라 돌지 않는다).
    /// 칠 시각을 머리 위 표식 · 카운터 타이밍 고리(BattleCues)와 결투자 몸 표시(ObjectContext.MovePhase)에 알린다.
    /// Param1 = 예고 박 ("2"). 도약처럼 예고 도중에 다른 줄이 이어서 움직이면 "2:1.25" = 칠 때까지 2박, 이 줄은 1.25박만 기다린다
    /// Param2 = 대응법 (Melee = 카운터, Low = 점프, Charge = 대시, Counter = 때리지 않기, Projectile = 움직임)
    /// </summary>
    public class BossWindupCommand : BossCommand
    {
        #region Fields
        private float _totalBeats;
        private float _waitBeats;
        private BattleCues.ThreatKind _kind;
        #endregion

        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var context = boss.Context;
            boss.StopMove();
            float now = Time.time;
            //반박 격자에 맞춰 시작한다: 칠 시각 = 다음 반박 + 예고 박
            double start = System.Math.Ceiling(BattleBeat.Now * 2.0 - 1e-6) / 2.0;
            float strikeTime = BattleBeat.TimeOf(start + _totalBeats);
            float waitUntil = strikeTime - (_totalBeats - _waitBeats) * BattleBeat.BeatSeconds;
            BattleCues.SetThreat(boss.transform, strikeTime, _kind);
            context.SetMovePhase(BossMovePhase.Windup, now, strikeTime, _kind);
            //칠 방향은 예고를 시작하는 순간 굳힌다 (2026/11/28 피드백: 끝까지 플레이어를 따라 돌면 반대로 피해도 휙 돌아서 맞아 불합리하다)
            boss.FaceTarget();
            //뒤따르는 도약 · 내리꽂기가 갈 자리도 지금 굳힌다
            BossAirMotion.LockTarget(boss);
            while (Time.time < waitUntil) await UniTask.WaitForFixedUpdate(cancellationToken);
            //예고를 다 기다렸으면 이제 친다 (타격 번쩍). 도약처럼 이어서 움직이는 줄이 남았으면 예고 표시를 그대로 둔다
            if (_waitBeats >= _totalBeats) context.SetMovePhase(BossMovePhase.Strike, Time.time, Time.time + BattleBeat.BeatSeconds * 0.5f, _kind);
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader)
        {
            bool ok = reader.ReadText(1, "Beats", out string beats) & reader.ReadEnum(2, "Kind", out _kind);
            if (!ok) return false;
            string[] parts = beats.Split(':');
            if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out _totalBeats) || _totalBeats <= 0f)
                return reader.Error($"Beats must be a positive number or total:wait (was '{beats}').");
            _waitBeats = _totalBeats;
            if (parts.Length > 1 && (!float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out _waitBeats) || _waitBeats < 0f || _waitBeats > _totalBeats))
                return reader.Error($"Beats wait must be between 0 and total (was '{beats}').");
            return true;
        }
        #endregion
    }
}
