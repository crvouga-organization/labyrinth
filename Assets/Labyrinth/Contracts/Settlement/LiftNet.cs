using System;
using System.Runtime.CompilerServices;

namespace Labyrinth.Contracts
{
    // A small lift net worked by one person between the pier piles.
    // Measures in metres. Progress follows one shift, including the soak.
    public readonly struct LiftNet
    {
        public const float Branch = .193f, Cord = .0047f, Hook = .102f;
        public const float Reach = .12f;
        public const float BasketDepth = .17f, BasketHeight = 1.72f;
        public const float StandOff = .53f, Overhang = .32f;
        public readonly Point Near, At;
        public readonly int Side;
        public readonly float Progress, Surface, Soaked;
        public bool Active => Side != 0;

        public static Point Look(Point stand, int side) => stand + new Point(side * 2, 0);

        public static Point Between(Harbor harbor, int side, int bay) =>
            QuayFitting.Station(harbor, side, bay) + new Point(0, Harbor.Bay * .5f);

        public static Point Stand(Point edge, int side) => edge - new Point(side * StandOff, 0);

        // Keep the same clear lane, the same outer edge and the same gap
        // between piles after a rounded pose crosses the room boundary.
        public static bool Station(Harbor harbor, Point at, out Point edge)
        {
            edge = default;
            if (harbor.Wharf.Count == 0) return false;
            int side = Math.Sign(at.X - harbor.Landing.X);
            int bay = (int)MathF.Floor((at.Z - harbor.Toe.Z - QuayFitting.Toe) / Harbor.Bay);
            if (side == 0 || (uint)bay >= harbor.Bays) return false;
            edge = Between(harbor, side, bay);
            if (Stand(edge, side).Distance(at) > Reach + .002f) return false;
            for (int i = 0; i < harbor.Wharf.Count; i++)
                if (harbor.Wharf.House(harbor, i).Floor.Contains(edge)) return false;
            return true;
        }

        // The outer piles are deep enough to dip a hoop on most piers.
        // At the landward end a sandbar can leave the same post high and
        // dry. Sound the open water once for a short, unobstructed cast.
        sealed class Grounds
        {
            public readonly Point[] Wet;
            public Grounds(IIsland island)
            {
                var h = island.Port.Harbor;
                Wet = new Point[h.Bays * 2];
                for (int i = 0; i < Wet.Length; i++)
                {
                    int side = (i & 1) * 2 - 1;
                    Point post = Between(h, side, i / 2);
                    Point near = post + new Point(side * Overhang, 0);
                    if (h.OnPier(near)) continue;
                    Wet[i] = Sound(island, near, side);
                }
            }

            static Point Sound(IIsland island, Point near, int side)
            {
                var h = island.Port.Harbor;
                bool Marine(Point p)
                {
                    var s = island.Sample(p);
                    return s.Water <= Harbor.Sea + .06f && s.Y < Harbor.Sea - .49f;
                }
                bool Dip()
                {
                    // Include the span of the hoop under the largest worker.
                    for (int j = 0; j < 8; j++)
                        if (!Marine(near + Point.Forward(j * (MathF.PI / 4)) * .24f)) return false;
                    return Marine(near);
                }
                if (Dip()) return near;

                // Test both shoulders of this same opening before fishing
                // further out. The bend of a brook can leave a pocket of
                // moving water alongside a dry bar. Check an entire swell
                // period at maximum wave height for the short leader.
                const float end = Harbor.Bay * .5f - QuayFitting.PileRadius - .20f;
                var soundings = Waters.For(island);
                for (int i = 0; i < 8; i++)
                {
                    Point p = near + new Point(0, (i % 2 == 0 ? 1 : -1) * ((i / 2 + 1) * end / 4));
                    if (h.OnPier(p, .09f)) continue;
                    bool afloat = true;
                    for (int j = 0; j < 16; j++)
                    {
                        var water = soundings.At(p, Swell.Period * (j / 16f), 1, true);
                        if (water.Depth <= Hook + .054f || water.Frozen)
                        {
                            afloat = false;
                            break;
                        }
                    }
                    if (afloat) return p;
                }

                // Cast within an outward fan, preferring the shortest
                // clear leader on an eighteen metre handline.
                float best = 18;
                Point wet = default;
                const float high = Harbor.Deck + .68f;
                for (int i = 0; i < 19; i++)
                {
                    float angle = ((i + 1) / 2) * ((i & 1) != 0 ? .158f : -.158f);
                    Point outwards = new Point(side * MathF.Cos(angle), MathF.Sin(angle));
                    float slope = float.NegativeInfinity;
                    for (float distance = .25f; distance < best; distance += .25f)
                    {
                        Point p = near + outwards * distance;
                        var s = island.Sample(p);
                        if (h.OnPier(p, .13f) || s.Y >= Harbor.Deck) break;
                        // A taut line must pass over every bank on the way
                        // out, even under the lip of an ebbing wave.
                        slope = MathF.Max(slope, (s.Y + .047f - high) / distance);
                        if (distance < .5f || high + slope * distance > Harbor.Sea - .117f ||
                            s.Water > Harbor.Sea + .06f || s.Y >= Harbor.Sea - .26f) continue;
                        wet = p;
                        best = distance;
                        break;
                    }
                }
                return wet;
            }
        }
        static readonly ConditionalWeakTable<IIsland, Grounds> survey = new ConditionalWeakTable<IIsland, Grounds>();
        static readonly ConditionalWeakTable<IIsland, Grounds>.CreateValueCallback mount = island => new Grounds(island);

        static Point Wet(IIsland island, int side, int bay) =>
            survey.GetValue(island, mount).Wet[2 * bay + (side > 0 ? 1 : 0)];

        public static bool CanWork(IIsland island, int side, int bay) => !Wet(island, side, bay).Equals(default(Point));
        public bool Angling => !Near.Equals(At);

        public LiftNet(IIsland island, Point edge, float progress, float seconds, float rain)
        {
            Progress = progress;
            var h = island.Port.Harbor;
            Side = Math.Sign(edge.X - h.Landing.X);
            Near = edge + new Point(Overhang * Side, 0);
            int bay = (int)MathF.Floor((edge.Z - h.Toe.Z - QuayFitting.Toe) / Harbor.Bay);
            At = Wet(island, Side, bay);
            Surface = Soaked = 0;
            if (At.Equals(default(Point)))
            {
                Side = 0;
                return;
            }
            // On a falling line the float has not yet reached its mark.
            // Resolve the wave and the bank beneath it at this instant.
            var water = Waters.For(island).At(Contact, seconds, rain);
            Surface = water.Level;
            Soaked = Angling ? MathF.Max(Surface - .02f, water.Bed + Hook + .018f)
                             : MathF.Max(Surface - .46f, water.Bed + .24f);
        }

        // The basket goes out over the lip before dropping, then comes in
        // above it. Pay out quickly and haul more slowly than the descent.
        public float Extended => Rules.Ease((Progress - .052f) / .106f) * Rules.Ease((.968f - Progress) / .108f);
        public float Paying => Rules.Ease((Progress - .158f) / .168f);
        public float Hauling => Rules.Ease((Progress - .535f) / .325f);
        public float Lowered => Paying * (1 - Hauling);
        public Point Contact => Angling ? Near + (At - Near) * Lowered : At;
        public float Rim(float height)
        {
            float high = Harbor.Deck + height * .395f;
            float down = Lowered;
            // Toss the float, then draw it back low along the taut leader.
            // The lift net travels vertically on both strokes.
            float toss = Angling && Hauling == 0 ? down * (1 - down) * (1.3f + Near.Distance(At) * .58f) : 0;
            return high + down * (Soaked - high) + toss;
        }

        public float Foot(float height) => Rim(height) - (Angling ? Hook : height * (BasketDepth / BasketHeight));
    }
}
