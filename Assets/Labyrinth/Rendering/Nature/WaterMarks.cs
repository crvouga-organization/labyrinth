using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;
using V4 = System.Numerics.Vector4;

namespace Labyrinth.Rendering
{
    // One corner of a card on the water. The graphics card moves it on from
    // the second it was made, so a card is written once.
    [StructLayout(LayoutKind.Sequential)]
    internal struct MarkCorner
    {
        public const int Size = 48;
        public V Position;
        // m/s along x and z, the second it was made, the seconds it lasts.
        public V4 Motion;
        // Corner from -1 to 1, half its size in metres at first and at last.
        public V4 Shape;
        // What it is, how strong, a die, 255 where it rides the sea.
        public byte Kind, Strength, Seed, Marine;
    }

    // What moves through water leaves on it: rings and a crown of drops under
    // a foot, foam off a bow, the lines of a wake. It reads what happened in
    // the last frame and never tells the game anything.
    internal sealed class WaterMarks
    {
        public const int Most = 256;
        public const byte Ring = 1, Crown = 2, Foam = 3, Hem = 4, Mist = 5, Rain = 6;

        readonly Waters waters;
        readonly Point ship;
        readonly bool cutter;
        public BoatPose Cutter { get; set; }
        readonly MarkCorner[] corners = new MarkCorner[Most * 4];
        readonly double[] until = new double[Most];
        readonly struct Seen { public readonly Point At; public readonly float Under; public readonly double Next, When; public Seen(Point at, float under, double next, double when) { At = at; Under = under; Next = next; When = when; } }
        readonly Seen[] pools = new Seen[2];
        readonly Dictionary<int, Seen> bodies = new Dictionary<int, Seen>();
        int next;
        Point stern;
        bool sailed;
        ulong dice;

        // Nothing marks ice.
        readonly bool cold;
        public WaterMarks(IIsland island, bool cold = false)
        {
            waters = Waters.For(island);
            ship = island.Port.Harbor.Ship;
            cutter = island.Port.Harbor.Davits;
            this.cold = cold;
        }

        public MarkCorner[] Corners => corners;
        // Something was written since the last look.
        public bool Fresh { get; private set; }
        public bool Take() { bool was = Fresh; Fresh = false; return was; }

        void Add(byte kind, Point at, float y, Point velocity, double now, float lasts, float from, float to, float strength, bool marine)
        {
            int slot = next;
            // The oldest makes room only when all are in use.
            for (int k = 0; k < Most && until[slot] > now; k++) slot = (slot + 1) % Most;
            next = (slot + 1) % Most;
            until[slot] = now + lasts;
            var corner = new MarkCorner
            {
                Position = new V(at.X, y, at.Z), Motion = new V4(velocity.X, velocity.Z, (float)now, lasts),
                Kind = kind, Strength = (byte)(Rules.Clamp(strength, 0, 1) * 255), Seed = (byte)(Rules.Stream(0x4d41524bUL, dice++) >> 40), Marine = marine ? (byte)255 : (byte)0
            };
            for (int i = 0; i < 4; i++)
            {
                corner.Shape = new V4((i & 1) * 2 - 1, (i & 2) - 1, from, to);
                corners[4 * slot + i] = corner;
            }
            Fresh = true;
        }

        // Standing water that no survey knows. Half is metres from its middle
        // to a side. A pool on the road has a depth in its middle and thins out
        // round it. Without one it is a square with a level face, as deep as
        // the floor lies below it.
        public void Lay(Point at, float half, float level, float deep = 0) => sheets.Add(new Sheet(at, half, level, deep));

        readonly struct Sheet
        {
            public readonly Point At; public readonly float Half, Level, Deep;
            public Sheet(Point at, float half, float level, float deep) { At = at; Half = half; Level = level; Deep = deep; }
        }
        readonly List<Sheet> sheets = new List<Sheet>();

        // The water round something whose lowest point is at y. Under is how
        // far that point is below the surface.
        readonly struct Met
        {
            public readonly float Level, Depth, Under; public readonly Point Current; public readonly bool Marine;
            public Met(float level, float depth, float under, Point current, bool marine) { Level = level; Depth = depth; Under = under; Current = current; Marine = marine; }
        }

