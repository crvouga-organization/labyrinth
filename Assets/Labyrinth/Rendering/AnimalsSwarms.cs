using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Shoals in the shallows, butterflies over the flowers, moths and bats at
    // the lamps. All of them follow from the clock; a shoal alone remembers
    // for a moment that somebody waded into it.
    internal sealed class Swarms
    {
        const int Fish = 15, Cells = 16;
        const float Cell = 2.6f;

        struct Lamp { public Vector3 At; public float Reach, High; public bool Bat; }

        readonly AnimalPlaces places;
        readonly IIsland island;
        readonly Waters waters;
        readonly ulong seed;
        readonly float plenty;
        readonly float[] fright;
        readonly Vector2[] away;
        readonly Lamp[] lamps;
        // What grows in the cells around the eye, read as it moves on.
        readonly int[] cellX = new int[Cells * Cells], cellZ = new int[Cells * Cells];
        readonly Vector3[] flower = new Vector3[Cells * Cells * 3];
        readonly bool[] blooms = new bool[Cells * Cells];
        ulong tick = ulong.MaxValue;

        public Swarms(AnimalPlaces places, IReadOnlyList<Vector3> lights, ulong seed)
        {
            this.places = places; this.seed = seed; island = places.Island; waters = Waters.For(island);
            plenty = places.Fate.Snow > .5f ? 0 : places.Plenty * (1 - .5f * places.Fate.Rain);
            fright = new float[places.Shoals.Count]; away = new Vector2[places.Shoals.Count];
            Array.Fill(cellX, int.MinValue);
            var hung = new List<Lamp>();
            if (lights != null && plenty > 0)
                foreach (var at in lights)
                {
                    if (hung.Count == 64) break;
                    float ground = island.Sample(new Point(at.X, at.Z)).Y;
                    bool taken = at.Y < ground + .9f || at.Y > ground + 7;
                    foreach (var other in hung) taken |= Vector3.DistanceSquared(other.At, at) < 9;
                    if (taken) continue;
                    var lamp = new Lamp { At = at };
                    ulong own = Rules.Stream(seed, (ulong)hung.Count + 7000);
                    if (Rules.Unit(own, 1) < .5f * places.Plenty) Room(ref lamp, own);
                    hung.Add(lamp);
                }
            lamps = hung.ToArray();
        }

        // Room for a bat to go round without meeting a wall: higher until there is.
        void Room(ref Lamp lamp, ulong own)
        {
            lamp.Reach = 4.5f + 3 * Rules.Unit(own, 2);
            var about = new List<Stem>();
            foreach (var tree in island.Trees) if ((tree.At - new Point(lamp.At.X, lamp.At.Z)).Squared < 100) about.Add(tree);
            for (lamp.High = 1.4f; lamp.High < 9; lamp.High += .8f)
            {
                bool clear = true;
                for (int k = 0; k < 40 && clear; k++)
                {
                    var p = Circle(lamp, own, k * .37f);
                    var level = new Point(p.X, p.Z);
                    clear = p.Y > island.Sample(level).Y + 1.8f;
                    foreach (var plot in island.Plots) clear &= !plot.Walls.Contains(level, 1.0f) || p.Y > plot.Walls.Top + 3.4f;
                    foreach (var tree in about) clear &= (tree.At - level).Squared > 2.2f || p.Y > island.Sample(tree.At).Y + tree.Height;
                }
                if (clear) { lamp.Bat = true; return; }
            }
        }

        static Vector3 Circle(in Lamp lamp, ulong own, float t)
        {
            float a = t * 1.05f + 6 * Rules.Unit(own, 3);
            return lamp.At + new Vector3(lamp.Reach * Sin(a), lamp.High + .7f * Sin(a * 1.7f), lamp.Reach * .62f * Sin(2 * a + .8f));
        }

        // The same smooth noise and the same beds as the flowers in LabyrinthCover.shader.
        static float Hash(float x, float y)
        {
            float a = Part(x * .1031f), b = Part(y * .1031f), c = a, d = a * (b + 33.33f) + b * (c + 33.33f) + c * (a + 33.33f);
            a += d; b += d; c += d;
            return Part((a + b) * c);
        }
        static float Part(float x) => x - Floor(x);
        static float Noise(float x, float y)
        {
            float i = Floor(x), j = Floor(y), u = x - i, v = y - j;
            u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v);
            float a = Hash(i, j) + (Hash(i + 1, j) - Hash(i, j)) * u, b = Hash(i, j + 1) + (Hash(i + 1, j + 1) - Hash(i, j + 1)) * u;
            return a + (b - a) * v;
        }
        public static float Bed(Point p) => Rules.Ease(Rules.Clamp((Noise(p.X * .13f + 31, p.Z * .13f + 31) * .62f + Noise(p.X * .7f + 7, p.Z * .7f + 7) * .38f - .50f) / .22f, 0, 1));

        bool Meadow(Point p, out float y)
        {
            var s = island.Sample(p);
            y = s.Y;
            // In the sun: the survey's cover is that of trees.
            return s.Water < s.Y && s.Y > Harbor.Sea + .6f && s.Cover < .5f && s.Wear < .3f && Bed(p) > .3f && places.Open(p, .25f, .5f);
        }

        // A few cells a tick, so that walking never costs more than standing.
        void Survey(Vector3 eye, int most)
        {
            int x0 = (int)Floor(eye.X / Cell) - Cells / 2, z0 = (int)Floor(eye.Z / Cell) - Cells / 2;
            for (int z = z0; z < z0 + Cells; z++)
            for (int x = x0; x < x0 + Cells; x++)
            {
                int at = (z & Cells - 1) * Cells + (x & Cells - 1);
                if (cellX[at] == x && cellZ[at] == z) continue;
                if (most-- <= 0) return;
                cellX[at] = x; cellZ[at] = z; blooms[at] = false;
                ulong own = Rules.Stream(seed, ((ulong)(uint)x << 32) ^ (uint)z);
                if (Rules.Unit(own, 1) > .16f * plenty) continue;
                int found = 0;
                for (int k = 0; k < 7 && found < 3; k++)
                {
                    var p = new Point((x + Rules.Unit(own, (ulong)(2 + 2 * k))) * Cell, (z + Rules.Unit(own, (ulong)(3 + 2 * k))) * Cell);
                    if (Meadow(p, out float y)) flower[at * 3 + found++] = new Vector3(p.X, y + .24f + .1f * Rules.Unit(own, (ulong)(20 + k)), p.Z);
                }
                blooms[at] = found == 3;
            }
        }

        // Every cell at once, for a picture that has no time before it.
        public void Settle(Vector3 eye) => Survey(eye, int.MaxValue);

        public void Step(AnimalNews news)
        {
            if (news.Tick == tick) return;
            tick = news.Tick;
            if (plenty > 0 && news.Night < .5f && news.Rain < .4f) Survey(news.Eye, 5);
            for (int i = 0; i < fright.Length; i++)
            {
                var middle = Middle(i, news.Seconds);
                float alarm = news.Alarm(new Vector3(middle.X, Harbor.Sea - .2f, middle.Y), 3.4f, 5, out int whom);
                fright[i] += ((alarm > 1 ? 1 : 0) - fright[i]) * (alarm > 1 ? .22f : .012f);
                if (whom < 0) continue;
                var off = new Vector2(middle.X - news.At[whom].X, middle.Y - news.At[whom].Z);
                away[i] += (off / Max(.3f, off.Length()) - away[i]) * .2f;
            }
        }

        Vector2 Middle(int i, double seconds)
        {
            var (at, radius) = places.Shoals[i];
            float t = (float)(seconds % 7200) * .11f + i * 1.9f, wide = radius * .55f;
            return new Vector2(at.X + wide * Sin(t), at.Z + wide * Sin(t * 1.37f + 1));
        }

        public void Show(AnimalNews news, AnimalSheet sheet)
        {
            float s = (float)(news.Seconds % 3600);
            Shoal(news, s, sheet);
            if (plenty > 0 && news.Night < .5f && news.Rain < .4f) Meadows(news, s, sheet);
            if (news.Night > .5f && news.Rain < .5f) Lights(news, s, sheet);
        }

        // The water that is over a fish now, nose and tail: a trough or a steep wave would leave it in the air.
        // The short waves of the wind sea count as well. Together they dig a good hand deep.
        internal static float Low(Waters waters, Point middle, float yaw, float reach, AnimalNews news)
        {
            var nose = Point.Forward(yaw) * reach;
            float moment = (float)news.Seconds;
            return Min(waters.Sea(middle + nose, moment, news.Rain), waters.Sea(middle - nose, moment, news.Rain)) + Min(0, WaterTiles.Chop(middle, waters.Swell.At(middle), news.Wind, moment));
        }

        // The highest ground under a fish, nose to tail. The bed can climb faster than it is long.
        internal static float Bed(IIsland island, Point middle, float yaw, float reach)
        {
            var nose = Point.Forward(yaw) * reach;
            return Max(island.Sample(middle).Y, Max(island.Sample(middle + nose).Y, island.Sample(middle - nose).Y));
        }

        void Shoal(AnimalNews news, float s, AnimalSheet sheet)
        {
            float length = AnimalBody.For(AnimalKind.Fish).Reach;
            for (int i = 0; i < fright.Length; i++)
            {
                var (home, radius) = places.Shoals[i];
                if ((home - new Point(news.Eye.X, news.Eye.Z)).Squared > 45 * 45) continue;
                Vector2 now = Middle(i, news.Seconds), then = Middle(i, news.Seconds + .5), go = then - now;
                float head = Atan2(go.X, go.Y), scare = fright[i];
                int count = (int)Round(Fish * (.6f + .4f * places.Plenty));
                for (int k = 0; k < count; k++)
                {
                    ulong own = Rules.Stream(seed, (ulong)(i * 32 + k + 300));
                    float a = Rules.Unit(own, 1) * 2 * PI, r = Sqrt(Rules.Unit(own, 2)), o = Rules.Unit(own, 3), drift = s * (.5f + .3f * o) + 20 * o;
                    // Longer than it is wide. A scare opens it like a hand.
                    var off = new Vector2(Cos(a) * r * .42f + .07f * Sin(drift), Sin(a) * r * .85f + .10f * Sin(drift * .7f + 2)) * (1 + .7f * scare);
                    var at = now + new Vector2(off.X * Cos(head) + off.Y * Sin(head), -off.X * Sin(head) + off.Y * Cos(head)) + away[i] * scare * .8f;
                    // Never up the beach.
                    var out_ = at - new Vector2(home.X, home.Z);
                    if (out_.Length() > radius) at = new Vector2(home.X, home.Z) + out_ * (radius / out_.Length());
                    float flee = Atan2(Sin(Atan2(away[i].X, away[i].Y) - head), Cos(Atan2(away[i].X, away[i].Y) - head));
                    // Whoever sees none of them pays for no waves.
                    float size = .62f + .22f * o;
                    if (!sheet.Sees(AnimalKind.Fish, new Vector3(at.X, Harbor.Sea - .3f, at.Y), size, out _)) continue;
                    float yaw = head + .16f * Sin(drift * 1.3f) + flee * scare;
                    var middle = new Point(at.X, at.Y);
                    float y = Max(Low(waters, middle, yaw, length * size, news) - .21f - .13f * Rules.Unit(own, 4) - .05f * scare, Bed(island, middle, yaw, length * size) + .05f);
                    sheet.Put(new AnimalSight
                    {
                        Kind = AnimalKind.Fish, At = new Vector3(at.X, y, at.Y), Yaw = yaw, Size = size, Tint = 0x808080, Own = o,
                        Mood = new Mood { Seconds = s, Own = o, Beat = s * (1.9f + .5f * o) + 5 * scare + o * 7, Power = .35f + .6f * scare, Go = 1 }
                    });
                }
            }
        }

        void Meadows(AnimalNews news, float s, AnimalSheet sheet)
        {
            for (int c = 0; c < blooms.Length; c++)
            {
                if (!blooms[c]) continue;
                ulong own = Rules.Stream(seed, ((ulong)(uint)cellX[c] << 32) ^ (uint)cellZ[c]);
                float o = Rules.Unit(own, 40), block = 5 + 5 * o, t = s / block + 30 * o, turn = Floor(t), into = (t - turn) * block, sat = block * (.35f + .3f * Rules.Unit(own, 41));
                var from = flower[c * 3 + (int)turn % 3]; var to = flower[c * 3 + ((int)turn + 1) % 3];
                float e = Rules.Ease(Rules.Clamp((into - sat) / (block - sat), 0, 1)), fly = Rules.Clamp(Min((into - sat) * 5, (block - into) * 5), 0, 1);
                // It never goes straight anywhere.
                Vector3 Path(float f, float when) => Vector3.Lerp(from, to, f) + 4 * f * (1 - f) * new Vector3(.45f * Sin(when * 3.7f + 9 * o), .42f + .22f * Sin(when * 5.1f + 5 * o), .45f * Cos(when * 2.9f + 7 * o));
                var at = Path(e, s);
                float ahead = Rules.Ease(Rules.Clamp((into + .1f - sat) / (block - sat), 0, 1));
                var way = Path(ahead, s + .1f) - at;
                // Up and out of the way of a boot.
                float near = Rules.Clamp(news.Alarm(at, 1.5f, 2, out _) - .8f, 0, 1);
                at.Y += .7f * near;
                fly = Max(fly, near);
                uint tint = o < .45f ? 0x808080u : o < .75f ? 0xb0a840u : 0x6088b0u;
                sheet.Put(new AnimalSight
                {
                    Kind = AnimalKind.Butterfly, At = at, Yaw = fly > .05f && way.LengthSquared() > 1e-6f ? Atan2(way.X, way.Z) : o * 6, Size = .95f + .35f * Rules.Unit(own, 42), Tint = tint, Own = o,
                    Mood = new Mood { Seconds = s, Own = o, Fly = fly, Beat = s * 7.5f + 9 * o }
                });
            }
        }

        void Lights(AnimalNews news, float s, AnimalSheet sheet)
        {
            for (int i = 0; i < lamps.Length; i++)
            {
                ref readonly var lamp = ref lamps[i];
                float gap = Vector3.Distance(lamp.At, news.Eye);
                ulong own = Rules.Stream(seed, (ulong)i + 7000);
                if (gap < 14)
                    for (int k = 0; k < 3; k++)
                    {
                        float o = Rules.Unit(own, (ulong)(10 + k)), t = s * (2.3f + 1.4f * o) + 40 * o, r = .20f + .13f * Sin(t * .61f);
                        // Round the glass, in at it, and off again.
                        var off = new Vector3(r * Cos(t * 1.7f), .13f * Sin(t * 2.3f + 4 * o) - .02f, r * Sin(t * 1.7f + .4f * Sin(t)));
                        sheet.Put(new AnimalSight
                        {
                            Kind = AnimalKind.Moth, At = lamp.At + off, Yaw = -t * 1.7f, Size = .8f + .4f * o, Tint = 0x808080, Own = o,
                            Mood = new Mood { Seconds = s, Own = o, Fly = 1, Beat = s * 14 + 9 * o, Bank = .5f * Sin(t), Climb = .5f * Cos(t * 2.3f) }
                        });
                    }
                if (!lamp.Bat || gap > 40) continue;
                Vector3 at = Circle(lamp, own, s), next = Circle(lamp, own, s + .1f), later = Circle(lamp, own, s + .2f);
                Vector3 go = next - at, then = later - next;
                float yaw = Atan2(go.X, go.Z), turn = Atan2(then.X, then.Z) - yaw;
                sheet.Put(new AnimalSight
                {
                    Kind = AnimalKind.Bat, At = at, Yaw = yaw, Size = 1.1f, Tint = 0x808080, Own = Rules.Unit(own, 5),
                    Mood = new Mood { Seconds = s, Own = Rules.Unit(own, 5), Fly = 1, Beat = s * 8.5f, Bank = Rules.Clamp(Atan2(Sin(turn), Cos(turn)) * 3.5f, -.9f, .9f), Climb = Atan2(go.Y, Sqrt(go.X * go.X + go.Z * go.Z)) }
                });
            }
        }

        internal int Lamps => lamps.Length;
        internal int Butterflies { get { int n = 0; foreach (bool one in blooms) if (one) n++; return n; } }
        internal bool BatAt(int i, float s, out Vector3 at) { at = Circle(lamps[i], Rules.Stream(seed, (ulong)i + 7000), s); return lamps[i].Bat; }
        internal float Fright(int i) => fright[i];
    }
}
