using System;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using Labyrinth.Contracts;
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
            // Unity leaves coverage off where no colour is written. A pass that counts
            // on it there lays depth that no colour fills, and the sky shows through.
            foreach (string name in new[] { "LabyrinthTree", "LabyrinthFarTree", "LabyrinthPlant" })
                foreach (Match pass in Regex.Matches(FromRepository($"Assets/Labyrinth/Rendering/Resources/{name}.shader"), "Name \"(\\w+)\"(.*?)ENDHLSL", RegexOptions.Singleline))
                    Require(!pass.Groups[2].Value.Contains("ColorMask 0") || !pass.Groups[2].Value.Contains("AlphaToMask"), $"{name} \"{pass.Groups[1].Value}\" cuts by coverage without writing a colour");
            string shared = FromRepository("Assets/Labyrinth/Rendering/Resources/LabyrinthTrees.hlsl");
            Require(shared.Contains(FormattableString.Invariant($"TreeReach = float3({Forest.Close}, {Forest.Mid}, {Forest.Far});")), "the shader hands trees over at other distances than the picker");
            Require(!ForestPicker.SolidShadow(Timber.Palm, 2) && !ForestPicker.SolidShadow(Timber.Holm, 1) &&
                    ForestPicker.SolidShadow(Timber.Holm, 2), "A distant palm lost its fronds or close shadows lost their leaves");
            CheckCrownFit();
            CheckShadowSides();
            Console.WriteLine($"Trees: depth and colour share {a.Length} lines that make their corners");
        }

        static void CheckShadowSides()
        {
            var eye = new Vector3(714, 12, -812);
            var view = new Vector4[4];
            var sides = new Vector4[6];
            var lens = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 2, 1, .05f, 1000);
            ForestPicker.Planes(Matrix4x4.CreateLookAt(eye, eye + Vector3.UnitZ, Vector3.UnitY) * lens, view);
            bool CanShade(Vector3 tree, Vector3 light)
            {
                var clip = sides.AsSpan(0, ForestPicker.ShadowSides(view, light, sides));
                return ForestPicker.Meets(clip, eye + tree - Vector3.One, eye + tree + Vector3.One);
            }
            // Off the right of the picture. Only the light from that side
            // can put its shadow on the path. Behind us it misses either way.
            var right = new Vector3(30, 4, 10);
            Require(CanShade(right, Vector3.UnitX) && !CanShade(right, -Vector3.UnitX) &&
                    !CanShade(new Vector3(30, 4, -10), Vector3.UnitX),
                "Off-camera trees ignored which side the sun was on");
            // Hold the building and the light fixed. A glance back must
            // restore a shadow without waiting for the next skyline update.
            var eaves = eye + new Vector3(0, 6, -20);
            var edge = eye + new Vector3(0, 6, -4);
            var sweep = sides.AsSpan(0, ForestPicker.ShadowSides(view, Vector3.UnitX, sides));
            Require(!ForestPicker.Shades(sweep, eaves, eaves + Vector3.One, 2) &&
                    !ForestPicker.Shades(sweep, edge, edge, 0) && ForestPicker.Shades(sweep, edge, edge, 2),
                "A roof behind the camera lost the margin for a change of view");
            ForestPicker.Planes(Matrix4x4.CreateLookAt(eye, eye - Vector3.UnitZ, Vector3.UnitY) * lens, view);
            sweep = sides.AsSpan(0, ForestPicker.ShadowSides(view, Vector3.UnitX, sides));
            Require(ForestPicker.Shades(sweep, eaves, eaves + Vector3.One, 0),
                "A turn did not restore a roof shadow");
            ForestPicker.Planes(Matrix4x4.CreateLookAt(eye, eye + Vector3.UnitZ, Vector3.UnitY) * lens, view);
            // A ray to the light from any corner of the view must survive.
            // Include rays parallel to a face, low sun and overhead light.
            for (int x = -1; x <= 1; x++)
            for (int y = 0; y <= 1; y++)
            for (int z = -1; z <= 1; z++)
            {
                if (x == 0 && y == 0 && z == 0) continue;
                var light = Vector3.Normalize(new Vector3(x, y, z));
                for (int i = -1; i <= 1; i++)
                for (int j = -1; j <= 1; j++)
                {
                    var path = new Vector3(10 * i, 10 * j, 10);
                    Require(CanShade(path, light) && CanShade(path + light * 36, light),
                        $"Tree shading {path} from {light} was lost");
                }
            }
        }

        static void CheckCrownFit()
        {
            var habit = TreeSpecies.Habit((int)Timber.Holm * TreeSpecies.Forms);
            var build = new TreeStock.Build { Habit = habit, Wide = habit.Spread * 1.2f, Tall = habit.Height * 1.1f };
            for (int draw = 0; draw < 256; draw++)
            {
                Trunk Olive(float width) => new Trunk(default, 4.2f, .16f, width, Timber.Holm, 4, 123,
                                                       (byte)draw, 80, false, true);
                var tree = Olive(2.5f);
                var exposed = new LandCell { SoilCm = 35, Wind = 178, Sun = 200, Temperature10 = 222, Moisture = 63 };
                var damp = new RuinCell { Damp = 180 };
                var wet = exposed;
                wet.Moisture = damp.Damp;
                byte dry = Forest.LeafTone(tree, exposed, default, default);
                byte green = Forest.LeafTone(tree, exposed, damp, default);
                Require(dry > green && Forest.LeafTone(tree, wet, default, default) == green,
                        "Rain and retained moisture disagree on the colour of the same olive");
                var turned = new Trunk(tree.At, tree.Height, tree.Radius, tree.Crown, tree.Kind, tree.Species,
                    51, tree.Draw, tree.Closed, tree.Young, tree.Surveyed);
                Require(Forest.LeafTone(turned, exposed, default, default) == dry,
                        "Turning an olive changed its leaf colour");
                var fit = new Forest.Fit(tree, build, true, (byte)draw);
                var narrow = new Forest.Fit(Olive(2), build, true, (byte)draw);
                var issued = new Forest.Fit(tree, build, false, (byte)draw);
                Require(issued.Size == tree.Height / habit.Height && issued.Across == 1 && issued.Draw == draw / 255f,
                        "An issued tree changed shape");
                Require(fit.Size == narrow.Size && fit.Across > narrow.Across &&
                        MathF.Abs(fit.Size * build.Tall - tree.Height) < .0001f &&
                        MathF.Abs(fit.Across * fit.Size * build.Wide - tree.Crown) < .0001f,
                        "A wind-pruned olive lost its surveyed spread");
                foreach (var shape in new[] { fit, narrow })
                {
                    // Pass through the actual float precision of m10, then
                    // recover the bark width at the foot and the draw byte.
                    float code = -(shape.Draw * .01f * 100) * 256;
                    float radius = habit.Bole * shape.Across * shape.Size * 4 * (code - MathF.Floor(code));
                    Require((int)code == draw && MathF.Abs(radius - tree.Radius) < .0001f,
                            "The rendered butt differs from the contact or changes the leaf tint");
                }
            }
        }

        // Use the stock that the player actually draws. Over a measured
        // grove the close trees, plate and both shadow lists share the fit.
        static void CheckForestDraws(Forest forest)
        {
            var trees = forest.Woods;
            if (trees.Count == 0) return;
            var plates = forest.Plates(out var indices);
            Require(indices.Length == 6 * trees.Count, "Missing tree plates");
            for (int i = 0; i < trees.Count; i++)
            {
                ref readonly var t = ref trees[i];
                var plate = plates[4 * i];
                var build = forest.Of(t);
                var fit = forest.Fitted(i, build);
                int tone = fit.Draw < 0 ? (int)(-fit.Draw * .01f * 100 * 256) : (int)MathF.Round(fit.Draw * 255);
                for (int k = 0; k < 4; k++)
                {
                    // Mirror the normalized byte decode in the far vertex program.
                    var v = plates[4 * i + k];
                    float side = MathF.Round((v.Side / 255f) * 255);
                    float rise = MathF.Round((v.Rise / 255f) * 255);
                    float x = MathF.Floor(side * .5f), y = MathF.Floor(rise * .5f);
                    Require(x + 128 * y == tone && v.Draw == t.Turn &&
                            side - 2 * x == (k & 1) && rise - 2 * y == k >> 1,
                        "A tree changed colour, bearing or corner at the far handover");
                }
                if (!trees.RegionalFlora || t.Kind == Timber.Snag)
                {
                    Require(plate.Size == t.Height / build.Habit.Height, "Rescaled an issued tree or snag");
                    continue;
                }
                float unit = 32 * plate.Size / 65535;
                Require(MathF.Abs(plate.Tall * unit - t.Height) < .002f &&
                        MathF.Abs(plate.Wide * unit - t.Crown) < .002f, "A tree changed shape at a distance");
            }
            var picker = new ForestPicker(forest);
            int centre = trees.Count / 2;
            var at = trees[centre].At;
            var eye = new Vector3(at.X, forest.Heights[centre] + 1.6f, at.Z);
            var light = Vector3.Normalize(new Vector3(.3f, .8f, -.7f));
            var view = new Vector4[4];
            var shadow = new Vector4[6];
            ForestPicker.Planes(Matrix4x4.CreateLookAt(eye, eye + Vector3.UnitZ, Vector3.UnitY) *
                Matrix4x4.CreatePerspectiveFieldOfView(FrameFacts.VerticalFov, 1.6f, .05f, 1000), view);
            void Around()
            {
                picker.Begin();
                picker.See(eye, Array.Empty<Vector4>());
                var sides = shadow.AsSpan(0, ForestPicker.ShadowSides(view, light, shadow));
                picker.Cast(0, eye, 15, light, eye, sides, 12);
                picker.Cast(1, eye, 50, light, eye, sides, 12);
                picker.End();
            }
            Around(); Around();
            int count = picker.Trees;
            long bytes = MeasuredBytes(Around);
            Require(count > 0 && count == picker.Trees && bytes == 0,
                    $"Tree draw changed from {count} to {picker.Trees} or allocated {bytes} bytes after warm-up");

            // Look in every direction with the sun overhead and both
            // shafts wide enough to include every possible caster.
            // Count straight from the trunks, including the two cutoffs.
            var steps = new[] { -Forest.Far, -Forest.Mid, -.01f, .01f, Forest.Mid, Forest.Far };
            for (int i = 0; i < trees.Count; i += Math.Max(1, trees.Count / 13))
                foreach (float step in steps)
                {
                    var point = trees[i].At;
                    var here = new Vector3(point.X, forest.Heights[i], point.Z + step);
                    int visible = 0, casters = 0;
                    for (int j = 0; j < trees.Count; j++)
                    {
                        var root = trees[j].At;
                        float range = Vector3.Distance(here, new Vector3(root.X, forest.Heights[j], root.Z));
                        if (range < Forest.Far) visible++;
                        if (range < Forest.Mid) casters++;
                    }
                    picker.Begin();
                    picker.See(here, default);
                    picker.Cast(0, here, Forest.Far, Vector3.UnitY, here);
                    picker.Cast(1, here, Forest.Far, Vector3.UnitY, here);
                    picker.End();
                    int near = 0, middle = 0;
                    foreach (var draw in picker.Draws)
                    {
                        if (ForestPicker.Map(draw.List) == 0) near += draw.Count;
                        if (ForestPicker.Map(draw.List) == 1) middle += draw.Count;
                    }
                    Require(picker.Trees == visible && near == casters && middle == casters,
                            $"Tree rows at {here} gave {picker.Trees}/{visible} trees, {near} and {middle}/{casters} shadows");
                }
        }
    }
}
