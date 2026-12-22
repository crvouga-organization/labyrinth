using System;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // What the hills hide. All round somebody who stands on the land it rises
    // to a skyline, and whatever stays below the part of it that is nearer
    // need not be drawn. The game and the offline viewer ask here.
    internal sealed class Skyline
    {
        // The land in cells of two dots of its map, some two metres.
        const int Dots = 2, Side = GroundHeights.Size / Dots;
        // Directions looked along, and how far. No two of them are further
        // apart out there than a cell is wide.
        const int Rays = 512, Steps = 100;
        const float Step = 2.5f;
        // Frames in which every direction is looked along again, and the step
        // of the eye after which all of them are at once.
        public const int Round = 8;
        const float Leap = 1.25f;
        // Metres by which the land may be drawn too low from afar, and by which
        // the eye may rise before its next look. A thing may stand out of its
        // box a little: leaves, ropes and the far levels.
        const float Slack = .8f, Loose = .3f;
        // A shadow is followed down to the ground in steps of so many metres.
        const float Stride = 12;

        static readonly float[] Across = new float[Rays], Along = new float[Rays], Part = new float[Steps];
        static Skyline()
        {
            for (int i = 0; i < Rays; i++)
            {
                Across[i] = MathF.Cos(i * (MathF.PI * 2 / Rays));
                Along[i] = MathF.Sin(i * (MathF.PI * 2 / Rays));
            }
            for (int k = 0; k < Steps; k++) Part[k] = 1 / ((k + 1) * Step);
        }

        // The lowest land in every cell and those round it, so that no gap
        // between two directions is overlooked.
        readonly float[] low = new float[Side * Side];
        readonly Point scale, offset;
        // For every direction the steepest rise to any land up to each step.
        readonly float[] rise = new float[Rays * Steps];
        Vector3 eye, from = new Vector3(float.PositiveInfinity);
        int turn;
        bool open;

        public Skyline(GroundHeights land) : this(land.Metres, land.Scale, land.Offset) { }

        internal Skyline(float[] metres, Point scale, Point offset)
        {
            this.scale = scale * Side; this.offset = offset * Side;
            var wide = new float[Side * Side];
            for (int z = 0; z < Side; z++)
            for (int x = 0; x < Side; x++)
            {
                int at = (z * GroundHeights.Size + x) * Dots;
                float a = metres[at], b = metres[at + 1], c = metres[at + GroundHeights.Size], d = metres[at + GroundHeights.Size + 1];
                a = a < b ? a : b; c = c < d ? c : d;
                wide[z * Side + x] = a < c ? a : c;
            }
            const float under = Harbor.Sea - Slack;
            var row = new float[Side];
            for (int z = 0; z < Side; z++)
            {
                int here = z * Side, before = Math.Max(0, z - 1) * Side, after = Math.Min(Side - 1, z + 1) * Side;
                for (int x = 0; x < Side; x++)
                {
                    float a = wide[here + x], b = wide[before + x], c = wide[after + x];
                    a = a < b ? a : b;
                    row[x] = (a < c ? a : c) + under;
                }
                for (int x = 0; x < Side; x++)
                {
                    float a = row[x], b = row[Math.Max(0, x - 1)], c = row[Math.Min(Side - 1, x + 1)];
                    a = a < b ? a : b;
                    low[here + x] = a < c ? a : c;
                }
            }
        }

        // Before every picture. True if the eye has jumped, so that everything
        // has to be asked for again.
        public bool Look(Vector3 now)
        {
            bool all = !(Vector3.DistanceSquared(now, from) < Leap * Leap);
            eye = now;
            float u = eye.X * scale.X + offset.X, v = eye.Z * scale.Z + offset.Z;
            // In a pit or a cellar the land is no guide to what can be seen.
            open = !(u >= 0 && v >= 0 && u < Side && v < Side) || low[(int)v * Side + (int)u] < eye.Y - .3f;
            if (all) turn = 0;
            if (turn == 0) from = eye;
            const int some = Rays / Round;
            int first = turn * some, last = all ? Rays : first + some;
            turn = all ? 0 : (turn + 1) % Round;
            for (int i = first; i < last; i++)
            {
                float du = Across[i] * Step * scale.X, dv = Along[i] * Step * scale.Z, x = u, z = v, most = float.MinValue;
                for (int k = 0, at = i * Steps; k < Steps; k++, at++)
                {
                    x += du; z += dv;
                    if (x >= 0 && z >= 0 && x < Side && z < Side)
                    {
                        float here = (low[(int)z * Side + (int)x] - eye.Y) * Part[k];
                        if (here > most) most = here;
                    }
                    rise[at] = most;
                }
            }
            return all;
        }

        // Whether nothing in this box can be seen.
        public bool Hides(Vector3 lowest, Vector3 highest)
        {
            if (!open) return false;
            float x0 = lowest.X - Loose - eye.X, x1 = highest.X + Loose - eye.X, z0 = lowest.Z - Loose - eye.Z, z1 = highest.Z + Loose - eye.Z;
            float x = MathF.Max(0, MathF.Max(x0, -x1)), z = MathF.Max(0, MathF.Max(z0, -z1)), near = MathF.Sqrt(x * x + z * z);
            int step = Math.Min(Steps, (int)(near / Step)) - 1;
            if (step < 1) return false;
            float top = highest.Y + Loose - eye.Y;
            if (top > 0) top /= near;
            else
            {
                x = MathF.Max(-x0, x1); z = MathF.Max(-z0, z1);
                top /= MathF.Sqrt(x * x + z * z);
            }
            // The directions it takes up, each measured from its middle.
            float mx = x0 + x1, mz = z0 + z1, left = 0, right = 0;
            Turn(x0, z0); Turn(x0, z1); Turn(x1, z0); Turn(x1, z1);
            float middle = MathF.Atan2(mz, mx);
            const float each = Rays / (MathF.PI * 2);
            int first = (int)MathF.Floor((middle + left) * each), last = (int)MathF.Ceiling((middle + right) * each);
            for (int i = first; i <= last; i++)
                if (rise[(i & Rays - 1) * Steps + step] <= top) return false;
            return true;

            void Turn(float px, float pz)
            {
                float a = MathF.Atan2(mx * pz - mz * px, mx * px + mz * pz);
                if (a < left) left = a; else if (a > right) right = a;
            }
        }

        // Whether the shadow of something hidden may fall where it can be seen.
        // toward: the sun. reach: metres from the eye that have shadows at all.
        public bool Shades(Vector3 lowest, Vector3 highest, Vector3 toward, float reach)
        {
            if (toward.Y < .02f) return true;
            Vector3 middle = (lowest + highest) * .5f - eye, half = (highest - lowest) * .5f;
            float around = MathF.Sqrt(half.X * half.X + half.Z * half.Z);
            // No further than to where it passes the eye by, and out of reach again.
            float flat = toward.X * toward.X + toward.Z * toward.Z, by = flat < 1e-6f ? 0 : MathF.Max(0, (middle.X * toward.X + middle.Z * toward.Z) / flat);
            float x = middle.X - toward.X * by, z = middle.Z - toward.Z * by;
            if (x * x + z * z > (reach + around) * (reach + around)) return false;
            float end = by + (reach + around) / MathF.Max(.1f, MathF.Sqrt(flat));
            for (float at = 0; at < end; at += Stride)
            {
                Vector3 a = toward * at, b = toward * (at + Stride), l = Vector3.Min(lowest - a, lowest - b), h = Vector3.Max(highest - a, highest - b);
                if (h.Y < Harbor.Sea) return false;
                if (!Hides(l, h)) return true;
            }
            return false;
        }
    }
}