        Met Meet(Point at, float y, double now, float rain)
        {
            if (ShipLayout.Inside(at - ship, y) || Cutter.Dry(at,y)) return default;
            var water = waters.At(at, (float)now, rain, cold);
            if (water.Frozen) return default;
            if (!cold)
                foreach (var s in sheets)
                {
                    Point off = at - s.At;
                    if (Abs(y - s.Level) > 1.5f) continue;
                    float t = off.Length / s.Half, deep = s.Deep * (1 - t * t);
                    if (deep > 0) return new Met(Max(s.Level, water.Bed + .05f), deep, deep - Max(0, y - water.Bed), default, false);
                    if (s.Deep <= 0 && y < s.Level && Max(Abs(off.X), Abs(off.Z)) < s.Half) return new Met(s.Level, s.Level - y, s.Level - y, default, false);
                }
            return new Met(water.Level, water.Depth, water.Dry ? 0 : water.Level - y, water.Current, water.Marine);
        }

        // A foot, a hand or a fall into the water. Force from 0 to 1.
        public void Strike(Point at, float y, float force, double now, float rain)
        {
            var water = Meet(at, y, now, rain);
            if (water.Depth < .025f || y > water.Level + .25f) return;
            Point drift = water.Current * .8f;
            float deep = Min(1, water.Depth * 3);
            Add(Ring, at, water.Level, drift, now, 1.3f, .06f, .34f + .55f * force, .35f + .6f * force * deep, water.Marine);
            Add(Crown, at, water.Level, drift, now, .34f + .30f * force, .07f + .06f * force, .16f + .36f * force * (.4f + .6f * deep), .5f + .5f * force, water.Marine);
            if (force > .55f) Add(Foam, at, water.Level, drift, now, 2.6f, .10f, .22f + .5f * force, .55f * force, water.Marine);
        }

        // Something that stands, wades or floats. Metres from the axis to its
        // side. Call it every frame while it may touch water.
        public void Body(int id, Point at, float bottom, float height, float wide, double now, float rain)
        {
            bodies.TryGetValue(id, out var last);
            var water = Meet(at, bottom, now, rain);
            float under = water.Under;
            float past = (float)(now - last.When);
            if (last.When <= 0 || past > .5f || past <= 0) { bodies[id] = new Seen(at, under, now, now); return; }
            double due = last.Next;
            if (under > .04f && water.Depth > .04f && bottom + height > water.Level - .1f)
            {
                Point against = (at - last.At) * (1 / past) - water.Current;
                float pace = Min(4, against.Length);
                if (under - last.Under > .25f && past < .2f)
                    Strike(at, bottom, Min(1, .45f + wide), now, rain);
                if (now >= due)
                {
                    float stir = Min(1, .25f + .45f * pace);
                    Add(Ring, at, water.Level, water.Current * .8f, now, 1.6f, wide, wide + .35f + .30f * pace, stir * .8f, water.Marine);
                    if (pace > .7f) Add(Foam, at - against.Unit * wide, water.Level, water.Current * .8f + against * .1f, now, 1.8f + pace * .5f, wide * .7f, wide * 1.3f + .16f * pace, .20f * pace, water.Marine);
                    due = now + .62f / (1 + .8f * pace);
                }
            }
            bodies[id] = new Seen(at, under, due, now);
        }

        // Each submerged spoon makes a small standing swirl. It stays
        // in the water after the boat has gone. The crown belongs to
        // the catch and the release, never a clock or the dry recovery.
        void Oars(double now)
        {
            for (int i = 0; i < 2; ++i)
            {
                var last = pools[i];
                var oar = Tender.Oar(Cutter,i*2-1);
                Point at = Cutter.World(oar.Blade+(oar.Pin-oar.Blade)*(.101f*oar.Wet));
                float past = (float)(now-last.When);
                bool cut = past <= 0 || past > .38f || at.Distance(last.At) > 1.8f;
                double due = cut ? now : last.Next;
                bool under = oar.Wet > .045f, was = last.Under > .045f;
                if (!cut && under != was)
                {
                    Point where = under ? at : last.At;
                    float force = under ? .85f : .62f;
                    var drift = (at-last.At).Unit*.11f;
                    Add(Ring,where,Harbor.Sea,drift,now,1.69f,.059f,.871f,force,true);
                    Add(Crown,where,Harbor.Sea,drift,now,.37f,.057f,.211f,force,true);
                }
                if (under && now >= due)
                {
                    float load = .13f+.51f*oar.Drive;
                    Add(Foam,at,Harbor.Sea,default,now,1.7f,.137f,.46f,load,true);
                    due = now+.164f;
                }
                pools[i] = new Seen(at,oar.Wet,due,now);
            }
        }

