using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Scanning
{
    // Lays every painting on shared pages and writes the pack. A part keeps to
    // one page, so one draw needs one layer. Places are multiples of 32 texels:
    // the first six mips never mix two parts.
    static class Pages
    {
        internal const int Size = 1024, Mips = 7, Unit = 32;
        sealed class Page { internal readonly bool[,] Used = new bool[Size / Unit, Size / Unit]; internal readonly List<(Canvas Canvas, int X, int Y)> Items = new(); }

        static bool Seat(Page page, int w, int h, out int px, out int py)
        {
            int cw = Math.Max(1, w / Unit), ch = Math.Max(1, h / Unit), n = Size / Unit, step = (cw | ch) & -(cw | ch);
            for (int y = 0; y + ch <= n; y += step)
                for (int x = 0; x + cw <= n; x += step)
                {
                    bool free = true;
                    for (int j = 0; j < ch && free; j++) for (int i = 0; i < cw && free; i++) free = !page.Used[y + j, x + i];
                    if (!free) continue;
                    for (int j = 0; j < ch; j++) for (int i = 0; i < cw; i++) page.Used[y + j, x + i] = true;
                    px = x * Unit; py = y * Unit;
                    return true;
                }
            px = py = 0;
            return false;
        }

        internal static byte[] Write(IReadOnlyList<Part> parts, out string report)
        {
            var pages = new List<Page>();
            var home = new int[parts.Count];
            var at = new Dictionary<Canvas, (int X, int Y)>();
            // Parts that share a painting are seated together.
            var groups = Enumerable.Range(0, parts.Count).GroupBy(i => parts[i].Canvases[0]).OrderByDescending(g => g.SelectMany(i => parts[i].Canvases).Distinct().Sum(c => c.W * c.H)).ThenBy(g => g.Min()).ToList();
            foreach (var group in groups)
            {
                var canvases = group.SelectMany(i => parts[i].Canvases).Distinct().OrderByDescending(c => c.W * c.H).ToList();
                int seat = -1;
                for (int p = 0; seat < 0; p++)
                {
                    if (p == pages.Count) pages.Add(new Page());
                    var before = (bool[,])pages[p].Used.Clone();
                    var placed = new List<(Canvas, int, int)>();
                    foreach (var c in canvases)
                    {
                        if (!Seat(pages[p], c.W, c.H, out int x, out int y)) break;
                        placed.Add((c, x, y));
                    }
                    if (placed.Count < canvases.Count) { Array.Copy(before, pages[p].Used, before.Length); continue; }
                    pages[p].Items.AddRange(placed);
                    foreach (var (c, x, y) in placed) at.Add(c, (x, y));
                    seat = p;
                }
                foreach (int i in group) home[i] = seat;
            }

            var pictures = new byte[pages.Count][][];
            for (int p = 0; p < pages.Count; p++) pictures[p] = Encode(pages[p]);

            using var file = new MemoryStream();
            using var write = new BinaryWriter(file);
            var starts = new List<int>();
            write.Write(Encoding.ASCII.GetBytes(ScanPack.Tag));
            write.Write(pages.Count); write.Write(Size); write.Write(Mips); write.Write(parts.Count); write.Write(0);
            for (int i = 0; i < parts.Count + 2 * pages.Count; i++) write.Write(0);
            for (int i = 0; i < parts.Count; i++)
            {
                starts.Add((int)file.Position);
                write.Write(home[i]); write.Write(parts[i].Levels.Count);
                for (int l = 0; l < parts[i].Levels.Count; l++)
                    Shape(write, parts[i], parts[i].Levels[l], at[parts[i].Canvases[parts[i].Paint[l]]]);
            }
            int start = (int)file.Position;
            foreach (var page in pictures) foreach (var picture in page) { starts.Add((int)file.Position); write.Write(picture); }
            write.Flush();
            var bytes = file.ToArray();
            void Put(int where, int value) => BitConverter.TryWriteBytes(bytes.AsSpan(where), value);
            Put(24, bytes.Length);
            for (int i = 0; i < starts.Count; i++) Put(28 + 4 * i, starts[i]);
            Console.WriteLine("pages " + string.Join(", ", pictures.Select(p => $"{p[0].Length / 1024}+{p[1].Length / 1024} kB")));
            double used = pages.Sum(p => p.Used.Cast<bool>().Count(u => u)) / (double)(pages.Count * Size / Unit * Size / Unit);
            report = $"{parts.Count} parts, {pages.Count} pages ({used:P0} taken), {start} bytes of shapes, {bytes.Length - start} bytes of texture, {bytes.Length} in all";
            return bytes;
        }

        static sbyte Signed(float v) => (sbyte)Math.Clamp((int)MathF.Round(v * 127), -127, 127);

        internal static (sbyte, sbyte) Octahedral(Vector3 n)
        {
            n /= MathF.Abs(n.X) + MathF.Abs(n.Y) + MathF.Abs(n.Z);
            if (n.Y < 0) (n.X, n.Z) = ((1 - MathF.Abs(n.Z)) * (n.X < 0 ? -1 : 1), (1 - MathF.Abs(n.X)) * (n.Z < 0 ? -1 : 1));
            return (Signed(n.X), Signed(n.Z));
        }

        static void Shape(BinaryWriter write, Part part, Level l, (int X, int Y) at)
        {
            var (index, order) = Order(l.I, l.P.Length);
            int n = order.Length;
            var size = part.Max - part.Min;
            static ushort Share(float v) => (ushort)Math.Clamp((int)MathF.Round(v * 65535), 0, 65535);
            static byte Byte(float v) => (byte)Math.Clamp((int)(v * 255 + .5f), 0, 255);
            var fields = new byte[18][];
            for (int f = 0; f < fields.Length; f++) fields[f] = new byte[n];
            var last = new int[13];
            for (int i = 0; i < n; i++)
            {
                int v = order[i];
                var p = (l.P[v] - part.Min) / size;
                var (nx, ny) = Octahedral(l.N[v]); var (tx, ty) = Octahedral(l.G[v]);
                var wide = new int[] { Share(p.X), Share(p.Y), Share(p.Z), Share((at.X + l.T[v].X) / Size), Share(1 - (at.Y + l.T[v].Y) / Size) };
                var narrow = new int[] { (byte)nx, (byte)ny, (byte)tx, (byte)ty, Byte(l.C[v].X), Byte(l.C[v].Y), Byte(l.C[v].Z), Byte(l.C[v].W) };
                for (int k = 0; k < 5; k++)
                {
                    short step = (short)(wide[k] - last[k]); last[k] = wide[k];
                    ushort coded = (ushort)(step << 1 ^ step >> 15);
                    fields[2 * k][i] = (byte)coded; fields[2 * k + 1][i] = (byte)(coded >> 8);
                }
                for (int k = 0; k < 8; k++) { fields[10 + k][i] = (byte)(narrow[k] - last[5 + k]); last[5 + k] = narrow[k]; }
            }
            write.Write(n); write.Write(index.Length); write.Write((int)MathF.Round(l.Error * 1e6f));
            foreach (var f in fields) write.Write(f);
            var low = new byte[index.Length]; var high = new byte[index.Length];
            int from = 0;
            for (int i = 0; i < index.Length; i++)
            {
                short step = (short)(index[i] - from); from = index[i];
                ushort coded = (ushort)(step << 1 ^ step >> 15);
                low[i] = (byte)coded; high[i] = (byte)(coded >> 8);
            }
            write.Write(low); write.Write(high);
        }

        // Triangles follow each other through a small cache of corners, and
        // corners are stored as they are first used (after Forsyth, "Linear-Speed
        // Vertex Cache Optimisation", 2006).
        internal static (int[] Index, int[] Order) Order(int[] index, int count)
        {
            int faces = index.Length / 3;
            var around = new List<int>[count];
            for (int c = 0; c < index.Length; c++) (around[index[c]] ??= new List<int>()).Add(c / 3);
            var left = around.Select(a => a?.Count ?? 0).ToArray();
            var cache = new List<int>(); var done = new bool[faces];
            float Score(int v)
            {
                if (left[v] == 0) return -1;
                int place = cache.IndexOf(v);
                float s = place < 0 ? 0 : place < 3 ? .75f : MathF.Pow(1 - (place - 3) / 29f, 1.5f);
                return s + 2 * MathF.Pow(left[v], -.5f);
            }
            var result = new List<int>(index.Length); int scan = 0;
            while (result.Count < index.Length)
            {
                int best = -1; float most = -1;
                foreach (int v in cache)
                    foreach (int f in around[v])
                    {
                        if (done[f]) continue;
                        float s = Score(index[3 * f]) + Score(index[3 * f + 1]) + Score(index[3 * f + 2]);
                        if (s > most || s == most && f < best) { most = s; best = f; }
                    }
                if (best < 0) { while (done[scan]) scan++; best = scan; }
                done[best] = true;
                for (int k = 0; k < 3; k++)
                {
                    int v = index[3 * best + k];
                    result.Add(v); left[v]--; cache.Remove(v); cache.Insert(0, v);
                }
                if (cache.Count > 32) cache.RemoveRange(32, cache.Count - 32);
            }
            var map = new int[count]; Array.Fill(map, -1);
            var order = new List<int>();
            for (int i = 0; i < result.Count; i++)
            {
                if (map[result[i]] < 0) { map[result[i]] = order.Count; order.Add(result[i]); }
                result[i] = map[result[i]];
            }
            return (result.ToArray(), order.ToArray());
        }

        sealed class Layer
        {
            internal readonly int Side;
            internal readonly Vector4[] Colour;        // premultiplied linear, alpha
            internal readonly Vector3[] Normal;        // mean, unnormalized
            internal readonly float[] Rough, Shade;    // roughness to the fourth
            internal Layer(int side) { Side = side; Colour = new Vector4[side * side]; Normal = new Vector3[side * side]; Rough = new float[side * side]; Shade = new float[side * side]; }
        }

        // How finely each channel is kept: light finely, tint coarsely, and
        // cutouts without grain, which would leave specks around the leaves.
        static readonly Labyrinth.Materials.SurfaceGrade[] ColourGrades =
            { new(2.4f, 1.6f), new(3f, 1.5f, true), new(3f, 1.5f, true), new(12f, 2f, false, 0) };
        static readonly Labyrinth.Materials.SurfaceGrade[] SlopeGrades =
            { new(4.4f, 2.4f), new(4.4f, 2.4f), new(8f, 3f), new(9f, 3f) };

        static byte[][] Encode(Page page)
        {
            var colour = new byte[(int)Math.Log2(Size) + 1][]; var slope = new byte[colour.Length][];
            var layer = new Layer(Size);
            Array.Fill(layer.Colour, new Vector4(.05f, .05f, .04f, 1)); Array.Fill(layer.Normal, Vector3.UnitZ);
            Array.Fill(layer.Rough, .5f); Array.Fill(layer.Shade, 1);
            foreach (var (c, px, py) in page.Items)
                for (int y = 0; y < c.H; y++)
                    for (int x = 0; x < c.W; x++)
                    {
                        // The first row in memory is the bottom of the picture.
                        int from = y * c.W + x, to = (Size - 1 - py - y) * Size + px + x;
                        float a = c.Alpha[from], weight = MathF.Max(a, 1e-3f);
                        layer.Colour[to] = new Vector4(c.Colour[from] * weight, a);
                        layer.Normal[to] = c.Normal[from]; layer.Rough[to] = MathF.Pow(c.Rough[from], 4); layer.Shade[to] = c.Shade[from];
                    }
            Calm(layer, page);
            var cover = page.Items.Select(i => i.Canvas.Alpha.Any(a => a < .5f) ? Cover(layer, i, 0, 1) : -1).ToArray();
            for (int mip = 0; mip < colour.Length; mip++)
            {
                if (mip > 0) layer = Half(layer);
                int side = layer.Side;
                byte[] a = new byte[side * side * 4], b = new byte[side * side * 4];
                var gain = new float[side * side]; Array.Fill(gain, 1);
                for (int i = 0; i < page.Items.Count; i++)
                {
                    if (cover[i] < 0 || mip == 0) continue;
                    // Leaves keep the area they cover instead of thinning out.
                    float lo = .5f, hi = 6;
                    for (int k = 0; k < 18; k++) { float mid = (lo + hi) / 2; if (Cover(layer, page.Items[i], mip, mid) < cover[i]) lo = mid; else hi = mid; }
                    Visit(page.Items[i], mip, side, at => gain[at] = hi);
                }
                for (int i = 0; i < side * side; i++)
                {
                    var c = layer.Colour[i]; float w = MathF.Max(c.W, 1e-3f);
                    var n = layer.Normal[i]; float length = MathF.Min(1, n.Length()); n /= MathF.Max(1e-4f, length);
                    float spread = length > .9999f ? 0 : (1 - length * length) / (length * (3 - length * length));
                    a[4 * i] = Image.ToGamma(c.X / w); a[4 * i + 1] = Image.ToGamma(c.Y / w); a[4 * i + 2] = Image.ToGamma(c.Z / w);
                    a[4 * i + 3] = (byte)Math.Clamp((int)(c.W * gain[i] * 255 + .5f), 0, 255);
                    b[4 * i] = Unit8(n.X * .5f + .5f); b[4 * i + 1] = Unit8(n.Y * .5f + .5f);
                    b[4 * i + 2] = Unit8(MathF.Pow(MathF.Min(1, layer.Rough[i] + spread), .25f)); b[4 * i + 3] = Unit8(layer.Shade[i]);
                }
                colour[mip] = a; slope[mip] = b;
            }
            return new[] { Labyrinth.Materials.SurfaceWriter.Write(colour, Size, true, ColourGrades, 1), Labyrinth.Materials.SurfaceWriter.Write(slope, Size, false, SlopeGrades, 1) };
        }

        // What no level ever reads costs download all the same. Beyond a few
        // texels from the paint, keep only the broad local mean.
        static void Calm(Layer l, Page page)
        {
            var near = new bool[Size * Size];
            foreach (var (c, px, py) in page.Items)
                for (int y = 0; y < c.H; y++)
                    for (int x = 0; x < c.W; x++)
                    {
                        if (!c.Full[y * c.W + x]) continue;
                        for (int dy = -3; dy <= 3; dy++)
                            for (int dx = -3; dx <= 3; dx++)
                            {
                                int qx = x + dx, qy = y + dy;
                                if (qx >= 0 && qy >= 0 && qx < c.W && qy < c.H) near[(Size - 1 - py - qy) * Size + px + qx] = true;
                            }
                    }
            var levels = new List<(Vector3 C, Vector3 N, float R, float S, float W)[]>();
            var first = new (Vector3 C, Vector3 N, float R, float S, float W)[Size * Size];
            for (int i = 0; i < near.Length; i++) if (near[i]) { var c = l.Colour[i]; first[i] = (new Vector3(c.X, c.Y, c.Z) / MathF.Max(c.W, 1e-3f), l.Normal[i], l.Rough[i], l.Shade[i], 1); }
            levels.Add(first);
            for (int side = Size / 2; side > 0; side /= 2)
            {
                var from = levels[^1]; var to = new (Vector3 C, Vector3 N, float R, float S, float W)[side * side];
                for (int i = 0; i < from.Length; i++)
                {
                    int at = i / (2 * side) / 2 * side + i % (2 * side) / 2; var f = from[i]; ref var t = ref to[at];
                    t = (t.C + f.C * f.W, t.N + f.N * f.W, t.R + f.R * f.W, t.S + f.S * f.W, t.W + f.W);
                }
                for (int i = 0; i < to.Length; i++) if (to[i].W > 0) { ref var t = ref to[i]; t = (t.C / t.W, t.N / t.W, t.R / t.W, t.S / t.W, 1); }
                levels.Add(to);
            }
            // Fill each level's gaps from the coarser one, blended between its texels.
            for (int k = levels.Count - 2, side = 2; k >= 0; k--, side *= 2)
            {
                var up = levels[k + 1]; var to = levels[k]; int half = side / 2;
                for (int i = 0; i < to.Length; i++)
                {
                    if (to[i].W > 0) continue;
                    float x = Math.Clamp((i % side + .5f) / 2 - .5f, 0, half - 1), y = Math.Clamp((i / side + .5f) / 2 - .5f, 0, half - 1);
                    int x0 = (int)x, y0 = (int)y, x1 = Math.Min(x0 + 1, half - 1), y1 = Math.Min(y0 + 1, half - 1); float fx = x - x0, fy = y - y0;
                    var a = up[y0 * half + x0]; var b = up[y0 * half + x1]; var c = up[y1 * half + x0]; var d = up[y1 * half + x1];
                    float wa = (1 - fx) * (1 - fy), wb = fx * (1 - fy), wc = (1 - fx) * fy, wd = fx * fy;
                    to[i] = (a.C * wa + b.C * wb + c.C * wc + d.C * wd, a.N * wa + b.N * wb + c.N * wc + d.N * wd, a.R * wa + b.R * wb + c.R * wc + d.R * wd, a.S * wa + b.S * wb + c.S * wc + d.S * wd, 1);
                }
            }
            for (int i = 0; i < near.Length; i++)
            {
                if (near[i]) continue;
                var f = first[i]; float a = l.Colour[i].W;
                l.Colour[i] = new Vector4(f.C * MathF.Max(a, 1e-3f), a); l.Normal[i] = f.N.LengthSquared() > 1e-6f ? Vector3.Normalize(f.N) : Vector3.UnitZ; l.Rough[i] = f.R; l.Shade[i] = f.S;
            }
        }

        static byte Unit8(float v) => (byte)Math.Clamp((int)(v * 255 + .5f), 0, 255);

        static void Visit((Canvas Canvas, int X, int Y) item, int mip, int side, Action<int> visit)
        {
            int w = Math.Max(1, item.Canvas.W >> mip), h = Math.Max(1, item.Canvas.H >> mip), x0 = item.X >> mip, y0 = side - (item.Y >> mip) - h;
            for (int y = y0; y < y0 + h; y++) for (int x = x0; x < x0 + w; x++) if (y >= 0 && x < side) visit(y * side + x);
        }

        static float Cover(Layer l, (Canvas Canvas, int X, int Y) item, int mip, float gain)
        {
            int solid = 0, all = 0;
            Visit(item, mip, l.Side, at => { all++; if (l.Colour[at].W * gain >= .5f) solid++; });
            return solid / (float)Math.Max(1, all);
        }

        static Layer Half(Layer l)
        {
            var next = new Layer(l.Side / 2);
            for (int y = 0; y < next.Side; y++)
                for (int x = 0; x < next.Side; x++)
                {
                    int to = y * next.Side + x; float weight = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        int at = (2 * y + (k >> 1)) * l.Side + 2 * x + (k & 1);
                        float w = MathF.Max(l.Colour[at].W, 1e-3f);
                        next.Colour[to] += l.Colour[at] / 4;
                        next.Normal[to] += l.Normal[at] * w; next.Rough[to] += l.Rough[at] * w; next.Shade[to] += l.Shade[at] * w; weight += w;
                    }
                    next.Normal[to] /= weight; next.Rough[to] /= weight; next.Shade[to] /= weight;
                }
            return next;
        }

        // The C# table the authority and the renderer share.
        internal static string Table(IReadOnlyList<Part> parts)
        {
            static string F(float v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "f";
            var text = new StringBuilder("namespace Labyrinth.Contracts\n{\n    // Generated by tools/scans. Change the recipe, not this table.\n    public static partial class Scans\n    {\n        static readonly Scan[] Table =\n        {\n");
            foreach (var p in parts)
            {
                bool cut = p.Canvases[0].Alpha.Any(a => a < .5f);
                text.Append($"            new Scan(\"{p.Recipe.Name}\", ScanKind.{p.Recipe.Kind}, {F(p.Min.X)}, {F(p.Min.Y)}, {F(p.Min.Z)}, {F(p.Max.X)}, {F(p.Max.Y)}, {F(p.Max.Z)}, {F(p.Radius)}, {(cut ? "true" : "false")}, {string.Join(", ", p.Levels.Select(l => l.Triangles))}),\n");
            }
            return text.Append("        };\n    }\n}\n").ToString();
        }

        // Boxes are rounded outward to a millimetre, and corners are stored
        // against the rounded box, so the table alone restores them.
        internal static void Round(Part p)
        {
            static Vector3 To(Vector3 v, Func<float, float> f) => new(f(v.X * 1000) / 1000, f(v.Y * 1000) / 1000, f(v.Z * 1000) / 1000);
            p.Min = To(p.Min, MathF.Floor); p.Max = To(p.Max, MathF.Ceiling);
            p.Radius = MathF.Ceiling(p.Radius * 1000) / 1000;
        }
    }
}
