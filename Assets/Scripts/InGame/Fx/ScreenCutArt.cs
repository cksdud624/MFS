using System;
using UnityEngine;

namespace InGame.Fx
{
    /// <summary>
    /// 화면 연출 그림 하나. 킷의 '게임에 넣기'가 cut- 그림에서 만든다(Fx/ScreenCuts/(그림 이름).asset). 어느 규칙(ScreenCutRule)에든 끼워 쓴다.
    /// 컷마다 스프라이트 한 장(빈 곳은 잘라 내고 기준점은 캔버스 정가운데)과, 그 컷이 몇 장 동안 보일지(1코마, 2코마)를 든다.
    /// 빠르기는 규칙의 초당 장 수가 정한다: 컷 시간 = Holds[i] ÷ Fps
    /// </summary>
    public sealed class ScreenCutArt : ScriptableObject
    {
        #region Fields
        //작업실 그림 이름
        public string Key;
        //컷마다 스프라이트
        public Sprite[] Cuts = Array.Empty<Sprite>();
        //컷마다 몇 장 동안 보일지. 비어 있으면 1이다
        public int[] Holds = Array.Empty<int>();
        //캔버스(110F)와 그 안의 화면(100F, 16:9) 크기(px). 재생기가 화면(100F)을 게임 화면에 맞춘다
        public int CanvasW = 2112, CanvasH = 1188, FrameW = 1920, FrameH = 1080;

        /// <summary>그릴 컷이 있는지</summary>
        public bool HasCuts => Cuts != null && Cuts.Length > 0;

        /// <summary>모든 컷의 장 수 합</summary>
        public int TotalHolds
        {
            get
            {
                int total = 0;
                for (int i = 0; i < (Cuts?.Length ?? 0); i++) total += HoldAt(i);
                return total;
            }
        }
        #endregion

        #region Public
        /// <summary>i번째 컷이 몇 장 동안 보이는지. 적지 않았거나 1보다 작으면 1이다</summary>
        public int HoldAt(int i) => Holds != null && i < Holds.Length ? Mathf.Max(1, Holds[i]) : 1;

        /// <summary>재생을 시작하고 frame장째에 보일 컷 번호. 끝을 넘으면 마지막 컷이다</summary>
        public int CutAt(float frame)
        {
            int sum = 0;
            for (int i = 0; i < Cuts.Length; i++)
            {
                sum += HoldAt(i);
                if (frame < sum) return i;
            }
            return Cuts.Length - 1;
        }
        #endregion
    }
}
