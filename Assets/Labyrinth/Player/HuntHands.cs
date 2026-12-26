using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Player
{
    // One hunter's weapon arm. The state says how many ticks are left. This
    // remembers only which blow they belong to, so that using a bandage is
    // never drawn as the end of a swing.
    internal struct HuntHands
    {
        Ware weapon;
        bool swinging;

        public SpearMotion Observe(PlaySnapshot view, int seat, float alpha, ISpearSpace space)
        {
            var p = view.Crew[seat];
            var v = view.Hunt.Crew[seat];
            if (v.Swing > 0) { swinging = true; weapon = v.Weapon; }
            else if (v.Ready == 0) swinging = false;
            bool drawn = p.Active && v.Speaker < 0 && v.Climb == 0 && !view.Won && !view.Wipe && view.ReachingSeat != seat &&
                view.BarrelHolder != seat && !(view.Holder == seat && (view.Grip == Grip.Player || view.Grip == Grip.Stowing));
            if (!drawn) return default;
            float wound = 0, drive = 0;
            if (swinging)
            {
                var card = Wares.Card(weapon);
                float age = card.Windup + card.Recover - v.Ready + alpha - 1;
                Stroke(age, card.Windup, card.Recover, out wound, out drive);
            }
            // Ease the point out of a neighbour's face on the approach.
            // The room's offer already accounts for reach and sight.
            bool greeting = !swinging && v.Hint == RunHint.Talk;
            return v.Weapon == Ware.Spear ? new SpearMotion(true, drive, null, space, atSide: greeting) :
                SpearMotion.Swing(wound, drive, space, greeting);
        }

        // The head arrives on the tick the authority lands the blow.
        internal static void Stroke(float age, float windup, float recover, out float wound, out float drive)
        {
            const float snap = 2.4f;
            wound = drive = 0;
            if (age <= 0) return;
            if (age < windup + .5f)
            {
                wound = Rules.Ease(age / (windup * .75f));
                drive = Rules.Clamp((age - windup + snap) / (snap + .5f), 0, 1);
                drive *= drive;
                return;
            }
            float rest = (age - windup - 3) / (recover * .75f);
            drive = 1 - Rules.Ease(rest);
        }
    }
}
