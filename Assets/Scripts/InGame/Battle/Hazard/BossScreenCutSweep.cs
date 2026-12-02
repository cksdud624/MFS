using System.Threading;
using Cysharp.Threading.Tasks;
using InGame.Fx;
using UnityEngine;

namespace InGame.Battle.Hazard
{
    /// <summary>
    /// 압축 패턴(P2-02)의 화면 연출. 고화질 그림(BossHiResSweep)과 같은 경로(압축 공간 가운데 기준, 같은 박, 같은 커브, 시작 · 끝 옮기기)로 보이지 않는 물체가 지나가고,
    /// 카메라 화면에 들어오는 순간 화면 연출 그림을 화면 전체에 한 번 재생한다(ScreenCutPlayer). 물체가 다 지나가고 재생도 끝나야(또는 생략되어야) 끝난다.
    /// 그림과 규칙은 BossCompressSweepSettings.Image의 CutArt, CutRule이 정한다. ViewHeight, Brightness, FacesRight는 쓰지 않는다(화면을 꽉 채우고, 방향은 규칙의 뒤집기)
    /// </summary>
    public static class BossScreenCutSweep
    {
        #region Public
        public static async UniTask Play(ScreenCutRule rule, ScreenCutArt art, Vector2 spaceCenter, float direction, BossCompressSweepSettings.Image look,
            float duration, CancellationToken cancellationToken)
        {
            var anchor = new Vector2(spaceCenter.x, spaceCenter.y + look.OffsetY);
            ScreenCutPlayer.TryGetViewRect(Camera.main, out var view);
            //기본 경로: 화면(+ 규칙의 들어옴 여유) 밖에서 시작해 반대쪽 밖에서 끝난다
            float halfTravel = view.width * 0.5f + Mathf.Abs(view.center.x - anchor.x) + Mathf.Max(0f, rule.TriggerMargin) + 1f;
            float from = anchor.x - direction * halfTravel + direction * look.StartOffset;
            float to = anchor.x + direction * halfTravel + direction * look.EndOffset;
            duration = Mathf.Max(0.05f, duration);
            float begin = Time.time;
            await ScreenCutPlayer.Play(rule, art,
                () => new Vector2(Mathf.LerpUnclamped(from, to, look.Progress(Mathf.Clamp01((Time.time - begin) / duration))), anchor.y),
                () => Time.time - begin >= duration, direction, cancellationToken);
            //재생이 먼저 끝나도 물체가 다 지나갈 때까지 기다린다(다음 박에 결투자가 나타나는 시점이 고화질 그림과 같게)
            while (Time.time - begin < duration) await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
        }
        #endregion
    }
}
