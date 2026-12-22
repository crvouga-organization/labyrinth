using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    internal sealed partial class Mantle
    {
        // The space a hedge fills. Local axes: x along it, y up from its foot,
        // z towards whoever looks at it.
        internal struct HedgeBox
        {
            public Vector3 Foot, Along, Out;
            public Vector3 Low, High;
            // Which of the sides -x +x +y -z +z anybody can see.
            public bool Left, Right, Top, Back, Front;
            // Metres the ground and the top differ from the box at x.
            public Func<float, float> Ground, Lift;
            // How uneven it has grown, 0 for the shears of last week.
            public float Wild;
            public uint Seed;
            public Vector3 World(Vector3 p) => Foot + Along * p.X + Up * p.Y + Out * p.Z;
            public Vector3 Turned(Vector3 n) => Along * n.X + Up * n.Y + Out * n.Z;
        }

        static readonly List<float> gridA = new List<float>(), gridB = new List<float>();
        static void Ticks(List<float> to, float a, float b, bool roundA, bool roundB, float round, float step)
        {
            to.Clear();
            to.Add(a);
            if (roundA) { to.Add(a + round * .4f); to.Add(a + round); }
            float x = to[to.Count - 1], end = roundB ? b - round : b;
            int n = Math.Max(1, (int)Round((end - x) / step));
            for (int i = 1; i <= n; i++) to.Add(x + (end - x) * i / n);
            if (roundB) { to.Add(b - round * .4f); to.Add(b); }
        }

        const float Rounding = .16f;

        // A point on the box, rounded where two seen faces meet and swollen
        // by how the plants have grown. All faces agree along their edges.
        static Vector3 OnHedge(in HedgeBox b, Vector3 q, out Vector3 normal)
        {
            float Core(float v, float low, float high, bool lowSeen, bool highSeen) =>
                Min(Max(v, lowSeen ? low + Rounding : v), highSeen ? high - Rounding : float.MaxValue);
            var core = new Vector3(Core(q.X, b.Low.X, b.High.X, b.Left, b.Right), Core(q.Y, b.Low.Y, b.High.Y, false, b.Top),
                Core(q.Z, b.Low.Z, b.High.Z, b.Back, b.Front));
            var way = q - core;
            normal = way.LengthSquared() > 1e-8f ? Vector3.Normalize(way) : Vector3.UnitZ;
            var p = core + normal * Rounding;
            float tall = b.High.Y - b.Low.Y, rise = Rules.Clamp((p.Y - b.Low.Y) / tall, 0, 1);
            var at = b.World(p);
            float broad = Field(at * .85f, b.Seed) - .5f, fine = Field(at * 2.3f, b.Seed + 1) - .5f;
            p += normal * ((.17f * broad + .09f * fine) * b.Wild);
            p.Y += b.Ground(p.X) + b.Lift(p.X) * rise * rise;
            return p;
        }

        // The closed face of a hedge. The shader opens it into three depths of
        // leaves, so nothing has to be drawn twice.
        public void Hedge(in HedgeBox box, in HedgeLook look)
        {
            int page = Leaves.At(Leaves.Find("clipped")).Slice;
            float shift = Rules.Unit(box.Seed, 3);
            void Side(int axis, bool high, HedgeBox b, HedgeLook k)
            {
                // The two directions that span this face.
                Span<float> low = stackalloc float[] { b.Low.X, b.Low.Y, b.Low.Z }, top = stackalloc float[] { b.High.X, b.High.Y, b.High.Z };
                int s = axis == 0 ? 2 : 0, t = axis == 1 ? 2 : 1;
                bool Seen(int a, bool h) => a == 0 ? h ? b.Right : b.Left : a == 1 ? h && b.Top : h ? b.Front : b.Back;
                Ticks(gridA, low[s], top[s], Seen(s, false), Seen(s, true), Rounding, .46f);
                Ticks(gridB, low[t], top[t], Seen(t, false), Seen(t, true), Rounding, .46f);
                int first = Corners.Count, wide = gridA.Count;
                Span<float> q = stackalloc float[3];
                q[axis] = high ? top[axis] : low[axis];
                foreach (float v in gridB)
                    foreach (float u in gridA)
                    {
                        q[s] = u; q[t] = v;
                        var at = new Vector3(q[0], q[1], q[2]);
                        var p = OnHedge(b, at, out var n);
                        // The normal of the swollen face, from two near points.
                        Vector3 du = default, dv = default;
                        q[s] = u + .12f; du = OnHedge(b, new Vector3(q[0], q[1], q[2]), out _);
                        q[s] = u - .12f; du -= OnHedge(b, new Vector3(q[0], q[1], q[2]), out _);
                        q[s] = u; q[t] = v + .12f; dv = OnHedge(b, new Vector3(q[0], q[1], q[2]), out _);
                        q[t] = v - .12f; dv -= OnHedge(b, new Vector3(q[0], q[1], q[2]), out _);
                        var facing = Vector3.Cross(du, dv);
                        if (facing.LengthSquared() > 1e-9f)
                        {
                            facing = Vector3.Normalize(facing);
                            if (Vector3.Dot(facing, n) < 0) facing = -facing;
                            n = Vector3.Normalize(n * .35f + facing);
                        }
                        float rise = Rules.Clamp((at.Y - b.Low.Y) / (b.High.Y - b.Low.Y), 0, 1);
                        var world = b.World(p);
                        var sprig = k.At(world, rise, n.Y, b.Seed);
                        // Unroll the bend, or leaves would stretch over it.
                        Corner(world, b.Turned(n), page, (u - low[s]) + shift, (v - low[t]) + shift, sprig);
                    }
                for (int j = 0; j + 1 < gridB.Count; j++)
                    for (int i = 0; i + 1 < wide; i++)
                    {
                        int a = first + j * wide + i, c = a + wide;
                        Quad(a, a + 1, c + 1, c, b.Turned(axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ) * (high ? 1 : -1));
                    }
            }
            if (box.Front) Side(2, true, box, look);
            if (box.Back) Side(2, false, box, look);
            if (box.Left) Side(0, false, box, look);
            if (box.Right) Side(0, true, box, look);
            if (box.Top) Side(1, true, box, look);
        }

        void Quad(int a, int b, int c, int d, Vector3 toward)
        {
            Vector3 A = Corners[a].Position, B = Corners[b].Position, C = Corners[c].Position;
            // Unity winds the seen side clockwise, which in its left-handed
            // space is this cross product.
            if (Vector3.Dot(Vector3.Cross(B - A, C - A), toward) >= 0) { Face(a, b, c); Face(a, c, d); }
            else { Face(a, c, b); Face(a, d, c); }
        }

        // Sprigs that stand out of the closed face. The shears missed them.
        // Large ones belong to the outline and stay, small ones end early.
        internal static void Shoots(Mantle cards, Mantle fine, in HedgeBox box, in HedgeLook look, ref Luck luck)
        {
            var (first, count) = Leaves.Of(LeafKind.Hedge);
            float wide = box.High.X - box.Low.X, tall = box.High.Y - box.Low.Y, deep = box.High.Z - box.Low.Z;
            void Some(float area, int axis, bool high, ref Luck roll, in HedgeBox b, in HedgeLook k)
            {
                int small = (int)(area * 5.2f * k.Growth), large = (int)(area * 1.1f * k.Growth);
                for (int i = 0; i < small + large; i++)
                {
                    bool big = i >= small;
                    float x = roll.Roll(), y = roll.Roll();
                    var q = new Vector3(axis == 0 ? high ? b.High.X : b.Low.X : b.Low.X + wide * x, axis == 1 ? b.High.Y : b.Low.Y + tall * y,
                        axis == 2 ? high ? b.High.Z : b.Low.Z : b.Low.Z + deep * (axis == 0 ? x : y));
                    var p = OnHedge(b, q, out var n);
                    var facing = b.Turned(n);
                    // Growth looks for light: out of the face, then up.
                    var drift = b.Along * roll.Bell() * .9f + Up * (.35f + .55f * roll.Roll());
                    var along = Vector3.Normalize(facing * roll.Between(.12f, big ? .55f : .95f) + drift);
                    var across = Vector3.Cross(along, facing + b.Along * (roll.Bell() * .8f));
                    if (across.LengthSquared() < 1e-4f) continue;
                    across = Vector3.Normalize(across);
                    float rise = Rules.Clamp((q.Y - b.Low.Y) / tall, 0, 1), size = big ? roll.Between(.75f, 1.15f) : roll.Between(.45f, .85f);
                    var root = b.World(p) - facing * .05f - along * (.10f * size);
                    var s = k.At(root, rise, n.Y, b.Seed);
                    s.Sky = Min(1, s.Sky * 1.1f + .1f); s.Draw = roll.Roll(); s.Sway = .55f; s.Dye *= roll.Between(.95f, 1.3f);
                    s.Reach = big ? Far : roll.Between(24, 38);
                    int cell = roll.Roll() < k.Bare ? Leaves.Pick(LeafKind.Twig, (uint)i) : first + roll.Pick(count);
                    (big ? cards : fine).Card(cell, root, along, across, Vector3.Normalize(facing + along * .5f), cell >= first + count || cell < first ? size * .5f : size, 0, s);
                }
            }
            if (box.Front) Some(wide * tall, 2, true, ref luck, box, look);
            if (box.Back) Some(wide * tall * .4f, 2, false, ref luck, box, look);
            if (box.Left) Some(deep * tall, 0, false, ref luck, box, look);
            if (box.Right) Some(deep * tall, 0, true, ref luck, box, look);
            if (box.Top) Some(wide * Max(.4f, deep) * 1.7f, 1, true, ref luck, box, look);
        }
    }

    // How the plants of one hedge are faring.
    internal struct HedgeLook
    {
        public Vector3 Sound, Sick;    // dyes over the scanned leaf
        public float Share;            // of the sick ones
        public float Growth, Lost, Bare;

        public Sprig At(Vector3 p, float rise, float up, uint seed)
        {
            float broad = Mantle.Field(p * .42f, seed + 7), small = Mantle.Field(p * 1.7f, seed + 9);
            float sick = Rules.Clamp((broad * .7f + small * .3f - (1 - Share)) * 4 + .5f, 0, 1) * Math.Sign(Share);
            var dye = Vector3.Lerp(Sound, Sick, sick) * (.86f + .28f * small);
            // Light falls in from above. The foot of a hedge stands in dusk.
            float sky = Rules.Clamp(.34f + .42f * rise + .30f * Max(0, up), 0, 1);
            return new Sprig(dye, sky, small) { Lost = Lost * (.5f + .5f * sick) };
        }

        public static HedgeLook Of(Theme theme) => theme switch
        {
            Theme.Plague => new HedgeLook { Sound = new Vector3(1.10f, 1.06f, .80f), Sick = new Vector3(2.35f, 1.50f, .85f), Share = .48f, Growth = .85f, Lost = .35f, Bare = .10f },
            Theme.Haunted => new HedgeLook { Sound = new Vector3(.92f, .98f, 1.25f), Sick = new Vector3(1.35f, 1.15f, 1.5f), Share = .3f, Growth = .8f, Lost = .3f, Bare = .18f },
            Theme.Overgrown => new HedgeLook { Sound = new Vector3(.95f, 1.12f, .80f), Sick = new Vector3(1.5f, 1.35f, .8f), Share = .3f, Growth = 1.5f },
            Theme.Frozen => new HedgeLook { Sound = new Vector3(.95f, .85f, .85f), Sick = new Vector3(1.9f, 1.05f, .8f), Share = .3f, Growth = .7f, Lost = .3f, Bare = .15f },
            Theme.Ashen => new HedgeLook { Sound = new Vector3(1.6f, .95f, .8f), Sick = new Vector3(2.2f, 1.05f, .85f), Share = .6f, Growth = .8f, Lost = .8f, Bare = .55f },
            Theme.Flooded => new HedgeLook { Sound = new Vector3(.86f, 1f, .92f), Sick = new Vector3(1.5f, 1.2f, .75f), Share = .25f, Growth = 1f },
            Theme.Pirates => new HedgeLook { Sound = new Vector3(1.12f, 1.08f, .85f), Sick = new Vector3(1.7f, 1.3f, .85f), Share = .3f, Growth = .9f },
            _ => new HedgeLook { Sound = new Vector3(1.0f, 1.08f, .88f), Sick = new Vector3(1.45f, 1.3f, .82f), Share = .22f, Growth = .75f }
        };
    }
}
