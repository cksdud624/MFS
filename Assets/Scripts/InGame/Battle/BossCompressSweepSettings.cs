using UnityEngine;

namespace InGame.Battle
{
    /// <summary>
    /// 압축 패턴(P2-02) 고화질 그림의 위치 · 크기 설정 (2026/11/30). 에셋은 Assets/Resources/BossHiRes/CompressSweepSettings.asset 하나다.
    /// 패턴이 사이클마다 새로 읽으므로, 플레이 중에 이 에셋을 골라 인스펙터에서 값을 바꾸면 다음 그림부터 바로 반영되고, 플레이를 끝내도 값이 남는다.
    /// 경로 기준점 = 압축 공간 가운데(결투장 가운데 x · 압축 바닥과 천장 사이 y). 카메라가 움직여도 그림은 따라가지 않는다
    /// </summary>
    [CreateAssetMenu(menuName = "MFS/보스 압축 패턴 그림 설정", fileName = "CompressSweepSettings")]
    public class BossCompressSweepSettings : ScriptableObject
    {
        #region Types
        public enum Kind { Front, Back }

        [System.Serializable]
        public class Image
        {
            [Tooltip("그림 높이 = 시작할 때 화면 높이 × 이 값. 1보다 크면 화면을 넘쳐 카메라를 가린다")]
            public float ViewHeight = 1f;
            [Tooltip("세로 위치: 기준점(압축 공간 가운데)에서 위(+) · 아래(-)로 몇 칸")]
            public float OffsetY;
            [Tooltip("시작 위치: 기본(화면 밖)에서 지나가는 쪽으로(+) · 반대로(-) 몇 칸 옮길지. + 면 화면 안쪽에서 시작한다")]
            public float StartOffset;
            [Tooltip("끝 위치: 기본(반대쪽 화면 밖)에서 지나가는 쪽으로(+) · 반대로(-) 몇 칸 옮길지. - 면 화면 안쪽에서 멈춘다")]
            public float EndOffset;
            [Tooltip("밝기 (1 = 원래 색)")]
            [Range(0f, 1f)] public float Brightness = 1f;
            [Tooltip("그림이 오른쪽을 보게 그려졌는지. 지나가는 쪽과 다르면 뒤집는다")]
            public bool FacesRight;
            //2026/11/30 : 이동 속도 (절대 속도 = 지나가는 시간, 가속 · 감속 = 커브)
            [Tooltip("한 번 지나가는 데 걸리는 박 수 (170BPM 1박 ≈ 0.35초). 길게 하면 도트 결투자 입장도 그만큼 늦어진다(다음 박에 맞춰 들어온다)")]
            public float TravelBeats = 4f;
            [Tooltip("이동 커브: 가로 = 시간(0 ~ 1), 세로 = 지나간 거리(0 ~ 1). 기울기가 가파르면 빠르고 완만하면 느리다. 끝이 (1, 1)이어야 화면 밖으로 다 나간다")]
            public AnimationCurve Curve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

            /// <summary>시간 비율(0 ~ 1) → 지나간 거리 비율. 커브가 비어 있으면 일정한 속도</summary>
            public float Progress(float t)
            {
                if (Curve == null || Curve.length < 2) return t;
                return Curve.Evaluate(t);
            }
        }

        /// <summary>조절 창의 커브 프리셋</summary>
        public enum Ease { Linear, Accelerate, Decelerate, SmoothInOut, SlowMiddle }
        #endregion

        #region Fields
        [Tooltip("근경: 카메라를 가리며 앞으로 지나가는 그림 (Resources/BossHiRes/CompressFront)")]
        public Image Front = new() { ViewHeight = 1.35f, Brightness = 1f, FacesRight = false };
        [Tooltip("원경: 뒤로 작게 지나가는 그림 (Resources/BossHiRes/CompressBack)")]
        public Image Back = new() { ViewHeight = 0.45f, Brightness = 0.55f, FacesRight = true };
        [Tooltip("사이클마다 쓸 그림 (첫 번째 = 패턴이 나올 때). 사이클 수보다 짧으면 마지막 것을 이어 쓴다")]
        public Kind[] Cycles = { Kind.Front, Kind.Back, Kind.Front };
        [Tooltip("여러 장일 때 초당 프레임")]
        public float Fps = 12f;
        #endregion

        #region Public
        public const string ResourcePath = "BossHiRes/CompressSweepSettings";
#if UNITY_EDITOR || MFS_DEVTOOLS
        /// <summary>
        /// 2026/11/30 : 작업 도구가 내보내기 전 그림을 바로 넣어 볼 때 (그림 폴더 경로 → 컷들, 이름순 대신 이 순서로 튼다).
        /// null 이거나 빈 배열을 돌려주면 평소처럼 Resources 의 그림을 쓴다. 개발용(에디터 · MFS_DEVTOOLS)에서만 있다
        /// </summary>
        public static System.Func<string, Sprite[]> ToolFrames;
#endif
        private static BossCompressSweepSettings _fallback;

        /// <summary>설정 에셋을 읽는다. 없으면 기본값</summary>
        public static BossCompressSweepSettings Load()
        {
            var settings = Resources.Load<BossCompressSweepSettings>(ResourcePath);
            if (settings != null) return settings;
            if (_fallback == null) _fallback = CreateInstance<BossCompressSweepSettings>();
            return _fallback;
        }

        /// <summary>프리셋 커브 (일정 · 점점 빠르게 · 점점 느리게 · 천천히 출발하고 천천히 도착 · 가운데서 느리게)</summary>
        public static AnimationCurve PresetCurve(Ease ease)
        {
            switch (ease)
            {
                case Ease.Accelerate: return new AnimationCurve(new Keyframe(0f, 0f, 0f, 0f), new Keyframe(1f, 1f, 2f, 2f));
                case Ease.Decelerate: return new AnimationCurve(new Keyframe(0f, 0f, 2f, 2f), new Keyframe(1f, 1f, 0f, 0f));
                case Ease.SmoothInOut: return AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
                case Ease.SlowMiddle: return new AnimationCurve(new Keyframe(0f, 0f, 2.2f, 2.2f), new Keyframe(0.5f, 0.5f, 0.25f, 0.25f), new Keyframe(1f, 1f, 2.2f, 2.2f));
                default: return AnimationCurve.Linear(0f, 0f, 1f, 1f);
            }
        }

        public Kind KindAt(int cycle)
        {
            if (Cycles == null || Cycles.Length == 0) return cycle == 1 ? Kind.Back : Kind.Front;
            return Cycles[Mathf.Clamp(cycle, 0, Cycles.Length - 1)];
        }
        #endregion
    }
}
