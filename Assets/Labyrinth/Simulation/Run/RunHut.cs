using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        // Hear() has just measured the travelling sound of each crew
        // member. The boards carry a tread to the pillow. A silent visitor
        // behind the house cannot rouse her by entering a distance band.
        void StepHut()
        {
            if (plan.Hut is not WoodlandHut hut) return;
            var host = run.Host;
            int owner = hut.Index + 1;
            if (!run.Present(owner)) return;
            bool visiting = false, occupied = false;
            Point from = host.At(hut);
            for (int i = 0; i < Rules.Crew; ++i)
            {
                var p = crew[i];
                if (!p.Active) continue;
                if (run.Crew[i].Speaker == owner) return;
                if (MathF.Abs(p.Y - hut.Deck) > .28f || !hut.Inside(p.Position)) continue;
                occupied = true;
                Point source = host.Rest > .5f ? hut.Roll : from;
                Point d = p.Position - source;
                if (d.Squared < din[i] * din[i] || host.Rest == 0 && d.Dot(Point.Forward(host.Facing(hut))) >= 0 &&
                    !plan.Built.Crosses(source, hut.Deck + 1.5f, p.Position, p.Y + 1.5f, run, run.Ticks))
                    visiting = true;
            }

            byte value = host.Next(plan, Clock, visiting);
            if (run.Spots[hut.Index] == value) return;
            var next = new HutLife(value);
            Point to = next.At(hut);
            if (!from.Equals(to))
            {
                // A visitor can occupy the aisle when she is in bed. Keep
                // the intention to get up and let existing overlaps part.
                float girth = plan.Spots[owner].Solid + Mechanics.SailorRadius;
                for (int i = 0; i < Rules.Crew; ++i)
                {
                    var p = crew[i];
                    if (!p.Online || MathF.Abs(p.Y - hut.Deck) > 1.55f) continue;
                    float gap = (p.Position - to).Squared;
                    if (gap < girth * girth && gap < (p.Position - from).Squared)
                    {
                        run.Spots[hut.Index] = HutLife.Encode(host.Step, next.Returning);
                        return;
                    }
                }
                if (host.Plants(next))
                    Tell(VoyageEventKind.Foot, to, hut.Deck, value: from.Distance(to) * Rules.Hz);
            }
            run.Spots[hut.Index] = value;
            // Answer from the bedside after sitting up, even when a body
            // in the aisle prevents the first step towards the caller.
            if (occupied && next.Returning && host.Rest > 0 && next.Rest == 0)
                Tell(VoyageEventKind.Voice, to, hut.Deck + 1.5f, target: RunStory.VoiceSource(Person.Sedge), value: 34);
        }

        // The invitation to ring belongs to the handbell, not the far end
        // of the counter or the puzzle bells. A single ring commits the
        // return, including while the aisle is blocked.
        bool AtHandbell(in Sailor p, Point face, out float distance)
        {
            distance = 0;
            if (plan.Hut is not WoodlandHut hut || MathF.Abs(p.Y - hut.Deck) > .28f ||
                run.Host.Step == 0 || run.Host.Returning || !run.Present(hut.Index + 1)) return false;
            Point d = hut.Bell - p.Position;
            distance = d.Squared;
            return distance < 1.5f * 1.5f && d.Dot(face) > .45f * d.Length &&
                contacts.Clear(p.Position, p.Y + 1.56f, hut.Bell, hut.Deck + WoodlandHut.Bench + .24f, .03f);
        }

        void RingForService(int seat)
        {
            var hut = plan.Hut;
            if (run.Host.Returning || run.Host.Step == 0) return;
            run.Spots[hut.Index] = HutLife.Encode(run.Host.Step, true);
            Tell(VoyageEventKind.Chimed, hut.Bell, hut.Deck + WoodlandHut.Bench + .08f, seat, 1, 46);
        }
    }
}
