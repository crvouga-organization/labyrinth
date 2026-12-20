using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Player
{
    // One observation per crew member. Remember the contact through recovery
    // even when the hit removed the hunter from the same published snapshot.
    internal struct SpearObservation
    {
        uint run;
        ulong strike;
        Vector3? impact;

        public SpearMotion Observe(in ViewFrame frame, int seat, Point at, IReadOnlyList<PlayContact> contacts,
                                   SpearSpace space)
        {
            var motion = Observe(frame.Previous, frame.Current, seat, frame.Alpha, contacts);
            return motion.Drawn ? motion.WithClearance(space.Around(frame, seat, at)) : motion;
        }

        public SpearMotion Observe(PlaySnapshot before, PlaySnapshot view, int seat, float alpha,
                                   IReadOnlyList<PlayContact> contacts)
        {
            var p = view.Crew[seat];
            bool drawn = p.Active && (p.Gear & Gear.Spear) != 0 && p.Selected == Outfitter.SpearSlot &&
                    !view.Won && !view.Wipe && view.ReachingSeat != seat && view.BarrelHolder != seat &&
                    !(view.Holder == seat && (view.Grip == Grip.Player || view.Grip == Grip.Stowing));
            if (p.StrikeTicks == 0) { impact = null; return new SpearMotion(drawn); }
            int elapsed = Rules.StrikeDuration - p.StrikeTicks;
            ulong at = view.Tick - (ulong)elapsed;
            if (at != strike || run != view.Run)
            {
                run = view.Run;
                strike = at;
                impact = null;
            }
            for (int i = 0; i < contacts.Count; ++i)
            {
                var hit = contacts[i];
                if (hit.Kind == ContactKind.Thrust && hit.Source == seat && hit.Tick == strike)
                    impact = new Vector3(hit.At.X, hit.Y, hit.At.Z);
            }
            // A restored pose may have outlived the contact history. Use only
            // a confirmed stunned body and never follow it after the blow.
            if (!impact.HasValue && view.HunterStun > 0 && view.Actors.Count > 0)
            {
                var actor = view.Actors[view.Actors.Count - 1];
                if (actor.Kind == ActorKind.Hunter && actor.Body.Visible)
                    impact = new Vector3(actor.Body.At.X, actor.Body.Bottom + Outfitter.HunterShoulder, actor.Body.At.Z);
            }
            // Extend into the contact on the confirming step, pause briefly
            // under load, then recover the guard over half the recovery time.
            bool adjacent = before.Run == view.Run && before.Tick + 1 == view.Tick;
            float age = elapsed + (adjacent ? alpha - 1 : 0);
            float drive = Rules.Ease(age + 1) * (1 - Rules.Ease((age - 2) / (Rules.StrikeDuration * 0.5f)));
            return new SpearMotion(drawn, drive, impact);
        }
    }
}
