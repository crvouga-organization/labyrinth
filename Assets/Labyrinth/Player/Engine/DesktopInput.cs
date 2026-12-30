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

        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern int LabyrinthJournalRead([System.Runtime.InteropServices.Out] byte[] text, int capacity);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int LabyrinthJournalWrite(string text);

        static int pointerMode;
        internal static bool Pointing => pointerMode != 0;
#endif
        // Lost storage costs the player their history and nothing else.
        internal static Journal ReadJournal(string root)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            var text = new byte[Journal.Limit];
            int size = LabyrinthJournalRead(text, text.Length);
            return Journal.Parse(System.Text.Encoding.ASCII.GetString(text, 0, size));
#else
            try { return Journal.Load(root); }
            catch (System.IO.IOException) { return new Journal(); }
            catch (System.UnauthorizedAccessException) { return new Journal(); }
#endif
        }

        internal static void WriteJournal(Journal journal, string root)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            LabyrinthJournalWrite(journal.Write());
#else
            try { journal.Save(root); }
            catch (System.IO.IOException) { }
            catch (System.UnauthorizedAccessException) { }
#endif
        }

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

        // The mouse only fights once the game holds the pointer. Before that,
        // a press is how the page is asked for it.
        static Buttons Clicks(bool held, byte slot)
        {
            var mouse = Mouse.current;
            if (!held || mouse == null) return Buttons.None;
            Buttons keys = Buttons.None;
            if (mouse.leftButton.wasPressedThisFrame) keys |= Buttons.Attack;
            if (mouse.rightButton.wasPressedThisFrame) keys |= Buttons.Item;
            float turn = mouse.scroll.ReadValue().y;
            if (turn != 0) keys |= (Buttons)((int)Buttons.One << (slot + (turn < 0 ? 1 : Labyrinth.Contracts.Rules.Slots - 1)) % Labyrinth.Contracts.Rules.Slots);
            return keys;
        }

        public static void Read(Voyage voyage, Preferences preferences)
        {
            var controls = voyage.Controls;
            var k = Keyboard.current;
            Buttons keys = Buttons.None, taps = Buttons.None;
            if (k != null)
            {
                void Move(UnityEngine.InputSystem.Controls.KeyControl key, Buttons bit)
                {
                    if (key.isPressed) keys |= bit;
                    else if (key.wasPressedThisFrame) taps |= bit;
                }
                Move(k.wKey, Buttons.W);
                Move(k.aKey, Buttons.A);
                Move(k.sKey, Buttons.S);
                Move(k.dKey, Buttons.D);
                if (k.leftShiftKey.isPressed || k.rightShiftKey.isPressed) keys |= Buttons.Run;
                if (k.eKey.wasPressedThisFrame) keys |= Buttons.E;
                if (k.qKey.wasPressedThisFrame) keys |= Buttons.Q;
                if (k.fKey.wasPressedThisFrame) keys |= Buttons.F;
                if (k.rKey.wasPressedThisFrame) keys |= Buttons.R;
                if (k.zKey.wasPressedThisFrame) keys |= Buttons.Z;
                if (k.nKey.wasPressedThisFrame) keys |= Buttons.N;
                if (k.spaceKey.wasPressedThisFrame) keys |= Buttons.Dodge;
                if (k.xKey.wasPressedThisFrame) keys |= Buttons.Item;
                if (k.lKey.wasPressedThisFrame) keys |= Buttons.Lamp;
                if (k.cKey.wasPressedThisFrame) keys |= Buttons.Attack;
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
            keys |= Clicks(mode == 2, controls.Slot);
            controls.Sample(true, keys, delta.x, delta.y, preferences, voyage.Current, taps);
#else
            keys |= Clicks(Cursor.lockState == CursorLockMode.Locked, controls.Slot);
            controls.Sample(Cursor.lockState == CursorLockMode.Locked, keys, delta.x, delta.y, preferences, voyage.Current, taps);
#endif
        }
    }
}
