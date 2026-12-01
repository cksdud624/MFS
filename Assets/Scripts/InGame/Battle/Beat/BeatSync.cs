using System;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle.Beat
{
    /// <summary>
    /// 박 맞추기 (플레이어 공격 · 카운터 공격). 맞는 순간만 박 격자(반박 단위)에 살짝 붙인다 — 휘두르기는 누르자마자 시작한다.
    ///  · 맞을 시각이 다음 격자보다 조금(BeatSyncEarlyWindow) 이르면 그 격자까지 미룬다. 그 대신 휘두르기 애니메이션을 그만큼 아주 조금 늦춘다(최대 BeatSyncMaxSlow)
    ///  · 격자를 막 지나서(BeatSyncLateWindow 안) 맞으면 그대로 두고 박에 맞은 것으로 본다
    ///  · 그 밖이면 아무것도 바꾸지 않는다 — 박을 무시하고 쳐도 어색하지 않게
    ///  · 맞는 소리는 오디오 예약 재생으로 격자 시각에 정확히 울린다 (물리 주기 20ms에 끌려가지 않게)
    ///  · 박에 가까울수록(정확도 0 ~ 1) 데미지 · 히트스톱 · 소리가 조금씩 진해진다. 정박/엇박 둘로 끊지 않는다
    /// 전투마다 하나이고 BattleContext가 든다(BeatSync). 켜고 끄기와 화면 아래 수치 표시는 에디터 테스트 키(EditorTestKeys)로 바꾼다
    /// </summary>
    public class BeatSync
    {
        #region Fields
        //전투의 박자 시계. 격자와 정박을 이 박으로 잰다
        private readonly BattleBeat _beat;

        //켜져 있는지. 끄면 예전 방식(시작 시각 정박 판정)으로 돌아간다
        public bool Enabled { get; private set; } = BeatSyncEnabledByDefault;
        //수치 표시를 켰는지
        public bool ShowReadout { get; private set; }
        //마지막 타격 기록 (수치 표시)
        public string LastReport { get; private set; } = "아직 친 기록 없음";
        #endregion

        #region Init
        public BeatSync(BattleBeat beat)
        {
            _beat = beat;
        }
        #endregion

        #region Public
        public void SetEnabled(bool enabled) => Enabled = enabled;

        public void SetShowReadout(bool show) => ShowReadout = show;

        /// <summary>
        /// 원래 맞을 시각(naturalHitTime)을 박 격자에 붙일지 정한다. 붙이면 true와 함께 미룰 시간(delay, 0 이상)과 격자 시각(gridTime)을 준다.
        /// 꺼져 있거나 격자에서 멀면 false (delay 0, gridTime -1)
        /// </summary>
        public bool TryPlan(float naturalHitTime, out float delay, out float gridTime)
        {
            delay = 0f;
            gridTime = -1f;
            if (!Enabled) return false;

            float step = BeatSeconds * BeatSyncGridBeats;
            float zero = _beat.TimeOf(0);
            double index = (naturalHitTime - zero) / step;
            float previous = zero + (float)(Math.Floor(index) * step);
            float next = previous + step;

            //격자를 막 지났다: 이미 박에 맞았다
            if (naturalHitTime - previous <= BeatSyncLateWindow)
            {
                gridTime = previous;
                return true;
            }
            //격자 조금 앞이다: 격자까지 미룬다
            if (next - naturalHitTime <= BeatSyncEarlyWindow)
            {
                delay = next - naturalHitTime;
                gridTime = next;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 누른 시각이 정박(온박)에 얼마나 가까운지 0 ~ 1. 정박에서 BeatSyncBonusWindow 떨어지면 0, 사이는 부드럽게(smoothstep).
        /// 데미지 · 히트스톱 · 소리의 진하기를 정한다
        /// </summary>
        public float Closeness(float pressTime)
        {
            float distance = _beat.DistanceToBeat(pressTime);
            float k = Mathf.Clamp01(1f - distance / Mathf.Max(0.001f, BeatSyncBonusWindow));
            return k * k * (3f - 2f * k);
        }

        /// <summary>미룬 시간을 휘두르기 길이에 나눠 늦출 애니메이션 속도 (1 = 그대로). 최대 BeatSyncMaxSlow까지만 늦춘다</summary>
        public float AnimationSpeedFor(float swingSeconds, float delay)
        {
            if (delay <= 0f || swingSeconds <= 0f) return 1f;
            return Mathf.Max(1f - BeatSyncMaxSlow, swingSeconds / (swingSeconds + delay));
        }

        /// <summary>정확도로 데미지 배율 (1 ~ 정박 배율)</summary>
        public float PowerMultiplier(float closeness) => Mathf.Lerp(1f, OnBeatPowerMultiplier, Mathf.Clamp01(closeness));

        /// <summary>타격 기록을 남긴다 (화면 아래 수치 표시)</summary>
        public void Report(string label, float pressTime, float delay, float speed, float closeness, bool snapped)
        {
            //누른 시각이 가장 가까운 정박보다 이르면 −, 늦으면 +
            double beat = (pressTime - _beat.TimeOf(0)) / BeatSeconds;
            float offset = (float)((beat - Math.Round(beat)) * BeatSeconds);
            LastReport = $"{label} · 정박에서 {Signed(offset * 1000f)}ms"
                         + $" · {(snapped ? $"격자에 붙임(미룸 {delay * 1000f:0}ms)" : "그대로")}"
                         + $" · 애니 {speed * 100f:0}% · 정확도 {closeness * 100f:0}%";
        }
        #endregion

        #region Private
        private static string Signed(float value) => value >= 0f ? $"+{value:0}" : $"{value:0}";
        #endregion
    }
}
