using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    // A stream of draws that is the same on every machine.
    internal struct TreeDice
    {
        readonly ulong seed;
        ulong n;
        public TreeDice(ulong seed) { this.seed = seed; n = 0; }
        public float Next() => Rules.Unit(seed, ++n);
        public float Span(float low, float high) => low + (high - low) * Next();
        public float Even() => 2 * Next() - 1;
        public V Ball()
        {
            V v;
            do v = new V(Even(), Even(), Even()); while (v.LengthSquared() > 1);
            return v;
        }
    }

    // How one build of tree grows. Metres, for a tree of the given height.
    internal sealed class TreeHabit
    {
        public Timber Kind;
        public float Height, Bole, Spread;     // bole and crown radius
        public float Bare;                     // share of the height without a crown
        public float Low, High;                // how the crown closes at its foot and its top
        public float Lobes, Bend, Lean;
        public int Points, Leaders = 1;
        public float Step = .3f, Reach = 2.6f, Kill = .62f, Up = .12f, Along = .45f, Leader = .75f;
        public float Card = .66f;              // metres across one spray
        public int Cards = 3;                  // sprays at the end of a twig
        public float Side = .8f;               // and on each piece of it before the end
        public float Lift = .7f;               // how much sprays turn to the sky
        public float Flare = .8f;
        public int Skin, Leaf;                 // slices of the scans and of the leaves
        public int Clouds;                     // foliage in flat pads instead of one crown
        public bool Whorls;                    // boughs in tiers up a straight leader
        public int Fronds;                     // one crown of long leaves and no branches
        public float Broken;                   // share of the height a dead tree has lost
    }

    // Nodes of wood, every one after its parent.
    internal sealed class TreeWood
    {
        public readonly List<V> At = new List<V>();
        public readonly List<int> Parent = new List<int>();
        public readonly List<bool> Live = new List<bool>();  // may still branch
        public float[] Radius;
        public int[] Heir;       // the child that continues the limb
        public int[] Shoots;     // children
        public readonly TreeHabit Habit;
        public TreeWood(TreeHabit habit) => Habit = habit;

        public int Add(V p, int parent, bool live = true)
        {
            At.Add(p); Parent.Add(parent); Live.Add(live);
            return At.Count - 1;
        }

        // Leaves pull the wood towards them until each has a twig. After
        // Runions, Lane and Prusinkiewicz 2007, "Modeling Trees with a Space
        // Colonization Algorithm".
        public IEnumerable<bool> Grow(ulong seed)
        {
            var dice = new TreeDice(seed);
            var wood = this;
            var h = Habit;
            float foot = h.Bare * h.Height, tall = h.Height - foot;

            // A crown is lopsided and has bites out of it.
            const int waves = 7;
            var swell = new float[waves * 4];
            for (int i = 0; i < waves; i++)
            {
                swell[4 * i] = (i + 1) * .5f + (i & 1) * .5f;
                swell[4 * i + 1] = dice.Next() * 6.2832f;
                swell[4 * i + 2] = dice.Even() * 7;
                swell[4 * i + 3] = dice.Span(.4f, 1) / MathF.Sqrt(i + 1.5f);
            }
            float peak = h.Low / (h.Low + h.High), most = MathF.Pow(peak, h.Low) * MathF.Pow(1 - peak, h.High);
            V lean = new V(dice.Even(), 0, dice.Even()) * h.Lean;
            float bendA = dice.Next() * 6.2832f, bendB = dice.Next() * 6.2832f, turn = dice.Next() * 6.2832f;
            V Stem(float y)
            {
                float t = y / h.Height, sway = h.Bend * h.Height * t * (1.15f - .5f * t);
                float a = MathF.Sin(t * 5.1f + bendA) - MathF.Sin(bendA), b = MathF.Sin(t * 8.3f + bendB) - MathF.Sin(bendB);
                return new V(sway * (MathF.Cos(turn) * a + .5f * MathF.Sin(turn) * b), y, sway * (MathF.Sin(turn) * a - .5f * MathF.Cos(turn) * b)) + lean * (h.Height * t * t);
            }
            var pull = new List<V>(h.Points);
            var bites = new (V At, float R)[6];
            for (int i = 0; i < bites.Length; i++)
            {
                float t = dice.Span(.1f, .8f), a = dice.Next() * 6.2832f;
                bites[i] = (Stem(foot + tall * t) + new V(MathF.Cos(a), 0, MathF.Sin(a)) * (h.Spread * dice.Span(.55f, 1)), h.Spread * dice.Span(.18f, .36f));
            }
            var clouds = new (V At, V Half)[Math.Max(1, h.Clouds)];
            for (int i = 0; i < h.Clouds; i++)
            {
                // Pads of needles, wider and lower down where light is left.
                float t = (i + .5f) / h.Clouds, a = i * 2.4f + dice.Even() * .7f;
                float round = MathF.Pow(1 - t * .92f, .6f), out_ = h.Spread * round * dice.Span(.42f, .78f) * (i + 1 < h.Clouds ? 1 : .15f);
                float size = h.Spread * dice.Span(.38f, .56f) * (.65f + .5f * round);
                clouds[i] = (Stem(foot + tall * (.12f + .84f * t)) + new V(MathF.Cos(a), 0, MathF.Sin(a)) * out_, new V(size, size * dice.Span(.34f, .5f), size));
            }
            for (int guard = 0; pull.Count < h.Points && guard < h.Points * 30; guard++)
            {
                V p;
                if (h.Clouds > 0)
                {
                    var c = clouds[(int)(dice.Next() * h.Clouds) % h.Clouds];
                    p = c.At + dice.Ball() * c.Half;
                }
                else
                {
                    float t = dice.Next(), r = MathF.Pow(t, h.Low) * MathF.Pow(1 - t, h.High) / most;
                    if (dice.Next() > r * r) continue;
                    float a = dice.Next() * 6.2832f, wave = 0;
                    for (int i = 0; i < waves; i++) wave += swell[4 * i + 3] * MathF.Sin(MathF.Ceiling(swell[4 * i]) * a + swell[4 * i + 1] + swell[4 * i + 2] * t);
                    r *= h.Spread * MathF.Max(.35f, 1 - h.Lobes * .5f + h.Lobes * .62f * wave) * MathF.Pow(dice.Next(), .30f);
                    p = Stem(foot + tall * t) + new V(MathF.Cos(a) * r, 0, MathF.Sin(a) * r);
                    bool bitten = false;
                    foreach (var b in bites) bitten |= (p - b.At).LengthSquared() < b.R * b.R;
                    if (bitten) continue;
                }
                pull.Add(p);
            }

            if (h.Fronds > 0)
            {
                int tip = wood.Add(Stem(0), -1, false);
                for (float y = h.Step; y < foot; y += h.Step) tip = wood.Add(Stem(y), tip, false);
                wood.Post(.8f);
                yield break;
            }
            if (h.Whorls) { wood.Tiers(dice, Stem, foot); yield break; }

            // The bole, then as much of a leader as the species keeps.
            int top = wood.Add(Stem(0), -1, false);
            float up = foot + tall * h.Leader, fork = h.Leaders > 1 ? foot * .8f : up;
            for (float y = h.Step; y < fork; y += h.Step) top = wood.Add(Stem(y), top, y > foot * .86f);
            for (int k = 0; k < h.Leaders && h.Leaders > 1; k++)
            {
                float a = turn + k * 6.2832f / h.Leaders + dice.Even() * .4f, slope = dice.Span(.34f, .62f);
                int n = top;
                V way = V.Normalize(new V(MathF.Cos(a) * slope, 1, MathF.Sin(a) * slope));
                for (float s = 0; s < tall * dice.Span(.34f, .5f); s += h.Step)
                {
                    way = V.Normalize(way + dice.Ball() * .16f + V.UnitY * .03f);
                    n = wood.Add(wood.At[n] + way * h.Step, n);
                }
            }

            int count = pull.Count;
            var near = new int[count];
            var gap = new float[count];
            Array.Fill(gap, float.MaxValue);
            int seen = 0;
            void Meet()
            {
                for (; seen < wood.At.Count; seen++)
                {
                    if (!wood.Live[seen]) continue;
                    V at = wood.At[seen];
                    for (int i = 0; i < count; i++)
                    {
                        if (gap[i] < 0) continue;
                        float d = (pull[i] - at).LengthSquared();
                        if (d < gap[i]) { gap[i] = d; near[i] = seen; }
                    }
                }
                for (int i = 0; i < count; i++) if (gap[i] >= 0 && gap[i] < h.Kill * h.Kill) gap[i] = -1;
            }
            yield return false;
            Meet();
            yield return false;
            var drawn = new Dictionary<int, V>();
            var order = new List<int>();
            for (int round = 0; round < 110 && wood.At.Count < 6000; round++)
            {
                drawn.Clear(); order.Clear();
                float reach = round < 6 ? h.Spread * 1.3f : h.Reach;
                for (int i = 0; i < count; i++)
                {
                    if (gap[i] < 0 || gap[i] > reach * reach) continue;
                    V d = (pull[i] - wood.At[near[i]]) / MathF.Sqrt(gap[i]);
                    if (!drawn.TryGetValue(near[i], out V sum)) order.Add(near[i]);
                    drawn[near[i]] = sum + d;
                }
                if (order.Count == 0) break;
                int before = wood.At.Count;
                foreach (int n in order)
                {
                    V sum = drawn[n];
                    int parent = wood.Parent[n];
                    V along = parent < 0 ? V.UnitY : V.Normalize(wood.At[n] - wood.At[parent]);
                    V way = V.Normalize(sum + dice.Ball() * .001f);
                    way = V.Normalize(way + along * h.Along + V.UnitY * h.Up + dice.Ball() * .30f);
                    V p = wood.At[n] + way * h.Step;
                    // Two leaves on opposite sides can hold a twig still.
                    bool twin = false;
                    for (int j = before - 1; j > n && j > before - 400 && !twin; j--) twin = wood.Parent[j] == n && (wood.At[j] - p).LengthSquared() < h.Step * h.Step * .1f;
                    if (!twin) wood.Add(p, n);
                }
                if (wood.At.Count == before) break;
                Meet();
                yield return false;
            }
            wood.Thicken();
        }

        // A straight leader with boughs in rings, long below and short above.
        // Each bough sags under its own needles and lifts again at the tip.
        void Tiers(TreeDice dice, Func<float, V> stem, float foot)
        {
            var h = Habit;
            int top = Add(stem(0), -1, false);
            float tall = h.Height - foot, next = foot, turn = dice.Next() * 6.28f;
            var starts = new List<(int, float)>();
            for (float y = h.Step; y < h.Height; y += h.Step)
            {
                top = Add(stem(y), top, false);
                if (y < next || y > h.Height - .4f) continue;
                starts.Add((top, y));
                next = y + MathF.Max(h.Height * .022f, tall * .034f) * dice.Span(.8f, 1.2f);
            }
            foreach (var (from, y) in starts)
            {
                float t = (y - foot) / tall, reach = h.Spread * MathF.Pow(1 - t, .82f) * (t < .12f ? .72f + 2.3f * t : 1);
                int ring = t < .85f ? 4 + (int)(dice.Next() * 2.4f) : 3;
                turn += 2.4f;
                for (int k = 0; k < ring; k++)
                {
                    if (dice.Next() < .09f) continue;
                    float a = turn + (k + .3f * dice.Even()) * 6.2832f / ring, run = reach * dice.Span(.7f, 1.1f), step = MathF.Max(.16f, run / 9);
                    float rise = .10f + .8f * t * t - .26f * (1 - t);
                    int n = from;
                    for (float s = step; s <= run; s += step)
                    {
                        float q = s / run;
                        V p = At[from] + new V(MathF.Cos(a) * s, run * (rise * q - .30f * q * (1 - q) + .16f * q * q * q), MathF.Sin(a) * s) + dice.Ball() * .02f;
                        n = Add(p, n);
                    }
                }
            }
            Thicken();
        }

        // A single stem of even girth.
        void Post(float top)
        {
            int n = At.Count;
            Radius = new float[n]; Heir = new int[n]; Shoots = new int[n];
            for (int i = 0; i < n; i++)
            {
                Heir[i] = i + 1 < n ? i + 1 : -1; Shoots[i] = i + 1 < n ? 1 : 0;
                Radius[i] = Habit.Bole * (1 + (top - 1) * MathF.Min(1, i / (n * .6f)));
            }
        }

        // Every limb carries what its twigs carry.
        public void Thicken()
        {
            int n = At.Count;
            Radius = new float[n]; Heir = new int[n]; Shoots = new int[n];
            Array.Fill(Heir, -1);
            const float twig = .007f, power = 2.25f;
            var load = new float[n];
            float tip = MathF.Pow(twig, power);
            for (int i = n - 1; i >= 0; i--)
            {
                if (load[i] == 0) load[i] = tip;
                load[i] += tip * .12f;
                Radius[i] = MathF.Pow(load[i], 1 / power);
                int p = Parent[i];
                if (p < 0) continue;
                load[p] += load[i];
                Shoots[p]++;
                if (Heir[p] < 0 || Radius[Heir[p]] <= Radius[i]) Heir[p] = i;
            }
            float girth = (Habit.Bole - twig) / MathF.Max(1e-4f, Radius[0] - twig);
            for (int i = 0; i < n; i++) Radius[i] = twig + (Radius[i] - twig) * girth;
            // A stem never thickens upward, and straight steps bend a little.
            for (int pass = 0; pass < 2; pass++)
                for (int i = 1; i < n; i++)
                    if (Heir[i] >= 0 && Live[i]) At[i] = At[i] * .5f + (At[Parent[i]] + At[Heir[i]]) * .25f;
        }
    }
}
