using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    public sealed partial class RunPlan
    {
        readonly HashSet<int> dials = new HashSet<int>();

        // A court or two of the Clock is nothing but its own face, with one
        // iron hand sweeping round. There is room to walk round outside it,
        // and time to cross behind it.
        void LayDials(Pitches land, Dice dice)
        {
            foreach (var area in areas)
            {
                if (area.Kind != AreaKind.Clock) continue;
                var open = new List<int>();
                foreach (int bay in area.Bays)
                {
                    var b = Maze.Bays[bay];
                    if (b.Depth < 2 || b.Gates != 0 || b.Exits < 2 || lofty.Contains(bay) || Puzzling(bay)) continue;
                    bool busy = false;
                    foreach (var s in spots) busy |= s.At.Distance(b.At) < 6.5f && MathF.Abs(s.Y - b.Y) < 6;
                    foreach (var den in lairs) busy |= den.At.Distance(b.At) < 4.6f;
                    if (busy) continue;
                    var court = new Pitches.Court(land, b.At);
                    court.Ground(b.At, new Point(4.1f, 4.1f), out float low, out float high);
                    if (high - low < .85f && court.Room(b.At, new Point(4.3f, 4.3f), 0)) open.Add(bay);
                }
                dice.Shuffle(open);
                for (int i = 0; i < Math.Min(open.Count, 1 + area.Bays.Count / 14); i++)
                {
                    int bay = open[i];
                    Point at = Maze.Bays[bay].At;
                    float y = island.Sample(at).Y;
                    dials.Add(bay);
                    Built.Add(new Built(BuiltKind.Dial, area.Kind, bay, at, new Point(.42f, .42f), y - .5f, y + Hazard.HandHeight + .15f));
                    hazards.Add(new Hazard(HazardKind.Hand, area.Kind, bay, at, new Point(0, 1), y, Hazard.HandLength, dice.Below(Hazard.Period(HazardKind.Hand, false))));
                }
            }
        }
    }
}
