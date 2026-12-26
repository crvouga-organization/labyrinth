using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;

namespace Labyrinth.World
{
    internal readonly struct Offer
    {
        internal readonly Geography Frame;
        internal readonly Point Wheel;
        internal readonly Harbor Harbor;
        internal Point Landing => Harbor.Landing;
        internal readonly Block Bridge;
        internal readonly int Id, Score;
        internal readonly float Fisheries, Shelter, Power, Gap;
        internal Offer(Geography frame, Point landing, Point wheel, Block bridge,
                       int id, int score, float fisheries, float shelter, float power, float gap,
                       int bays = Harbor.IssuedBays, bool davits = false)
        {
            Frame = frame; Harbor = new Harbor(landing, bays, davits: davits); Wheel = wheel; Bridge = bridge;
            Id = id; Score = score; Fisheries = fisheries; Shelter = shelter; Power = power; Gap = gap;
        }
    }

    // The planning window faces inland. No bay is excavated around a pier.
    // Proposals come from every deck-height contour segment on the survey.
    internal static class Coast
    {
        internal const bool SideLaunch = true;
        internal const int Half = 52, Inland = 80;
        const int WheelHalf = 36, WheelFar = 62;
        static readonly float WheelRange = MathF.Sqrt(WheelHalf * WheelHalf + WheelFar * WheelFar) + Terrain.Step;

        internal static List<Offer> Rank(Terrain land, Reservation reserve, CancellationToken token)
        {
            var offers = new List<Offer>();
            var rivers = new List<int>();
            var nearby = new List<int>();
            for (int i = 0; i < Terrain.Length; i++)
                // Feeder channels moisten the hillside long before a
                // dependable flow can turn the mill in the valley.
                if (land.Cells[i].Running && land.Cells[i].Catchment >= 360 &&
                    land.Cells[i].Stage > Terrain.Tide + 72) rivers.Add(i);
            for (int i = 0; i < Terrain.Length - Terrain.Size; i++)
            {
                if ((i & 1023) == 0) token.ThrowIfCancellationRequested();
                if (land.Cells[i].Wet || land.Cells[i].Height < Harbor.Deck) continue;
                for (int k = 0; k < 4; k++)
                {
                    int j = i + Terrain.Adjacent[k];
                    var a = land.Cells[i];
                    var b = land.Cells[j];
                    if (b.Height >= Harbor.Deck) continue;
                    float f = (a.Height - Harbor.Deck) / (a.Height - b.Height);
                    Point p = Terrain.At(i) + (Terrain.At(j) - Terrain.At(i)) * f;
                    Point heart = reserve.Origin - p;
                    if (heart.Squared < 235 * 235) continue;
                    Point rise = new Point(land.Sample(p + East * 6).Y - land.Sample(p - East * 6).Y,
                                           land.Sample(p + North * 6).Y - land.Sample(p - North * 6).Y);
                    if (rise.Squared < 0.4f) continue;
                    // A wheel can be at most 36 m across and 62 m inland in
                    // any heading. Keep the original river order and leave an
                    // extra survey cell beyond even the far corner.
                    nearby.Clear();
                    foreach (int cell in rivers)
                        if ((Terrain.At(cell) - p).Squared <= WheelRange * WheelRange)
                            nearby.Add(cell);
                    if (nearby.Count == 0) continue;
                    Point inland = rise.Unit, toward = heart.Unit;
                    float? shelter = null;
                    for (int h = 0; h < Bearings.Length; h++)
                    {
                        var heading = Bearings[h];
                        if (heading.Dot(inland) < 0.6f || heading.Dot(toward) < 0.23f) continue;
                        var frame = new Geography(reserve.Origin, new Point(-heading.X, heading.Z));
                        var landing = frame.ToWorld(p);
                        if (!Mill(land, nearby, frame, landing, out Point wheel, out Block bridge,
                                  out float power)) continue;
                        int bays = Berth(land, p, heading);
                        if (bays == 0) continue;
                        float banks = 0, soil = 0, fish = 0;
                        for (int x = -40; x <= 40; x += 10)
                        {
                            for (int z = 12; z <= 76; z += 8)
                            {
                                Point q = p + heading.Right * x + heading * z;
                                Surface s = land.Sample(q);
                                if (s.Depth > 0 || s.Y < Harbor.Deck ||
                                    MathF.Abs(land.Sample(q + heading * 6).Y - s.Y) > 2) continue;
                                banks++;
                                soil += s.Fertility * (1 - s.Flood);
                            }
                            for (int z = 6; z <= 54; z += 8)
                            {
                                Surface s = land.Sample(p + heading.Right * x - heading * z);
                                if (s.Depth > 0.4f && s.Depth < 9) fish++;
                            }
                        }
                        if (banks < 44) continue;
                        // Measure the full reservation only for viable banks.
                        float gap = Gap(reserve, frame, landing);
                        if (gap < 90) continue;
                        float protection = shelter ??= Fetch(land, p);
                        float fisheries = fish / 63;
                        float score = banks * 0.6f + soil * 0.68f + fisheries * 16 + protection * 25 +
                                      MathF.Min(10, power * 0.6f) + inland.Dot(heading) * 9 +
                                      heading.Dot(toward) * 5 - heart.Length * 0.033f;
                        int id = (i * 4 + k) * 32 + h;
                        offers.Add(new Offer(frame, landing, wheel, bridge, id, Round(score * 100),
                                             fisheries, protection, power, gap, bays, SideLaunch));
                    }
                }
            }

            return DistinctBanks(offers);
        }

