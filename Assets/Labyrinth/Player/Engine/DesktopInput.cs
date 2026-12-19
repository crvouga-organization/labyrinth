using UnityEngine;
using UnityEngine.InputSystem;

namespace Labyrinth.Player
{
    internal static class DesktopInput
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void LabyrinthEnableLook(int enabled);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int LabyrinthPointerCaptured();
        [System.Runtime.InteropServices.DllImport("__Internal")] internal static extern void LabyrinthBackToLobby();
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern int LabyrinthInvitation(string text, [System.Runtime.InteropServices.Out] byte[] code, int capacity);

        internal static string BrowserRoom(string text)
        {
            // A NUL would truncate the pasted invitation at the WebGL string boundary.
            if (string.IsNullOrEmpty(text) || text.IndexOf('\0') >= 0) return "";
            var code = new byte[32];
            int size = LabyrinthInvitation(text, code, code.Length);
            return size > 0 && size <= code.Length ? System.Text.Encoding.ASCII.GetString(code, 0, size) : "";
        }

        static int pointerMode;
        internal static bool Pointing => pointerMode != 0;
#endif
        public static void Capture(bool enabled)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (!enabled) pointerMode = 0;
            // Unity can defer a lock request until a mouse move. Enable a
            // click handler instead so merely crossing the game won't turn it.
            LabyrinthEnableLook(enabled ? 1 : 0);
#else
            CursorLockMode mode = enabled ? CursorLockMode.Locked : CursorLockMode.None;
            if (Cursor.lockState != mode) Cursor.lockState = mode;
            if (Cursor.visible == enabled) Cursor.visible = !enabled;
#endif
        }

        public static void Read(Voyage voyage, Preferences preferences)
        {
            var controls = voyage.Controls;
            var k = Keyboard.current;
            Buttons keys = Buttons.None;
            if (k != null)
            {
                if (k.wKey.isPressed) keys |= Buttons.W;
                if (k.aKey.isPressed) keys |= Buttons.A;
                if (k.sKey.isPressed) keys |= Buttons.S;
                if (k.dKey.isPressed) keys |= Buttons.D;
                if (k.leftShiftKey.isPressed || k.rightShiftKey.isPressed) keys |= Buttons.Run;
                if (k.eKey.wasPressedThisFrame) keys |= Buttons.E;
                if (k.qKey.wasPressedThisFrame) keys |= Buttons.Q;
                if (k.fKey.wasPressedThisFrame) keys |= Buttons.F;
                if (k.rKey.wasPressedThisFrame) keys |= Buttons.R;
                if (k.zKey.wasPressedThisFrame) keys |= Buttons.Z;
                if (k.nKey.wasPressedThisFrame) keys |= Buttons.N;
                if (k.digit1Key.wasPressedThisFrame) keys |= Buttons.One;
                if (k.digit2Key.wasPressedThisFrame) keys |= Buttons.Two;
                if (k.digit3Key.wasPressedThisFrame) keys |= Buttons.Three;
                if (k.digit4Key.wasPressedThisFrame) keys |= Buttons.Four;
            }
            Vector2 delta = Mouse.current?.delta.ReadValue() ?? Vector2.zero;
#if UNITY_WEBGL && !UNITY_EDITOR
            // The browser can defer or deny a lock until a trusted click. Don't
            // turn from hovering, or from the warp on entry to either mode.
            int mode = LabyrinthPointerCaptured() == 1 ? 2 : Mouse.current?.leftButton.isPressed == true ? 1 : 0;
            if (mode == 0 || mode != pointerMode) delta = Vector2.zero;
            pointerMode = mode;
            controls.Sample(true, keys, delta.x, delta.y, preferences, voyage.Current);
#else
            controls.Sample(Cursor.lockState == CursorLockMode.Locked, keys, delta.x, delta.y, preferences, voyage.Current);
#endif
        }
    }
}
