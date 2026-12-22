using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Labyrinth.Scanning
{
    sealed class Finish
    {
        internal string Name;
        internal Image Colour, Normal, Surface, Alpha;   // Surface: occlusion, roughness, metal
        internal bool SurfaceHasShade;
        internal Vector2 UvOffset, UvScale = Vector2.One;
    }

    // One pinned model. Metres, +Y up, in the game's left-handed frame.
    sealed class Model
    {
        internal Vector3[] P, N;
        internal Vector2[] T;
        internal int[] I;
        internal byte[] Face;                            // finish of each triangle
        internal readonly List<Finish> Finishes = new();
        internal readonly List<(string Name, int First, int Count)> Nodes = new();
        internal int Triangles => I.Length / 3;

        internal static Model Load(string cache, string asset)
        {
            string folder = Path.Combine(cache, asset);
            using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, asset + ".gltf")));
            var g = json.RootElement;
            var model = new Model();
            var bins = g.GetProperty("buffers").EnumerateArray()
                .Select(b => File.ReadAllBytes(Local(folder, b.GetProperty("uri").GetString()))).ToArray();
            var images = g.GetProperty("images").EnumerateArray().Select(i => i.GetProperty("uri").GetString()).ToArray();
            var textures = g.GetProperty("textures").EnumerateArray().Select(t => t.GetProperty("source").GetInt32()).ToArray();
            var decoded = new Dictionary<string, Image>();
            Image Read(string uri, bool linear)
            {
                if (!decoded.TryGetValue(uri, out var image))
                    decoded.Add(uri, image = Sources.Decode(Local(folder, uri), linear));
                return image;
            }
            var coords = new List<int>();
            // Bark and leaves can share one picture. Only a finish that asks to be
            // cut out is, unless the model never says.
            bool Cut(JsonElement m) => m.TryGetProperty("alphaMode", out var mode) && mode.GetString() != "OPAQUE";
            bool says = g.GetProperty("materials").EnumerateArray().Any(Cut);
            foreach (var m in g.GetProperty("materials").EnumerateArray())
            {
                var f = new Finish { Name = m.GetProperty("name").GetString() };
                var pbr = m.GetProperty("pbrMetallicRoughness");
                int coord = 0;
                if (pbr.TryGetProperty("baseColorTexture", out var colour))
                {
                    string uri = images[textures[colour.GetProperty("index").GetInt32()]];
                    f.Colour = Read(uri, false);
                    if (colour.TryGetProperty("texCoord", out var c)) coord = c.GetInt32();
                    if (colour.TryGetProperty("extensions", out var e) && e.TryGetProperty("KHR_texture_transform", out var t))
                    {
                        if (t.TryGetProperty("offset", out var o)) f.UvOffset = new Vector2(o[0].GetSingle(), o[1].GetSingle());
                        if (t.TryGetProperty("scale", out var s)) f.UvScale = new Vector2(s[0].GetSingle(), s[1].GetSingle());
                    }
                    // The model file omits the separately published cutout.
                    string stem = Path.GetFileName(uri);
                    foreach (string mask in Directory.GetFiles(Path.Combine(folder, "textures"), "*alpha.png"))
                    {
                        string part = Path.GetFileName(mask)[..^"alpha.png".Length];
                        if (stem.StartsWith(part + "diff", StringComparison.Ordinal) && (!says || Cut(m)))
                            f.Alpha = Read("textures/" + Path.GetFileName(mask), true);
                    }
                }
                if (m.TryGetProperty("normalTexture", out var normal))
                    f.Normal = Read(images[textures[normal.GetProperty("index").GetInt32()]], true);
                if (pbr.TryGetProperty("metallicRoughnessTexture", out var arm))
                {
                    string uri = images[textures[arm.GetProperty("index").GetInt32()]];
                    f.Surface = Read(uri, true);
                    f.SurfaceHasShade = uri.Contains("_arm_", StringComparison.Ordinal);
                }
                coords.Add(coord);
                model.Finishes.Add(f);
            }

            var p = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>();
            var index = new List<int>(); var face = new List<byte>();
            var accessors = g.GetProperty("accessors"); var views = g.GetProperty("bufferViews");
            ReadOnlySpan<byte> Bytes(int accessor, out int count, out int type)
            {
                var a = accessors[accessor];
                var v = views[a.GetProperty("bufferView").GetInt32()];
                if (v.TryGetProperty("byteStride", out _)) throw new NotSupportedException("Interleaved " + asset);
                int offset = (v.TryGetProperty("byteOffset", out var o) ? o.GetInt32() : 0) +
                             (a.TryGetProperty("byteOffset", out var q) ? q.GetInt32() : 0);
                count = a.GetProperty("count").GetInt32();
                type = a.GetProperty("componentType").GetInt32();
                int width = a.GetProperty("type").GetString() switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, _ => 4 } *
                            type switch { 5121 => 1, 5123 => 2, _ => 4 };
                return bins[v.GetProperty("buffer").GetInt32()].AsSpan(offset, count * width);
            }
            var nodes = g.GetProperty("nodes");
            void Visit(int id, Matrix4x4 parent)
            {
                var node = nodes[id];
                var m = Matrix4x4.Identity;
                if (node.TryGetProperty("scale", out var s)) m *= Matrix4x4.CreateScale(s[0].GetSingle(), s[1].GetSingle(), s[2].GetSingle());
                if (node.TryGetProperty("rotation", out var r))
                    m *= Matrix4x4.CreateFromQuaternion(new Quaternion(r[0].GetSingle(), r[1].GetSingle(), r[2].GetSingle(), r[3].GetSingle()));
                if (node.TryGetProperty("translation", out var t)) m *= Matrix4x4.CreateTranslation(t[0].GetSingle(), t[1].GetSingle(), t[2].GetSingle());
                m *= parent;
                if (node.TryGetProperty("mesh", out var mesh))
                {
                    int first = index.Count / 3;
                    foreach (var prim in g.GetProperty("meshes")[mesh.GetInt32()].GetProperty("primitives").EnumerateArray())
                    {
                        int start = p.Count;
                        int finish = prim.TryGetProperty("material", out var mat) ? mat.GetInt32() : 0;
                        var attributes = prim.GetProperty("attributes");
                        foreach (var at in MemoryMarshal.Cast<byte, Vector3>(Bytes(attributes.GetProperty("POSITION").GetInt32(), out _, out _)))
                            p.Add(Vector3.Transform(at, m));
                        foreach (var at in MemoryMarshal.Cast<byte, Vector3>(Bytes(attributes.GetProperty("NORMAL").GetInt32(), out _, out _)))
                            n.Add(Vector3.Normalize(Vector3.TransformNormal(at, m)));
                        var look = model.Finishes[finish];
                        foreach (var at in MemoryMarshal.Cast<byte, Vector2>(Bytes(attributes.GetProperty("TEXCOORD_" + coords[finish]).GetInt32(), out _, out _)))
                            uv.Add(at * look.UvScale + look.UvOffset);
                        var raw = Bytes(prim.GetProperty("indices").GetInt32(), out int count, out int type);
                        for (int i = 0; i < count; i++)
                            index.Add(start + (type == 5125 ? MemoryMarshal.Cast<byte, int>(raw)[i] :
                                type == 5123 ? MemoryMarshal.Cast<byte, ushort>(raw)[i] : raw[i]));
                        for (int i = 0; i < count / 3; i++) face.Add((byte)finish);
                    }
                    model.Nodes.Add((node.TryGetProperty("name", out var name) ? name.GetString() : "node" + id, first, index.Count / 3 - first));
                }
                if (node.TryGetProperty("children", out var children))
                    foreach (var child in children.EnumerateArray()) Visit(child.GetInt32(), m);
            }
            foreach (var root in g.GetProperty("scenes")[0].GetProperty("nodes").EnumerateArray()) Visit(root.GetInt32(), Matrix4x4.Identity);
            // The game's frame has X the other way. Turning the corners with it
            // keeps Cross(b - a, c - a) pointing out, as everywhere in Art.
            model.P = p.Select(v => new Vector3(-v.X, v.Y, v.Z)).ToArray();
            model.N = n.Select(v => new Vector3(-v.X, v.Y, v.Z)).ToArray();
            model.T = uv.ToArray();
            model.I = index.ToArray(); model.Face = face.ToArray();
            for (int f = 0; f < model.I.Length; f += 3) (model.I[f + 1], model.I[f + 2]) = (model.I[f + 2], model.I[f + 1]);
            return model;
        }

        static string Local(string folder, string uri)
        {
            string path = Path.GetFullPath(Path.Combine(folder, uri));
            if (!path.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidDataException("Path leaves the model " + uri);
            return path;
        }

        // Keep only the given triangles, in order, with their own compact vertices.
        internal Model Take(IEnumerable<int> triangles, Matrix4x4 place)
        {
            var part = new Model();
            part.Finishes.AddRange(Finishes);
            var map = new Dictionary<int, int>();
            var p = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<Vector2>();
            var index = new List<int>(); var face = new List<byte>();
            foreach (int f in triangles)
            {
                for (int k = 0; k < 3; k++)
                {
                    int i = I[3 * f + k];
                    if (!map.TryGetValue(i, out int to))
                    {
                        map.Add(i, to = p.Count);
                        p.Add(Vector3.Transform(P[i], place));
                        n.Add(Vector3.Normalize(Vector3.TransformNormal(N[i], place)));
                        t.Add(T[i]);
                    }
                    index.Add(to);
                }
                face.Add(Face[f]);
            }
            part.P = p.ToArray(); part.N = n.ToArray(); part.T = t.ToArray();
            part.I = index.ToArray(); part.Face = face.ToArray();
            part.Nodes.Add(("part", 0, face.Count));
            return part;
        }

        // Vertices that share an exact position count as one.
        internal static int[] Weld(Vector3[] p, out int count)
        {
            var seen = new Dictionary<Vector3, int>(p.Length);
            var map = new int[p.Length];
            for (int i = 0; i < p.Length; i++)
            {
                if (!seen.TryGetValue(p[i], out int at)) seen.Add(p[i], at = seen.Count);
                map[i] = at;
            }
            count = seen.Count;
            return map;
        }

        // Triangles joined through shared positions, largest piece first.
        internal List<List<int>> Pieces(float near = 0)
        {
            var weld = Weld(near > 0 ? P.Select(v => new Vector3(MathF.Round(v.X / near), MathF.Round(v.Y / near), MathF.Round(v.Z / near)) + Vector3.Zero).ToArray() : P, out int count);
            var root = new int[count];
            for (int i = 0; i < count; i++) root[i] = i;
            int Find(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
            for (int f = 0; f < I.Length; f += 3)
            {
                int a = Find(weld[I[f]]);
                for (int k = 1; k < 3; k++) { int b = Find(weld[I[f + k]]); if (b < a) (a, b) = (b, a); root[b] = a; }
            }
            var groups = new Dictionary<int, List<int>>();
            var order = new List<List<int>>();
            for (int f = 0; f < I.Length / 3; f++)
            {
                int r = Find(weld[I[3 * f]]);
                if (!groups.TryGetValue(r, out var list)) { groups.Add(r, list = new List<int>()); order.Add(list); }
                list.Add(f);
            }
            return order.OrderByDescending(l => l.Count).ToList();
        }

        internal (Vector3 Min, Vector3 Max) Box()
        {
            Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
            foreach (int i in I) { lo = Vector3.Min(lo, P[i]); hi = Vector3.Max(hi, P[i]); }
            return (lo, hi);
        }
    }
}