        internal static List<Offer> DistinctBanks(List<Offer> offers)
        {
            offers.Sort((a, b) => a.Score != b.Score ? b.Score.CompareTo(a.Score) : a.Id.CompareTo(b.Id));
            // Rank the best distinct banks before near-identical bearings
            // competing for the same stretch of coast. No disqualified site
            // is repaired by changing its island's seed.
            var keys = new HashSet<int>();
            var ranked = new List<Offer>(offers.Count);
            var close = new List<Offer>();
            foreach (var proposal in offers)
            {
                Point p = proposal.Frame.ToGeographic(proposal.Landing);
                int bank = Round(p.X / 16) * 256 + Round(p.Z / 16);
                if (keys.Add(bank)) ranked.Add(proposal);
                else close.Add(proposal);
            }
            ranked.AddRange(close);
            return ranked;
        }

        static float Gap(Reservation region, Geography frame, Point landing)
        {
            float best = float.MaxValue;
            foreach (var bay in region.Bays)
            {
                Point d = frame.ToWorld(bay.Geographic) - landing;
                float x = MathF.Max(0, MathF.Abs(d.X) - Half);
                float z = MathF.Max(0, MathF.Abs(d.Z - Inland / 2) - Inland / 2);
                best = MathF.Min(best, x * x + z * z);
                if (best < 95 * 95) return 0;
            }
            return MathF.Sqrt(best) - 5.657f; // diagonal radius of an 8 m bay
        }

        static float Fetch(Terrain land, Point p)
        {
            float sum = 0, possible = 0;
            for (int i = 0; i < 32; i += 2)
            {
                var axis = Bearings[i];
                float weight = 0.2f + MathF.Max(0, -land.Wind.Dot(axis));
                int open = 0;
                for (int m = 12; m <= 108; m += 12)
                {
                    if (land.Sample(p + axis * m).Y >= Harbor.Sea) break;
                    open++;
                }
                sum += weight * open;
                possible += 9 * weight;
            }
            return 1 - sum / possible;
        }

        // Hang cargo inboard of the landing stage. Leave two open bays
        // at the head for a passing launch to turn off the strand. Walk
        // the trestles out by one span at a time until both hulls float.
        internal static int Berth(Terrain land, Point p, Point forward)
        {
            for (int bays = Harbor.WorkingBays; bays <= Harbor.MaxBays; bays++)
            {
                var h = new Harbor(default, bays, davits: SideLaunch);
                float inside = h.PierLength - 2 * Harbor.Bay;
                if (land.Sample(p - forward * inside).Y > Harbor.Sea - .55f && bays < Harbor.MaxBays)
                    continue;
                if (Sound(land, p, forward, 4, h) && Sound(land, p, forward, .5f, h)) return bays;
            }
            return 0;
        }

