using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Scanning
{
    // Reads the finished pack the way the game does, so pictures and checks
    // judge the shipped bytes and not the working copy.
    sealed class Packed
    {
        internal readonly ScanPack Pack;
        readonly byte[][][] texels;        // map, page: first mip

        internal Packed(byte[] bytes)
        {
            Pack = new ScanPack(bytes);
            var all = new byte[2][][]; all[0] = new byte[Pack.Pages][]; all[1] = new byte[Pack.Pages][];
            Parallel.For(0, 2 * Pack.Pages, Paint.Threads, i => all[i % 2][i / 2] = Decode(i % 2, i / 2));
            texels = all;
        }

        // Opened, packed for the graphics card and read back.
        byte[] Decode(int map, int page)
        {
            var stream = Pack.Open(map, page);
            foreach (bool _ in stream.Decode()) { }
            int side = Pack.PageSize; var rgba = new byte[side * side * 4];
            var packer = map == 0 ? new SurfaceBlocks(.6f, 1, .4f, .6f) : new SurfaceBlocks(1, 1, .7f, .45f);
            var rows = new int[4]; var block = new byte[16]; var open = new byte[64];
            for (int y = 0; y < side; y += 4)
                for (int x = 0; x < side; x += 4)
                {
                    for (int k = 0; k < 4; k++) rows[k] = 4 * ((y + k) * side + x);
                    packer.Pack(stream.Texels, rows, block, 0);
                    Block.Read(block, 0, open);
                    for (int k = 0; k < 4; k++) Buffer.BlockCopy(open, 16 * k, rgba, rows[k], 16);
                }
            return rgba;
        }

        internal ISurface Level(int part, int level) => new Seen(this, part, level);

        internal static Vector3 Direction(sbyte x, sbyte z)
        {
            float a = x / 127f, b = z / 127f, y = 1 - MathF.Abs(a) - MathF.Abs(b), t = MathF.Max(-y, 0);
            return Vector3.Normalize(new Vector3(a + (a >= 0 ? -t : t), y, b + (b >= 0 ? -t : t)));
        }

        sealed class Seen : ISurface
        {
            readonly Vector3[] p, n, g; readonly Vector2[] t; readonly ushort[] index; readonly byte[] a, b; readonly int side;
            public Tree Tree { get; }
            public bool Leaves { get; }

            internal Seen(Packed from, int part, int level)
            {
                var item = from.Pack.Part(part); var l = item.Levels[level]; var scan = Scans.At(part);
                Vector3 lo = new(scan.MinX, scan.MinY, scan.MinZ), size = new Vector3(scan.MaxX, scan.MaxY, scan.MaxZ) - lo;
                p = l.Corners.Select(c => lo + size * new Vector3(c.X, c.Y, c.Z) / 65535f).ToArray();
                n = l.Corners.Select(c => Direction(c.NormalX, c.NormalY)).ToArray();
                g = l.Corners.Select(c => Direction(c.TangentX, c.TangentY)).ToArray();
                t = l.Corners.Select(c => new Vector2(c.U, c.V) / 65535f).ToArray();
                index = l.Indices; Leaves = scan.Cutout; side = from.Pack.PageSize;
                a = from.texels[0][item.Page]; b = from.texels[1][item.Page];
                Tree = new Tree(p, index.Select(i => (int)i).ToArray());
            }

            Vector4 Read(byte[] map, int f, float u, float v, bool gamma)
            {
                var uv = (t[index[3 * f]] * (1 - u - v) + t[index[3 * f + 1]] * u + t[index[3 * f + 2]] * v) * side - new Vector2(.5f);
                int x = (int)MathF.Floor(uv.X), y = (int)MathF.Floor(uv.Y); float fx = uv.X - x, fy = uv.Y - y;
                Vector4 At(int px, int py)
                {
                    int i = 4 * (Math.Clamp(py, 0, side - 1) * side + Math.Clamp(px, 0, side - 1));
                    return gamma ? new Vector4(Image.ToLinear[map[i]], Image.ToLinear[map[i + 1]], Image.ToLinear[map[i + 2]], map[i + 3] / 255f)
                        : new Vector4(map[i], map[i + 1], map[i + 2], map[i + 3]) / 255f;
                }
                return Vector4.Lerp(Vector4.Lerp(At(x, y), At(x + 1, y), fx), Vector4.Lerp(At(x, y + 1), At(x + 1, y + 1), fx), fy);
            }

            public bool Solid(int f, float u, float v) => !Leaves || Read(a, f, u, v, true).W >= .5f;
            public Vector3 Flat(int f) => Vector3.Normalize(Vector3.Cross(p[index[3 * f + 1]] - p[index[3 * f]], p[index[3 * f + 2]] - p[index[3 * f]]));

            public Sample At(int f, float u, float v)
            {
                int i = index[3 * f], j = index[3 * f + 1], k = index[3 * f + 2];
                var up = Vector3.Normalize(n[i] * (1 - u - v) + n[j] * u + n[k] * v);
                var side = g[i] * (1 - u - v) + g[j] * u + g[k] * v;
                side = Vector3.Normalize(side - up * Vector3.Dot(up, side));
                var c = Read(a, f, u, v, true); var m = Read(b, f, u, v, false);
                float x = m.X * 2 - 1, y = m.Y * 2 - 1, z = MathF.Sqrt(MathF.Max(0, 1 - x * x - y * y));
                return new Sample { Colour = new Vector3(c.X, c.Y, c.Z), Alpha = c.W, Roughness = m.Z, Shade = m.W,
                    Normal = Vector3.Normalize(side * x + Vector3.Cross(up, side) * y + up * z) };
            }
        }
    }
}
