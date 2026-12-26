using System;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    public sealed partial class Village
    {
        float turns;

        // Turns/s under the intended load. Lower empty at two turns/s,
        // let the bucket fill, then wind back up at the worker's tempo.
        static float Winding(in Resident r) => 1.24f / (1 + .045f * r.CapacityKg);

        const float Fill = .75f, Descent = 2;

        int DrawTicks(in Resident r, Mind m) =>
            (int)MathF.Ceiling((Fill + turns * (1 / Descent + 1 / (Winding(r) * m.Tempo))) * Hz);

        // Remaining work survives an interruption. Unwind to the measured
        // level, pause while filling, then reverse under load to the curb.
        float DrawPhase(in Resident r, Mind m)
        {
            float speed = Winding(r) * m.Tempo;
            float left = (m.Work - 1) * Dt;
            float down = left - turns / speed - Fill;
            return Wrap(down > 0 ? Descent * down - turns : -MathF.Min(turns, left * speed));
        }

        static Errand WaterFor(in Resident r, Mind m) =>
            r.Occupation == Trade.Garden || r.Role == MarketRole.Farmer && m.Seen[(int)Errand.Garden] == 0
                ? Errand.Garden : Errand.Inn;

        // Taking the bucket commits the carrier to three walks. Budget
        // the work still to do and the loaded leg before joining the queue.
        bool CanDraw(in Resident r, Mind m, Point street, float time, float pace)
        {
            Point at = ground.Well.Stance, to = sites[(int)WaterFor(r, m)], home = r.Home.Approach;
            float winding = (r.Errand == Errand.Well && m.Work > 0 ? m.Work : DrawTicks(r, m)) * Dt;
            float load = 1 + .026f * r.CapacityKg;
            float lower = (street.Distance(at) + at.Distance(to) * load + to.Distance(home)) / pace;
            if (lower * 1.28f + winding + 19 >= time) return false;
            if (4 * lower + winding + 52 < time) return true;
            float there = search.Metres(street, at, Wellhead.Tolerance, Shoulder);
            float loaded = search.Metres(at, to, .82f, Shoulder + Basket);
            float back = search.Metres(to, home, .045f, Shoulder);
            return (there + loaded * load + back) * 1.28f / pace + winding + 21 < time;
        }

        bool AtBucket(ref Resident r, Mind m)
        {
            var well = ground.Well;
            Point at = well.Stance;
            // Earlier saves targeted the axis. Keep the person and load
            // exactly where they were and walk to the working edge afresh.
            if (!r.Destination.Equals(at)) Assign(ref r, m, Errand.Well);
            if (r.Position.Distance(at) < 3.5f)
            {
                var crowd = Nearby(Source.Resident, r.Id, r.Motion, Shoulder + Basket);
                foreach (var other in crowd)
                {
                    if (other.At.Distance(at) >= other.Space - .06f) continue;
                    // Leave the way out open for the departing carrier.
                    // Seen bodies reserve space, including an idle visitor.
                    Point side = well.Outward.Right;
                    if ((r.Position - at).Dot(side) < 0) side = -side;
                    Point wait = at + side + well.Outward * .35f;
                    if (r.Position.Distance(at) > Wellhead.Tolerance && r.Position.Distance(wait) > .12f &&
                        ground.Dry(wait, Shoulder) && Neighbour.Clear(crowd, r.Position, wait, 0))
                    {
                        Walk(ref r, m, wait, .10f);
                        return false;
                    }
                    Wait(Source.Resident, r.Id, ref r.Motion, m.Path, default, r.LoadKg);
                    r.Job = Job.Rest;
                    Face(ref r.Motion, well.Grip, 3.6f);
                    r.DelayedTicks++;
                    if (m.Path.Stalled >= DrawTicks(r, m) + 5 * Hz)
                    {
                        Miss(ref r, m);
                        Next(ref r, m);
                    }
                    return false;
                }
            }
            if (!ApproachWork(ref r, m, at, Wellhead.Tolerance, true)) return false;
            if (well.InReach(r.Position, r.Y) && ground.Dry(r.Position, Shoulder + Basket) &&
                Point.Forward(r.Yaw).Dot((well.Grip - r.Position).Unit) > .97f &&
                ground.Visible(r.Position, r.Y + 1.2f, well.Grip, well.Base + Wellhead.GripHeight)) return true;
            Pause(ref r, m, Job.Rest, well.Grip);
            return false;
        }
    }
}
