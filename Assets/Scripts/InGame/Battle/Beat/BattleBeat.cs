using System;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle.Beat
{
    /// <summary>
    /// 전투의 박자 시계. mori-kit 결투(Duel)의 박 시계를 옮긴 것이다. 보스의 박 커맨드(Sync, UntilBeat)와 박 판정(정박 공격)이 같이 쓴다.
    /// 전투마다 하나이고 BattleContext가 든다(Beat). 보스전이 시작될 때(BossBattleController.Begin) 0박을 다시 잡는다. 그 전에 물으면 처음 물은 순간이 0박이다.
    /// 지금은 음악과 묶지 않고 BPM(BattleBpm. 한 박의 길이는 BeatSeconds)으로 센다. 음악(FMOD)을 붙이면 0박의 시각을 음악이 시작한 시각으로 맞추면 된다
    /// </summary>
    public class BattleBeat
    {
        #region Fields
        //0박의 시각(초. Time.time). 음수면 아직 잡지 않았다
        private float _startTime = -1f;

        /// <summary>지금이 몇 박째인지(소수 포함)</summary>
        public double Now => (Time.time - StartTime) / BeatSeconds;

        //아직 0박을 잡지 않았으면 처음 물은 지금이 0박이다
        private float StartTime
        {
            get
            {
                if (_startTime < 0f) _startTime = Time.time;
                return _startTime;
            }
        }
        #endregion

        #region Public
        /// <summary>0박을 지금으로 다시 잡는다 (보스전 시작)</summary>
        public void Restart() => _startTime = Time.time;

        /// <summary>박 번호의 시각(초. Time.time)</summary>
        public float TimeOf(double beat) => StartTime + (float)(beat * BeatSeconds);

        /// <summary>그 시각이 가장 가까운 박에서 몇 초 떨어져 있는지</summary>
        public float DistanceToBeat(float time)
        {
            double beat = (time - StartTime) / BeatSeconds;
            return Mathf.Abs((float)((beat - Math.Round(beat)) * BeatSeconds));
        }

        /// <summary>그 시각이 정박인지 (OnBeatWindow 안)</summary>
        public bool IsOnBeat(float time) => DistanceToBeat(time) <= OnBeatWindow;
        #endregion
    }
}
