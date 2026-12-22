using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // One corner of what grows on stone. LabyrinthMantle.shader reads it.
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal readonly struct MantleCorner
    {
        public const int Bytes = 28;
        public readonly Vector3 Position;
        // Facing, then what it wears: a leaf page, or a scan from Mantle.Scan on.
        readonly uint normal;
        // Open sky, give in the wind, a draw of the sprig, metres until it is gone.
        readonly uint facts;
        readonly uint uv;
        // Dye as square roots of a quarter, then how much of the young growth is lost.
        readonly uint dye;

        public MantleCorner(Vector3 at, Vector3 facing, int wears, float u, float v, in Sprig s, float sway)
        {
            Position = at;
            normal = Signed(facing.X) | Signed(facing.Y) << 8 | Signed(facing.Z) << 16 | (uint)wears << 24;
            facts = Byte(s.Sky) | Byte(sway) << 8 | Byte(s.Draw) << 16 | Byte(s.Reach / Mantle.Far) << 24;
            uv = Short(u) | Short(v) << 16;
            dye = Byte(Sqrt(s.Dye.X * .25f)) | Byte(Sqrt(s.Dye.Y * .25f)) << 8 | Byte(Sqrt(s.Dye.Z * .25f)) << 16 | Byte(s.Lost) << 24;
        }

        MantleCorner(in MantleCorner from, Vector3 by) { this = from; Position += by; }
        public MantleCorner Moved(Vector3 by) => new MantleCorner(this, by);
        public int Wears => (int)(normal >> 24);
        public Vector3 Facing => new Vector3((sbyte)normal, (sbyte)(normal >> 8), (sbyte)(normal >> 16)) / 127f;
        static uint Signed(float v) => (uint)(int)Round(Rules.Clamp(v, -1, 1) * 127) & 255;
        static uint Byte(float v) => (uint)Round(Rules.Clamp(v, 0, 1) * 255);
        static uint Short(float v) => (uint)Round(Rules.Clamp(v / Mantle.Tiles, 0, 1) * 65535);
    }

    // What the corners of one leaf card, twig or face have in common.
    internal struct Sprig
    {
        public Vector3 Dye;
        public float Sky, Sway, Draw, Reach, Lost;
        public Sprig(Vector3 dye, float sky, float draw)
        {
            Dye = dye; Sky = sky; Draw = draw; Sway = 0; Reach = Mantle.Far; Lost = 0;
        }
    }

    // Draws in a row from one seed, the same on every machine.
    internal struct Luck
    {
        readonly ulong seed;
        ulong n;
        public Luck(ulong seed) { this.seed = seed; n = 0; }
        public float Roll() => Rules.Unit(seed, ++n);
        public float Between(float a, float b) => a + (b - a) * Roll();
        // Mostly near the middle, never past one.
        public float Bell() => (Roll() + Roll() + Roll()) * (2f / 3) - 1;
        public int Pick(int count) => Math.Min(count - 1, (int)(Roll() * count));
    }

    // A set of growth in one mesh: cards cut from the leaf pages, stems and
    // roots in scanned bark, and the closed faces of hedges.
    internal sealed partial class Mantle
    {
        public const float Tiles = 16, Far = 64;
        public const int Scan = 64;
        internal static readonly Vector3 Up = Vector3.UnitY;

        public readonly List<MantleCorner> Corners = new List<MantleCorner>();
        public readonly List<int> Faces = new List<int>();
        public bool Empty => Faces.Count == 0;

        int Corner(Vector3 at, Vector3 facing, int wears, float u, float v, in Sprig s, float sway = 0)
        {
            Corners.Add(new MantleCorner(at, facing, wears, u, v, s, sway));
            return Corners.Count - 1;
        }

        void Face(int a, int b, int c) { Faces.Add(a); Faces.Add(b); Faces.Add(c); }

        // One cutout, rooted at the middle of its lower edge. A swell lifts its
        // middle towards the eye, so that light runs over it as over a bush.
        public void Card(int cell, Vector3 root, Vector3 along, Vector3 across, Vector3 facing, float size, float swell, in Sprig s)
        {
            ref readonly var c = ref Leaves.At(cell);
            // Ivy fills its cell, so a plain square does. Others are cut close.
            var edge = c.Kind == LeafKind.Ivy ? Square : Leaves.Outline(cell);
            float wide = c.Width * size, high = c.Height * size;
            int n = edge.Length / 2, first = Corners.Count;
            float mx = 0, my = 0;
            for (int i = 0; i < n; i++) { mx += edge[2 * i]; my += edge[2 * i + 1]; }
            mx /= n * 255; my /= n * 255;
            if (swell > 0)
                Corner(root + across * ((mx - .5f) * wide) + along * (my * high) + facing * swell, facing, c.Slice,
                    c.U0 + (c.U1 - c.U0) * mx, c.V0 + (c.V1 - c.V0) * my, s, s.Sway * my);
            for (int i = 0; i < n; i++)
            {
                float x = edge[2 * i] / 255f, y = edge[2 * i + 1] / 255f;
                var off = across * (x - mx) + along * (y - my);
                Corner(root + across * ((x - .5f) * wide) + along * (y * high), swell > 0 ? Vector3.Normalize(facing + off * .9f) : facing, c.Slice,
                    c.U0 + (c.U1 - c.U0) * x, c.V0 + (c.V1 - c.V0) * y, s, s.Sway * y);
            }
            if (swell > 0) for (int i = 0; i < n; i++) Face(first, first + 1 + i, first + 1 + (i + 1) % n);
            else for (int i = 1; i + 1 < n; i++) Face(first, first + i, first + i + 1);
        }

        static readonly byte[] Square = { 0, 0, 255, 0, 255, 255, 0, 255 };

        // A stem or a root through the points, in bark. uv in metres. One that
        // clings to a wall has no back, and none of it is made inside a hedge.
        public void Tube(List<Vector3> path, float from, float to, int sides, Skin bark, in Sprig s, WallFace wall = null)
        {
            int n = path.Count;
            if (n < 2) return;
            if (wall != null) { Clinging(path, from, to, (sides + 1) / 2, bark, s, wall); return; }
            Vector3 way = Vector3.Normalize(path[1] - path[0]);
            var side = Vector3.Normalize(Vector3.Cross(way, Abs(way.Y) < .9f ? Up : Vector3.UnitX));
            float run = 0, turn = Max(.12f, 2 * PI * (from + to) * .5f);
            int before = -1;
            for (int k = 0; k < n; k++)
            {
                if (k > 0) { run += (path[k] - path[k - 1]).Length(); way = Vector3.Normalize(path[Math.Min(n - 1, k + 1)] - path[k - 1]); }
                side = Vector3.Normalize(side - way * Vector3.Dot(side, way));
                var other = Vector3.Cross(way, side);
                float r = from + (to - from) * k / (n - 1);
                int first = Corners.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float a = 2 * PI * i / sides;
                    var off = side * Cos(a) + other * Sin(a);
                    Corner(path[k] + off * r, off, Scan + (int)bark, turn * i / sides, run % Tiles, s);
                }
                if (before >= 0)
                    for (int i = 0; i < sides; i++) { Face(before + i, before + i + 1, first + i + 1); Face(before + i, first + i + 1, first + i); }
                before = first;
            }
        }

        // The seen half of a stem, turned towards whoever looks at the wall. Where
        // it comes over the coping, that is up.
        void Clinging(List<Vector3> path, float from, float to, int sides, Skin bark, in Sprig s, WallFace wall)
        {
            const float arc = 1.75f;
            int n = path.Count, before = -1;
            float run = 0, turn = Max(.12f, 2 * PI * (from + to) * .5f) * arc / PI;
            bool Lost(int k) => k < 0 || k >= n || wall.Hedges.Count > 0 && Hidden(wall, path[k] + wall.Out * (from + (to - from) * k / (n - 1)));
            bool last = true, here = Lost(0);
            for (int k = 0; k < n; k++)
            {
                if (k > 0) run += (path[k] - path[k - 1]).Length();
                bool next = Lost(k + 1);
                if (here && last && next) { before = -1; last = here; here = next; continue; }
                var way = Vector3.Normalize(path[Math.Min(n - 1, k + 1)] - path[Math.Max(0, k - 1)]);
                var front = wall.Out - way * Vector3.Dot(wall.Out, way);
                if (front.LengthSquared() < .12f) front = Up - way * way.Y;
                front = Vector3.Normalize(front);
                var side = Vector3.Cross(way, front);
                float r = from + (to - from) * k / (n - 1);
                int first = Corners.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float a = arc * (2f * i / sides - 1);
                    var off = front * Cos(a) + side * Sin(a);
                    Corner(path[k] + off * r, off, Scan + (int)bark, turn * i / sides, run % Tiles, s);
                }
                if (before >= 0 && !(last && here))
                    for (int i = 0; i < sides; i++) { Face(before + i, before + i + 1, first + i + 1); Face(before + i, first + i + 1, first + i); }
                before = first;
                last = here; here = next;
            }
        }

        // Smooth noise in space, 0 to 1. Metres times whatever detail is asked.
        internal static float Field(Vector3 p, uint seed)
        {
            int x = (int)Floor(p.X), y = (int)Floor(p.Y), z = (int)Floor(p.Z);
            float u = p.X - x, v = p.Y - y, w = p.Z - z;
            u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v); w = w * w * (3 - 2 * w);
            float At(int i, int j, int k)
            {
                uint h = unchecked((uint)(x + i) * 374761393u + (uint)(y + j) * 668265263u + (uint)(z + k) * 2147483647u + seed * 1274126177u);
                h = unchecked((h ^ h >> 13) * 1274126177u);
                return ((h ^ h >> 16) & 0xffff) / 65535f;
            }
            float Row(int j, int k) => At(0, j, k) + (At(1, j, k) - At(0, j, k)) * u;
            float Sheet(int k) => Row(0, k) + (Row(1, k) - Row(0, k)) * v;
            float a = Sheet(0);
            return a + (Sheet(1) - a) * w;
        }
    }
}
