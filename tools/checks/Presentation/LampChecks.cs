using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        const string LampWord = "_LAB_LAMPS";

        // Two pieces of a road side by side are lit by the same lamps, or the light
        // of a lantern ends in a straight line where they meet.
        static void CheckLampSheet()
        {
            // What a lamp adds to a flat place that faces it, as in LampLight.
            float Arrives((V At, float Range, V Light) lamp, V p)
            {
                float squared = MathF.Max(1e-4f, V.DistanceSquared(lamp.At, p)), part = squared / (lamp.Range * lamp.Range);
                if (part >= 1) return 0;
                part = 1 - part * part; float near = part * part / squared;
                return lamp.Light.X * 1.2f * near / (1 + .5f * near);
            }
            const float visible = .05f; // the lantern gives more than 3 to the ground a metre away
            // A market at night: seventeen lamps that light four metres each, candles
            // brighter than the lantern among them, and somebody who carries one through.
            var lamps = new List<(V At, float Range, V Light)>();
            for (int i = 0; i < 17; i++)
                lamps.Add((new V((i % 6 - 2.5f) * 3.1f, 1.2f + i % 3 * .6f, (i / 6 - 1) * 5.3f + i % 2), 4, new V(5 + i % 2 * 2, 2, .5f)));
            const float wide = 8, over = .03f; // a piece of road, and how far one stands out of its box
            int edges = 0, broken = 0;
            Span<Vector4> planes = stackalloc Vector4[4];
            var sheet = new LampSheet();
            for (float walk = -14; walk < 14; walk += .5f)
            {
                var all = new List<(V At, float Range, V Light)>(lamps) { (new V(walk, 1, .4f), 15, new V(4.6f, 2.2f, .55f)) };
                V eye = new V(walk - 5, 1.6f, -4), look = new V(walk, 1, .4f);
                var view = Matrix4x4.CreateLookAtLeftHanded(eye, look, V.UnitY) * Matrix4x4.CreatePerspectiveFieldOfViewLeftHanded(1.05f, 1.54f, .08f, 6000);
                ForestPicker.Planes(view, planes);
                sheet.Begin(eye); foreach (var lamp in all) sheet.Add(lamp.At, lamp.Range, lamp.Light, planes); sheet.End();
                Require(sheet.Count > 0 && sheet.Count <= all.Count && sheet.Lamps[1].W == sheet.Count, "lamps of a market");
                // The rule this one has replaced: every piece had the eight that are strongest at its box.
                int[] Eight(float x, float z) => Enumerable.Range(0, all.Count).Select(i =>
                {
                    V at = all[i].At, near = V.Clamp(at, new V(x, -over, z), new V(x + wide, over, z + wide));
                    return (i, squared: V.DistanceSquared(at, near));
                }).Where(l => l.squared < all[l.i].Range * all[l.i].Range).OrderByDescending(l => all[l.i].Light.X / (1 + l.squared)).Take(8).Select(l => l.i).ToArray();
                for (float x = -24; x < 24; x += wide)
                    for (float z = -16; z < 16; z += wide)
                        foreach (bool ahead in new[] { false, true })
                        {
                            int[] here = Eight(x, z), there = ahead ? Eight(x, z + wide) : Eight(x + wide, z);
                            for (float along = .25f; along < wide; along += .5f)
                            {
                                V p = ahead ? new V(x + along, 0, z + wide) : new V(x + wide, 0, z + along);
                                bool shown = true; foreach (var plane in planes) shown &= Vector4.Dot(plane, new Vector4(p, 1)) > 0;
                                if (!shown) continue;
                                for (int i = 0; i < all.Count; i++)
                                {
                                    if (Arrives(all[i], p) < visible) continue;
                                    edges++;
                                    if (here.Contains(i) != there.Contains(i)) broken++;
                                    bool listed = false;
                                    for (int k = 0; k < sheet.Count; k++)
                                        listed |= sheet.Lamps[2 * k] == new Vector4(all[i].At, 1 / (all[i].Range * all[i].Range)) &&
                                                  sheet.Lamps[2 * k + 1].X == all[i].Light.X && sheet.Lamps[2 * k + 1].Z == all[i].Light.Z;
                                    Require(listed, $"a lamp at {all[i].At} lights the edge at {p} and is not in the list of the picture");
                                }
                            }
                        }
            }
            Require(edges > 5000 && broken > 100, $"eight lamps a piece part company at {broken} of {edges} places, too few to show anything");

            // More lamps than there is room for: the nearest burn whole. The last ones, some
            // ten times their reach away, make room for each other dimly and not at a stroke.
            var street = new List<(V At, float Range, V Light)>();
            for (int i = 0; i < 160; i++) street.Add((new V((i % 2) * 8 - 4, 2.5f, i * 1.5f), 4 + i % 3, V.One));
            Dictionary<float, float> before = null;
            for (float z = 0; z < 60; z += .05f)
            {
                var eye = new V(0, 1.6f, z);
                var view = Matrix4x4.CreateLookAtLeftHanded(eye, eye + V.UnitZ, V.UnitY) * Matrix4x4.CreatePerspectiveFieldOfViewLeftHanded(1.05f, 1.54f, .08f, 6000);
                ForestPicker.Planes(view, planes);
                sheet.Begin(eye); foreach (var lamp in street) sheet.Add(lamp.At, lamp.Range, lamp.Light, planes); sheet.End();
                var now = new Dictionary<float, float>();
                for (int k = 0; k < sheet.Count; k++) now[sheet.Lamps[2 * k].Z] = sheet.Lamps[2 * k + 1].X;
                Require(sheet.Count == LampSheet.Most && sheet.Lamps[1].X == 1 && sheet.Lamps[2 * LampSheet.Most - 1].X < .35f, "a long street of lamps");
                // Lamps beside the eye come and go with the edge of the picture. Further off none may jump.
                foreach (float at in before == null ? Enumerable.Empty<float>() : before.Keys.Union(now.Keys).Where(at => at > z + 12))
                    Require(MathF.Abs(now.GetValueOrDefault(at) - before.GetValueOrDefault(at)) < .35f, $"the lamp at {at} jumps from {before.GetValueOrDefault(at)} to {now.GetValueOrDefault(at)}");
                before = now;
            }

            // A lamp behind a hill makes room, unless its light stands out over the crest.
            const int size = GroundHeights.Size;
            var map = new float[size * size];
            for (int z = 0; z < size; z++) for (int x = 0; x < size; x++) map[z * size + x] = z > 560 && z < 572 ? 10 : 0;
            var hill = new Skyline(map, new Point(1f / size, 1f / size), new Point(.5f, .5f));
            V Over(float x, float y, float z) => new V(x, Harbor.Sea + y, z);
            hill.Look(Over(0, 1.6f, 0)); sheet.Begin(Over(0, 1.6f, 0));
            foreach (var at in new[] { Over(3, 2, 20), Over(6, 2, 100), Over(9, 14, 100) }) sheet.Add(at, 4, V.One, ReadOnlySpan<Vector4>.Empty, hill);
            sheet.End();
            Require(sheet.Count == 2 && sheet.Lamps[0].X == 3 && sheet.Lamps[2].X == 9, "lamps before, behind and above a hill");
            sheet.Begin(V.Zero); sheet.End(); Require(sheet.Count == 0 && sheet.Lamps[1].W == 0, "no lamps");

            // Nothing asks the pipeline for its own choice, and no Light is left out.
            string rendering = Path.GetDirectoryName(PathInRepository("Assets/Labyrinth/Rendering/Resources/LabyrinthFrame.hlsl"));
            foreach (string file in Directory.GetFiles(rendering).Where(f => f.EndsWith(".hlsl") || f.EndsWith(".shader")))
                Require(!File.ReadAllText(file).Contains("GetAdditional"), Path.GetFileName(file) + " takes the lamps that the pipeline chose for each piece");
            foreach (string file in new[] { "Assets/Labyrinth/Rendering/Resources/LabyrinthFrame.hlsl", "tools/studio/look/studio.hlsl" })
                Require(FromRepository(file).Contains($"float4 _LabLamps[{2 * LampSheet.Most}];"), file + " has room for another number of lamps");
            Require(FromRepository("Assets/Labyrinth/Rendering/Engine/LitPrograms.cs").Contains($"Lamps = \"{LampWord}\"") &&
                    FromRepository("Assets/Labyrinth/Rendering/Engine/LampLights.cs").Contains("LitPrograms.Burning(burning);"), "nobody says when the lamps burn");
            string engine = Path.GetDirectoryName(PathInRepository("Assets/Labyrinth/Rendering/Engine/LampLights.cs"));
            int kindled = 0;
            foreach (string file in Directory.GetFiles(Path.GetDirectoryName(engine), "*.cs", SearchOption.AllDirectories))
                foreach (string line in File.ReadLines(file).Where(l => l.Contains("AddComponent<Light>") && !l.Contains("Sun and moon")))
                {
                    Require(line.Contains("Kindle("), $"{Path.GetFileName(file)} makes a light that nothing sees: {line.Trim()}");
                    kindled++;
                }
            Require(kindled > 4, "the lights of the game have moved");
            int twins = CheckLampTwins(Directory.GetFiles(rendering).Where(f => f.EndsWith(".hlsl") || f.EndsWith(".shader")).ToDictionary(f => Path.GetFileName(f), File.ReadAllText));
            Console.WriteLine($"Lamps: {twins} passes carry them and each has a program without");
            Console.WriteLine($"Lamps: {edges} places on the edge between two pieces, all lit alike; with eight a piece {broken} were not");
        }

        // On the player's Mac a program costs what it carries, run or not. So whatever
        // may be lit by lamps needs a program without them for the day, and nothing else
        // needs a second one. Follows the calls from the two entries of every pass.
        static int CheckLampTwins(Dictionary<string, string> files)
        {
            const string word = "#pragma multi_compile _ " + LampWord;
            static string Bare(string text) => Regex.Replace(text, @"//[^\n]*", "");
            static IEnumerable<(string Name, string Body)> Functions(string text)
            {
                foreach (Match m in Regex.Matches(text, @"\b(?!(?:if|for|while|switch)\b)(\w+)\s*\([^;{}]*\)\s*(?::\s*\w+\s*)?\{"))
                {
                    int depth = 0, at = m.Index + m.Length - 1, end = at;
                    do { if (text[end] == '{') depth++; else if (text[end] == '}') depth--; end++; } while (depth > 0 && end < text.Length);
                    yield return (m.Groups[1].Value, text.Substring(at, end - at));
                }
            }
            string frame = files["LabyrinthFrame.hlsl"];
            Require(frame.Contains("#if defined(" + LampWord + ")"), "LabyrinthFrame.hlsl carries the lamps whether they burn or not");
            var shared = files.Where(f => f.Key.EndsWith(".hlsl")).SelectMany(f => Functions(Bare(f.Value))).ToLookup(f => f.Name, f => f.Body);
            int twins = 0;
            foreach (var (file, text) in files.Where(f => f.Key.EndsWith(".shader")).OrderBy(f => f.Key, StringComparer.Ordinal))
            {
                string whole = Bare(text);
                var own = Functions(whole).ToLookup(f => f.Name, f => f.Body);
                foreach (Match pass in Regex.Matches(whole, "Name \"(\\w+)\"(.*?)ENDHLSL", RegexOptions.Singleline))
                {
                    var ahead = new Stack<string>(Regex.Matches(pass.Groups[2].Value, @"#pragma (?:vertex|fragment) (\w+)").Select(m => m.Groups[1].Value));
                    var seen = new HashSet<string>();
                    while (ahead.Count > 0)
                    {
                        string name = ahead.Pop();
                        if (!seen.Add(name)) continue;
                        foreach (string body in own[name].Concat(shared[name]))
                            foreach (Match call in Regex.Matches(body, @"\b(\w+)\s*\(")) ahead.Push(call.Groups[1].Value);
                    }
                    bool lit = seen.Contains("LampLight") || seen.Contains("LampGlint"), split = pass.Groups[2].Value.Contains(word);
                    Require(lit == split, $"{file} \"{pass.Groups[1].Value}\" " + (lit ? "carries the lamps by day too: it wants " + word : "has two programs and lights nothing by lamps"));
                    if (lit) twins++;
                }
            }
            return twins;
        }
    }
}
