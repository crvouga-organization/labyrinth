using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Labyrinth.Art;
using Labyrinth.Motion;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Unity takes the corners of a mesh as bytes and finds each channel by
        // adding up the list it was given. It never compares the two, and a list
        // in another order than its corner tears every such mesh apart without a
        // word. So each list is read here from the source, beside its corner, the
        // names the shader gives the channels and what the offline viewer reads.
        static readonly (string File, string List, Type[] Corners, string Viewer, string[] Shaders)[] VertexLists =
        {
            ("Motion/Engine/Crowd.cs", "Layout", new[] { typeof(FigureCorner) }, "person", new[] { "People" }),
            // The larger animals keep what moves apart from what stays. The viewer has none of them.
            ("Player/Engine/Animals.cs", "Layout", new[] { typeof(AnimalSkin.Frame), typeof(AnimalSkin.Coating) }, null, new[] { "District" }),
            ("Rendering/Engine/AnimalView.cs", "Layout", new[] { typeof(AnimalCorner) }, "beast", new[] { "Animal" }),
            ("Rendering/Engine/CoverView.cs", "Layout", new[] { typeof(BladeCorner) }, "blade", new[] { "Cover" }),
            ("Rendering/Engine/CoverView.cs", "PlantLayout", new[] { typeof(PlantCorner) }, "plant", new[] { "Plant" }),
            ("Rendering/Engine/DistrictMeshes.cs", "Layout", new[] { typeof(DistrictCorner) }, "corner", new[] { "District", "Ground" }),
            ("Rendering/Engine/DistrictMeshes.Mantle.cs", "GrownLayout", new[] { typeof(MantleCorner) }, "mantle", new[] { "Mantle" }),
            ("Rendering/Engine/ForestView.cs", "FarLayout", new[] { typeof(PlateCorner) }, "plate", new[] { "FarTree" }),
            ("Rendering/Engine/HuntScene.Puzzles.cs", "layout", new[] { typeof(MarkCorner) }, "mark", new[] { "Dust" }),
            ("Rendering/Engine/Rehearsal.cs", "Bare", new[] { typeof(Vector3) }, "point", Array.Empty<string>()),
            ("Rendering/Engine/ScanMeshes.cs", "Layout", new[] { typeof(ScanCorner) }, "scan", new[] { "Rock" }),
            ("Rendering/Engine/SeaAndSky.cs", "mesh", new[] { typeof(Vector3) }, "point", Array.Empty<string>()),
            ("Rendering/Engine/TreeShelf.cs", "Layout", new[] { typeof(TreeCorner) }, "tree", new[] { "Tree" }),
            ("Rendering/Engine/WaterMeshes.cs", "Water", new[] { typeof(BrookCorner) }, "brook", new[] { "Stream" }),
            ("Rendering/Engine/WaterMeshes.cs", "Stone", new[] { typeof(CobbleCorner) }, "cobble", new[] { "Cobble" }),
            ("Rendering/Engine/WaterTrails.cs", "Layout", new[] { typeof(MarkCorner) }, "mark", new[] { "Spray" })
        };

        // How Unity writes a number, how WebGL does, and what may hold it in a
        // corner. A whole number holds two or four small ones.
        static readonly Dictionary<string, (int Bytes, string Viewer, Type[] Holds)> VertexFormats = new Dictionary<string, (int, string, Type[])>
        {
            ["Float32"] = (4, "FLOAT", new[] { typeof(float), typeof(Vector2), typeof(Vector3), typeof(Vector4) }),
            ["UNorm8"] = (1, "UNSIGNED_BYTE", new[] { typeof(byte), typeof(uint) }),
            ["SNorm8"] = (1, "BYTE", new[] { typeof(sbyte), typeof(uint) }),
            ["UNorm16"] = (2, "UNSIGNED_SHORT", new[] { typeof(ushort), typeof(uint) }),
            ["SNorm16"] = (2, "SHORT", new[] { typeof(short), typeof(uint) })
        };

        // The order Unity itself keeps them in. A list in another order would
        // be laid out otherwise by some of its calls than by others.
        static readonly string[] VertexOrder = { "POSITION", "NORMAL", "TANGENT", "COLOR",
            "TEXCOORD0", "TEXCOORD1", "TEXCOORD2", "TEXCOORD3", "TEXCOORD4", "TEXCOORD5", "TEXCOORD6", "TEXCOORD7" };

        internal readonly struct VertexChannel
        {
            public readonly string Meaning, Format;
            public readonly int Count, Stream;
            public VertexChannel(string meaning, string format, int count, int stream) { Meaning = meaning; Format = format; Count = count; Stream = stream; }
        }

        static void CheckVertexLists()
        {
            const string channel = @"new VertexAttributeDescriptor\(VertexAttribute\.(\w+), VertexAttributeFormat\.(\w+), (\d)(?:, (\d))?\)";
            string root = Path.GetDirectoryName(Path.GetDirectoryName(PathInRepository("Assets/Labyrinth.meta")));
            string game = Path.Combine(root, "Assets", "Labyrinth"), folder = Path.DirectorySeparatorChar + "Engine" + Path.DirectorySeparatorChar;
            var viewer = ViewerLayouts(root);
            var met = new HashSet<(string, string)>();
            var animals = Array.Empty<VertexChannel>();
            int channels = 0;
            foreach (string path in Directory.GetFiles(game, "*.cs", SearchOption.AllDirectories).Where(p => p.Contains(folder)).OrderBy(p => p, StringComparer.Ordinal))
            {
                string text = WithoutRemarks(File.ReadAllText(path)), file = Path.GetRelativePath(game, path).Replace('\\', '/');
                int read = 0;
                foreach (Match run in Regex.Matches(text, channel + @"(?:\s*,\s*" + channel + ")*"))
                {
                    var name = Regex.Match(text.Substring(Math.Max(0, run.Index - 300), Math.Min(300, run.Index)), @"(?:(\w+)\s*=\s*(?:new(?: VertexAttributeDescriptor)?\[\]\s*)?\{|(\w+)\.SetVertexBufferParams\([^;]*,)\s*$");
                    string list = name.Groups[1].Success ? name.Groups[1].Value : name.Groups[2].Value;
                    var known = VertexLists.FirstOrDefault(l => l.File == file && l.List == list);
                    Require(known.File != null, $"{file} lists the channels of a corner as \"{list}\", which no check compares with that corner");
                    met.Add((file, list));
                    var said = Regex.Matches(run.Value, channel).Select(m => new VertexChannel(m.Groups[1].Value.ToUpperInvariant(), m.Groups[2].Value,
                        int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture), m.Groups[4].Success ? int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture) : 0)).ToArray();
                    read += said.Length;
                    Require(known.Viewer == null || viewer.ContainsKey(known.Viewer), $"the offline viewer has lost its layout \"{known.Viewer}\"");
                    string wrong = Misfit(said, known.Corners, known.Viewer == null ? null : viewer[known.Viewer], known.Shaders.Select(ShaderChannels).ToArray());
                    Require(wrong == null, $"{file} \"{list}\": {wrong}");
                    if (known.Corners[0] == typeof(AnimalCorner)) animals = said;
                }
                int written = Regex.Matches(text, @"\bnew\s*(?:VertexAttributeDescriptor\s*)?\(\s*VertexAttribute\.").Count;
                Require(written == read, $"{file} lists {written} channels and only {read} could be read");
                channels += read;
            }
            foreach (var l in VertexLists) Require(met.Contains((l.File, l.List)), $"{l.File} has lost its list \"{l.List}\"");

            // Every animal was once torn apart by cloth listed before joints.
            // That list has to fail, and so has a shader that swaps two alike.
            var torn = animals.Take(3).Append(new VertexChannel("TEXCOORD0", "Float32", 2, 0)).Append(new VertexChannel("TEXCOORD1", "UNorm8", 4, 0)).ToArray();
            Require(Misfit(torn, new[] { typeof(AnimalCorner) }, null, Array.Empty<Dictionary<string, string>>()) != null, "the list that tore the animals apart passes");
            var brook = new[] { new VertexChannel("POSITION", "Float32", 3, 0), new VertexChannel("TEXCOORD0", "Float32", 4, 0), new VertexChannel("TEXCOORD1", "UNorm8", 4, 0), new VertexChannel("TEXCOORD2", "UNorm8", 4, 0) };
            var swapped = ShaderChannels("Stream");
            (swapped["facts"], swapped["more"]) = (swapped["more"], swapped["facts"]);
            Require(Misfit(brook, new[] { typeof(BrookCorner) }, viewer["brook"], new[] { swapped }) != null, "a shader may swap two channels unseen");
            Console.WriteLine($"Corners: {channels} channels in {met.Count} lists lie where their corners, shaders and the viewer have them");
        }

        // What is wrong with a list, or null.
        static string Misfit(VertexChannel[] list, Type[] corners, Dictionary<string, (int Count, string Type, bool Share, int At)> viewer, Dictionary<string, string>[] shaders)
        {
            var ends = new int[corners.Length];
            var places = new Dictionary<string, (VertexChannel Channel, int At)>();
            int last = -1;
            foreach (var c in list)
            {
                int turn = Array.IndexOf(VertexOrder, c.Meaning);
                if (turn <= last) return $"{c.Meaning} comes out of turn";
                last = turn;
                if (!VertexFormats.TryGetValue(c.Format, out var format)) return $"nobody here knows the format {c.Format}";
                if (c.Stream >= corners.Length) return $"{c.Meaning} lies in stream {c.Stream}, which has no corner";
                int at = ends[c.Stream], end = ends[c.Stream] = at + c.Count * format.Bytes;
                if ((end - at) % 4 != 0) return $"{c.Meaning} takes {end - at} bytes, and a graphics card wants whole fours";
                places.Add(c.Meaning, (c, at));
                var corner = corners[c.Stream];
                // A bare point is its own only field.
                var held = format.Holds.Contains(corner) ? new[] { (Name: corner.Name, Type: corner, From: 0) } :
                    corner.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                        .Select(f => (Name: f.Name, Type: f.FieldType, From: Marshal.OffsetOf(corner, f.Name).ToInt32())).ToArray();
                foreach (var f in held)
                {
                    int to = f.From + Marshal.SizeOf(f.Type);
                    if (to <= at || f.From >= end) continue;
                    if (f.From < at || to > end || !format.Holds.Contains(f.Type))
                        return $"{c.Meaning} reads {c.Count} {c.Format} from byte {at} to {end}, where {corner.Name}.{f.Name} is a {f.Type.Name} from {f.From} to {to}";
                }
            }
            for (int i = 0; i < corners.Length; i++)
                if (ends[i] != Marshal.SizeOf(corners[i])) return $"it adds up to {ends[i]} bytes, and {corners[i].Name} has {Marshal.SizeOf(corners[i])}";
            foreach (var shader in shaders)
                foreach (var (name, meaning) in shader)
                {
                    if (!places.TryGetValue(meaning, out var place)) return $"the shader reads {name} from {meaning}, which nobody sends";
                    if (viewer == null) continue;
                    if (!viewer.TryGetValue(name, out var seen)) return $"the viewer does not know {name}";
                    var asked = (place.Channel.Count, VertexFormats[place.Channel.Format].Viewer, place.Channel.Format != "Float32", place.At);
                    if (seen != asked) return $"the shader reads {name} as {asked}, the viewer as {seen}";
                }
            return null;
        }

        // What a shader calls each channel of its corner.
        static Dictionary<string, string> ShaderChannels(string shader)
        {
            string text = WithoutRemarks(FromRepository($"Assets/Labyrinth/Rendering/Resources/Labyrinth{shader}.shader"));
            var corner = Regex.Matches(text, @"struct \w+\s*\{([^{}]*:\s*POSITION\s*;[^{}]*)\}");
            Require(corner.Count == 1, $"the shader {shader} has {corner.Count} kinds of corner");
            var channels = new Dictionary<string, string>();
            foreach (Match m in Regex.Matches(corner[0].Groups[1].Value, @"(\w+)\s*:\s*(\w+)\s*;"))
                channels.Add(m.Groups[1].Value, m.Groups[2].Value == "COLOR0" ? "COLOR" : m.Groups[2].Value);
            return channels;
        }

        // Where the offline viewer finds the same channels, by the names of the
        // shader. The land has its layout in the page, all others in the pack.
        static Dictionary<string, Dictionary<string, (int Count, string Type, bool Share, int At)>> ViewerLayouts(string root)
        {
            var layouts = new Dictionary<string, Dictionary<string, (int, string, bool, int)>>();
            void Add(string name, string text)
            {
                var channels = new Dictionary<string, (int, string, bool, int)>();
                foreach (Match m in Regex.Matches(text, @"(\w+)[\\""]*:\s*\[(\d),\s*(?:gl\.|\\"")(\w+?)(?:\\"")?,\s*(true|false),\s*(\d+)\]"))
                    channels.Add(m.Groups[1].Value, (int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), m.Groups[3].Value, m.Groups[4].Value == "true", int.Parse(m.Groups[5].Value, CultureInfo.InvariantCulture)));
                Require(channels.Count > 0, $"cannot read the viewer's layout \"{name}\"");
                layouts.Add(name, channels);
            }
            foreach (string path in Directory.GetFiles(Path.Combine(root, "tools", "studio"), "*.cs").OrderBy(p => p, StringComparer.Ordinal))
                foreach (Match m in Regex.Matches(File.ReadAllText(path), @"pack\.Layout\(""(\w+)"",[^""]*""((?:\\.|[^""\\])*)"""))
                    Add(m.Groups[1].Value, m.Groups[2].Value);
            string page = Regex.Match(FromRepository("tools/studio/look/view.js"), @"const layouts = \{(.*?\})\s*\}", RegexOptions.Singleline).Groups[1].Value;
            foreach (Match m in Regex.Matches(page, @"(\w+): \{([^{}]*)\}")) Add(m.Groups[1].Value, m.Groups[2].Value);
            return layouts;
        }

        static string WithoutRemarks(string text) => Regex.Replace(text, @"//[^\n]*|/\*.*?\*/", "", RegexOptions.Singleline);
    }
}
