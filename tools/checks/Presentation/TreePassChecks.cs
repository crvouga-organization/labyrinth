using System;
using System.Linq;
using System.Numerics;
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
            Require(a.Any(l => l.StartsWith("vertex ")) && a.SequenceEqual(b), $"the depth of a tree and its colour have two vertex programs: {string.Join(" | ", a.Except(b).Concat(b.Except(a)))}");
            Require(!Regex.IsMatch(solid, @"^\s*Offset ", RegexOptions.Multiline), "the depth of a tree lies behind its colour, which is lit only where they are equal");
            foreach (string state in new[] { "ZTest [_TreeTest]", "ZWrite [_TreeWrite]", "AlphaToMask [_TreeMask]", "_LAID" })
                Require(lit.Contains(state), $"the colour of a tree has lost {state}");
            // Its colour fills all that the depth has laid down, down to a single sample.
            string filled = Regex.Replace(lit, @"#ifndef _LAID.*?#endif", "", RegexOptions.Singleline);
            Require(lit.Contains("clip(") && !Regex.IsMatch(filled, @"\b(clip\(|discard\b)"), "the colour of a tree throws away what its depth has laid down");
            // Unity leaves coverage off where no colour is written. A pass that counts
            // on it there lays depth that no colour fills, and the sky shows through.
            foreach (string name in new[] { "LabyrinthTree", "LabyrinthFarTree", "LabyrinthPlant" })
                foreach (Match pass in Regex.Matches(FromRepository($"Assets/Labyrinth/Rendering/Resources/{name}.shader"), "Name \"(\\w+)\"(.*?)ENDHLSL", RegexOptions.Singleline))
                    Require(!pass.Groups[2].Value.Contains("ColorMask 0") || !pass.Groups[2].Value.Contains("AlphaToMask"), $"{name} \"{pass.Groups[1].Value}\" cuts by coverage without writing a colour");
            string shared = FromRepository("Assets/Labyrinth/Rendering/Resources/LabyrinthTrees.hlsl");
            Require(shared.Contains(FormattableString.Invariant($"TreeReach = float3({Forest.Close}, {Forest.Mid}, {Forest.Far});")), "the shader hands trees over at other distances than the picker");
            CheckSides();
            Console.WriteLine($"Trees: depth and colour share {a.Length} lines that make their corners");
        }

        // Whether the crown hides a bough is asked at each of its corners. With
        // two answers a card would be drawn as a splinter.
        static void CheckSides()
        {
            var cut = new TreeOutline { From = 0, To = 1, Left = new[] { -1f, -1f, -1f }, Right = new[] { 1f, 1f, 1f } };
            for (int i = 0; i < 64; i++)
            {
                float turn = i * MathF.PI / 32, up = i % 5 * .3f, phase = i / 64f;
                var way = Vector3.Normalize(new Vector3(MathF.Cos(turn), up, MathF.Sin(turn)));
                var shape = new TreeShape();
                shape.Card(new TreeHabit { Spread = 3 }, new TreeSpray { Root = way * 3, Along = way, Face = Vector3.Normalize(Vector3.Cross(way, Vector3.UnitY)), Out = way, Size = 2, Phase = phase, Cell = -1 }, 2, 2, 0, 1, cut, i % 3 == 0);
                int code = shape.Corners[0].Phase, aside = code & 7, bearing = code >> 3 & 31;
                Require(shape.Corners.Count == 6 && shape.Corners.All(c => c.Phase == code && c.Slice > 64) && (code >> 8 & 1) == (i % 3 == 0 ? 1 : 0), "the corners of a bough hang on two sides of the crown");
                var read = new Vector3(MathF.Cos(bearing * MathF.PI / 16), 0, MathF.Sin(bearing * MathF.PI / 16)) * (aside / 7f);
                Require(Vector3.Distance(read, new Vector3(way.X, 0, way.Z)) < .18f && MathF.Abs((code >> 9) / 63f - phase) < .009f, $"a bough at {way} is read as at {read}");
            }
            // The lowest boughs are seen from below against the sky. They keep both cards.
            foreach (bool second in new[] { false, true })
                Require(((int)MathF.Round(TreeCorner.Side(.5f, Vector3.Normalize(new Vector3(.8f, -.6f, .3f)), second) * 32767) & 7) == 0, "a crown hides its lowest boughs");
            // Nor has a frond a far side. It wears the picture of a bough from afar.
            var palm = new TreeShape();
            palm.Frond(new TreeHabit { Spread = 3, Leaf = TreeLeaf.Palm }, new TreeSpray { Along = Vector3.UnitX, Face = Vector3.UnitY, Size = 3, Sky = 1, Phase = .6f }, 4, false);
            Require(palm.Corners.All(c => c.Slice > 64 && (c.Phase & 7) == 0), "a crown hides the frond of a palm");
        }
    }
}
