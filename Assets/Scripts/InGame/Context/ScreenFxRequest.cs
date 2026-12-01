using UnityEngine;
using static Common.GameDefine;

namespace InGame.Context
{
    /// <summary>
    /// 전투 화면 이펙트 하나의 요청. 종류마다 쓰는 값이 달라서, BattleContext의 RequestSparks, RequestRing 등이 필요한 값만 채워서 만든다.
    /// 이펙트마다 이벤트를 따로 두지 않으려고 하나로 묶었다. 크기와 속도는 화면 판(BattleStageView) 기준이고, 자리만 월드 좌표다
    /// </summary>
    public struct ScreenFxRequest
    {
        public ScreenFxKind Kind;
        //이펙트가 나올 자리 (월드)
        public Vector3 World;
        public Color Color;
        //개수 (불꽃, 빛줄기)
        public int Count;
        //처음 값과 끝 값. 고리는 반지름, 빛줄기는 길이, 가로 충격파는 반폭이고 불꽃은 속도의 최소와 최대다
        public float From, To;
        //이어지는 시간(초). 불꽃은 수명이다
        public float Duration;
        //선 굵기 (고리, 빛줄기, 가로 충격파)
        public float Width;
        //크기 (불꽃, X 표시)
        public float Size;
        //불꽃이 튀는 방향과 퍼지는 각(도), 줄기 모양인지, 중력
        public float Direction, Spread;
        public bool Streak;
        public float Gravity;
        //빛줄기가 도는 빠르기
        public float Spin;
    }
}
