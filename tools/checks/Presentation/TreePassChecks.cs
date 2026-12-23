using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The depth of near trees goes ahead of their colour. Nothing in the browser
        // promises that two programs put a corner in the same place. Lit only where
        // the depth was equal, whole trees once stayed dark blue. So the depth has to
        // lie behind, and the colour has to cut its leaves as the depth did.
        static void CheckTreePasses()
        {
            string shader = FromRepository("Assets/Labyrinth/Rendering/Resources/LabyrinthTree.shader");
            string Pass(string name) => Regex.Match(shader, "Name \"" + name + "\"(.*?)ENDHLSL", RegexOptions.Singleline).Groups[1].Value;
            string lit = Pass("Tree"), solid = Pass("Solid");
            Require(Regex.IsMatch(solid, @"^\s*Offset 1, 1\s*$", RegexOptions.Multiline) && solid.Contains("#pragma vertex GrownBehind") && solid.Contains("TransformWorldToHClip(o.world + sight * ((.002 + 4e-6 * away)"), "the depth of a tree does not lie behind its colour");
            Require(!lit.Contains("ZTest") && !FromRepository("Assets/Labyrinth/Rendering/Engine/ForestView.cs").Contains("CompareFunction.Equal"), "a tree is lit only where two programs agree on its depth");
            foreach (string state in new[] { "ZWrite [_TreeWrite]", "AlphaToMask [_TreeMask]", "_LAID", "clip(cover - .45)" })
                Require(lit.Contains(state), $"the colour of a tree has lost {state}");
            foreach (string cut in new[] { "LeafLeft(i, ", "LeafCover(i, cover, level)", "Barked(i.normal.w)" })
                Require(lit.Contains(cut) && solid.Contains(cut), $"the depth of a tree and its colour are cut differently: {cut}");
            // Unity leaves coverage off where no colour is written. A pass that counts
            // on it there lays depth that no colour fills, and the sky shows through.
            foreach (string name in new[] { "LabyrinthTree", "LabyrinthFarTree", "LabyrinthPlant" })
                foreach (Match pass in Regex.Matches(FromRepository($"Assets/Labyrinth/Rendering/Resources/{name}.shader"), "Name \"(\\w+)\"(.*?)ENDHLSL", RegexOptions.Singleline))
                    Require(!pass.Groups[2].Value.Contains("ColorMask 0") || !pass.Groups[2].Value.Contains("AlphaToMask"), $"{name} \"{pass.Groups[1].Value}\" cuts by coverage without writing a colour");
            CheckTables();
            string shared = FromRepository("Assets/Labyrinth/Rendering/Resources/LabyrinthTrees.hlsl");
            Require(shared.Contains(FormattableString.Invariant($"TreeReach = float3({Forest.Close}, {Forest.Mid}, {Forest.Far});")), "the shader hands trees over at other distances than the picker");
            Console.WriteLine("Trees: the depth lies behind the colour and is cut the same");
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
                foreach (Match table in Regex.Matches(Regex.Replace(File.ReadAllText(file), "//.*", ""), @"\bconst\s+\w+\s+(\w+)\s*\[\s*\d*\s*\]\s*="))
                    Require(false, $"{Path.GetFileName(file)} keeps the table {table.Groups[1].Value}: the browser fills it again for every dot. Give it to FrameFacts");
        }
    }
}
