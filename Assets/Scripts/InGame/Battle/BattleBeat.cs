using System;
using UnityEngine;

namespace InGame.Battle
{
    /// <summary>
    /// 전투의 박자 시계. mori-kit 결투(Duel)의 박 시계를 옮긴 것이다. 보스의 박 커맨드(BossBeatClock)와 박 판정(정박 공격)이 같이 쓴다.
    /// 보스전이 시작될 때(BossBattleController.Begin) 0박을 다시 잡는다. 그 전에 물으면 처음 물은 순간이 0박이다.
    /// 지금은 음악과 묶지 않고 BPM으로 센다. 음악(FMOD)을 붙이면 StartTime을 음악이 시작한 시각으로 맞추면 된다
    /// </summary>
    public static class BattleBeat
    {
        #region Fields
        //테이블로 차후 관리해야하는 부분
        //전투의 템포. 2026/11/26 회의에서 테스트 기준으로 정한 값이다
        public const float Bpm = 170f;
        //정박으로 보는 오차(초). 박에서 이만큼 안쪽에 시작한 공격이 정박 공격이다
        public const float OnBeatWindow = 0.07f;
        //정박 공격의 위력 배율
        public const float OnBeatPowerMultiplier = 1.5f;

        public static float BeatSeconds => 60f / Bpm;
        //0박의 시각(초. Time.time). 음수면 아직 잡지 않았다
        private static float _startTime = -1f;
        #endregion

        #region Public
        /// <summary>0박을 지금으로 다시 잡는다 (보스전 시작)</summary>
        public static void Restart() => _startTime = Time.time;

        /// <summary>지금이 몇 박째인지(소수 포함)</summary>
        public static double Now => (Time.time - StartTime) / BeatSeconds;

        /// <summary>박 번호의 시각(초. Time.time)</summary>
        public static float TimeOf(double beat) => StartTime + (float)(beat * BeatSeconds);

        /// <summary>그 시각이 가장 가까운 박에서 몇 초 떨어져 있는지</summary>
        public static float DistanceToBeat(float time)
        {
            double beat = (time - StartTime) / BeatSeconds;
            return Mathf.Abs((float)((beat - Math.Round(beat)) * BeatSeconds));
        }

        /// <summary>그 시각이 정박인지 (OnBeatWindow 안)</summary>
        public static bool IsOnBeat(float time) => DistanceToBeat(time) <= OnBeatWindow;
        #endregion

        #region Private
        //플레이를 다시 시작하면 Time.time이 처음부터 다시 세므로 지난 플레이의 0박이 남아 있으면 다시 잡는다
        private static float StartTime
        {
            get
            {
                if (_startTime < 0f || _startTime > Time.time) _startTime = Time.time;
                return _startTime;
            }
        }
        #endregion
    }
}
