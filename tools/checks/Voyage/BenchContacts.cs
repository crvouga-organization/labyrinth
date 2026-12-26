using System;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Voyage
{
    // Test data source, deliberately limited to this cardinal yard. No solver, no general
    // island support. Integrate the requested free speeds, clip at known benches and
    // report contacts. Friction, rolling, oblique impacts and solver slop need Unity.
    internal sealed class BenchContacts : IVoyageContacts, IVoyageWorldLifetime
    {
        MeasuredIsland site;
        Harbor harbor;
        readonly Guide[] guides = new Guide[(int)DoorId.Count];
        readonly float[] lift = new float[(int)DoorId.Count];
        readonly Point[] positions = new Point[(int)BodyId.Count];
        readonly float[] heights = new float[(int)BodyId.Count];
        public bool Disposed { get; private set; }
        public int Bindings { get; private set; }
        public int Detachments { get; private set; }
        public bool HoldCradleReaction, SideOnly, NoImpulse;
        public Block? Obstruction;
        public int SocketContacts;
        public float MaxCargoStep;

        public void Bind(IIsland island, MotionFrame start)
        {
            Program.Require(!Disposed && site == null, "rebound an attached world");
            Bindings++;
            site = (MeasuredIsland)island;
            harbor = site.Port.Harbor;
            for (int i = 0; i < lift.Length; i++)
            {
                guides[i] = start[(DoorId)i];
                lift[i] = guides[i].Lift;
            }
        }

        void IVoyageWorldLifetime.Unbind()
        {
            Program.Require(!Disposed && site != null, "world detached twice");
            site = null;
            Detachments++;
        }

        bool InOpening(Guide gate, Point p, float pad)
        {
            Point q = p - gate.Opening.Center;
            Point f = gate.Opening.Outward;
            return MathF.Abs(q.Dot(f)) < gate.Depth / 2 + pad &&
                   MathF.Abs(q.Dot(f.Right)) < gate.Opening.HalfWidth - Mechanics.Jamb + pad;
        }

        bool Blocked(Point q, float y, float pad)
        {
            if (Obstruction is Block b && b.Top > y && b.Contains(q, pad)) return true;
            for (int i = 0; i < site.Walls.Count; i++)
                if (site.Walls[i].Top > y && site.Walls[i].Contains(q, pad)) return true;
            for (int i = 0; i < guides.Length; i++)
                if (guides[i].Opening.Base + lift[i] < y && InOpening(guides[i], q, pad)) return true;
            return false;
        }

        public bool Clear(Point a, float yA, Point b, float yB, float radius = 0)
        {
            // A thin inserted obstruction can lie entirely between sample points.
            if (Obstruction is Block barrier && MathF.Max(yA, yB) < barrier.Top)
            {
                float lo = 0, hi = 1;
                bool Slab(float start, float end, float half)
                {
                    if (end == start) return MathF.Abs(start) <= half;
                    float s = (-half - start) / (end - start), t = (half - start) / (end - start);
                    lo = MathF.Max(lo, MathF.Min(s, t));
                    hi = MathF.Min(hi, MathF.Max(s, t));
                    return lo <= hi;
                }
                Point from = a - barrier.Center, to = b - barrier.Center;
                if (Slab(from.X, to.X, barrier.Half.X + radius) &&
                    Slab(from.Z, to.Z, barrier.Half.Z + radius)) return false;
            }
            int steps = Math.Max(1, (int)MathF.Ceiling(a.Distance(b) / 0.12f));
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                if (Blocked(a + (b - a) * t, yA + (yB - yA) * t + radius, radius)) return false;
            }
            return true;
        }

        public void Solve(MotionFrame motion, ContactReport report)
        {
            for (int i = 0; i < guides.Length; i++) guides[i] = motion[(DoorId)i];
            Point stone = motion[BodyId.Ballast].Start.Position;
            for (int i = 0; i < positions.Length; i++)
            {
                BodyId id = (BodyId)i;
                BodyDrive d = motion[id];
                Body b = d.Start;
                if (!b.Active || d.Fixed) continue;
                bool loose = id == BodyId.Tideglass || id == BodyId.Barrel;
                Point drive = loose ? Journey.SurveyContacts.Slide(motion, d) : d.Velocity;
                Point q = b.Position + drive * Rules.Seconds;
                float vy = d.Vertical - Mechanics.Gravity * Rules.Seconds;
                float y = b.Y + vy * Rules.Seconds;
                if (i < Rules.Crew) Push(ref q, b.Position, ref stone);
                if (id == BodyId.Ballast) q = stone;
                if (Blocked(q, b.Y + d.Height, d.Radius)) q = b.Position;
                float floor = Floor(q, motion.BoatTo, b.Y, out Support surface);
                if (id == BodyId.Tideglass)
                {
                    Point chest = site.Works.Chest;
                    Point f = site.Works.Sluice.Outward;
                    float x = (q - chest).Dot(f.Right), z = (q - chest).Dot(f);
                    if (MathF.Abs(x) < Chest.Half.X && MathF.Abs(z) < Chest.Half.Z)
                    {
                        floor += Chest.Rest; surface = Support.Chest;
                        if (y < floor + Chest.Rim - Chest.Rest)
                        {
                            Point room = Chest.Half - new Point(1, 1) * (Chest.Wall + Harbor.CargoRadius);
                            q = chest + f.Right * Rules.Clamp(x, -room.X, room.X) + f * Rules.Clamp(z, -room.Z, room.Z);
                        }
                    }
                    if (q.Distance(harbor.Cradle) < Mechanics.CradleRadius)
                    {
                        surface = Support.Cradle; floor = Harbor.Deck + Harbor.Lip;
                    }
                    MaxCargoStep = MathF.Max(MaxCargoStep, q.Distance(b.Position));
                }
                if (id == BodyId.Ballast && surface != Support.Pan)
                {
                    floor = site.Works.Lock.Base + Mechanics.PanLip;
                    surface = Support.Other;
                }
                Point v = (q - b.Position) * Rules.Hz;
                if (y <= floor + 0.001f)
                {
                    y = floor; vy = 0;
                    if (id == BodyId.Ballast || (loose && surface != Support.Boat)) v = default;
                    if (surface == Support.Cradle && id == BodyId.Tideglass) SocketContacts++;
                    bool pan = surface == Support.Pan || surface == Support.Plate;
                    float impulse = (pan && NoImpulse || surface == Support.Cradle && HoldCradleReaction)
                        ? 0 : d.Kg * Mechanics.Gravity * Rules.Seconds;
                    report.Bear(id, surface, pan && SideOnly ? 0.5f : 1, impulse);
                    // Multiple upward patches on an upright base must not double its mass.
                    if (pan) report.Bear(id, surface, SideOnly ? 0.5f : 1, impulse / 2);
                }
                report.Resolve(id, q, y, v, vy);
                positions[i] = q; heights[i] = y;
            }
            for (int i = 0; i < Rules.Crew; i++)
                if (motion[(BodyId)i].Start.Active &&
                    positions[(int)BodyId.Hunter].Distance(positions[i]) <= 0.70f &&
                    MathF.Abs(heights[(int)BodyId.Hunter] - heights[i]) < 1.05f &&
                    Clear(positions[i], heights[i] + 1, positions[(int)BodyId.Hunter], heights[i] + 1))
                    report.HunterContact(i);
            for (int i = 0; i < guides.Length; i++)
            {
                Guide g = guides[i];
                float low = g.Minimum;
                for (int j = 0; j < positions.Length; j++)
                {
                    BodyDrive body = motion[(BodyId)j];
                    if (!body.Start.Active || !InOpening(g, positions[j], body.Radius)) continue;
                    float top = heights[j] + body.Height - g.Opening.Base;
                    if (top <= g.Lift + 0.002f) low = MathF.Max(low, top);
                }
                lift[i] = Rules.Clamp(g.Lift + g.Velocity * Rules.Seconds, low, g.Maximum);
                float speed = lift[i] == low || lift[i] == g.Maximum ? 0 : g.Velocity;
                report.Resolve((DoorId)i, lift[i], speed);
            }
        }

        void Push(ref Point q, Point before, ref Point stone)
        {
            const float touch = Mechanics.SailorRadius + Mechanics.BallastHalf;
            if (MathF.Abs(q.X - stone.X) >= touch || MathF.Abs(q.Z - stone.Z) >= touch) return;
            float sign = MathF.Sign(stone.Z - before.Z);
            if (MathF.Abs(before.Z - stone.Z) < touch - 0.01f || (q.Z - before.Z) * sign <= 0)
            {
                q = before;
                return;
            }
            stone = new Point(stone.X, Rules.Clamp(q.Z + sign * touch, site.Works.Ballast.Z,
                                                   site.Works.Pan.Z + Mechanics.RailStop));
            q = new Point(q.X, stone.Z - sign * touch);
        }

        static bool Inside(Point at, Point center, float half) =>
            MathF.Abs(at.X - center.X) < half && MathF.Abs(at.Z - center.Z) < half;

        float Floor(Point q, Point boat, float y, out Support surface)
        {
            Point delta = q - boat;
            if (MathF.Abs(delta.X) <= Harbor.BoatHalfWidth && MathF.Abs(delta.Z) <= Harbor.BoatHalfLength)
            {
                surface = Support.Boat; return Harbor.Deck;
            }
            if (harbor.OnShip(q)) { surface = Support.Ship; return ShipLayout.Bearing(q - harbor.Ship, y); }
            if (harbor.OnPier(q)) { surface = Support.Pier; return Harbor.Deck; }
            if (site.Port.Bridge.Contains(q)) { surface = Support.Bridge; return site.Port.Bridge.Top; }
            if (Inside(q, site.Works.Pan, Mechanics.PanHalf))
            {
                surface = Support.Pan; return site.Works.Lock.Base + Mechanics.PanLip;
            }
            if (Inside(q, site.Works.Plate, Mechanics.PlateHalf))
            {
                surface = Support.Plate; return site.Sample(site.Works.Plate).Y + Mechanics.PanLip;
            }
            surface = Support.Ground; return site.Sample(q).Y;
        }

        public void Dispose() => Disposed = true;
    }
}
