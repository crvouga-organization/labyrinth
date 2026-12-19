using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // One observation per crew member. Remember the contact through recovery
    // even when the hit removed the hunter from the same published snapshot.
    public struct SpearMotion
    {
        uint run;
        ulong strike;
        Vector3? impact;
        internal bool Drawn;
        internal float Drive;

        public void Observe(PlaySnapshot before, PlaySnapshot view, int seat, float alpha,
                            IReadOnlyList<PlayContact> contacts)
        {
            var p = view.Crew[seat];
            Drawn = p.Active && (p.Gear & Gear.Spear) != 0 && p.Selected == Outfitter.SpearSlot &&
                    !view.Won && !view.Wipe && view.ReachingSeat != seat && view.BarrelHolder != seat &&
                    !(view.Holder == seat && (view.Grip == Grip.Player || view.Grip == Grip.Stowing));
            Drive = 0;
            if (p.StrikeTicks == 0) { impact = null; return; }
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
                    impact = BodyMotion.XYZ(hit.At, hit.Y);
            }
            // A restored pose may have outlived the contact history. Use only
            // a confirmed stunned body and never follow it after the blow.
            if (!impact.HasValue && view.HunterStun > 0 && view.Actors.Count > 0)
            {
                var actor = view.Actors[view.Actors.Count - 1];
                if (actor.Kind == ActorKind.Hunter && actor.Body.Visible)
                    impact = BodyMotion.XYZ(actor.Body.At, actor.Body.Bottom + Outfitter.HunterShoulder);
            }
            // Extend into the contact on the confirming step, pause briefly
            // under load, then recover the guard over half the recovery time.
            bool adjacent = before.Run == view.Run && before.Tick + 1 == view.Tick;
            float age = elapsed + (adjacent ? alpha - 1 : 0);
            Drive = Rules.Ease(age + 1) * (1 - Rules.Ease((age - 2) / (Rules.StrikeDuration * 0.5f)));
        }

        internal Vector3 Aim(Vector3 shoulder, Vector3 forward, float reach, out float distance)
        {
            Vector3 through = impact.HasValue ? impact.Value - shoulder : forward * (reach + Outfitter.SpearLength);
            if (Vector3.Dot(through, forward) <= 0.001f) through = forward * (reach + Outfitter.SpearLength);
            // At very close range the shaft passes the impact. Avoid folding
            // the elbow against the shoulder to make the tip stop at the skin.
            distance = Rules.Clamp(through.Length() - Outfitter.SpearLength, 0.48f * reach, reach);
            return Vector3.Normalize(through);
        }
    }
}
