using System;
using InGame.Context;
using InGame.Fx;
using UnityEngine;

namespace InGame.Battle
{
    /// <summary>
    /// 작업 도구(킷 작업실, 작업 오버레이)가 전투를 들여다보고 멈추는 통로. 도구 쪽이 값을 넣고 빼며, 전투 쪽은 누가 넣는지 모른다.
    ///  · Panel : 전투 화면 판(BattleStageView, uGUI)이 화면 대신 그릴 텍스처. 있는 동안 판은 전용 카메라로 이 텍스처에 그린다
    ///  · Gui : IMGUI 표시(BattleHud, BattleCues, BattleFeel 섬광, 연출 재생기 섬광)가 화면 대신 그릴 텍스처. 프레임마다 첫 그리기 때 지운다
    ///  · HideBattleUi : 도구가 화면을 덮는 동안 전투 화면 정보와 IMGUI 표시를 숨긴다
    ///  · TimeScale : 전투 빠르기와 히트스톱 위에 곱하는 배율 (1 = 그대로, 0 = 멈춤)
    ///  · Battle : 지금 돌고 있는 전투 (에디터 전용. 도구가 연출 재생기와 레이어 프리팹 사전을 볼 때)
    /// 아무도 값을 넣지 않으면 평소와 같다. 전투 오브젝트보다 먼저 있고 씬을 넘어도 남는 도구가 쓰므로 Context가 아니라 static으로 둔다
    /// </summary>
    public static class BattleToolLink
    {
        #region Types
        /// <summary>BeginGui가 돌려주는 범위. 끝날 때 그리기 대상을 되돌린다</summary>
        public readonly struct GuiScope : IDisposable
        {
            private readonly bool _active;
            private readonly RenderTexture _previous;

            public GuiScope(RenderTexture previous)
            {
                _active = true;
                _previous = previous;
            }

            public void Dispose()
            {
                if (!_active) return;
                GL.PopMatrix();
                RenderTexture.active = _previous;
            }
        }

        //그릴 것이 없는 프레임에도 Gui 텍스처를 지우려고 두는 빈 OnGUI
        private sealed class GuiClearer : MonoBehaviour
        {
            private void OnGUI()
            {
                using var _ = BeginGui();
            }
        }
        #endregion

        #region Fields
        //전투 화면 판이 그릴 텍스처. null이면 화면에 그린다
        public static RenderTexture Panel { get; set; }
        //전투 화면 정보와 IMGUI 표시를 숨길지
        public static bool HideBattleUi { get; set; }

        //IMGUI 표시가 그릴 텍스처
        private static RenderTexture _gui;
        //Gui 텍스처를 마지막으로 지운 프레임. 한 프레임에 여러 OnGUI가 그려도 처음 한 번만 지운다
        private static int _clearedFrame = -1;
        //빈 OnGUI를 단 오브젝트. Gui를 처음 넣을 때 만든다
        private static GameObject _clearer;
        //도구가 거는 빠르기 배율
        private static float _timeScale = 1f;

        /// <summary>IMGUI 표시가 화면 대신 그릴 텍스처. 화면과 같은 크기여야 자리가 맞는다</summary>
        public static RenderTexture Gui
        {
            get => _gui;
            set
            {
                _gui = value;
                //연출 재생기의 섬광도 같은 텍스처에 그려야 도구의 미리보기 칸 안에 들어간다
                FxPlayer.GuiScope = _gui != null ? () => BeginGui() : null;
                if (_gui != null && _clearer == null)
                {
                    _clearer = new GameObject("Battle Tool Link (IMGUI clear)") { hideFlags = HideFlags.HideAndDontSave };
                    UnityEngine.Object.DontDestroyOnLoad(_clearer);
                    _clearer.AddComponent<GuiClearer>();
                }
            }
        }

        /// <summary>도구가 거는 빠르기 배율 (1 = 그대로, 0.5 = 절반, 0 = 멈춤). BattleFeel이 전투 빠르기와 히트스톱 위에 곱한다. 도구가 끝나면 1로 되돌린다</summary>
        public static float TimeScale
        {
            get => _timeScale;
            set => _timeScale = Mathf.Clamp01(value);
        }
        #endregion

        #region Public
        /// <summary>OnGUI 첫머리에서 using으로 부른다. Gui 텍스처가 있으면 그리는 동안 그쪽으로 돌린다</summary>
        public static GuiScope BeginGui()
        {
            var target = _gui;
            if (target == null || Event.current == null || Event.current.type != EventType.Repaint) return default;
            if (!target.IsCreated()) target.Create();
            var previous = RenderTexture.active;
            RenderTexture.active = target;
            if (_clearedFrame != Time.frameCount)
            {
                _clearedFrame = Time.frameCount;
                GL.Clear(false, true, Color.clear);
            }
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0);
            return new GuiScope(previous);
        }
        #endregion

        #region Editor
#if UNITY_EDITOR
        /// <summary>
        /// 지금 돌고 있는 전투. 도구가 연출 재생기(Fx)와 레이어 프리팹 사전(SpriteLayers)을 들여다볼 때 쓴다. 전투가 없으면 null이다.
        /// 게임 코드는 이것을 읽지 않고 자기 Context로 닿는다
        /// </summary>
        public static BattleContext Battle { get; private set; }

        /// <summary>GameController가 전투를 준비하면 넣고 씬이 내려가면 null로 비운다</summary>
        public static void SetBattle(BattleContext battle) => Battle = battle;
#endif
        #endregion
    }
}
