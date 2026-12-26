using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Life
{
    // Measure the verge of the actual street, including the paths the
    // settlement paid for between each doorway and its workplace. Leave
    // the full width of the path and a shoulder outside it for a pause.
    internal sealed class Conversation
    {
        readonly List<(Point From, Point To, float Room)> lanes = new List<(Point, Point, float)>();
        readonly ISettlement town;
        readonly Ground ground;

        internal Conversation(ISettlement town, Ground ground)
        {
            this.town = town;
            this.ground = ground;
            void Leave(IReadOnlyList<Point> walk, float width)
            {
                for (int i = 1; i < walk.Count; i++) lanes.Add((walk[i - 1], walk[i], width));
            }
            Leave(town.Road, Rules.FreightRadius);
            Leave(town.ToCounter, .62f);
            foreach (var h in town.Homes)
                lanes.Add((h.Door, h.Approach + h.Outward * 1.25f, Interior.HalfOpening + .31f));
            var sites = (town as ILayeredIsland)?.Atlas?.Town?.Sites;
            if (sites == null) return;
            int plot = -1;
            Point last = default;
            foreach (var s in sites)
            {
                if (s.Kind != Feature.Trail || s.Why != Cause.Occupation) continue;
                Point next = town.Frame.ToWorld(s.At);
                if (plot == s.Subtype) lanes.Add((last, next, s.Radius));
                plot = s.Subtype;
                last = next;
            }
        }

        // A walker can squeeze past a frame, or step across a high lip.
        // Someone telling a story should be able to shift their weight.
        internal bool Stance(Point at, out float rise)
        {
            rise = 0;
            foreach (var plot in town.Plots)
                if (plot.Walls.Contains(at, 1.18f)) return false;
            foreach (var path in lanes)
                if (Village.Beside(path.From, path.To, at) < path.Room + .66f) return false;
            if (!ground.Dry(at, .66f)) return false;
            float level = ground.Support(at, town.Sample(at), out Footing on);
            if (on == Footing.Planks) return false; // keep the pier and bridge clear
            for (int i = 0; i < 8; i++)
            {
                Point foot = at + Point.Forward(i * PI / 4) * .38f;
                if (!ground.Dry(foot, 0)) return false;
                rise = Max(rise, Abs(ground.Height(foot) - level));
                if (rise > .08f) return false;
            }
            return true;
        }

        internal bool Pair(Point a, Point b, out float cost)
        {
            cost = 0;
            if (!Stance(a, out float left) || !Stance(b, out float right)) return false;
            float here = ground.Height(a), there = ground.Height(b);
            if (Abs(here - there) > .17f || !ground.Clear(a, b, .34f) ||
                !ground.Visible(a, here + 1.45f, b, there + 1.45f)) return false;
            // Prefer level shoulders, out of the busiest stream of feet.
            cost = left + right + Abs(here - there) + .25f * (town.Sample(a).Wear + town.Sample(b).Wear);
            return true;
        }
    }

    public sealed partial class Village
    {
        void FindConversations(Conversation street, int kin, Func<Point, float, bool> free, Func<Point, bool> within)
        {
            if (kin < 2) return;
            var pockets = new List<(Point A, Point B, float Cost)>();
            // Look along a frontage, parallel to the wall, or around
            // shared destinations. Never put a pair astride an entrance.
            void Try(Point middle, Point along)
            {
                Point a = middle - along * .66f, b = middle + along * .66f;
                if (!free(a, 1.25f) || !free(b, 1.25f) || !street.Pair(a, b, out float cost)) return;
                pockets.Add((a, b, cost));
            }
            foreach (var h in settlement.Homes)
                for (int side = -1; side <= 1; side += 2)
                for (int row = 0; row < 3; row++)
                for (int i = 0; i < 3; i++)
                {
                    Point along = h.Outward.Right;
                    Try(h.Approach + h.Outward * (row * 1.48f) + along * (side * (2.3f + i * 1.45f)), along);
                }
            void Around(Point at)
            {
                for (int i = 0; i < 16; i++)
                {
                    Point n = Point.Forward(i * PI / 8);
                    for (int band = 0; band < 3; band++)
                        Try(at + n * (2.65f + band * 1.6f), n.Right);
                }
            }
            Around(island.Port.Center);
            Around(island.Port.Market);
            Around(ground.Well.Stance);
            Around(island.Port.Landing);

            // Each gathering needs room for its own conversation. A path
            // search is needed only for the best unused spots.
            for (int pair = 0; pair < Min(8, (kin + 1) / 2);)
            {
                int best = -1;
                for (int i = 0; i < pockets.Count; i++)
                    if (best < 0 || pockets[i].Cost < pockets[best].Cost) best = i;
                if (best < 0) break;
                var p = pockets[best];
                pockets.RemoveAt(best);
                if (!within(p.A) || !within(p.B)) continue;
                haunts.Add(new Haunt(Pastime.Talk, p.A, p.B, -1));
                haunts.Add(new Haunt(Pastime.Talk, p.B, p.A, -1));
                Point centre = (p.A + p.B) * .5f;
                pockets.RemoveAll(q => ((q.A + q.B) * .5f).Distance(centre) < 5);
                pair++;
            }
        }
    }
}