        // The launch under way. Both bows turn a furrow aside and the stern
        // leaves a trail that stays for a while.
        public void Hull(Point middle, Point velocity, double now, float rain)
        {
            if (cutter && Cutter.Davits)
            {
                Oars(now);
                // While the oar is bearing against the ship the boat
                // moves sideways and has no advancing bow.
                if (MathF.Abs(velocity.Dot(Cutter.Forward)) < .24f) { stern = middle; return; }
            }
            float pace = velocity.Length;
            if (!sailed) { stern = middle; sailed = true; }
            if (middle.Distance(stern) > 6) stern = middle;
            if (pace < .25f || middle.Distance(stern) < .8f) return;
            stern = middle;
            Point way = velocity.Unit, side = way.Right;
            float length = cutter ? Tender.HalfLength : LaunchLayout.HalfHull;
            float beam = cutter ? Tender.Beam((way.Z >= 0 ? .84f : -.84f)*length) : LaunchLayout.Beam(way.Z*length);
            float quick = Min(1, pace / 3.6f), level = Harbor.Sea;
            for (int k = -1; k <= 1; k += 2)
            {
                Point bow = middle + way * (length * .94f) + side * (k * beam * .83f);
                Add(Foam, bow, level, side * (k * (.28f + .16f * pace)) + way * (.12f * pace), now, 3.2f + 2 * quick, .22f, .55f + .75f * quick, .30f + .55f * quick, true);
                if (quick > .3f && (dice & 1) == 0)
                    Add(Crown, bow + way * .3f, level, side * (k * .5f * pace) + way * (.6f * pace), now, .42f, .10f, .20f + .34f * quick, .7f * quick, true);
                Add(Foam, middle - way * length + side * (k * (cutter ? .42f : .7f)), level, side * (k * .10f), now, 5.5f + 3 * quick, .55f, 1.2f + .6f * quick, .20f + .30f * quick, true);
            }
        }

        public static void Card(List<int> faces, int c)
        {
            faces.Add(c); faces.Add(c + 1); faces.Add(c + 2); faces.Add(c + 2); faces.Add(c + 1); faces.Add(c + 3);
        }

        // Foam that clings to whatever stands in the sea: a strip round it,
        // on the wave as the picture draws it. x of the shape runs from the
        // solid out, y counts metres around.
        static void Collar(List<MarkCorner> corners, List<int> faces, ReadOnlySpan<Point> outline, float wide, float strength, byte seed, Point origin = default)
        {
            int first = corners.Count, n = outline.Length;
            float round = 0;
            for (int i = 0; i <= n; i++)
            {
                Point p = outline[i % n], a = outline[(i + n - 1) % n], b = outline[(i + 1) % n], off = (b - a).Unit.Right;
                if (i > 0) round += p.Distance(outline[i - 1]);
                for (int k = 0; k < 2; k++)
                {
                    Point q = p + off * (k * wide) + origin;
                    corners.Add(new MarkCorner
                    {
                        Position = new V(q.X, Harbor.Sea, q.Z), Shape = new V4(k, round, wide, 0), Motion = new V4(off.X, off.Z, 0, 0),
                        Kind = Hem, Strength = (byte)(strength * 255), Seed = seed, Marine = 255
                    });
                }
                if (i == n) break;
                int c = first + 2 * i;
                faces.Add(c); faces.Add(c + 1); faces.Add(c + 2);
                faces.Add(c + 2); faces.Add(c + 1); faces.Add(c + 3);
            }
        }

        static Point[] Round(Point at, float radius)
        {
            var ring = new Point[8];
            for (int i = 0; i < 8; i++) ring[i] = at + Point.Forward(-i * PI / 4) * radius;
            return ring;
        }

        // Of the launch, in its own frame.
        public static void Launch(List<MarkCorner> corners, List<int> faces)
        {
            // Its skin where the sea cuts it, as the shipwright draws it.
            const int n = 9;
            var hull = new Point[2 * n];
            for (int i = 0; i < n; i++)
            {
                float z = LaunchLayout.HalfHull * (i / (n - 1f) * 2 - 1);
                hull[i] = new Point(LaunchLayout.Beam(z) * .897f, z * .988f);
                hull[2 * n - 1 - i] = new Point(-hull[i].X, hull[i].Z);
            }
            Collar(corners, faces, hull, .55f, .9f, 3);
        }

