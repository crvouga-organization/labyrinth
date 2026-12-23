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
            // The next hedge goes on from here at the same depth, but it may be
            // lower. This end is closed and keeps its edge.
            public bool JoinLeft, JoinRight;
            // Another one stands against its back, on the far side of the wall.
            public bool Twin;
            // The back stands in the middle of a wall up to this height.
            public float Buried;
            // Metres the ground and the top differ from the box at x.
            public Func<float, float> Ground, Lift;
            // How uneven it has grown, 0 for the shears of last week.
            public float Wild;
            // Where the bed stands. The face swells by its place in the world, so
            // one hedge runs on into the next.
            public Vector3 From;
            // Shears leave an edge, growth softens it.
            public float Round => .10f + .17f * Wild;
            public Vector3 World(Vector3 p) => Foot + Along * p.X + Up * p.Y + Out * p.Z;
            public Vector3 Turned(Vector3 n) => Along * n.X + Up * n.Y + Out * n.Z;
        }

        static readonly List<float> gridA = new List<float>(), gridB = new List<float>();
        static void Ticks(List<float> to, float a, float b, bool roundA, bool roundB, float round, float step, bool far)
        {
            to.Clear();
            to.Add(a);
            if (far) roundA = roundB = false;
            if (roundA) to.Add(a + round);
            float x = to[to.Count - 1], end = roundB ? b - round : b;
            int n = Math.Max(1, (int)Round((end - x) / step));
            for (int i = 1; i <= n; i++) to.Add(x + (end - x) * i / n);
            if (roundB) to.Add(b);
        }

        // A point on the box, rounded where two seen faces meet and swollen
        // by how the plants have grown. All faces agree along their edges.
        static Vector3 OnHedge(in HedgeBox b, Vector3 q, out Vector3 normal)
        {
            float round = b.Round;
            float Core(float v, float low, float high, bool lowSeen, bool highSeen) =>
                Min(Max(v, lowSeen ? low + round : v), highSeen ? high - round : float.MaxValue);
            var core = new Vector3(Core(q.X, b.Low.X, b.High.X, b.Left, b.Right), Core(q.Y, b.Low.Y, b.High.Y, false, b.Top),
                Core(q.Z, b.Low.Z, b.High.Z, b.Back, b.Front));
            var way = q - core;
            // The inner edge of a joint lies in the wall.
            if (way.LengthSquared() < 1e-8f) { normal = Vector3.UnitZ; return q + Up * b.Ground(q.X); }
            normal = Vector3.Normalize(way);
            var p = core + normal * round;
            float tall = b.High.Y - b.Low.Y, rise = Rules.Clamp((p.Y - b.Low.Y) / tall, 0, 1);
            var at = b.World(p) + b.From;
            // Shears of many hands leave a face that sags and bulges over two or
            // three metres, never back to the stones nor far into the way.
            float sag = Field(at * .45f, 12) - .5f, broad = Field(at * .85f, 10) - .5f, fine = Field(at * 2.3f, 11) - .5f;
            p += normal * (Rules.Clamp(.46f * sag + .24f * broad + .08f * fine, -.12f, .20f) * (.25f + .75f * b.Wild));
            p.Y += b.Ground(p.X) + b.Lift(p.X) * rise * rise;
            // The top sinks in behind its rim. Seen from below it would else be a
            // sliver along the edge, too thin for the shape of any leaf.
            const float rim = .7072f;
            p.Y -= Max(0, normal.Y - rim) * (round + .10f);
            return p;
        }

        // Whether a point stands in the middle of a hedge, where the outer
        // leaves close before anybody could see it.
        static bool Within(in HedgeBox b, Vector3 at)
        {
            var d = at - b.Foot;
            var p = new Vector3(Vector3.Dot(d, b.Along), d.Y, Vector3.Dot(d, b.Out));
            // What the plants and the ground may take away from the box.
            float round = b.Round + .22f, ground = b.Ground(p.X);
            if (p.X < b.Low.X + (b.Left ? round : 0) || p.X > b.High.X - (b.Right ? round : 0) ||
                p.Y < b.Low.Y + ground || p.Y > b.High.Y + ground - .28f - round) return false;
            return p.Z < OnHedge(b, new Vector3(p.X, p.Y - ground, b.High.Z), out _).Z - .08f;
        }

        // The closed face of a hedge. The shader opens it into three depths of
        // leaves, so nothing has to be drawn twice.
        // From afar only its outline and its swells are left.
        public void Hedge(in HedgeBox box, in HedgeLook look, bool far = false)
        {
            int page = Leaves.At(Leaves.Find("clipped")).Slice;
            // A coordinate of the page, whole metres off its place in the world.
            static float Start(float at) => at - Floor(at);
            void Side(int axis, bool high, HedgeBox b, HedgeLook k)
            {
                bool joint = axis == 0 && !(high ? b.Right : b.Left);
                // The two directions that span this face.
                Span<float> low = stackalloc float[] { b.Low.X, b.Low.Y, b.Low.Z }, top = stackalloc float[] { b.High.X, b.High.Y, b.High.Z };
                int s = axis == 0 ? 2 : 0, t = axis == 1 ? 2 : 1;
                bool Seen(int a, bool h) => a == 0 ? h ? b.Right : b.Left : a == 1 ? h && b.Top : h ? b.Front : b.Back;
                // What the shears have been over is flat.
                float step = far ? 2.7f : b.Wild < .5f ? .9f : .72f;
                Ticks(gridA, low[s], top[s], Seen(s, false), Seen(s, true), b.Round, step, far || joint);
                float from = axis == 2 && !high && b.Buried > low[t] ? b.Buried : low[t];
                Ticks(gridB, from, top[t], Seen(t, false), Seen(t, true), b.Round, step, far);
                int first = Corners.Count, wide = gridA.Count;
                Span<float> q = stackalloc float[3];
                var origin = b.Foot + b.From;
                float startU = Start((s == 0 ? Vector3.Dot(origin, b.Along) : Vector3.Dot(origin, b.Out)) + low[s]),
                    startV = Start((t == 1 ? origin.Y : Vector3.Dot(origin, b.Out)) + low[t]);
                q[axis] = high ? top[axis] : low[axis];
                foreach (float v in gridB)
                    foreach (float u in gridA)
                    {
                        q[s] = u; q[t] = v;
                        var at = new Vector3(q[0], q[1], q[2]);
                        var p = OnHedge(b, at, out var n);
                        if (joint) n = high ? Vector3.UnitX : -Vector3.UnitX;
                        // The normal of the swollen face, from two near points.
                        Vector3 du = default, dv = default;
                        q[s] = u + .12f; du = OnHedge(b, new Vector3(q[0], q[1], q[2]), out _);
                        q[s] = u - .12f; du -= OnHedge(b, new Vector3(q[0], q[1], q[2]), out _);
                        q[s] = u; q[t] = v + .12f; dv = OnHedge(b, new Vector3(q[0], q[1], q[2]), out _);
                        q[t] = v - .12f; dv -= OnHedge(b, new Vector3(q[0], q[1], q[2]), out _);
                        var facing = Vector3.Cross(du, dv);
                        if (!joint && facing.LengthSquared() > 1e-9f)
                        {
                            facing = Vector3.Normalize(facing);
                            if (Vector3.Dot(facing, n) < 0) facing = -facing;
                            n = Vector3.Normalize(n * .35f + facing);
                        }
                        float rise = Rules.Clamp((at.Y - b.Low.Y) / (b.High.Y - b.Low.Y), 0, 1);
                        var world = b.World(p);
                        var sprig = k.At(world, rise, n.Y);
                        // Unroll the bend, or leaves would stretch over it. The page
                        // drifts as it goes, so that no two square metres line up.
                        float slipU = .55f * Field((world + b.From) * .55f, 13), slipV = .55f * Field((world + b.From) * .55f, 15);
                        Corner(world, b.Turned(n), page, u - low[s] + startU + slipU, v - low[t] + startV + slipV, sprig);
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
            if (box.Left || box.JoinLeft) Side(0, false, box, look);
            if (box.Right || box.JoinRight) Side(0, true, box, look);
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

        // What grew this year is a little warmer than the face behind it.
        static readonly Vector3 Young = new Vector3(1.10f, 1, .92f);

        // Sprigs that stand out of the closed face. The shears missed them.
        // Large ones belong to the outline and stay, small ones end early.
        internal static void Shoots(Mantle cards, Mantle fine, in HedgeBox box, in HedgeLook look, ref Luck luck)
        {
            var (first, count) = Leaves.Of(LeafKind.Hedge);
            float wide = box.High.X - box.Low.X, tall = box.High.Y - box.Low.Y, deep = box.High.Z - box.Low.Z;
            void Some(float area, int axis, bool high, ref Luck roll, in HedgeBox b, in HedgeLook k)
            {
                int small = (int)(area * 3.8f * k.Growth), large = (int)(area * .75f * k.Growth);
                for (int i = 0; i < small + large; i++)
                {
                    bool big = i >= small;
                    float x = roll.Roll(), y = roll.Roll();
                    var q = new Vector3(axis == 0 ? high ? b.High.X : b.Low.X : b.Low.X + wide * x, axis == 1 ? b.High.Y : b.Low.Y + tall * y,
                        axis == 2 ? high ? b.High.Z : b.Low.Z : b.Low.Z + deep * (axis == 0 ? x : y));
                    var p = OnHedge(b, q, out var n);
                    var facing = b.Turned(n);
                    bool buried = axis == 2 && !high && b.Buried > 0 && q.Y < b.Buried;
                    // Growth looks for light: out of the face, then up.
                    var drift = b.Along * roll.Bell() * .9f + Up * (.35f + .55f * roll.Roll());
                    var along = Vector3.Normalize(facing * roll.Between(.25f, big ? .9f : 1.1f) + drift);
                    var across = Vector3.Cross(along, facing + b.Along * (roll.Bell() * .8f));
                    if (across.LengthSquared() < 1e-4f) continue;
                    across = Vector3.Normalize(across);
                    // Every other one stands on edge to the face. Those are what
                    // somebody sees who looks along it, where the others vanish.
                    if ((i & 1) != 0)
                    {
                        float turn = PI / 2 + roll.Bell() * .6f;
                        across = across * Cos(turn) + Vector3.Cross(along, across) * Sin(turn);
                    }
                    // Shears keep the face short. The top gets the long ones.
                    float rise = Rules.Clamp((q.Y - b.Low.Y) / tall, 0, 1), size = (big ? roll.Between(.75f, 1.15f) : roll.Between(.55f, .95f)) * (axis == 1 ? 1 : .62f);
                    var root = b.World(p) - facing * .05f - along * (.10f * size);
                    var s = k.At(root, rise, n.Y);
                    s.Sky = Min(1, s.Sky * 1.1f + .1f); s.Draw = roll.Roll(); s.Sway = .55f; s.Dye *= Young * roll.Between(.95f, 1.3f);
                    s.Reach = big ? Far : roll.Between(24, 38);
                    int cell = roll.Roll() < k.Bare ? Leaves.Pick(LeafKind.Twig, (uint)i) : first + roll.Pick(count);
                    if (!buried) (big ? cards : fine).Card(cell, root, along, across, Vector3.Normalize(facing + along * .5f), cell >= first + count || cell < first ? size * .5f : size, 0, s);
                }
            }
            if (box.Front) Some(wide * tall, 2, true, ref luck, box, look);
            if (box.Back && !box.Twin) Some(wide * tall * .4f, 2, false, ref luck, box, look);
            if (box.Left) Some(deep * tall, 0, false, ref luck, box, look);
            if (box.Right) Some(deep * tall, 0, true, ref luck, box, look);
            if (box.Top) Some(wide * Max(.4f, deep) * 1.7f, 1, true, ref luck, box, look);

            // The outline is what anybody sees of a hedge from afar. Shoots of
            // this year stand along the rims and break it. On an upright corner
            // they grow outward, for one that grew up would only follow it.
            void Rim(Vector3 from, Vector3 to, Vector3 lean, float gap, ref Luck roll, in HedgeBox b, in HedgeLook k)
            {
                bool corner = to.Y - from.Y > .1f, over = false;
                float run = (to - from).Length();
                if (corner) gap = Min(gap, .34f);
                for (float at = gap * roll.Roll(); at < run; at += gap * roll.Between(.5f, 1.5f))
                {
                    var p = OnHedge(b, from + (to - from) * (at / run), out var n);
                    var facing = b.Turned(n);
                    // Every other one on a corner lies over it and hides the crease. The
                    // rest stand out on edge, broadside to whoever walks past.
                    over = corner && !over;
                    var aside = Vector3.Cross(Up, facing);
                    var along = Vector3.Normalize(
                        over ? Up * roll.Between(.5f, 1) + aside * (roll.Bell() * .9f) + facing * .2f
                        : corner ? facing * roll.Between(.5f, 1) + Up * roll.Between(.1f, .8f) + aside * (roll.Bell() * .4f)
                        : Up * roll.Between(.35f, 1) + b.Turned(lean) * roll.Between(.05f, .8f) + b.Along * (roll.Bell() * .7f));
                    var across = over ? Vector3.Cross(along, facing) : corner ? Vector3.Cross(along, aside + Up * (roll.Bell() * .6f))
                        : Vector3.Cross(along, facing + b.Out * .3f + b.Along * (roll.Bell() * .6f));
                    if (across.LengthSquared() < 1e-4f) continue;
                    float rise = Rules.Clamp((p.Y - b.Low.Y) / tall, 0, 1), size = roll.Between(.75f, 1.3f) * (.75f + .3f * b.Wild);
                    var root = b.World(p) - along * (.22f * size);
                    var s = k.At(root, rise, 1);
                    s.Draw = roll.Roll(); s.Sway = .6f; s.Dye *= Young * roll.Between(1, 1.3f); s.Reach = Far;
                    bool bare = roll.Roll() < k.Bare;
                    cards.Card(bare ? Leaves.Pick(LeafKind.Twig, (uint)(at * 97)) : first + roll.Pick(count), root, along, Vector3.Normalize(across),
                        Vector3.Normalize(facing + Up * .5f), bare ? size * .5f : size, 0, s);
                }
            }
            Vector3 lo = box.Low, hi = box.High;
            float every = .42f / Max(.3f, look.Growth) * (1.6f - .6f * box.Wild);
            if (box.Top && box.Front) Rim(new Vector3(lo.X, hi.Y, hi.Z), hi, Vector3.UnitZ, every, ref luck, box, look);
            if (box.Top && box.Back && !box.Twin) Rim(new Vector3(lo.X, hi.Y, lo.Z), new Vector3(hi.X, hi.Y, lo.Z), -Vector3.UnitZ, every, ref luck, box, look);
            float foot = lo.Y + .5f;
            for (int k = 0; k < (box.Back && !box.Twin && box.Buried <= 0 ? 2 : 1); k++)
            {
                float z = k == 0 ? hi.Z : lo.Z;
                if (box.Left) Rim(new Vector3(lo.X, foot, z), new Vector3(lo.X, hi.Y, z), -Vector3.UnitX, every, ref luck, box, look);
                if (box.Right) Rim(new Vector3(hi.X, foot, z), new Vector3(hi.X, hi.Y, z), Vector3.UnitX, every, ref luck, box, look);
            }
        }

        // What a hedge has shed lies along its foot, black and rotten under the
        // plants, dry where it has blown out from there.
        internal static void Shed(Mantle fine, in HedgeBox box, in HedgeLook look, ref Luck luck)
        {
            var (first, count) = Leaves.Of(LeafKind.Litter);
            // Needles come from other trees.
            count--;
            for (float x = box.Low.X + .2f; x < box.High.X - .1f; x += .62f)
                for (int k = 0; k < 2; k++)
                {
                    bool dry = k == 1;
                    if (dry && luck.Roll() < .35f) continue;
                    float at = Rules.Clamp(x + luck.Bell() * .3f, box.Low.X, box.High.X), turn = luck.Roll() * 2 * PI, size = dry ? luck.Between(.7f, 1.05f) : luck.Between(1.1f, 1.4f);
                    var along = box.Along * Sin(turn) + box.Out * Cos(turn);
                    var across = box.Along * Cos(turn) - box.Out * Sin(turn);
                    var middle = box.World(new Vector3(at, box.Ground(at) + (dry ? .035f : .02f), box.High.Z + (dry ? luck.Between(.05f, .35f) : .06f)));
                    var s = new Sprig(dry ? new Vector3(.52f, .60f, .58f) * luck.Between(.7f, 1.15f) : new Vector3(.30f, .34f, .33f), dry ? .55f : .34f, luck.Roll()) { Reach = luck.Between(24, 38) };
                    int cell = first + luck.Pick(count);
                    fine.Card(cell, middle - along * (Leaves.At(cell).Height * size * .5f), along, across, Up, size, 0, s);
                }
        }
    }

    // How the plants of one hedge are faring.
    internal struct HedgeLook
    {
        public Vector3 Sound, Sick;    // dyes over the scanned leaf
        // The same for a clipped hedge. Yew and box are deeper and colder than
        // whatever stands in the beds, and stay green when they ail.
        public Vector3 Box, Old;
        public float Share;            // of the sick ones
        public float Growth, Lost, Bare;
        // Where the bed stands, so that age runs on from one hedge to the next.
        public Vector3 From;

        public Sprig At(Vector3 p, float rise, float up)
        {
            p += From;
            float broad = Mantle.Field(p * .15f, 7), middle = Mantle.Field(p * .5f, 8), small = Mantle.Field(p * 1.7f, 9);
            // Drought and age come over metres, and never over all of a plant.
            float sick = Rules.Clamp((broad * .6f + middle * .3f + small * .1f - (1 - Share)) * 1.8f + .5f, 0, 1) * Math.Sign(Share);
            sick *= sick * (3 - 2 * sick);
            var dye = Vector3.Lerp(Box, Old, sick) * (.98f + .28f * small);
            // Light falls in from above. The foot of a hedge stands in dusk.
            float sky = Rules.Clamp(.44f + .36f * rise + .30f * Max(0, up), 0, 1);
            return new Sprig(dye, sky, small) { Lost = Lost * (.5f + .5f * sick) };
        }

        // Nothing flowers in the snow. Dry stalks stand there instead, and the
        // scan of those is straw already.
        public bool Winter;
        public static readonly Vector3 Straw = new Vector3(1.25f, 1, 1.25f);
        public LeafKind InBed(LeafKind kind) => Winter && kind == LeafKind.Flower ? LeafKind.Grass : kind;

        public static HedgeLook Of(Theme theme)
        {
            var look = Leaf(theme);
            // The sun and the light through the leaves make them warm again.
            (look.Box, look.Old) = theme switch
            {
                Theme.Frozen or Theme.Ashen => (look.Sound, look.Sick),
                Theme.Plague => (new Vector3(.82f, .98f, 1.08f), new Vector3(1.12f, 1.10f, .98f)),
                Theme.Haunted => (new Vector3(.75f, .92f, 1.30f), new Vector3(1.10f, 1.06f, 1.40f)),
                Theme.Overgrown => (new Vector3(.73f, 1.04f, 1.10f), new Vector3(.95f, 1.15f, 1.05f)),
                Theme.Flooded => (new Vector3(.70f, .95f, 1.18f), new Vector3(1.0f, 1.06f, 1.0f)),
                Theme.Pirates => (new Vector3(.82f, 1.0f, 1.15f), new Vector3(1.08f, 1.12f, 1.06f)),
                _ => (new Vector3(.75f, 1.0f, 1.19f), new Vector3(.98f, 1.10f, 1.05f))
            };
            return look;
        }
        static HedgeLook Leaf(Theme theme) => theme switch
        {
            Theme.Plague => new HedgeLook { Sound = new Vector3(1.10f, 1.06f, .80f), Sick = new Vector3(2.0f, 1.45f, .82f), Share = .48f, Growth = .85f, Lost = .35f, Bare = .10f },
            Theme.Haunted => new HedgeLook { Sound = new Vector3(.92f, .98f, 1.25f), Sick = new Vector3(1.35f, 1.15f, 1.5f), Share = .3f, Growth = .8f, Lost = .3f, Bare = .18f },
            Theme.Overgrown => new HedgeLook { Sound = new Vector3(.95f, 1.12f, .80f), Sick = new Vector3(1.22f, 1.24f, .82f), Share = .3f, Growth = 1.3f },
            Theme.Frozen => new HedgeLook { Sound = new Vector3(.95f, .85f, .85f), Sick = new Vector3(1.9f, 1.05f, .8f), Share = .3f, Growth = .7f, Lost = .3f, Bare = .15f, Winter = true },
            Theme.Ashen => new HedgeLook { Sound = new Vector3(1.6f, .95f, .8f), Sick = new Vector3(2.2f, 1.05f, .85f), Share = .6f, Growth = .8f, Lost = .8f, Bare = .55f },
            Theme.Flooded => new HedgeLook { Sound = new Vector3(.86f, 1f, .92f), Sick = new Vector3(1.25f, 1.12f, .8f), Share = .25f, Growth = 1f },
            Theme.Pirates => new HedgeLook { Sound = new Vector3(1.12f, 1.08f, .85f), Sick = new Vector3(1.35f, 1.2f, .85f), Share = .3f, Growth = .9f },
            _ => new HedgeLook { Sound = new Vector3(1.0f, 1.08f, .88f), Sick = new Vector3(1.22f, 1.2f, .86f), Share = .2f, Growth = .75f }
        };
    }
}
