using UnityEngine;
using UnityEngine.InputSystem;

namespace Labyrinth.Player
{
    internal static class DesktopInput
    {
        public static void Capture(bool enabled)
        {
            CursorLockMode mode = enabled ? CursorLockMode.Locked : CursorLockMode.None;
            if (Cursor.lockState != mode) Cursor.lockState = mode;
            if (Cursor.visible == enabled) Cursor.visible = !enabled;
        }

        public static void Read(Controls controls, Preferences preferences)
        {
            var k = Keyboard.current;
            Buttons keys = Buttons.None;
            if (k != null)
            {
                if (k.wKey.isPressed) keys |= Buttons.W;
                if (k.aKey.isPressed) keys |= Buttons.A;
                if (k.sKey.isPressed) keys |= Buttons.S;
                if (k.dKey.isPressed) keys |= Buttons.D;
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
            controls.Sample(Cursor.lockState == CursorLockMode.Locked, keys, delta.x, delta.y, preferences);
        }
    }
}
