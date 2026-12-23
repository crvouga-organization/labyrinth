using System;
using System.Collections.Generic;
using System.Numerics;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // A net somebody is mending. It falls from the fingers over the knees and
    // boots by its own weight, after Jakobsen's "Advanced Character Physics"
    // (2001), once and before anybody sees it. Metres, for somebody 1.72 m
    // tall who sits at the origin and looks along Z.
    internal static class DrapedNet
    {
        // Knots stand where column and row are both even or both odd.
        public const int Columns = 12, Rows = 17;
        const float Across = .052f, Along = .066f, Clear = .008f;

        // Whoever mends it holds two knots of the near edge between the fingers.
        const int Beside = 2;
        static bool Fast(int i, int j) => j == 0 && Abs(i - Columns / 2) == Beside;

        // What BodyMotion's sitter puts under it: thighs, shins and boots,
        // with either foot as far forward as it goes.
        static readonly (Vector3 A, Vector3 B, float Reach)[] Legs =
        {
            (new Vector3(-.10f, .490f, -.10f), new Vector3(-.11f, .480f, .30f), .092f),
            (new Vector3(.10f, .490f, -.10f), new Vector3(.11f, .480f, .30f), .092f),
            (new Vector3(-.11f, .480f, .30f), new Vector3(-.15f, .10f, .46f), .075f),
            (new Vector3(.11f, .480f, .30f), new Vector3(.15f, .10f, .46f), .075f),
            (new Vector3(-.15f, .045f, .44f), new Vector3(-.17f, .035f, .62f), .050f),
            (new Vector3(.15f, .045f, .44f), new Vector3(.17f, .035f, .62f), .050f)
        };
        // A long skirt stands out over the knees and hides the shins.
        static readonly (Vector3 A, Vector3 B, float Reach)[] Gown =
        {
            Legs[4], Legs[5],
            (new Vector3(-.11f, .500f, -.10f), new Vector3(-.12f, .492f, .27f), .112f),
            (new Vector3(0, .500f, -.10f), new Vector3(0, .492f, .27f), .112f),
            (new Vector3(.11f, .500f, -.10f), new Vector3(.12f, .492f, .27f), .112f),
            (new Vector3(-.12f, .492f, .27f), new Vector3(-.15f, .325f, .550f), .107f),
            (new Vector3(0, .492f, .27f), new Vector3(0, .325f, .560f), .107f),
            (new Vector3(.12f, .492f, .27f), new Vector3(.15f, .325f, .550f), .107f)
        };

        public static Vector3[,] Hang(bool gown)
        {
            var under = gown ? Gown : Legs;
            var at = new Vector3[Columns + 1, Rows + 1];
            var last = new Vector3[Columns + 1, Rows + 1];
            float cord = Sqrt(Across * Across + Along * Along);
            for (int j = 0; j <= Rows; j++)
                for (int i = j & 1; i <= Columns; i += 2)
                {
                    // Thrown out over the knees, a little crooked.
                    float x = (i - Columns * .5f) * Across, z = .385f + j * Along * .62f;
                    at[i, j] = last[i, j] = new Vector3(x + .012f * Sin(j * 1.9f + i), .635f + .01f * Sin(i * 2.3f + j), z);
                }
            foreach (int side in new[] { -1, 1 })
                at[Columns / 2 + side * Beside, 0] = last[Columns / 2 + side * Beside, 0] = new Vector3(side * .092f, .635f, .385f);
            for (int turn = 0; turn < 130; turn++)
            {
                for (int j = 0; j <= Rows; j++)
                    for (int i = j & 1; i <= Columns; i += 2)
                    {
                        if (Fast(i, j)) continue;
                        var p = at[i, j];
                        at[i, j] = p + (p - last[i, j]) * .92f - Vector3.UnitY * .0022f;
                        last[i, j] = p;
                    }
                for (int pass = 0; pass < 4; pass++)
                {
                    for (int j = 0; j <= Rows; j++)
                        for (int i = j & 1; i <= Columns; i += 2)
                        {
                            // Twine pulls and never pushes, but a heap of it keeps some room.
                            if (j < Rows && i < Columns) Hold(at, i, j, i + 1, j + 1, 0, cord);
                            if (j < Rows && i > 0) Hold(at, i, j, i - 1, j + 1, 0, cord);
                            if (i + 2 <= Columns) Hold(at, i, j, i + 2, j, Across * 1.35f, 9);
                            if (j + 2 <= Rows) Hold(at, i, j, i, j + 2, Along * .75f, 9);
                        }
                    for (int j = 0; j <= Rows; j++)
                        for (int i = j & 1; i <= Columns; i += 2)
                        {
                            if (Fast(i, j)) continue;
                            // What is left over was pushed up to the boots.
                            float room = (gown ? .84f : .80f) + .035f * Sin(i * .8f + 1) - (Rows - j) * .028f;
                            float back = Max(0, at[i, j].Z - Max(room, .66f)) * .2f;
                            at[i, j].Z -= back; last[i, j].Z -= back;
                            Rest(under, ref at[i, j], ref last[i, j]);
                        }
                }
            }
            return at;
        }

        static void Hold(Vector3[,] at, int i, int j, int k, int l, float least, float most)
        {
            var way = at[k, l] - at[i, j];
            float far = way.Length();
            if (far >= least && far <= most || far < 1e-6f) return;
            way *= (far - (far < least ? least : most)) / far;
            bool here = Fast(i, j), there = Fast(k, l);
            if (!here) at[i, j] += way * (there ? 1 : .5f);
            if (!there) at[k, l] -= way * (here ? 1 : .5f);
        }

        static void Rest((Vector3 A, Vector3 B, float Reach)[] under, ref Vector3 p, ref Vector3 last)
        {
            var from = p;
            foreach (var (a, b, reach) in under)
            {
                var along = b - a;
                var near = a + along * Math.Clamp(Vector3.Dot(p - a, along) / along.LengthSquared(), 0, 1);
                var off = p - near;
                float far = off.Length();
                if (far < reach + Clear && far > 1e-6f) p = near + off * ((reach + Clear) / far);
            }
            if (p.Y < Clear) p.Y = Clear;
            // Whatever touches, drags.
            if (p != from) last = Vector3.Lerp(last, p, .6f);
        }
    }
}
