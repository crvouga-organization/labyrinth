using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Labyrinth.Materials
{
    // One leaf, blade or flower cut from a scanned sheet. Rows run upwards.
    // Light is linear. The normal keeps only its two slopes.
    internal sealed class Sprite
    {
        public int Wide, High, Left, Bottom, Area;
        public Vector3[] Colour;
        public Vector2[] Slope;
        public float[] Alpha;
        // Where the stem leaves the sheet, the unit way to the tip, and the
        // distance between them, all in sheet texels.
        public Vector2 Root, Along, Middle;
        public float Length;

        const int Size = 2048;

        // Every separate piece of the sheet, top row first, then from the left.
        internal static Sprite[] Cut(Source source, string folder, int least = 900)
        {
            var maps = source.Maps(folder, Size);
            byte[] colour = maps["colour"], normal = maps["normal"], alpha = maps["alpha"];
            var label = new int[Size * Size];
            var found = new List<Sprite>();
            var queue = new List<int>();
            for (int start = 0; start < label.Length; start++)
            {
                if (label[start] != 0 || alpha[3 * start] < 100) continue;
                int id = found.Count + 1;
                queue.Clear(); queue.Add(start); label[start] = id;
                int x0 = Size, x1 = 0, y0 = Size, y1 = 0;
                for (int k = 0; k < queue.Count; k++)
                {
                    int at = queue[k], x = at % Size, y = at / Size;
                    x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
                    for (int v = Math.Max(0, y - 1); v <= Math.Min(Size - 1, y + 1); v++)
                        for (int u = Math.Max(0, x - 1); u <= Math.Min(Size - 1, x + 1); u++)
                        {
                            int next = v * Size + u;
                            if (label[next] != 0 || alpha[3 * next] < 100) continue;
                            label[next] = id; queue.Add(next);
                        }
                }
                // One extra texel keeps the soft edge.
                x0 = Math.Max(0, x0 - 2); y0 = Math.Max(0, y0 - 2);
                x1 = Math.Min(Size - 1, x1 + 2); y1 = Math.Min(Size - 1, y1 + 2);
                var piece = new Sprite { Left = x0, Bottom = y0, Wide = x1 - x0 + 1, High = y1 - y0 + 1, Area = queue.Count };
                found.Add(piece);
                if (piece.Area < least) continue;
                int n = piece.Wide * piece.High;
                piece.Colour = new Vector3[n]; piece.Slope = new Vector2[n]; piece.Alpha = new float[n];
                for (int y = 0; y < piece.High; y++)
                    for (int x = 0; x < piece.Wide; x++)
                    {
                        int from = (y0 + y) * Size + x0 + x, to = y * piece.Wide + x;
                        piece.Colour[to] = new Vector3(Surface.Linear(colour[3 * from] / 255f),
                            Surface.Linear(colour[3 * from + 1] / 255f), Surface.Linear(colour[3 * from + 2] / 255f));
                        float nx = normal[3 * from] / 127.5f - 1, ny = normal[3 * from + 1] / 127.5f - 1;
                        float nz = MathF.Max(.2f, normal[3 * from + 2] / 127.5f - 1);
                        piece.Slope[to] = new Vector2(nx, ny) / nz;
                        bool mine = label[from] == id || label[from] == 0;
                        piece.Alpha[to] = mine ? alpha[3 * from] / 255f : 0;
                    }
            }
            var kept = found.Where(p => p.Area >= least).ToList();
            kept.Sort((a, b) =>
            {
                int rowA = (Size - a.Bottom - a.High) / 128, rowB = (Size - b.Bottom - b.High) / 128;
                return rowA != rowB ? rowA.CompareTo(rowB) : a.Left.CompareTo(b.Left);
            });
            foreach (var piece in kept) piece.Point(new Vector2(0, 1));
            return kept.ToArray();
        }

        // Part of a sheet where a leaf hangs together with something else. The
        // corner and size are in sheet texels from the top left.
        internal static Sprite Crop(Source source, string folder, int x, int top, int wide, int high)
        {
            foreach (var piece in Cut(source, folder))
            {
                int left = x - piece.Left, bottom = Size - top - high - piece.Bottom;
                if (left < 0 || bottom < 0 || left + wide > piece.Wide || bottom + high > piece.High) continue;
                int n = wide * high;
                var part = new Sprite { Left = x, Bottom = Size - top - high, Wide = wide, High = high, Area = n,
                                        Colour = new Vector3[n], Slope = new Vector2[n], Alpha = new float[n] };
                for (int i = 0; i < n; i++)
                {
                    int from = (bottom + i / wide) * piece.Wide + left + i % wide;
                    part.Colour[i] = piece.Colour[from]; part.Slope[i] = piece.Slope[from]; part.Alpha[i] = piece.Alpha[from];
                }
                return part;
            }
            throw new ArgumentException("No piece covers that part of " + source.Asset);
        }

        // Say which way the piece grows on its sheet.
        internal Sprite Point(Vector2 along)
        {
            Along = Vector2.Normalize(along);
            float least = float.MaxValue, most = float.MinValue;
            for (int i = 0; i < Alpha.Length; i++)
            {
                if (Alpha[i] < .5f) continue;
                float t = Vector2.Dot(new Vector2(i % Wide, i / Wide), Along);
                least = MathF.Min(least, t); most = MathF.Max(most, t);
            }
            Length = most - least;
            var sum = Vector2.Zero; int count = 0;
            float weight = 0;
            for (int i = 0; i < Alpha.Length; i++)
            {
                sum += new Vector2(i % Wide, i / Wide) * Alpha[i]; weight += Alpha[i];
            }
            Middle = sum / weight; sum = Vector2.Zero;
            for (int i = 0; i < Alpha.Length; i++)
            {
                if (Alpha[i] < .5f) continue;
                var p = new Vector2(i % Wide, i / Wide);
                if (Vector2.Dot(p, Along) > least + .02f * Length + 1) continue;
                sum += p; count++;
            }
            Root = sum / Math.Max(1, count);
            return this;
        }
    }
}
