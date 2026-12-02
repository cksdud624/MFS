using UnityEngine;

namespace InGame.Fx
{
    /// <summary>
    /// 화면 연출 규칙. 그림과 따로 쓰는 ‘어떻게 재생할지’ 묶음이라 같은 규칙에 여러 그림(cut-…)을 끼워 쓴다(다른 보스전에서도).
    /// 보이지 않는 물체가 경로를 따라 움직이다 카메라 화면에 들어오는 순간, 화면 전체에 그림을 처음부터 끝까지 한 번 재생한다.
    /// 에셋은 AddressableAssets/Fx/ScreenCuts/Rules/(이름).asset이고, 킷 작업실 ‘이 그림’ 탭(화면 연출 그림을 열었을 때)에서 고르고 고친다
    /// </summary>
    public sealed class ScreenCutRule : ScriptableObject
    {
        #region Types
        public enum Missed { Skip, PlayAtEnd }

        /// <summary>그릴 정렬 레이어. GameDefine.SortingLayerEffects와 같은 순서이고, 이펙트 레이어라 씬 조명 대신 자체 조명만 받는다</summary>
        public enum Depth { EffectBack, EffectBack_1, EffectBack_2, Effect, Effect_1, Effect_2 }
        #endregion

        #region Fields
        [Tooltip("보이는 이름 (예: 근경 스쳐가기)")]
        public string Title = "새 규칙";

        [Tooltip("물체가 지나가는 동안 끝내 카메라에 안 들어왔을 때 — 생략 / 지나간 뒤 강제로 재생")]
        public Missed WhenMissed = Missed.Skip;

        [Tooltip("물체가 오른쪽에서 들어오면 그림을 좌우로 뒤집는다 (한 벌만 그리면 된다 — 그림은 왼쪽에서 들어오는 쪽으로 그린다)")]
        public bool FlipByDirection = true;

        [Tooltip("재생하는 동안 진행 방향으로 흐르는 거리 (화면 폭 비율, 0 = 화면에 고정). 110F 여유 안에서 0.1 까지")]
        [Range(0f, 0.1f)] public float Drift = 0.03f;

        [Tooltip("그릴 정렬 레이어 — Effect Back … = 캐릭터 뒤(Foreground 뒤), Effect … = 맨 앞")]
        public Depth DrawOn = Depth.Effect;

        [Tooltip("초당 장 수")]
        [Range(1f, 60f)] public float Fps = 12f;

        [Tooltip("화면 밖 이만큼(칸) 전부터 들어온 것으로 본다 (0 = 화면 끝에 닿는 순간)")]
        public float TriggerMargin;
        #endregion
    }
}
