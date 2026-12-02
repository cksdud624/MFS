using UnityEngine;

namespace InGame.Fx
{
    /// <summary>
    /// 화면 연출 그림 하나. 킷 작업실의 ‘게임에 넣기’ 가 cut- 그림에서 만든다(AddressableAssets/Fx/ScreenCuts/(그림 이름).asset). 어떤 규칙(ScreenCutRule)에든 끼워 쓴다.
    /// 컷마다 스프라이트 한 장(빈 곳은 잘라 냄, 기준점 = 캔버스 정가운데)과 몇 장 동안 보일지(애니메이션의 1코마, 2코마)를 든다.
    /// 재생 빠르기는 규칙의 초당 프레임이 정한다: 컷 시간 = Holds[i] ÷ Fps
    /// </summary>
    public sealed class ScreenCutArt : ScriptableObject
    {
        #region Fields
        //작업실 그림 이름
        public string Key;
        //컷마다 스프라이트
        public Sprite[] Cuts = new Sprite[0];
        //컷마다 몇 장 동안 보일지 (비어 있으면 1)
        public int[] Holds = new int[0];
        //캔버스(110F)와 그 안의 화면(100F, 16:9) 크기 (px). 재생기가 화면을 100F에 맞춘다
        public int CanvasW = 2112, CanvasH = 1188, FrameW = 1920, FrameH = 1080;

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
        public int HoldAt(int i) => Holds != null && i < Holds.Length ? Mathf.Max(1, Holds[i]) : 1;
        #endregion
    }
}