        internal static bool Sound(Terrain land, Point p, Point forward, float step, Harbor harbor)
        {
            // The coarse sailing search stops at the toe of the quay. During
            // the detailed sounding, also keep the bearers out of a freshet
            // crossing the shore end from one side.
            if (land.ChannelBanks && step <= .5f && !PierClear(land, p, forward, harbor.PierLength)) return false;
            float draught = harbor.Bays == Harbor.IssuedBays ? 1.6f : ShipLayout.Draught + .16f;
            // Do the sweep in local coordinates both when first ranked
            // and on reload. Translating a float through a distant origin
            // must not change the last sounding or beam at a station.
            var local = new Harbor(default, harbor.Bays, davits: harbor.Davits);
            float center = -local.Ship.Z;
            float bow = center - Harbor.ShipHalfLength;
            float stern = center + Harbor.ShipHalfLength;
            // An issued fore launch was aligned to the pier. The new boat's
            // swept area has its own soundings, including the port-side drop.
            float first = harbor.Davits ? bow : harbor.PierLength;
            for (float m = first; m <= stern + step; m += step)
            {
                float station = MathF.Min(m, stern);
                bool ship = station >= bow;
                float width = ship ? Harbor.Beam(center - station) : Harbor.BoatHalfWidth;
                for (int side = -1; side <= 1; side++)
                {
                    var q = p - forward * station + forward.Right * (width * side);
                    var s = land.Sample(q);
                    if (s.Y > Harbor.Sea - (ship ? draught : 0.57f) ||
                        (Terrain.Inside(q, Terrain.Step) && land.Cells[Terrain.Index(q)].Catchment != 0))
                        return false;
                }
            }
            if (harbor.Davits && step <= .5f)
            {
                Point toe = p - forward * harbor.PierLength;
                foreach (var sweep in Fairway.Strips)
                {
                    Point head = toe + forward * sweep.Along + forward.Right * sweep.Across;
                    if (!StripClear(land, head, forward, sweep.Length, sweep.Half, true)) return false;
                }
            }
            return true;
        }

        // Translate the boat, including the outside of its turn, into
        // short strips relative to the pier toe. The trajectory is identical
        // in every harbour. Check a conservative rectangle around the hull
        // and allow 56 cm of water under the keel for chop and a full load.
        static class Fairway
        {
            internal static readonly List<(float Along, float Across, float Length, float Half)> Strips = Trace();

            static List<(float, float, float, float)> Trace()
            {
                var strips = new List<(float, float, float, float)>();
                var h = new Harbor(default, Harbor.WorkingBays, davits: true);
                float head = float.MinValue, foot = float.MaxValue;
                float left = float.MaxValue, right = float.MinValue;
                for (int tick = Tender.Clear; tick <= h.Crossing; tick++)
                {
                    var pose = h.Passage(tick);
                    var d = pose.Center - h.Toe;
                    float x = MathF.Abs(pose.Forward.X), z = MathF.Abs(pose.Forward.Z);
                    float along = Tender.HalfLength * z + Tender.HalfBeam * x;
                    float across = Tender.HalfLength * x + Tender.HalfBeam * z;
                    head = MathF.Max(head, d.Z + along);
                    foot = MathF.Min(foot, d.Z - along);
                    left = MathF.Min(left, d.X - across);
                    right = MathF.Max(right, d.X + across);
                    if (tick < h.Crossing && head - foot < 2 * Tender.HalfLength + 4) continue;
                    strips.Add((head, (right + left) * .5f, head - foot, (right - left) * .5f + .02f));
                    head = float.MinValue; foot = float.MaxValue;
                    left = float.MaxValue; right = float.MinValue;
                }
                return strips;
            }
        }

        // Water height is linear over a survey facet. On its intersection
        // with a rotated pier the highest stage must be at a pier corner, an
        // enclosed survey vertex, or a crossing of a side and a facet edge.
        internal static bool PierClear(Terrain land, Point landing, Point forward,
                                       float length = Harbor.IssuedLength) =>
            StripClear(land, landing, forward, length, Harbor.PierHalfWidth, false);