        // Everything fixed that the sea washes round.
        public static void Fixed(IIsland island, RunPlan plan, List<MarkCorner> corners, List<int> faces)
        {
            var harbor = island.Port.Harbor;
            var hull = new Point[34];
            for (int i = 0; i < 17; i++)
            {
                float z = -Harbor.ShipHalfLength + i * (2 * Harbor.ShipHalfLength / 16);
                // The waterline is narrower than the deck.
                hull[i] = harbor.Ship + new Point(-Harbor.Beam(z) * .957f, z);
                hull[33 - i] = harbor.Ship + new Point(Harbor.Beam(z) * .957f, z);
            }
            Array.Reverse(hull);
            Collar(corners, faces, hull, .6f, .7f, 11);
            for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i <= harbor.Bays; i++)
            {
                Point post = QuayFitting.Station(harbor, side, i);
                if (island.Sample(post).Y < Harbor.Sea + .3f) Collar(corners, faces, Round(post, .12f), .34f, .9f, (byte)(i * 16 + side + 1));
            }
            foreach (var stone in Stones.For(island, plan).All)
            {
                if (stone.Top < Harbor.Sea - .1f || stone.Y > Harbor.Sea + .35f || island.Sample(stone.At).Water > Harbor.Sea + .1f) continue;
                if (corners.Count > 24000) break;
                Collar(corners, faces, Round(stone.At, stone.Radius * .82f), .25f + stone.Radius * .55f, 1, (byte)(stone.At.X * 7 + stone.At.Z * 13));
            }
        }

        // Drops that leap where rain strikes the sea. The shader deals them out
        // round the eye, as many as the rain is heavy.
        public static void Splashes(List<MarkCorner> corners, List<int> faces)
        {
            const int cards = 900;
            for (int i = 0; i < cards; i++)
            {
                ulong id = 0x5241494eUL + (ulong)i;
                int first = corners.Count;
                for (int c = 0; c < 4; c++)
                    corners.Add(new MarkCorner
                    {
                        Position = new V(Rules.Unit(id, 1), 0, Rules.Unit(id, 2)), Motion = new V4(0, 0, 8 * Rules.Unit(id, 3), 1.9f + .5f * Rules.Unit(id, 4)),
                        Shape = new V4((c & 1) * 2 - 1, (c & 2) - 1, .022f, .050f + .035f * Rules.Unit(id, 5)),
                        Kind = Rain, Strength = (byte)(255 * (i + .5f) / cards), Seed = (byte)(id * 37), Marine = 255
                    });
                Card(faces, first);
            }
        }

        // Spray that hangs over the higher falls of a brook. It never ends.
        public static void Falls(Brook brook, List<MarkCorner> corners, List<int> faces)
        {
            foreach (var sill in brook.Sills)
            {
                if (sill.Drop < .30f) continue;
                if (corners.Count > 60000) return;
                var line = brook.Reaches[sill.Reach];
                int i = 0;
                while (i + 1 < line.Length && line[i].Along < sill.Along + .35f) i++;
                ref readonly var s = ref line[i];
                if (s.Share < .9f || s.White < .15f) continue;
                int cards = 1 + (int)(s.Left + s.Right);
                for (int k = 0; k < Math.Min(4, cards); k++)
                {
                    ulong id = Rules.Stream((ulong)(sill.Along * 32) + (ulong)sill.Reach * 7919, (ulong)k);
                    float across = (k + .5f) / Math.Min(4, cards) * (s.Left + s.Right) - s.Left;
                    Point p = s.At + s.Way.Right * across;
                    int first = corners.Count;
                    for (int c = 0; c < 4; c++)
                        corners.Add(new MarkCorner
                        {
                            Position = new V(p.X, s.Level, p.Z), Motion = new V4(s.Way.X * .3f, s.Way.Z * .3f, Rules.Unit(id, 1) * 8, .9f + .5f * Rules.Unit(id, 2)),
                            Shape = new V4((c & 1) * 2 - 1, (c & 2) - 1, .16f + .22f * sill.Drop, .30f + .75f * sill.Drop),
                            Kind = Mist, Strength = (byte)(255 * Min(1, .25f + sill.Drop * 1.1f)), Seed = (byte)(id >> 20), Marine = 0
                        });
                    Card(faces, first);
                }
            }
        }
    }
}
