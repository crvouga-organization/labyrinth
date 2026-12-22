using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Four legs rise out of the walls of one court, lean together above the
    // stone and carry a shaft with a broken crown. It is the one part of the
    // maze to be seen from the sea, and from every court inside it.
    internal sealed partial class Fittings
    {
        // A straight pier of coursed stone between two square beds.
        void Pier(Vector3 low, float wide, Vector3 high, float narrow, uint color, ulong seed, float course = 3.1f)
        {
            int courses = (int)Max(1, Round(Vector3.Distance(low, high) / course));
            for (int i = 0; i < courses; i++)
            {
                float a = (float)i / courses, b = (i + 1f) / courses, luck = Rules.Unit(seed, (ulong)i);
                float inset = .05f + .09f * luck;
                Vector3 p = Vector3.Lerp(low, high, a), q = Vector3.Lerp(low, high, b);
                float r = (wide + (narrow - wide) * a) / 2 - inset, s = (wide + (narrow - wide) * b) / 2 - inset * .8f;
                uint tone = Dye(color, luck > .5f ? Shade : 0xa99c7cu, .1f + .32f * Abs(luck - .5f) * 2);
                byte panel = (byte)(DistrictPanels.Stone | (i * 5 + (int)(seed % 4)) % 4 << 2);
                Quad(p, r, q, s, tone, panel);
                // Seen from below, a course that stands out needs a bed.
                Face(p + new Vector3(-r, 0, -r), p + new Vector3(r, 0, -r), p + new Vector3(r, 0, r), Dye(tone, 0x2d2b28u, .45f), Matte, p + new Vector3(-r, 0, r));
                Face(q + new Vector3(-s, 0, s), q + new Vector3(s, 0, s), q + new Vector3(s, 0, -s), Dye(tone, 0xb9ad8cu, .4f), Matte, q + new Vector3(-s, 0, -s));
                // A shadowed joint between one course and the next.
                if (i + 1 < courses) Quad(q, s - .12f, q + Y * .16f, s - .12f, Dye(tone, 0x2d2b28u, .7f), 0);
            }
        }

        void Quad(Vector3 low, float r, Vector3 high, float s, uint color, byte panel)
        {
            for (int k = 0; k < 4; k++)
            {
                float turn = k * PI / 2;
                Vector3 n = new Vector3(Sin(turn), 0, Cos(turn)), t = new Vector3(n.Z, 0, -n.X);
                Face(low + n * r - t * r, low + n * r + t * r, high + n * s + t * s, color, Matte, high + n * s - t * s, panel);
            }
        }

        // The origin is the middle of the four courts, on their lowest ground.
        public static Fittings Spire(Spire spire, ulong seed)
        {
            var f = new Fittings();
            const uint stone = 0x8d8a78, pale = 0xb3a684;
            const float span = Maze.Pitch;
            float top = spire.Height, bearing = spire.Bearing - spire.Floor + 1.2f;
            float neck = bearing + (top - bearing) * .34f, crown = top - .17f * top;
            float room = Rules.Clamp(.12f * top, 10.6f, 18), hold = room / 2 - 1.3f;
            // Slim where people pass, broad once it is out of their way.
            for (int i = 0; i < spire.Feet.Count; i++)
            {
                Point at = spire.Feet[i];
                bool corner = at.X != 0 && at.Z != 0;
                ulong id = Rules.Stream(seed, (ulong)i);
                Vector3 foot = new Vector3(at.X, 0, at.Z), knee = foot + Y * bearing;
                float wide = corner ? 3.3f : 2.5f, rise = corner ? 1 : .8f;
                var hip = new Vector3(at.X / span * hold, bearing + (neck - bearing) * rise, at.Z / span * hold);
                f.Pier(foot - Y * 1.5f, 1.72f, knee, 1.68f, stone, id);
                f.Pier(knee - Y * .2f, 1.9f, knee + Y * 1.9f, wide + .5f, stone, id, 1);
                f.Pier(knee + Y * 1.9f, wide, hip, wide * .82f, stone, Rules.Stream(id, 1), 3.6f);
            }
            // Three rings tie the legs where they would spread.
            foreach (float t in new[] { .06f, .4f, .74f })
            {
                float y = bearing + 1.9f + (neck - bearing - 1.9f) * t, half = span + (hold - span) * t;
                for (int k = 0; k < 4; k++)
                {
                    float turn = k * PI / 2;
                    var beam = new Fittings();
                    beam.Block(default, half * 2 + 1, 1.7f, 1.35f, Dye(stone, Shade, .45f), Matte, .08f);
                    beam.Block(Y * 1.02f, half * 2 + 1.6f, .36f, 1.8f, Dye(stone, pale, .3f), Matte, .06f);
                    f.Add(beam, new Vector3(Sin(turn), 0, Cos(turn)) * half + Y * y, turn);
                }
            }
            // The shaft, in stages, each a little narrower than the last.
            float low = neck - 3.5f;
            int stages = (int)Rules.Clamp(Round((crown - neck) / 15), 2, 6);
            for (int i = 0; i < stages; i++)
            {
                float next = neck + (crown - neck) * (i + 1f) / stages, slim = room * .92f;
                f.Pier(Y * low, room, Y * next, slim, stone, Rules.Stream(seed, (ulong)(30 + i)), 3.6f);
                f.Pier(Y * (next - .3f), slim + 1.1f, Y * (next + .8f), slim + 1.5f, Dye(stone, pale, .35f), 5, 1.2f);
                // Tall slits, dark enough to read from the sea.
                for (int k = 0; k < 4; k++)
                {
                    float turn = k * PI / 2, height = (next - low) * .5f, middle = (low + next) / 2, face = (room + slim) / 4 + .02f;
                    var slits = new Fittings();
                    foreach (int s in Sides)
                    {
                        slits.Block(X * (s * room * .17f), 1.05f, height, .16f, 0x1c1e20, Matte, .02f);
                        slits.Block(new Vector3(s * room * .17f, -height / 2 - .25f, .16f), 1.7f, .42f, .6f, Dye(stone, pale, .3f), Matte, .05f);
                    }
                    f.Add(slits, new Vector3(Sin(turn), 0, Cos(turn)) * face + Y * middle, turn);
                }
                room = slim; low = next + .7f;
            }
            // A crown of four horns. The weather has had most of one and half of another.
            f.Pier(Y * (low - .1f), room - .8f, Y * (low + 2.4f), room - 1.6f, Dye(stone, Shade, .5f), 9, 1.3f);
            int lost = (int)(seed % 4);
            for (int i = 0; i < 4; i++)
            {
                var way = new Vector3(i < 2 ? 1 : -1, 0, i % 2 == 0 ? 1 : -1);
                float left = i == lost ? .2f : i == (lost + 3) % 4 ? .58f : 1;
                var root = Y * low + way * (room / 2 - .75f);
                Vector3 tip = root + Y * ((top - low) * left) + way * (1.2f * left), elbow = Vector3.Lerp(root, tip, .5f) + way * (1.4f * left);
                f.Pier(root, 3.1f, elbow, 2.3f, stone, Rules.Stream(seed, (ulong)(50 + i)), 2.4f);
                if (left > .3f) f.Pier(elbow, 2.2f, tip, .5f, stone, Rules.Stream(seed, (ulong)(60 + i)), 2.4f);
            }
            return f;
        }
    }
}