        static bool StripClear(Terrain land, Point landing, Point forward, float length, float half, bool afloat)
        {
            const float pier = Harbor.Deck - .18f; // 17 cm timber depth and 1 cm allowance
            const float bed = Harbor.Deck - Tender.Drop - Tender.Depth - .56f;
            bool Clear(Point v)
            {
                var s = land.Sample(v, true);
                return afloat ? s.Y <= bed : s.Water <= pier;
            }
            Point toe = landing - forward * length;
            Point side = forward.Right * half;
            if (!Edge(landing - side, landing + side) || !Edge(toe + side, toe - side) ||
                !Edge(landing + side, toe + side) || !Edge(toe - side, landing - side)) return false;

            Point mid = (landing + toe) * .5f;
            int x0 = (int)MathF.Floor(mid.X / Terrain.Step);
            int z0 = (int)MathF.Floor(mid.Z / Terrain.Step);
            int radius = (int)MathF.Ceiling((length * .5f + half) / Terrain.Step);
            for (int z = z0 - radius; z <= z0 + radius; z++)
            for (int x = x0 - radius; x <= x0 + radius; x++)
            {
                Point v = new Point(x * Terrain.Step, z * Terrain.Step);
                Point d = v - mid;
                if (MathF.Abs(d.Dot(forward)) <= length * .5f && MathF.Abs(d.Dot(forward.Right)) <= half &&
                    !Clear(v)) return false;
            }
            return true;

            bool Edge(Point a, Point b)
            {
                if (!Clear(a)) return false;
                return Crossings(a.X, b.X) && Crossings(a.Z, b.Z) &&
                       Crossings(a.X - a.Z, b.X - b.Z) && Crossings(a.X + a.Z, b.X + b.Z);

                bool Crossings(float first, float last)
                {
                    float min = MathF.Min(first, last), max = MathF.Max(first, last);
                    int start = (int)MathF.Floor(min / Terrain.Step) + 1;
                    for (int m = start * Terrain.Step; m < max; m += Terrain.Step)
                    {
                        Point v = a + (b - a) * ((m - first) / (last - first));
                        if (!Clear(v)) return false;
                    }
                    return true;
                }
            }
        }

        static bool Mill(Terrain land, List<int> rivers, Geography frame, Point landing,
                         out Point wheel, out Block bridge, out float power)
        {
            wheel = default; bridge = default; power = 0;
            float best = float.MinValue;
            foreach (int i in rivers)
            {
                Point q = frame.ToWorld(Terrain.At(i)), d = q - landing;
                if (MathF.Abs(d.X) > WheelHalf || d.Z < 16 || d.Z > WheelFar) continue;
                Earth e = land.Cells[i];
                Point flow = e.Current;
                // The mill's shaft spans the banks along world X. Either
                // direction through a bend can drive it, a cross-flow cannot.
                float along = flow.Dot(new Point(-frame.North.X, frame.North.Z));
                if (MathF.Abs(along) < 0.35f * flow.Length) continue;
                // Follow the same downstream reach, so the span always serves
                // the banks of the working stream. Power before wheel losses.
                int n = i;
                for (int steps = 0; steps < 5; steps++)
                {
                    var current = land.Cells[n];
                    if (!current.Running) break;
                    Point v = current.Current;
                    n += Math.Sign(v.X) + Terrain.Size * Math.Sign(v.Z);
                    if (steps < 2 || !land.Cells[n].Running) continue;
                    Point at = frame.ToWorld(Terrain.At(n));
                    var r = at - landing;
                    if (MathF.Abs(r.X) > 34 || r.Z < 8 || r.Z > 64 || at.Distance(q) < 11) continue;
                    float head = (e.Stage - land.Cells[n].Stage) * 0.01f;
                    if (head < 0.24f) continue;
                    float kw = 9.81f * head * flow.Length * (e.Stage - e.Bed) * 0.01f * 2;
                    float score = MathF.Min(12, kw) - MathF.Abs(d.Z - 37) * 0.2f -
                                  MathF.Abs(d.X) * 0.12f - MathF.Abs(r.X - d.X) * 0.6f;
                    if (score <= best) continue;
                    if (!Span(land, frame, at, out var deck)) continue;
                    wheel = q; bridge = deck; power = kw; best = score;
                }
            }
            return power > 0;
        }

        static bool Span(Terrain land, Geography frame, Point at, out Block bridge)
        {
            bridge = default;
            var mid = land.Sample(frame, at);
            for (int reach = 4; reach <= 8; reach++)
            {
                var a = land.Sample(frame, at - East * reach);
                var b = land.Sample(frame, at + East * reach);
                float level = MathF.Max(a.Y, b.Y) + 0.06f;
                if (a.Depth > 0 || b.Depth > 0 || MathF.Abs(a.Y - b.Y) > 0.85f ||
                    level < mid.Water + 0.19f || level > mid.Water + 2.2f) continue;
                bridge = new Block(at, new Point(reach, 1.9f), Quantize(level, 100));
                return true;
            }
            return false;
        }
    }
}
