using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    public enum BuiltKind : byte
    {
        House, Hedge, Shelf, Tomb, Column, Deck, Stairs, Plinth, Bed, Basin, Ruin,
        Engine, Door, Riser, Crate, Table, Core, Statue, Raft, Trap, Rail, Dial, Frame, Flight, Count
    }

    // One solid the maze grew between its surveyed walls. The same box stops
    // a sailor, a foe, the treasure and a line of sight, and is what is drawn.
    public readonly struct Built
    {
        public readonly BuiltKind Kind;
        public readonly AreaKind Area;
        public readonly byte Face;           // the way it looks, 0 to 3
        public readonly short Bay;
        public readonly short Key;           // the spot that opens it, or the trap that drops it. -1 for neither
        public readonly Point At, Half;
        public readonly Point Rise;          // how far the top climbs from the middle to each edge
        public readonly float Bottom, Top;   // metres above the sea, at the middle
        public readonly Point Travel;        // a raft swings this far each way
        public readonly short Period;        // in ticks

        public Built(BuiltKind kind, AreaKind area, int bay, Point at, Point half, float bottom, float top, int face = 0,
                     Point rise = default, int key = -1, Point travel = default, int period = 0)
        {
            Kind = kind; Area = area; Bay = (short)bay; At = at; Half = half; Bottom = bottom; Top = top;
            Face = (byte)face; Rise = rise; Key = (short)key; Travel = travel; Period = (short)period;
        }

        // Bends under one person, and bears them. It gives way under two, or
        // under one with the treasure in their arms or iron on their back.
        public bool Firm => Kind == BuiltKind.Trap && Face > 3;

        // Rests a little at each end, long enough to step on or off.
        public Point Shift(float ticks)
        {
            if (Period == 0) return default;
            float s = 1.35f * MathF.Sin(2 * MathF.PI * (ticks % Period) / Period);
            return Travel * Rules.Clamp(s, -1, 1);
        }

        // A steep flight and the landing it runs into form one closed
        // staircase. No vertical lip at the head can catch a shoulder.
        public Built Treads
        {
            get
            {
                if (Kind != BuiltKind.Flight) return this;
                Point delta = Maze.Ways[Face] * (AlleyHouse.Landing * .5f);
                return new Built(BuiltKind.Stairs, Area, Bay, At + delta,
                    Half - new Point(MathF.Abs(delta.X), MathF.Abs(delta.Z)), Bottom, Top, Face, Rise);
            }
        }

        public float TopAt(Point local)
        {
            if (Kind == BuiltKind.Flight)
            {
                var run = Treads;
                return run.Incline(local + (At - run.At));
            }
            return Incline(local);
        }

        float Incline(Point local) => Top +
            Rise.X * Rules.Clamp(local.X / Half.X, -1, 1) + Rise.Z * Rules.Clamp(local.Z / Half.Z, -1, 1);

        // From a point to the nearest part of the footprint.
        public float Gap(Point p)
        {
            float x = MathF.Max(0, MathF.Abs(p.X - At.X) - Half.X), z = MathF.Max(0, MathF.Abs(p.Z - At.Z) - Half.Z);
            return MathF.Sqrt(x * x + z * z);
        }
    }

    // Everything built, by the four metre tile it stands on.
    public sealed class Buildings
    {
        const int Tile = 4;
        // Taller than a stair, lower than a knee.
        public const float Step = .38f, Toe = .1f, Lean = .05f;
        readonly List<Built> all = new List<Built>();
        readonly Dictionary<long, List<int>> tiles = new Dictionary<long, List<int>>();
        static readonly List<int> none = new List<int>();

        public IReadOnlyList<Built> All { get; }
        public Buildings() => All = all.AsReadOnly();

        static int Cell(float n) => (int)MathF.Floor(n / Tile);
        // Spread neighbouring rows across the table. The odd multiplier
        // preserves every bit pattern of the signed tile coordinate.
        static long Key(int x, int z) => ((long)x << 32) | unchecked((uint)z * 397u);

        internal int Add(in Built b)
        {
            Point reach = b.Half + new Point(MathF.Abs(b.Travel.X) + 1, MathF.Abs(b.Travel.Z) + 1);
            for (int x = Cell(b.At.X - reach.X); x <= Cell(b.At.X + reach.X); x++)
            for (int z = Cell(b.At.Z - reach.Z); z <= Cell(b.At.Z + reach.Z); z++)
            {
                if (!tiles.TryGetValue(Key(x, z), out var list)) tiles.Add(Key(x, z), list = new List<int>());
                list.Add(all.Count);
            }
            all.Add(b);
            return all.Count - 1;
        }

        // A ruined house keeps its place in the list. The old tile index
        // remains conservative because its standing back is a strict subset.
        internal void Hollow(int index, in Built back)
        {
            var lot = all[index];
            if (lot.Kind is not (BuiltKind.House or BuiltKind.Frame) || lot.Area != AreaKind.Alleys ||
                back.Kind != BuiltKind.Frame || back.Bottom < lot.Bottom || back.Top > lot.Top ||
                MathF.Abs(back.At.X - lot.At.X) + back.Half.X > lot.Half.X + .001f ||
                MathF.Abs(back.At.Z - lot.At.Z) + back.Half.Z > lot.Half.Z + .001f)
                throw new InvalidOperationException("back wall outside the house");
            all[index] = back;
        }

        // Every box within a metre of a point.
        public List<int> Near(Point p) => tiles.TryGetValue(Key(Cell(p.X), Cell(p.Z)), out var list) ? list : none;

        // What stands under a pair of feet at this height, or minus infinity.
        public float Footing(Point p, float y, RunState run, float ticks, out int index)
        {
            float best = float.NegativeInfinity;
            index = -1;
            var near = Near(p);
            for (int n = 0; n < near.Count; n++)
            {
                var b = all[near[n]];
                Point d = p - b.At - b.Shift(ticks);
                if (MathF.Abs(d.X) >= b.Half.X + Toe || MathF.Abs(d.Z) >= b.Half.Z + Toe) continue;
                float top = b.TopAt(d);
                if (top > y + Step || top <= best || !run.Stands(b)) continue;
                best = top;
                index = near[n];
            }
            return best;
        }

        // Whether an upright body of this girth would be inside something.
        public bool Inside(Point p, float low, float high, float girth, RunState run, float ticks, float step = Step)
        {
            var near = Near(p);
            for (int n = 0; n < near.Count; n++)
                if (Holds(all[near[n]], p, low, high, girth, ticks, step) && run.Stands(all[near[n]])) return true;
            return false;
        }

        // A sleeping place has to clear even a closed door, a risen
        // column and the whole swing of a raft. There is no live run yet.
        internal bool Occupied(Point p, float low, float high, float girth)
        {
            var near = Near(p);
            for (int n = 0; n < near.Count; n++)
            {
                var b = all[near[n]];
                if (b.Travel.Squared > 0)
                {
                    Point d = p - b.At;
                    if (MathF.Abs(d.X) < b.Half.X + girth + MathF.Abs(b.Travel.X) &&
                        MathF.Abs(d.Z) < b.Half.Z + girth + MathF.Abs(b.Travel.Z)) return true;
                }
                else if (Holds(b, p, low, high, girth, 0, Step)) return true;
            }
            return false;
        }

        static bool Holds(in Built b, Point p, float low, float high, float girth, float ticks, float step)
        {
            Point d = p - b.At - b.Shift(ticks);
            return MathF.Abs(d.X) < b.Half.X + girth && MathF.Abs(d.Z) < b.Half.Z + girth &&
                   b.Bottom < high && b.TopAt(d) > low + step;
        }

        // Shorten a stride so that it stops at a face and slides along it.
        public Point Slide(Point p, float low, float high, float girth, Point velocity, RunState run, float ticks, float step = Step)
        {
            var near = Near(p);
            for (int n = 0; n < near.Count; n++)
            {
                var b = all[near[n]];
                if (b.Bottom >= high) continue;
                Point c = p - b.At - b.Shift(ticks), to = c + velocity * Rules.Seconds;
                float x = b.Half.X + girth, z = b.Half.Z + girth;
                if (MathF.Abs(to.X) >= x || MathF.Abs(to.Z) >= z || b.TopAt(to) <= low + step || !run.Stands(b)) continue;
                // Leave by the nearer face. From an old overlap, only outwards,
                // and pushed no further than leaning on it: between a bank and
                // the corner of a wall a stronger push would hold a body still.
                float outX = x - MathF.Abs(c.X), outZ = z - MathF.Abs(c.Z);
                bool alongX = outX < 0 && outZ >= 0 || outX < 0 && outX < outZ || outX >= 0 && outZ >= 0 && outX < outZ;
                if (alongX)
                {
                    float room = MathF.Max(0, MathF.Abs(c.X) - x);
                    if (velocity.X * c.X < 0) velocity = new Point(-MathF.Sign(c.X) * room * Rules.Hz * .98f, velocity.Z);
                    if (outX > Lean) velocity = new Point(MathF.Sign(c.X) * MathF.Min(2.5f, (outX - Lean) * Rules.Hz), velocity.Z);
                }
                else
                {
                    float room = MathF.Max(0, MathF.Abs(c.Z) - z);
                    if (velocity.Z * c.Z < 0) velocity = new Point(velocity.X, -MathF.Sign(c.Z) * room * Rules.Hz * .98f);
                    if (outZ > Lean) velocity = new Point(velocity.X, MathF.Sign(c.Z) * MathF.Min(2.5f, (outZ - Lean) * Rules.Hz));
                }
            }
            return velocity;
        }

        // A straight line from eye to eye, or the way of something thrown.
        public bool Crosses(Point a, float ya, Point b, float yb, RunState run, float ticks, float girth = 0)
            => Crosses(a, ya, b, yb, run, ticks, girth, -1);

        // Survey the completed street while fitting the opening in
        // one wall. Treat every other part as standing, at rest.
        internal bool AcrossStreet(Point a, float ya, Point b, float yb, int wall)
            => Crosses(a, ya, b, yb, null, 0, .025f, wall);

        bool Crosses(Point a, float ya, Point b, float yb, RunState run, float ticks, float girth, int wall)
        {
            Point d = b - a;
            int steps = Math.Max(1, (int)MathF.Ceiling(d.Length / 2));
            for (int s = 0; s <= steps; s++)
            {
                var near = Near(a + d * (s / (float)steps));
                for (int n = 0; n < near.Count; n++)
                {
                    var box = all[near[n]];
                    if (near[n] == wall) continue;
                    if (Meets(box, a, ya, d, yb - ya, girth, ticks) && (run == null || run.Stands(box))) return true;
                }
            }
            return false;
        }

        static bool Meets(in Built b, Point a, float ya, Point d, float rise, float girth, float ticks)
        {
            Point c = a - b.At - b.Shift(ticks);
            float enter = 0, leave = 1;
            if (!Cut(c.X, d.X, b.Half.X + girth, ref enter, ref leave) || !Cut(c.Z, d.Z, b.Half.Z + girth, ref enter, ref leave)) return false;
            if (girth > 0 || b.Rise.Squared == 0)
            {
                // A body keeps clear of a stair as of one level block.
                float roof = b.Top + MathF.Max(MathF.Abs(b.Rise.X), MathF.Abs(b.Rise.Z)) * (b.Kind == BuiltKind.Flight ? 1 : .5f);
                return Cut(ya - (b.Bottom + roof) * .5f, rise, (roof - b.Bottom) * .5f + girth, ref enter, ref leave) && enter < leave;
            }
            // A look or a hand passes over the treads themselves. Under a level
            // roof, whatever lay on the lower steps would be inside the stair.
            var run = b.Treads;
            if (b.Kind == BuiltKind.Flight && !Under(ya - b.Top - b.Rise.Length, rise, ref enter, ref leave)) return false;
            var tilt = new Point(run.Rise.X / run.Half.X, run.Rise.Z / run.Half.Z);
            return Under(ya - b.Top - (c + (b.At - run.At)).Dot(tilt), rise - d.Dot(tilt), ref enter, ref leave) &&
                   Under(b.Bottom - ya, -rise, ref enter, ref leave) && enter < leave;
        }

        // Narrow a stretch of the way to the part on which this is below nothing.
        static bool Under(float from, float along, ref float enter, ref float leave)
        {
            if (MathF.Abs(along) < 1e-6f) return from < 0;
            if (along > 0) leave = MathF.Min(leave, -from / along);
            else enter = MathF.Max(enter, -from / along);
            return enter < leave;
        }

        static bool Cut(float from, float along, float half, ref float enter, ref float leave)
        {
            if (MathF.Abs(along) < 1e-6f) return MathF.Abs(from) < half;
            float a = (-half - from) / along, b = (half - from) / along;
            enter = MathF.Max(enter, MathF.Min(a, b));
            leave = MathF.Min(leave, MathF.Max(a, b));
            return enter < leave;
        }
    }
}
