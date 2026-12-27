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
        // Beyond 250 m look for broad ridges. Keep every near measurement
        // and the same directions, with larger footprints as the rays diverge.
        const int Rays = 512, Steps = 100, Beyond = 48, Coarse = Side / 2;
        const float Step = 2.5f, Limit = Step * Steps, FarStep = 3 * Step;
        // Frames in which every direction is looked along again, and the step
        // of the eye after which all of them are at once.
        public const int Round = 8;
        const float Leap = 1.25f;
        const float Turn = .0025f; // change of unit direction between frames
        Vector3 lastLight;
        float lastReach;
        // Metres by which the land may be drawn too low from afar, and by which
        // the eye may rise before its next look. A thing may stand out of its
        // box a little: leaves, ropes and the far levels.
        const float Slack = .8f, Loose = .3f;
        // A shadow is followed down to the ground in steps of so many metres.
        const float Stride = 12;

        static readonly float[] Across = new float[Rays], Along = new float[Rays], Part = new float[Steps + Beyond];
        static Skyline()
        {
            for (int i = 0; i < Rays; i++)
            {
                Across[i] = MathF.Cos(i * (MathF.PI * 2 / Rays));
                Along[i] = MathF.Sin(i * (MathF.PI * 2 / Rays));
            }
            for (int k = 0; k < Steps; k++) Part[k] = 1 / ((k + 1) * Step);
            for (int k = 0; k < Beyond; k++) Part[Steps + k] = 1 / (Limit + (k + 1) * FarStep);
        }

        // The lowest land in every cell and those round it, so that no gap
        // between two directions is overlooked.
        readonly float[] low = new float[Side * Side];
        // The land as it is, and how many metres its dots are apart.
        readonly float[] metres;
        readonly float apart;
        readonly Point scale, offset;
        // For every direction the steepest rise to any land up to each step.
        readonly int samples;
        readonly float[] rise, far;
        const int Band = Rays / Round;
        // Preserve the scheduled eye of each sector even when the first
        // box that needs its rays comes several frames later.
        readonly Vector3[] origins = new Vector3[Round];
        readonly float[] heights = new float[Rays], uncertainty = new float[Rays];
        Vector3 eye, from = new Vector3(float.PositiveInfinity);
        int turn;
        bool open;

        public Skyline(GroundHeights land) : this(land.Metres, land.Scale, land.Offset) { }

        internal Skyline(float[] metres, Point scale, Point offset)
        {
            this.scale = scale * Side; this.offset = offset * Side;
            this.metres = metres;
            apart = 1 / (MathF.Min(scale.X, scale.Z) * GroundHeights.Size);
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

            // Each distant lookup covers a two by two block plus three
            // cells each way. Stop before half the angle between rays
            // spans two cells on the narrower axis of this particular map.
            float reach = 2 * Rays / (MathF.PI * MathF.Max(this.scale.X, this.scale.Z));
            samples = Steps + Math.Clamp((int)((reach - Limit) / FarStep), 0, Beyond);
            rise = new float[Rays * samples];
            if (samples == Steps) return;
            far = new float[Coarse * Coarse];
            for (int z = 1; z < Coarse - 1; z++)
            for (int x = 1; x < Coarse - 1; x++)
            {
                // An entry of low already covers three by three cells.
                // Read centres -2, 0, +3 to cover offsets -3 through +4.
                int mid = (z * Side + x) * 2;
                far[z * Coarse + x] = MathF.Min(Row(mid - 2 * Side), MathF.Min(Row(mid), Row(mid + 3 * Side)));
            }

            float Row(int at) => MathF.Min(low[at - 2], MathF.Min(low[at], low[at + 3]));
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
            var here = new Vector3(u, eye.Y, v);
            for (int sector = turn; sector < (all ? Round : turn + 1); sector++)
            {
                var old = origins[sector];
                if (!all && old == here) continue;
                origins[sector] = here;
                int start = sector * Band;
                if (all || old.X != u || old.Z != v)
                {
                    Array.Fill(uncertainty, float.PositiveInfinity, start, Band);
                    continue;
                }
                // Breathing above the same spot only changes slopes. The
                // nearest sample gives the largest possible change, also
                // for a maximum over many samples. Allow rounding as well.
                for (int i = start; i < start + Band; i++)
                {
                    if (uncertainty[i] == float.PositiveInfinity) continue;
                    float drift = MathF.Abs(heights[i] - eye.Y);
                    uncertainty[i] = drift == 0 ? 0 : drift / Step + .0005f;
                }
            }
            turn = all ? 0 : (turn + 1) % Round;
            return all;
        }

        void Trace(int i)
        {
            var source = origins[i / Band];
            uncertainty[i] = 0;
            heights[i] = source.Y;
            float du = Across[i] * Step * scale.X, dv = Along[i] * Step * scale.Z, x = source.X, z = source.Z;
            float most = float.MinValue;
            int at = i * samples;
            for (int k = 0; k < Steps; k++, at++)
            {
                x += du; z += dv;
                if (x >= 0 && z >= 0 && x < Side && z < Side)
                {
                    float here = (low[(int)z * Side + (int)x] - source.Y) * Part[k];
                    if (here > most) most = here;
                }
                rise[at] = most;
            }
            x *= .5f; z *= .5f;
            du *= .5f * FarStep / Step; dv *= .5f * FarStep / Step;
            for (int k = Steps; k < samples; k++, at++)
            {
                x += du; z += dv;
                if (x >= 1 && z >= 1 && x < Coarse - 1 && z < Coarse - 1)
                {
                    float here = (far[(int)z * Coarse + (int)x] - source.Y) * Part[k];
                    if (here > most) most = here;
                }
                rise[at] = most;
            }
        }

        // Whether nothing in this box can be seen.
        public bool Hides(Vector3 lowest, Vector3 highest)
        {
            if (!open) return false;
            float x0 = lowest.X - Loose - eye.X, x1 = highest.X + Loose - eye.X, z0 = lowest.Z - Loose - eye.Z, z1 = highest.Z + Loose - eye.Z;
            float x = MathF.Max(0, MathF.Max(x0, -x1)), z = MathF.Max(0, MathF.Max(z0, -z1)), near = MathF.Sqrt(x * x + z * z);
            int step = (near <= Limit ? (int)(near / Step) :
                Math.Min(samples, Steps + (int)((near - Limit) / FarStep))) - 1;
            if (step < 1) return false;
            float top = highest.Y + Loose - eye.Y;
            if (top > 0) top /= near;
            else
            {
                x = MathF.Max(-x0, x1); z = MathF.Max(-z0, z1);
                top /= MathF.Sqrt(x * x + z * z);
            }
            Bearings(x0, x1, z0, z1, out int first, out int last);
            for (int i = first; i <= last; i++)
            {
                int ray = i & Rays - 1, at = ray * samples + step;
                // A new bearing, or a vertical shift that might move
                // the skyline across this box. Resolve either before use.
                if (uncertainty[ray] > 0 && MathF.Abs(rise[at] - top) <= uncertainty[ray]) Trace(ray);
                if (rise[at] <= top) return false;
            }
            return true;
        }

        // The eye lies outside the rectangle. On the right, increasing z
        // turns away from the positive x axis counterclockwise. On the
        // left it turns clockwise. A rectangle spanning both sides shows
        // its widest angle on the nearer edge.
        internal static void Bearings(float x0, float x1, float z0, float z1, out int first, out int last)
        {
            float leftZ, rightZ;
            if (x0 >= 0) { leftZ = z0; rightZ = z1; }
            else if (x1 <= 0) { leftZ = z1; rightZ = z0; }
            else leftZ = rightZ = z0 > 0 ? z0 : z1;
            const float each = Rays / (MathF.PI * 2);
            float start = MathF.Atan2(leftZ, leftZ >= 0 ? x1 : x0) * each;
            float end = MathF.Atan2(rightZ, rightZ >= 0 ? x0 : x1) * each;
            if (MathF.Abs(start - MathF.Round(start)) > .0005f && MathF.Abs(end - MathF.Round(end)) > .0005f)
            {
                first = (int)MathF.Floor(start);
                last = (int)MathF.Ceiling(end);
                if (last < first) last += Rays;
                return;
            }
            // At a ray boundary, two aligned corners can round in opposite
            // directions. Keep the complete span about the middle.
            float mx = x0 + x1, mz = z0 + z1, left = 0, right = 0;
            Turn(x0, z0); Turn(x0, z1); Turn(x1, z0); Turn(x1, z1);
            float middle = MathF.Atan2(mz, mx);
            first = (int)MathF.Floor((middle + left) * each);
            last = (int)MathF.Ceiling((middle + right) * each);

            void Turn(float px, float pz)
            {
                float a = MathF.Atan2(mx * pz - mz * px, mx * px + mz * pz);
                if (a < left) left = a; else if (a > right) right = a;
            }
        }

        // Check all casters after a jump of the light or a change of quality.
        public bool LightChanged(Vector3 toward, float reach)
        {
            bool changed = lastReach != reach || Vector3.DistanceSquared(toward, lastLight) > Turn * Turn;
            lastLight = toward;
            lastReach = reach;
            return changed;
        }

        // URP fades out the main light's shadows in a sphere about the
        // eye. Sweep the caster away from the light. Even a very distant
        // tree or roof can cast across that sphere at a low sun.
        public bool Reaches(Vector3 lowest, Vector3 highest, Vector3 toward, float reach)
        {
            Vector3 middle = (lowest + highest) * .5f - eye;
            float distance = middle.LengthSquared();
            if (distance <= reach * reach) return true;
            float along = MathF.Max(0, Vector3.Dot(middle, toward));
            Vector3 closest = middle - toward * along;
            // An old and a new look can straddle the start of a round.
            // Allow a round of light travel, the eye moving between looks
            // and three metres of filtering, bias and loose tips.
            float slack = 3 * Leap + Round * Turn * MathF.Sqrt(distance) + 3;
            float limit = reach + (highest - lowest).Length() * .5f + slack;
            return closest.LengthSquared() <= limit * limit;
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

        // Metres of dark behind an edge that nobody would miss from so far away.
        public static float Unseen(float away) => MathF.Max(.1f, away * .0025f);

        // Nobody sees how far a shadow runs down under the water.
        const float Bed = -.3f;

        // How many dots ahead the land is looked at along the light.
        static readonly byte[] Ahead = { 1, 2, 3, 4, 6, 8, 12, 16, 20, 28, 40 };

        // Only the side of a hill that is turned to the sun is drawn into the
        // shadow maps. Below 30 degrees that side may lie further from where the
        // land falls away than anybody looks here, so then all land throws one.
        const float High = .5f;

        // Whether the land in this box throws a shadow at all. Somewhere it has
        // to fall away faster than the light comes down, or the light reaches
        // all there is on it. deep: metres of dark that nobody would miss.
        public bool Drops(Vector3 lowest, Vector3 highest, Vector3 toward, float deep)
        {
            const int n = GroundHeights.Size;
            float flat = MathF.Sqrt(toward.X * toward.X + toward.Z * toward.Z);
            if (toward.Y < High) return true;
            if (flat < .001f) return false;
            int x0 = Math.Max(0, (int)((lowest.X * scale.X + offset.X) * Dots)), x1 = Math.Min(n - 1, (int)((highest.X * scale.X + offset.X) * Dots));
            int z0 = Math.Max(0, (int)((lowest.Z * scale.Z + offset.Z) * Dots)), z1 = Math.Min(n - 1, (int)((highest.Z * scale.Z + offset.Z) * Dots));
            // The aprons far out at sea are too wide to be asked.
            if ((x1 - x0 + 1L) * (z1 - z0 + 1L) > 16384) return true;
            float du = -toward.X / flat * apart * scale.X * Dots, dv = -toward.Z / flat * apart * scale.Z * Dots;
            // An edge may lie anywhere between two dots, so the light is let
            // down a little later than it comes.
            float fall = toward.Y / flat * apart, spare = fall * .4f - deep;
            for (int k = 0; k < Ahead.Length; k++)
            {
                int right = (int)MathF.Round(du * Ahead[k]), up = (int)MathF.Round(dv * Ahead[k]);
                float under = fall * Ahead[k] - spare;
                for (int z = z0; z <= z1; z++)
                {
                    int here = z * n, there = Math.Clamp(z + up, 0, n - 1) * n + right;
                    for (int x = Math.Max(x0, -right), last = Math.Min(x1, n - 1 - right); x <= last; x++)
                        if (metres[here + x] - MathF.Max(metres[there + x], Bed) > under) return true;
                }
            }
            return false;
        }
    }
}
