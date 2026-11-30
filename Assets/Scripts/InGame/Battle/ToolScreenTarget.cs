using System;
using UnityEngine;

namespace InGame.Battle
{
    /// <summary>
    /// 2026/11/30 : 작업 도구가 전투 화면 정보를 화면 대신 텍스처에 그리게 하는 통로 (도구 쪽이 값을 넣고 뺀다. 메인은 도구를 모른다).
    ///  · Panel : 결투 화면 판(BattleStageView, UI Toolkit)이 그릴 텍스처
    ///  · Gui   : IMGUI 표시(BattleHud · BattleCues · BattleFeel 번쩍임 · 연출 재생기 섬광)가 그릴 텍스처. 매 프레임 첫 그리기 때 지운다
    /// 둘 다 null 이면 평소처럼 화면에 그린다. 텍스처는 화면과 같은 크기여야 자리가 맞는다
    /// </summary>
    public static class ToolScreenTarget
    {
        public static RenderTexture Panel { get; set; }

        private static RenderTexture _gui;
        private static int _clearedFrame = -1;
        private static GameObject _clearer;

        public static RenderTexture Gui
        {
            get => _gui;
            set
            {
                _gui = value;
                //연출 재생기(MoriFx)의 섬광도 같은 텍스처로 (킷 미리보기 칸 안에 그려지게)
                MoriFx.MoriFxPlayer.GuiScope = _gui != null ? (Func<IDisposable>)(() => BeginGui()) : null;
                //그릴 것이 없는 프레임에도 지워지게 빈 OnGUI 하나를 둔다
                if (_gui != null && _clearer == null)
                {
                    _clearer = new GameObject("Tool Screen Target (IMGUI clear)") { hideFlags = HideFlags.HideAndDontSave };
                    UnityEngine.Object.DontDestroyOnLoad(_clearer);
                    _clearer.AddComponent<Clearer>();
                }
            }
        }

        /// <summary>OnGUI 첫머리에서 using 으로 부른다. Gui 텍스처가 있으면 그리는 동안 그쪽으로 돌린다</summary>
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

        private sealed class Clearer : MonoBehaviour
        {
            private void OnGUI()
            {
                using var _ = BeginGui();
            }
        }
    }
}
