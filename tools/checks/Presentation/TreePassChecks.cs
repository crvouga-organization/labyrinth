using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Near trees are lit only where their depth is equal to the last bit.
        // Nothing in the browser promises that for two vertex programs, so both
        // passes have to be built from the same lines.
        static void CheckTreePasses()
        {
            string shader = FromRepository("Assets/Labyrinth/Rendering/Resources/LabyrinthTree.shader");
            string Pass(string name) => Regex.Match(shader, "Name \"" + name + "\"(.*?)ENDHLSL", RegexOptions.Singleline).Groups[1].Value;
            // All that has a say in the vertex program. What names the fragment alone may differ.
            string[] Corners(string pass) => Regex.Matches(pass, @"^\s*#pragma (.*?)\s*$", RegexOptions.Multiline).Select(m => m.Groups[1].Value)
                .Where(l => !l.StartsWith("fragment ") && !Regex.IsMatch(l, @"^\w+_fragment ")).ToArray();
            string lit = Pass("Tree"), solid = Pass("Solid");
            string[] a = Corners(lit), b = Corners(solid);
            // Without this line in both, an M5 rounded them apart and showed blue trees.
            string agree = FromRepository("Assets/Labyrinth/Rendering/Engine/TreeWeb.jslib"), trees = FromRepository("Assets/Labyrinth/Rendering/Resources/LabyrinthTrees.hlsl");
            Require(agree.Contains("'invariant gl_Position;") && agree.Contains("'_TreeDraw'") && Regex.IsMatch(trees, @"^float4 _TreeDraw;", RegexOptions.Multiline), "nothing tells the browser that both programs of a tree must place it alike");
            Require(FromRepository("Assets/Labyrinth/Rendering/Engine/ForestView.cs").Contains("                LabyrinthTreesAgree();"), "nobody asks for the agreement of the two programs of a tree");
            Require(a.Any(l => l.StartsWith("vertex ")) && a.SequenceEqual(b), $"the depth of a tree and its colour have two vertex programs: {string.Join(" | ", a.Except(b).Concat(b.Except(a)))}");
            Require(!Regex.IsMatch(solid, @"^\s*Offset ", RegexOptions.Multiline), "the depth of a tree lies behind its colour, which is lit only where they are equal");
            foreach (string state in new[] { "ZTest [_TreeTest]", "ZWrite [_TreeWrite]", "AlphaToMask [_TreeMask]", "_LAID" })
                Require(lit.Contains(state), $"the colour of a tree has lost {state}");
            // Unity leaves coverage off where no colour is written. A pass that counts
            // on it there lays depth that no colour fills, and the sky shows through.
            foreach (string name in new[] { "LabyrinthTree", "LabyrinthFarTree", "LabyrinthPlant" })
                foreach (Match pass in Regex.Matches(FromRepository($"Assets/Labyrinth/Rendering/Resources/{name}.shader"), "Name \"(\\w+)\"(.*?)ENDHLSL", RegexOptions.Singleline))
                    Require(!pass.Groups[2].Value.Contains("ColorMask 0") || !pass.Groups[2].Value.Contains("AlphaToMask"), $"{name} \"{pass.Groups[1].Value}\" cuts by coverage without writing a colour");
            CheckTables();
            // For Apple's chips the browser charges every dot for a loop it can't prove to end. The page
            // has to change the text before the first program of ours is made: LoopWeb.jslib, tried in loop-web.test.mjs.
            string awake = Regex.Match(FromRepository("Assets/Labyrinth/Player/Engine/DesktopPlayer.cs"), @"void Awake\(\)\s*\{(.*?)#if", RegexOptions.Singleline).Groups[1].Value;
            Require(awake.Contains("PagePrograms.Ready();") && FromRepository("Assets/Labyrinth/Rendering/Engine/PagePrograms.cs").Contains("Ready() => LabyrinthLoopsEnd();") &&
                    FromRepository("Assets/Labyrinth/Rendering/Engine/LoopWeb.jslib").Contains("LabyrinthLoopsEnd: function"), "nobody tells the browser that the loops of our programs end");
            string shared = FromRepository("Assets/Labyrinth/Rendering/Resources/LabyrinthTrees.hlsl");
            Require(shared.Contains(FormattableString.Invariant($"TreeReach = float3({Forest.Close}, {Forest.Mid}, {Forest.Far});")), "the shader hands trees over at other distances than the picker");
            Console.WriteLine($"Trees: depth and colour share {a.Length} lines that make their corners");
        }

        // Unity hands the browser every constant table as a writable one. Each dot
        // or corner fills it before it reads one entry, and the graphics chip then
        // keeps all its working values in memory. FrameFacts holds such tables.
        static void CheckTables()
        {
            // The offline viewer sets aside as much as the frame holds, or it draws black.
            Require(FromRepository("tools/studio/look/view.js").Contains(FormattableString.Invariant($"frame = new Float32Array({4 * FrameFacts.All})")), $"the offline viewer does not hold the frame's {FrameFacts.All} rows");
            string folder = Path.GetDirectoryName(PathInRepository("Assets/Labyrinth/Rendering/Resources/LabyrinthFrame.hlsl"));
            foreach (string file in Directory.GetFiles(folder).Where(f => f.EndsWith(".hlsl") || f.EndsWith(".shader")))
            {
                string source = Regex.Replace(File.ReadAllText(file), "//.*", "");
                foreach (Match table in Regex.Matches(source, @"\bconst\s+\w+\s+(\w+)\s*\[\s*\d*\s*\]\s*="))
                    Require(false, $"{Path.GetFileName(file)} keeps the table {table.Groups[1].Value}: the browser fills it again for every dot. Give it to FrameFacts");
                // The offline translator lets a variable be called half. Unity's compiler may not.
                var named = Regex.Match(source, @"\b(?:float|half|int|uint|bool)[234]?\s+(half|fixed|double|sample|line|point|triangle|linear|centroid|precise|pass)\b");
                Require(!named.Success, $"{Path.GetFileName(file)} has a variable called {named.Groups[1].Value}, a word of the shader language itself");
                // v[i] on a vector or a local array ends as such a table too. Only what the engine sets, _Name[i], may be read by a computed place.
                foreach (Match pick in Regex.Matches(source, @"(?<![\w.])([A-Za-z]\w*(?:\.\w+)*)\[([^\]\n]+)\]"))
                    Require(Regex.IsMatch(pick.Groups[2].Value, @"^\s*\d+u?\s*$") || Regex.IsMatch(pick.Value, @"^(\w+)\[_\w+\]$"), $"{Path.GetFileName(file)} picks {pick.Value} by a computed place: Unity makes a table of it that is filled again for every dot. Write the choice out");
            }
        }
    }
}
