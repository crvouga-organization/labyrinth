using System;
using Labyrinth.Contracts;
using System.Runtime.CompilerServices;

namespace Labyrinth.World
{
    internal static class Geometry
    {
        internal static readonly Point East = new Point(1, 0), North = new Point(0, 1);
        internal static readonly Point[] Axes = { East, North, -East, -North };

        // Compass independent of the chosen harbor. Equal integer pairs are
        // visited once, avoiding platform-specific angular argument reduction.
        internal static readonly Point[] Bearings = Compass();
        static Point[] Compass()
        {
            var result = new Point[32];
            for (int i = 0; i < result.Length; i++)
            {
                Point n = Axes[i / 8];
                result[i] = (n * 4 + n.Right * (4 - i % 8)).Unit;
            }
            return result;
        }

        internal static Point Cardinal(Point p) =>
            Scalar.Abs(p.X) > Scalar.Abs(p.Z) ? (p.X > 0 ? East : -East) : (p.Z > 0 ? North : -North);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static int Round(float f) => Scalar.Floor(f + 0.5f);
        internal static Point Snap(Point p) => new Point(Round(p.X), Round(p.Z));
        internal static float Quantize(float f, int units) => Round(f * units) / (float)units;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static float Saturate(float value) => Rules.Clamp(value, 0, 1);
        internal static byte Fraction(float value) => (byte)Round(Saturate(value) * 255);
        internal static short Cm(float metres) => checked((short)Round(metres * 100));
        internal static float Segment(Point p, Point a, Point b)
        {
            Point d = b - a;
            return (p - a - d * Saturate((p - a).Dot(d) / Scalar.Max(0.0001f, d.Squared))).Length;
        }

        // Half-open triangles share the SW–NE edge and reproduce the values
        // at exact vertices, including negative coordinates.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void Triangle(float u, float v, int stride, out int offset,
                                      out float a, out float b, out float c)
        {
            offset = u > v ? 1 : stride;
            a = 1 - Scalar.Max(u, v);
            b = Scalar.Abs(u - v);
            c = Scalar.Min(u, v);
        }

        internal static float Signed(ulong seed, int key) => 2 * Rules.Unit(seed, (ulong)key) - 1;
        internal static float Noise(ulong key, Point p, float period)
        {
            float u = p.X / period, v = p.Z / period;
            int x = Scalar.Floor(u), z = Scalar.Floor(v);
            float a = Rules.Ease(u - x), b = Rules.Ease(v - z);
            int id = Corner(x, z);
            return Blend(Signed(key, id), Signed(key, id + 1),
                         Signed(key, id + 8192), Signed(key, id + 8193), a, b);
        }

        static int Corner(int x, int z) => (z + 4096) * 8192 + x + 4096;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Blend(float sw, float se, float nw, float ne, float a, float b)
        {
            float south = sw * (1 - a) + se * a;
            float north = nw * (1 - a) + ne * a;
            return south * (1 - b) + north * b;
        }

        // Uplift samples the same square grid in every direction. Resolve
        // each lattice corner and each axis weight once per wavelength.
        internal sealed class NoiseGrid
        {
            readonly int[] cell = new int[Terrain.Size];
            readonly float[] weight = new float[Terrain.Size];
            readonly int stride;
            readonly float[] values;

            internal NoiseGrid(ulong key, float period, float scale)
            {
                int first = 0;
                for (int i = 0; i < Terrain.Size; i++)
                {
                    float u = Terrain.At(i).X * scale / period;
                    int x = Scalar.Floor(u);
                    if (i == 0) first = x;
                    cell[i] = x - first;
                    weight[i] = Rules.Ease(u - x);
                }
                stride = cell[Terrain.Size - 1] + 2;
                values = new float[stride * stride];
                for (int z = 0; z < stride; z++)
                for (int x = 0; x < stride; x++)
                    values[z * stride + x] = Signed(key, Corner(first + x, first + z));
            }

            internal float this[int x, int z]
            {
                get
                {
                    int i = cell[z] * stride + cell[x];
                    return Blend(values[i], values[i + 1], values[i + stride], values[i + stride + 1],
                                 weight[x], weight[z]);
                }
            }
        }
    }

    // Put the signed priority (including negative bed elevations) in the
    // high word. The vertex index in the low word breaks ties as before.
    // Only the position table needs space for every vertex on the map.
    internal sealed class Frontier
    {
        readonly int[] slot;
        long[] heap;
        internal int Capacity => slot.Length;
        internal int Count { get; private set; }

        internal Frontier(int capacity)
        {
            slot = new int[capacity];
            heap = new long[Scalar.Min(capacity + 1, 1024)];
        }

        static int Vertex(long key) => unchecked((int)key);

        void Put(int at, long key)
        {
            heap[at] = key;
            slot[Vertex(key)] = at;
        }

        internal void Clear()
        {
            while (Count > 0) slot[Vertex(heap[Count--])] = 0;
        }

        internal void Offer(int node, int priority)
        {
            long key = ((long)priority << 32) | (uint)node;
            int i = slot[node];
            if (i == 0)
            {
                i = ++Count;
                if (i == heap.Length) Array.Resize(ref heap, Scalar.Min(Capacity + 1, heap.Length * 2));
            }
            else if (key >= heap[i]) return;
            while (i > 1 && key < heap[i / 2])
            {
                Put(i, heap[i / 2]);
                i /= 2;
            }
            Put(i, key);
        }

        internal int Take()
        {
            int first = Vertex(heap[1]);
            long last = heap[Count--];
            slot[first] = 0;
            if (Count == 0) return first;
            int i = 1;
            while (2 * i <= Count)
            {
                int next = 2 * i;
                if (next < Count && heap[next + 1] < heap[next]) next++;
                if (heap[next] >= last) break;
                Put(i, heap[next]);
                i = next;
            }
            Put(i, last);
            return first;
        }
    }
}
