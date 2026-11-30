using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle
{
    /// <summary>
    /// 타격감 (mori-kit 결투의 히트스톱 · 화면 흔들림 · 섬광을 옮긴 것).
    ///  · 전투 빠르기: Time.timeScale을 BattleTimeScale로 둔다 (전체 템포)
    ///  · 히트스톱: 정해진 시간(실제 시간) 동안 HitStopTimeScale을 더 곱한다. 연출 카드가 주는 시간 배율도 곱한다
    ///  · 흔들림: 1080p 기준 px. 매 프레임 줄어들고, 카메라(CameraDirector)가 GetShakeOffset으로 읽어서 더한다
    ///  · 섬광: 화면 전체를 그 색으로 덮었다가 흐려진다
    /// 처음 부를 때 스스로 만들어진다
    /// </summary>
    public class BattleFeel : MonoBehaviour
    {
        #region Fields
        private static BattleFeel _instance;
        private float _hitStopRemain;
        private float _shake;
        private Color _flash;
        private Texture2D _white;
        //Time.timeScale을 이쪽이 바꿔 둔 상태인지. 다른 곳이 바꾼 값을 덮어쓰지 않게 바꿨을 때만 되돌린다
        private bool _ownsTimeScale;
        #endregion

        #region Public
        /// <summary>히트스톱(초)과 흔들림(px). 이미 더 큰 값이 걸려 있으면 그쪽을 둔다</summary>
        public static void Feel(float hitStop, float shake)
        {
            var feel = EnsureInstance();
            if (hitStop > 0f) feel._hitStopRemain = Mathf.Max(feel._hitStopRemain, hitStop);
            if (shake > 0f) feel._shake = Mathf.Max(feel._shake, shake);
        }

        /// <summary>
        /// 테스트 · 작업 도구용 빠르기 배율 (2026/11/30, 1 = 그대로 · 0.5 = 절반 · 0 = 멈춤). 전투 빠르기 · 히트스톱 위에 곱한다.
        /// 도구가 끝나면 1로 되돌린다. 1보다 작게 바꿀 때 스스로 만들어진다
        /// </summary>
        public static float ToolTimeScale
        {
            get => _toolTimeScale;
            set
            {
                _toolTimeScale = Mathf.Clamp01(value);
                if (_toolTimeScale < 1f) EnsureInstance();
            }
        }
        private static float _toolTimeScale = 1f;

        /// <summary>전투 빠르기(BattleTimeScale)를 건다. 플레이어가 생길 때 부른다</summary>
        public static void Ensure() => EnsureInstance();

        /// <summary>섬광. 색의 알파가 진하기다</summary>
        public static void Flash(Color color)
        {
            var feel = EnsureInstance();
            if (color.a >= feel._flash.a) feel._flash = color;
        }

        /// <summary>지금 흔들림을 그 카메라의 월드 거리로. 연출 카드의 흔들림도 더한다</summary>
        public static Vector2 GetShakeOffset(Camera camera)
        {
            if (_instance == null || camera == null) return Vector2.zero;
            float shake = _instance._shake;
            Vector2 px = shake > 0.3f ? new Vector2(Random.Range(-shake, shake), Random.Range(-shake, shake)) : Vector2.zero;
            var fx = MoriFx.MoriFxPlayer.Main;
            if (fx != null) px += fx.Screen.shake;
            if (px == Vector2.zero) return Vector2.zero;
            float unitsPerPx = camera.orthographic
                ? camera.orthographicSize * 2f / 1080f
                : 2f * Mathf.Abs(camera.transform.position.z) * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / 1080f;
            return px * unitsPerPx;
        }
        #endregion

        #region LifeCycle
        private static BattleFeel EnsureInstance()
        {
            if (_instance != null) return _instance;
            _instance = new GameObject("BattleFeel").AddComponent<BattleFeel>();
            return _instance;
        }

        private void Update()
        {
            //히트스톱은 느려진 시간이 아니라 실제 시간으로 센다
            float deltaTime = Time.unscaledDeltaTime;
            _hitStopRemain = Mathf.Max(0f, _hitStopRemain - deltaTime);
            _shake *= Mathf.Exp(-deltaTime * ShakeDecay);
            _flash.a = Mathf.Max(0f, _flash.a - deltaTime * FlashFadeSpeed);

            //전투 빠르기 위에 히트스톱 · 연출 카드의 느려짐을 곱한다
            float timeScale = BattleTimeScale * (_hitStopRemain > 0f ? HitStopTimeScale : 1f);
            var fx = MoriFx.MoriFxPlayer.Main;
            if (fx != null) timeScale *= Mathf.Clamp01(fx.Screen.timeScale);
            timeScale *= _toolTimeScale;
            if (timeScale < 1f)
            {
                Time.timeScale = timeScale;
                _ownsTimeScale = true;
            }
            else if (_ownsTimeScale)
            {
                Time.timeScale = 1f;
                _ownsTimeScale = false;
            }
        }

        private void OnDestroy()
        {
            if (_ownsTimeScale) Time.timeScale = 1f;
            if (_instance == this) _instance = null;
        }

        private void OnGUI()
        {
            if (_flash.a <= 0.003f || Event.current.type != EventType.Repaint || BattleStageView.HiddenForTools) return;
            using var toolTarget = ToolScreenTarget.BeginGui();
            if (_white == null)
            {
                _white = new Texture2D(1, 1);
                _white.SetPixel(0, 0, Color.white);
                _white.Apply();
            }
            var old = GUI.color;
            GUI.color = _flash;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), _white);
            GUI.color = old;
        }
        #endregion
    }
}
