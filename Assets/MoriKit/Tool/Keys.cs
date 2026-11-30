using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM && MORI_INPUTSYS
using UnityEngine.InputSystem;
#endif

namespace Mori.Client
{
    /// <summary>
    /// 키보드 직접 읽기(프레임마다). Input System 패키지가 있으면 그것을, 없으면 예전 Input Manager 를 쓴다.
    /// 2026/11/30 정리 6: 킷 결투장 · 리듬 입력(S · D · 엔터 레인, 누른 시각 기록, 화면 키 이벤트 대신 받기)과 F2 · F3 · F5 는 지웠다 — 작업실(F4) · 도트 편집기(방향키 · Ctrl · Shift · Space · 아무 키)만 쓴다.
    /// </summary>
    public static class Keys
    {
        public enum K { Space, Ctrl, Shift, Left, Right, Up, Down, F4 }

        /// <summary>프레임마다 키를 직접 읽을 수 있는지(Input System 또는 예전 Input Manager).</summary>
#if (ENABLE_INPUT_SYSTEM && MORI_INPUTSYS) || ENABLE_LEGACY_INPUT_MANAGER
        public const bool HasPolling = true;
#else
        public const bool HasPolling = false;
#endif

        /// <summary>지금 눌려 있는지(Held)를 키보드에서 직접 읽을 수 있는지.</summary>
        public static bool CanPoll => HasPolling && Available;

        /// <summary>실행 중에 키보드를 읽을 수 있는지(Input System 이 켜져 있어도 키보드 장치가 없을 수 있다).</summary>
        static bool Available
        {
            get
            {
#if ENABLE_INPUT_SYSTEM && MORI_INPUTSYS
                return Keyboard.current != null;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>이번 프레임에 눌렸는지.</summary>
        public static bool Down(K k)
        {
#if ENABLE_INPUT_SYSTEM && MORI_INPUTSYS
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
#elif ENABLE_LEGACY_INPUT_MANAGER
            switch (k)
            {
                case K.Space: return Input.GetKeyDown(KeyCode.Space);
                case K.Left: return Input.GetKeyDown(KeyCode.LeftArrow);
                case K.Right: return Input.GetKeyDown(KeyCode.RightArrow);
                case K.Up: return Input.GetKeyDown(KeyCode.UpArrow);
                case K.Down: return Input.GetKeyDown(KeyCode.DownArrow);
                case K.F4: return Input.GetKeyDown(KeyCode.F4);
                default: return false;
            }
#else
            return false;
#endif
        }

        // ───────── 아무 키나(KeyCode) 직접 읽기 — 편집기 단축키 보조 ─────────
#if ENABLE_INPUT_SYSTEM && MORI_INPUTSYS
        static readonly Dictionary<KeyCode, Key> codeMap = new Dictionary<KeyCode, Key>();
        /// <summary>KeyCode → Input System Key(이름 규칙이 조금 다름: Alpha1 → Digit1, Keypad1 → Numpad1, Return → Enter …). 없으면 Key.None.</summary>
        static Key ToKey(KeyCode c)
        {
            if (codeMap.TryGetValue(c, out var k)) return k;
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
            codeMap[c] = k;
            return k;
        }
#endif

        /// <summary>이 키가 이번 프레임에 눌렸는지(한글 입력기 등으로 화면 키 이벤트가 빠져도 실제 키보드에서 읽음).</summary>
        public static bool CodeDown(KeyCode c)
        {
            if (!CanPoll || c == KeyCode.None) return false;
#if ENABLE_INPUT_SYSTEM && MORI_INPUTSYS
            var k = ToKey(c);
            if (k == Key.None) return false;
            var kc = Keyboard.current[k];
            return kc != null && kc.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(c);
#else
            return false;
#endif
        }

        /// <summary>이 키가 지금 눌려 있는지.</summary>
        public static bool CodeHeld(KeyCode c)
        {
            if (!CanPoll || c == KeyCode.None) return false;
#if ENABLE_INPUT_SYSTEM && MORI_INPUTSYS
            var k = ToKey(c);
            if (k == Key.None) return false;
            var kc = Keyboard.current[k];
            return kc != null && kc.isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKey(c);
#else
            return false;
#endif
        }

        /// <summary>Alt 가 눌려 있는지.</summary>
        public static bool AltHeld()
        {
            if (!CanPoll) return false;
#if ENABLE_INPUT_SYSTEM && MORI_INPUTSYS
            return Keyboard.current.altKey.isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) || Input.GetKey(KeyCode.AltGr);
#else
            return false;
#endif
        }

        public static bool Held(K k)
        {
#if ENABLE_INPUT_SYSTEM && MORI_INPUTSYS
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
#elif ENABLE_LEGACY_INPUT_MANAGER
            switch (k)
            {
                case K.Ctrl: return Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) || Input.GetKey(KeyCode.LeftCommand);
                case K.Shift: return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                case K.Space: return Input.GetKey(KeyCode.Space);
                case K.Left: return Input.GetKey(KeyCode.LeftArrow);
                case K.Right: return Input.GetKey(KeyCode.RightArrow);
                case K.Up: return Input.GetKey(KeyCode.UpArrow);
                case K.Down: return Input.GetKey(KeyCode.DownArrow);
                default: return false;
            }
#else
            return false;
#endif
        }
    }
}
