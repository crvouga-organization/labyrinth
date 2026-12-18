using System.Text;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.UIElements;

namespace Labyrinth.Player
{
    // Screen-space text only. Never place a label, compass or target in the world.
    internal sealed class HeadsUp
    {
        readonly VisualElement group;
        readonly Label status, prompt, slots;
        readonly StringBuilder line = new StringBuilder(160);
        readonly PlayOffer[] shown = new PlayOffer[4];
        int count;
        byte purse, provisions, items, selected;
        double showSlotsUntil;

        public HeadsUp(VisualElement root)
        {
            group = DeckUI.Add(root, new VisualElement(), "hud");
            group.pickingMode = PickingMode.Ignore;
            status = DeckUI.Text(group, "", "prompt");
            status.AddToClassList("lab-status");
            prompt = DeckUI.Text(group, "", "prompt");
            slots = DeckUI.Text(group, "", "prompt");
            slots.AddToClassList("lab-slots");
            Hide();
        }

        public void Hide() => group.style.display = DisplayStyle.None;

        public void Reset()
        {
            count = -1;
            items = selected = byte.MaxValue;
            showSlotsUntil = 0;
            group.style.display = DisplayStyle.Flex;
        }

        static void Set(Label label, string value)
        {
            if (label.text != value) label.text = value;
            label.style.display = string.IsNullOrEmpty(value) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        public void Show(PlaySnapshot view, byte slot, bool prompts)
        {
            var sailor = view.Crew[view.Seat];
            string message = Prompts.Status(view);
#if UNITY_WEBGL && !UNITY_EDITOR
            if (prompts && !DesktopInput.Pointing && message.Length == 0)
                message = "Click to look around     WASD to move     Shift to run";
#endif
            Set(status, message);
            int n = prompts ? Mathf.Min(view.Offers.Count, shown.Length) : 0;
            bool dirty = count != n || purse != sailor.Purse || provisions != sailor.Provisions;
            for (int i = 0; i < n; ++i)
            {
                var a = shown[i];
                var b = view.Offers[i];
                dirty |= a.Kind != b.Kind || a.Price != b.Price || a.Stock != b.Stock ||
                         a.Item != b.Item || a.Target != b.Target;
                shown[i] = b;
            }
            if (dirty)
            {
                count = n;
                purse = sailor.Purse;
                provisions = sailor.Provisions;
                line.Clear();
                for (int i = 0; i < count; ++i)
                {
                    if (line.Length != 0) line.Append("      ");
                    line.Append(Prompts.Describe(shown[i], sailor));
                }
                Set(prompt, line.ToString());
            }
            if (selected != slot || items != sailor.Items)
            {
                if (selected != byte.MaxValue && selected != slot)
                    showSlotsUntil = Time.unscaledTimeAsDouble + 2;
                items = sailor.Items;
                selected = slot;
                line.Clear();
                for (int i = 0; i < Rules.Slots; ++i)
                {
                    if (i > 0) line.Append("     ");
                    if (slot == i) line.Append("[ ");
                    line.Append(i + 1).Append((items & (1 << i)) != 0 ? "  Apple" : "  –");
                    if (slot == i) line.Append(" ]");
                }
                slots.text = line.ToString();
            }
            slots.style.display = items != 0 || Time.unscaledTimeAsDouble < showSlotsUntil
                ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
