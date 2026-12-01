#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Kit.Tool
{
    /// <summary>
    /// 키보드를 Input System으로 프레임마다 직접 읽는다.
    /// 킷 결투장과 리듬 입력(S · D · 엔터 레인, 누른 시각 기록, 화면 키 이벤트로 대신 받기), F2 · F3 · F5는 지웠다.
    /// 작업실(F4)과 도트 편집기(방향키 · Ctrl · Shift · Space · 아무 키)만 쓴다.
    /// </summary>
    public static class Keys
    {
        #region Types
        public enum K { Space, Ctrl, Shift, Left, Right, Up, Down, F4 }
        #endregion

        #region Fields
        /// <summary>키보드 상태를 직접 읽을 수 있는지. Input System이 켜져 있어도 키보드 장치가 없을 수 있다.</summary>
        public static bool CanPoll => Keyboard.current != null;

        //KeyCode → Input System Key 변환을 기억해 둔다. 편집기 단축키 보조가 아무 키나 직접 읽을 때 쓴다
        private static readonly Dictionary<KeyCode, Key> CodeMap = new();
        #endregion

        #region Public
        /// <summary>이 키가 이번 프레임에 눌렸는지 본다.</summary>
        public static bool Down(K k)
        {
            var kb = Keyboard.current;
            if (kb == null) return false;
            switch (k)
            {
                case K.Space: return kb.spaceKey.wasPressedThisFrame;
                case K.Left: return kb.leftArrowKey.wasPressedThisFrame;
                case K.Right: return kb.rightArrowKey.wasPressedThisFrame;
                case K.Up: return kb.upArrowKey.wasPressedThisFrame;
                case K.Down: return kb.downArrowKey.wasPressedThisFrame;
                case K.F4: return kb.f4Key.wasPressedThisFrame;
                default: return false;
            }
        }

        /// <summary>이 키가 지금 눌려 있는지 본다.</summary>
        public static bool Held(K k)
        {
            var kb = Keyboard.current;
            if (kb == null) return false;
            switch (k)
            {
                case K.Ctrl: return kb.ctrlKey.isPressed || (kb.leftCommandKey != null && kb.leftCommandKey.isPressed);
                case K.Shift: return kb.shiftKey.isPressed;
                case K.Space: return kb.spaceKey.isPressed;
                case K.Left: return kb.leftArrowKey.isPressed;
                case K.Right: return kb.rightArrowKey.isPressed;
                case K.Up: return kb.upArrowKey.isPressed;
                case K.Down: return kb.downArrowKey.isPressed;
                default: return false;
            }
        }

        /// <summary>이 키가 이번 프레임에 눌렸는지 본다. 한글 입력기 등으로 화면 키 이벤트가 빠져도 실제 키보드에서 읽는다.</summary>
        public static bool CodeDown(KeyCode c)
        {
            if (!CanPoll || c == KeyCode.None) return false;
            var k = ToKey(c);
            if (k == Key.None) return false;
            var kc = Keyboard.current[k];
            return kc != null && kc.wasPressedThisFrame;
        }

        /// <summary>이 키가 지금 눌려 있는지 본다.</summary>
        public static bool CodeHeld(KeyCode c)
        {
            if (!CanPoll || c == KeyCode.None) return false;
            var k = ToKey(c);
            if (k == Key.None) return false;
            var kc = Keyboard.current[k];
            return kc != null && kc.isPressed;
        }

        /// <summary>Alt 가 눌려 있는지 본다.</summary>
        public static bool AltHeld()
        {
            if (!CanPoll) return false;
            return Keyboard.current.altKey.isPressed;
        }
        #endregion

        #region Private
        /// <summary>KeyCode 를 Input System 의 Key 로 바꾼다. 이름 규칙이 조금 다르다(Alpha1 → Digit1, Keypad1 → Numpad1, Return → Enter …). 없으면 Key.None 이다.</summary>
        private static Key ToKey(KeyCode c)
        {
            if (CodeMap.TryGetValue(c, out var k)) return k;
            string n = c.ToString();
            if (n.StartsWith("Alpha")) n = "Digit" + n.Substring(5);
            else if (n.StartsWith("Keypad")) n = "Numpad" + n.Substring(6);
            else if (n == "Return") n = "Enter";
            else if (n == "BackQuote") n = "Backquote";
            else if (n == "LeftControl") n = "LeftCtrl";
            else if (n == "RightControl") n = "RightCtrl";
            else if (n == "LeftCommand") n = "LeftMeta";
            else if (n == "RightCommand") n = "RightMeta";
            if (!System.Enum.TryParse(n, out k)) k = Key.None;
            CodeMap[c] = k;
            return k;
        }
        #endregion
    }
}
#endif
