using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle.Feel
{
    /// <summary>
    /// 타격감 (mori-kit 결투의 히트스톱 · 화면 흔들림 · 섬광을 옮긴 것).
    ///  · 전투 빠르기: Time.timeScale을 BattleTimeScale로 둔다 (전체 템포)
    ///  · 히트스톱: 정해진 시간(실제 시간) 동안 HitStopTimeScale을 더 곱한다. 연출 카드가 주는 시간 배율도 곱한다
    ///  · 흔들림: 1080p 기준 px. 매 프레임 줄어들고, 이번 프레임의 값을 BattleContext.ShakePixels에 적어 둔다. 카메라(CameraDirector)가 읽어서 더한다
    ///  · 섬광: 화면 전체를 그 색으로 덮었다가 흐려진다
    /// 요청은 BattleContext로 받는다(RequestFeel, RequestFlash). GameController가 만들고 Init한다
    /// </summary>
    public class BattleFeel : MonoBehaviour
    {
        #region Fields
        private BattleContext _battle;
        private float _hitStopRemain;
        private float _shake;
        private Color _flash;
        private Texture2D _white;
        //Time.timeScale을 이쪽이 바꿔 둔 상태인지. 다른 곳이 바꾼 값을 덮어쓰지 않게 바꿨을 때만 되돌린다
        private bool _ownsTimeScale;
        #endregion

        #region Init
        public void Init(BattleContext battle)
        {
            _battle = battle;
            _battle.OnFeelRequested += HandleFeelRequested;
            _battle.OnFlashRequested += HandleFlashRequested;
        }
        #endregion

        #region LifeCycle
        private void Update()
        {
            //히트스톱은 느려진 시간이 아니라 실제 시간으로 센다
            float deltaTime = Time.unscaledDeltaTime;
            _hitStopRemain = Mathf.Max(0f, _hitStopRemain - deltaTime);
            _shake *= Mathf.Exp(-deltaTime * ShakeDecay);
            _flash.a = Mathf.Max(0f, _flash.a - deltaTime * FlashFadeSpeed);
            _battle.SetShakePixels(GetShakePixels());

            //전투 빠르기 위에 히트스톱 · 연출 카드의 느려짐을 곱한다
            float timeScale = BattleTimeScale * (_hitStopRemain > 0f ? HitStopTimeScale : 1f);
            var fx = InGame.Fx.FxPlayer.Main;
            if (fx != null) timeScale *= Mathf.Clamp01(fx.Screen.timeScale);
            //작업 도구가 멈추거나 느리게 한 만큼 더 곱한다
            timeScale *= BattleToolLink.TimeScale;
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
            if (_battle == null) return;
            _battle.OnFeelRequested -= HandleFeelRequested;
            _battle.OnFlashRequested -= HandleFlashRequested;
            //흔들던 채로 사라지면 카메라가 마지막 값으로 계속 밀려 있는다
            _battle.SetShakePixels(Vector2.zero);
        }

        private void OnGUI()
        {
            if (_flash.a <= 0.003f || Event.current.type != EventType.Repaint || BattleToolLink.HideBattleUi) return;
            using var toolTarget = BattleToolLink.BeginGui();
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

        #region Event Handlers
        //히트스톱(초)과 흔들림(px). 이미 더 큰 값이 걸려 있으면 그쪽을 둔다
        private void HandleFeelRequested(float hitStop, float shake)
        {
            if (hitStop > 0f) _hitStopRemain = Mathf.Max(_hitStopRemain, hitStop);
            if (shake > 0f) _shake = Mathf.Max(_shake, shake);
        }

        //섬광. 색의 알파가 진하기다. 더 진한 섬광이 걸려 있으면 그쪽을 둔다
        private void HandleFlashRequested(Color color)
        {
            if (color.a >= _flash.a) _flash = color;
        }
        #endregion

        #region Private
        //이번 프레임의 흔들림(px). 남은 세기 안에서 매 프레임 새로 뽑고, 연출 카드의 흔들림도 더한다
        private Vector2 GetShakePixels()
        {
            Vector2 pixels = _shake > ShakeMinPixels ? new Vector2(Random.Range(-_shake, _shake), Random.Range(-_shake, _shake)) : Vector2.zero;
            var fx = InGame.Fx.FxPlayer.Main;
            if (fx != null) pixels += fx.Screen.shake;
            return pixels;
        }
        #endregion
    }
}
