using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.UIElements;

namespace Labyrinth.Player
{
    // Screen-space text only. Never place a label, compass or target in the world.
    internal sealed class HeadsUp
    {
        readonly VisualElement group, slots;
        readonly Label status, prompt;
        readonly Label[] keys = new Label[Rules.Slots];
        readonly PromptLines lines = new PromptLines();
        byte selected, items;
        bool choices;
        Gear gear;
        int width, height;

        public HeadsUp(VisualElement root)
        {
            group = DeckUI.Add(root, new VisualElement(), "hud");
            group.pickingMode = PickingMode.Ignore;
            status = DeckUI.Text(group, "", "prompt");
            status.AddToClassList("lab-status");
            prompt = DeckUI.Text(group, "", "prompt");
            prompt.style.unityFontStyleAndWeight = FontStyle.Bold;
            slots = DeckUI.Add(group, new VisualElement());
            slots.style.flexDirection = FlexDirection.Row;
            for (int i = 0; i < keys.Length; ++i)
            {
                keys[i] = DeckUI.Text(slots, "", "prompt");
                keys[i].AddToClassList("lab-slots");
            }
            Hide();
        }

        public void Hide() => group.style.display = DisplayStyle.None;

        public void Reset()
        {
            lines.Reset();
            selected = byte.MaxValue;
            slots.style.display = status.style.display = prompt.style.display = DisplayStyle.None;
            status.text = prompt.text = "";
            group.style.display = DisplayStyle.Flex;
        }

        static void Set(Label label, string value)
        {
            if (label.text == value) return;
            label.text = value;
            label.style.display = value.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
        }

        void Fit()
        {
            if (width == Screen.width && height == Screen.height) return;
            width = Screen.width;
            height = Screen.height;
            // Match the expanding 1280 x 720 panel. Keep 12 px text on a
            // 480 x 300 canvas and about 14 px at 800 x 500.
            float scale = Mathf.Min(width / 1280f, height / 720f);
            float size = Mathf.Clamp(14 / scale, 21, 32);
            status.style.fontSize = prompt.style.fontSize = size;
            for (int i = 0; i < keys.Length; ++i) keys[i].style.fontSize = size;
        }

        public void Show(PlaySnapshot view, byte slot, bool prompts)
        {
            Fit();
            lines.Update(view, slot, Time.unscaledTimeAsDouble, prompts);
            string message = Prompts.Status(view);
#if UNITY_WEBGL && !UNITY_EDITOR
            if (prompts && !DesktopInput.Pointing && message.Length == 0)
                message = "Click to look around     WASD to move     Shift to run";
#endif
            Set(status, message.Length == 0 ? lines.Detail : message);
            Set(prompt, lines.Action);
            var sailor = view.Crew[view.Seat];
            bool inventory = prompts && sailor.Active && !view.Won && !view.Wipe && sailor.Items != 0;
            if (!inventory && !lines.Choices)
            {
                if (selected != byte.MaxValue) slots.style.display = DisplayStyle.None;
                selected = byte.MaxValue;
                return;
            }
            if (selected == slot && items == sailor.Items && choices == lines.Choices && gear == sailor.Gear) return;
            selected = slot;
            items = sailor.Items;
            choices = lines.Choices;
            gear = sailor.Gear;
            slots.style.display = DisplayStyle.Flex;
            for (int i = 0; i < keys.Length; ++i)
            {
                var key = keys[i];
                key.text = Prompts.Key(i, sailor, choices);
                bool current = i == slot;
                key.style.backgroundColor = (Color)(current ? new Color32(244, 172, 80, 255) : new Color32(10, 35, 46, 230));
                key.style.color = (Color)(current ? new Color32(16, 47, 60, 255) : new Color32(225, 237, 218, 255));
                key.style.unityFontStyleAndWeight = current ? FontStyle.Bold : FontStyle.Normal;
            }
        }
    }
}
