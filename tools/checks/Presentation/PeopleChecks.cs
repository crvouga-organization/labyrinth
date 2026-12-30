using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static Figure people;
        static Figure People => people ??= Figure.Read(PeopleBytes);

        static byte[] PeopleBytes
        {
            get
            {
                // FIGURE tries a newly reduced figure without another build.
                using var from = Environment.GetEnvironmentVariable("FIGURE") is string file
                    ? File.OpenRead(file) : typeof(Program).Assembly.GetManifestResourceStream("LabyrinthFigure");
                using var to = new MemoryStream();
                from.CopyTo(to);
                return to.ToArray();
            }
        }

        static void CheckRigAxes()
        {
            // A skin row reads one component of each rotated axis. Include
            // single-axis half turns and compound rotations in both directions.
            for (int i = -32; i <= 32; i++)
            {
                float turn = MathF.PI * i / 32;
                Check(Quaternion.CreateFromAxisAngle(Vector3.UnitX, turn));
                Check(Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn));
                Check(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, turn));
                Check(Quaternion.CreateFromYawPitchRoll(turn, turn * .67f, turn * -.35f));
            }

            static void Check(Quaternion q)
            {
                FigureRig.Axes(q, out var x, out var y, out var z);
                Require(Vector3.Distance(x, Vector3.Transform(Vector3.UnitX, q)) < 1e-6f &&
                        Vector3.Distance(y, Vector3.Transform(Vector3.UnitY, q)) < 1e-6f &&
                        Vector3.Distance(z, Vector3.Transform(Vector3.UnitZ, q)) < 1e-6f,
                        $"skin axes disagree with joint rotation {q}");
            }
        }

        // The bodies everybody is drawn with, dressed for every trade and
        // both ends of the height and age ranges.
        static void CheckPeople()
        {
            CheckRigAxes();
            CheckFigureFile();
            var most = new int[Figure.Levels];
            var total = new long[Figure.Levels];
            var outlines = new HashSet<(int, int, int, int)>();
            var faces = new HashSet<(int, int, int, int)>();
            float stretch = 0, skirt = 0;
            string worst = "";
            int count = 0, slings = 0;
            var neighbours = new Outfit[FigureGroup.Limit];
            void Take(Outfit cut, string who)
            {
                count++;
                for (int l = 0; l < most.Length; l++)
                {
                    int triangles = cut.Levels[l].Faces.Length / 3;
                    most[l] = Math.Max(most[l], triangles);
                    total[l] += triangles;
                }
                outlines.Add(Outline(cut, 0, 1));
                faces.Add(Outline(cut, .87f, .96f));
                CheckCorners(cut, who);
                CheckCuts(cut);
                if (cut.Night != cut) CheckCuts(cut.Night);
                float strain = CheckStrain(cut, ref skirt, out string at);
                if (strain > stretch) { stretch = strain; worst = who + " " + at; }
            }
            for (ulong id = 0; id < 48; id++)
            {
                int age = 18 + (int)(id * 57 / 47);
                float height = id % 3 == 0 ? 1.49f : id % 3 == 1 ? 1.70f : 1.92f;
                ulong face = Rules.Stream(id, 5);
                var shape = BodyShape.Resident(face, height);
                var clothes = Wardrobe.For(face, 47, age, .08f, (Trade)(id % 6));
                var cut = Outfit.Resident(People, shape, clothes);
                if (id < (ulong)neighbours.Length) neighbours[id] = cut;
                if (CheckSling(cut, Labyrinth.Motion.Look.Of(People, shape, clothes))) slings++;
                Take(cut, $"resident {id}");
                if (id % 6 != 0) continue;
                // Changing complexion dyes skin and leaves everything else.
                var other = new Outfit(People, shape, Wardrobe.For(face, 47, age, .93f, (Trade)(id % 6)));
                int skin = 0;
                Require(cut.Body.Corners.Length == other.Body.Corners.Length, "complexion changed the wardrobe");
                for (int i = 0; i < cut.Body.Corners.Length; i++)
                {
                    var a = cut.Body.Corners[i];
                    var b = other.Body.Corners[i];
                    bool hide = (a.Kind >> 8 & 255) == (uint)Stuff.Skin;
                    Require(a.At == b.At && a.Normal == b.Normal && a.Bones == b.Bones && a.Weave == b.Weave && a.Kind == b.Kind &&
                            (hide || a.Colour == b.Colour || (a.Kind >> 8 & 255) == (uint)Stuff.Eye), "complexion leaked into a garment");
                    if (a.Colour != b.Colour && hide) skin++;
                }
                Require(skin > 600, "complexion did not change the skin");
                var again = new Outfit(People, shape, Wardrobe.For(face, 47, age, .08f, (Trade)(id % 6)));
                Require(cut.Body.Corners.AsSpan().SequenceEqual(again.Body.Corners), "one person dressed two ways");
            }
            for (ulong id = 0; id < 11; id++)
            {
                int age = 6 + (int)id;
                ulong face = Rules.Stream(id, 6);
                var small = BodyShape.Resident(face, (id % 2 == 0 ? 1.49f : 1.92f) * (.985f - .0275f * (17 - age)));
                Take(new Outfit(People, small, Wardrobe.For(face, 47, age, .5f, (Trade)(id % 6))), $"child of {age}");
            }
            var sailors = new List<(Vector3 Upper, Vector3 Lower, float Height)>();
            for (int seat = 0; seat < Rules.Crew; seat++)
                foreach (var armour in new[] { Ware.None, Ware.Jerkin, Ware.Mail })
                {
                    var cut = Outfit.Crew(People, seat, armour);
                    if (CheckSling(cut, Labyrinth.Motion.Look.Crew(People, cut.Shape, seat, armour))) slings++;
                    Take(cut, $"sailor {seat} in {armour}");
                    int metal = 0;
                    foreach (var v in cut.Body.Corners) if ((v.Kind >> 8 & 255) == (uint)Stuff.Mail) metal++;
                    Require(armour == Ware.Mail == metal > 300, "mail bought at a stall is not worn");
                    if (armour == Ware.None) sailors.Add((Mean(cut, .56f, .80f), Mean(cut, .1f, .45f), cut.Shape.Height));
                }
            Require(slings > 4, "missing ordinary satchel wearers");
            Console.WriteLine($"Sling fit and lower lip through {slings} greetings and departures");
            // At forty metres a sailor is a coat, a pair of legs and a height.
            float alike = 9;
            string pair = "";
            for (int a = 0; a < 4; a++)
                for (int b = 0; b < a; b++)
                {
                    float apart = Vector3.Distance(sailors[a].Upper, sailors[b].Upper) +
                        .5f * Vector3.Distance(sailors[a].Lower, sailors[b].Lower) + 1.5f * MathF.Abs(sailors[a].Height - sailors[b].Height);
                    if (apart < alike) { alike = apart; pair = $"{b} and {a}"; }
                }
            Console.WriteLine($"{count} dressed people, {outlines.Count} outlines and {faces.Count} heads at 1 cm, " +
                $"triangles up to {most[0]}/{most[1]}/{most[2]}, mean {total[0] / count}/{total[1] / count}/{total[2] / count}, " +
                $"longest strain while moving {stretch * 100:F1} cm ({worst}), skirts {skirt * 100:F1} cm, closest two sailors {pair}, {alike:F2} apart");
            Require(most[0] <= 11500 && most[1] <= 3000 && most[2] <= 700, "a person costs too much to draw");
            Require(outlines.Count >= 55 && faces.Count >= 40, "identical silhouettes");
            Require(alike > .3f, "two sailors look alike from the far bank");
            Require(stretch < .12f && skirt < .32f, "torn or stretched clothes");
            CheckNeighbours(neighbours);
            CheckDrench();
        }

        static void CheckNeighbours(Outfit[] outfits)
        {
            var group = new FigureGroup();
            var visible = new Dictionary<int, Outfit>();
            var origin = new Vector3(420, 5, -338);
            Vector3 Start(int row) => origin + new Vector3(255 - row, 0, 0);
            void Add(Outfit outfit, int row)
            {
                Require(outfit.IsResident, "a change of clothes lost the resident");
                group.Add(outfit.Levels[^1], row, Start(row), outfit.Shape.DrawSize);
                visible.Add(row, outfit);
            }
            void Check()
            {
                Require(group.Changed && group.Count == visible.Count, "missed a resident changing level");
                var corners = new FigureCorner[group.Vertices];
                var indices = new ushort[group.Indices];
                group.Pack(corners, indices);
                var seen = new HashSet<int>();
                int at = 0, face = 0;
                while (at < corners.Length)
                {
                    int row = (byte)corners[at].Kind;
                    Require(seen.Add(row), "resident drawn twice");
                    var cut = visible[row].Levels[^1];
                    for (int j = 0; j < cut.Corners.Length; j++)
                    {
                        var source = cut.Corners[j];
                        Require((source.Kind & 255) == 0, "the shared outfit kept a pose");
                        source.Kind |= (uint)row;
                        Require(source.Equals(corners[at + j]), "lost the resident's own clothes or bones");
                    }
                    foreach (ushort index in cut.Faces)
                        Require(indices[face++] == at + index, "faces crossed between residents");
                    at += cut.Corners.Length;
                }
                Require(seen.Count == visible.Count && face == indices.Length, "incomplete distant residents");
            }
            int changed = Array.FindIndex(outfits, outfit => outfit != outfit.Night);
            Require(changed >= 0, "the group needs someone who changes clothes at night");
            (outfits[2], outfits[changed]) = (outfits[changed], outfits[2]);
            Add(outfits[0], 255);
            Require(!group.Fits(outfits[1].Levels[^1], origin + 50 * Vector3.UnitZ), "batched across the harbour");
            for (int i = 1; i < outfits.Length; i++) Add(outfits[i], 255 - i);
            Require(!group.Fits(outfits[0].Levels[^1], origin), "overflowed the group");
            Check();
            group.Measure(out var low, out var high);
            Require(group.Move(253, Start(253) + 11 * Vector3.UnitZ), "a local step split the group");
            group.Measure(out var movedLow, out var movedHigh);
            Require(!group.Changed && movedLow.X == low.X && movedHigh.Z > high.Z + 10,
                "a step either rebuilt the clothes or left the resident outside the bounds");
            Require(!group.Move(253, Start(253) + 80 * Vector3.UnitZ), "a traveller stretched the group across town");
            group.Remove(253);
            visible.Remove(253);
            Check();
            Add(outfits[2].Night, 253);
            Check();
            foreach (int row in visible.Keys) group.Remove(row);
            visible.Clear();
            Check();
        }

        static void CheckFigureFile()
        {
            var bytes = PeopleBytes;
            Require(bytes.Length < 2_600_000, "the figure outgrew its download");
            Reject(() => Figure.Read(bytes.AsSpan(0, bytes.Length - 1).ToArray()), "truncated figure");
            var longer = new byte[bytes.Length + 1];
            bytes.CopyTo(longer, 0);
            Reject(() => Figure.Read(longer), "figure with a tail");
            var other = (byte[])bytes.Clone();
            other[3] ^= 1;
            Reject(() => Figure.Read(other), "another format");
        }

        static (int, int, int, int) Outline(Outfit cut, float low, float high)
        {
            float h = cut.Shape.Height, wide = 0, front = 0, back = 0, top = 0;
            foreach (var v in cut.Body.Corners)
            {
                float y = v.At.Y / h;
                if (y < low || y > high) continue;
                wide = MathF.Max(wide, v.At.X / h);
                front = MathF.Max(front, v.At.Z / h);
                back = MathF.Min(back, v.At.Z / h);
                top = MathF.Max(top, y);
            }
            static int Cm(float share) => (int)MathF.Round(170 * share);
            return (Cm(wide), Cm(front), Cm(back), Cm(top));
        }

        static Vector3 Mean(Outfit cut, float low, float high)
        {
            Vector3 sum = default;
            int n = 0;
            foreach (var v in cut.Levels[2].Corners)
            {
                float y = v.At.Y / cut.Shape.Height;
                if (y < low || y > high) continue;
                sum += new Vector3(v.Colour & 255, v.Colour >> 8 & 255, v.Colour >> 16 & 255) / 255;
                n++;
            }
            return sum / Math.Max(1, n);
        }

        static void CheckCuts(Outfit outfit)
        {
            var body = outfit.Body;
            Require((body.Arms.Length > 0) == outfit.IsCrew && (outfit.Sleeves != null) == outfit.IsCrew,
                "only a sailor needs the first-person cut");
            for (int l = 0; l < outfit.Levels.Length; l++) Check(outfit.Levels[l], body.Faces[l]);
            if (outfit.IsCrew) Check(outfit.Sleeves, body.Arms);

            void Check(Outfit.Cut cut, ushort[] source)
            {
                var order = new Dictionary<ushort, int>();
                Require(cut.Faces.Length == source.Length, "cut lost triangles");
                for (int i = 0; i < source.Length; i++)
                {
                    ushort corner = source[i];
                    if (!order.TryGetValue(corner, out int index))
                    {
                        index = order.Count;
                        order.Add(corner, index);
                        var a = body.Corners[corner];
                        var b = cut.Corners[index];
                        if (cut == outfit.Sleeves || cut == outfit.Levels[^1]) CheckJoints(a, b, cut == outfit.Sleeves);
                        else Require(a.Weights == b.Weights && a.Bones == b.Bones, "changed an articulated corner");
                        var weave = (a.Kind >> 8 & 255) == (uint)Stuff.Skin
                            ? new Vector2(b.At.X, b.At.Y) + b.At.Z * new Vector2(.71f, .43f) : a.Weave;
                        Require(a.Kind == b.Kind && a.Normal == b.Normal &&
                            a.Colour == b.Colour && weave == b.Weave && (cut == outfit.Sleeves || a.At == b.At),
                            "cut borrowed a corner from a different level");
                    }
                    Require(cut.Faces[i] == index, "corner order changed");
                }
                Require(cut.Corners.Length == order.Count, "cut kept unused corners");
            }
        }

        static void CheckJoints(in FigureCorner a, in FigureCorner b, bool sleeve)
        {
            Span<int> share = stackalloc int[Figure.Bones];
            share.Clear();
            for (int i = 0; i < 32; i += 8)
            {
                var joint = (Joint)(a.Bones >> i & 255);
                if (sleeve)
                {
                    if (!Dressed.Limb((uint)joint)) joint = a.At.X > 0 ? Joint.ArmR : Joint.ArmL;
                }
                else if (joint is >= Joint.FingersR) joint = Joint.HandR;
                else if (joint is >= Joint.FingersL) joint = Joint.HandL;
                else if (joint is >= Joint.Jaw and <= Joint.LipR) joint = Joint.Head;
                share[(int)joint] += (int)(a.Weights >> i & 255);
            }
            int total = 0;
            for (int i = 0; i < 32; i += 8)
            {
                int amount = (int)(b.Weights >> i & 255);
                if (amount == 0) break;
                int joint = (int)(b.Bones >> i & 255);
                Require(share[joint] == amount, "a remapped joint lost or repeated a skin weight");
                share[joint] = 0;
                total += amount;
            }
            Require(total == 255, "a remapped corner lost part of its pose");
        }

        static void CheckCorners(Outfit cut, string who)
        {
            float h = cut.Shape.Height;
            foreach (var v in cut.Body.Corners)
            {
                uint sum = 0, first = v.Weights & 255;
                for (int k = 0; k < 32; k += 8)
                {
                    uint w = v.Weights >> k & 255;
                    sum += w;
                    Require(w <= first && (v.Bones >> k & 255) < Figure.Bones, $"{who}: invalid binding");
                }
                Require(sum == 255 && Rules.Finite(v.At.LengthSquared()) && MathF.Abs(Dressed.Unpack(v.Normal).Length() - 1) < .02f &&
                        MathF.Abs(v.At.X) < .56f * h && MathF.Abs(v.At.Z) < .35f * h && v.At.Y < 1.12f * h &&
                        (v.Kind & 255) == 0 && (v.Kind >> 8 & 255) < (uint)Stuff.Count, $"{who}: invalid corner");
            }
            var rig = new FigureRig(People, cut.Body);
            rig.Solve(new BodyMotion(cut).Step(new BodyInput(default, 0, 0, default, default, default), 0));
            float left = 1, right = 1;
            foreach (var v in cut.Body.Corners)
            {
                var bone = (Joint)(v.Bones & 255);
                if (bone != Joint.FootL && bone != Joint.FootR && bone != Joint.ToeL && bone != Joint.ToeR) continue;
                Dressed.Skin(rig, v, out var at, out _);
                if (bone == Joint.FootL || bone == Joint.ToeL) left = MathF.Min(left, at.Y + rig.Origin.Y);
                else right = MathF.Min(right, at.Y + rig.Origin.Y);
            }
            Require(MathF.Max(MathF.Abs(left), MathF.Abs(right)) < .006f, $"{who}: stands {left * 1000:F0} and {right * 1000:F0} mm off the ground");
            // Distant figures have no fingers or eyelids to solve.
            foreach (var v in cut.Levels[2].Corners)
                for (int k = 0; k < 32; k += 8)
                {
                    uint b = v.Bones >> k & 255;
                    Require(b < (uint)Joint.FingersL && (b < (uint)Joint.Jaw || b > (uint)Joint.LipR), $"{who}: a distant figure needs unsolved bones");
                }
        }

        // Walk, turn, call out and lift, on the bones and weights the shader
        // uses. No edge of cloth may grow far beyond its cut length.
        static float CheckStrain(Outfit cut, ref float skirt, out string where)
        {
            static int Leg(uint bones)
            {
                int legs = 0;
                for (int k = 0; k < 32; k += 8)
                {
                    var b = (Joint)(bones >> k & 255);
                    if (b >= Joint.ThighL && b <= Joint.ToeL) legs |= 1;
                    if (b >= Joint.ThighR && b <= Joint.ToeR) legs |= 2;
                }
                return legs;
            }
            var rig = new FigureRig(People, cut.Body);
            var motion = new BodyMotion(cut);
            var level = cut.Levels[1];
            var at = new Vector3[level.Corners.Length];
            float worst = 0;
            where = "";
            for (int tick = 0; tick <= 72; tick++)
            {
                float yaw = 1.1f * Rules.Ease((tick - 15) / 26f);
                var walk = new Point(0, 1.55f);
                var input = new BodyInput(walk * (Math.Clamp(tick - 12, 0, 36) / 30f), 0, yaw, tick < 12 || tick >= 48 ? default : walk, default, default)
                    { Speaking = tick < 9 ? 1 : 0 };
                if (tick >= 48)
                {
                    var forward = Point.Forward(yaw);
                    // Nobody under two thirds of a sailor lifts the Tideglass.
                    bool small = cut.Shape.Height < 1.35f;
                    input.LoadKg = small ? 2 : Harbor.CargoKg;
                    if (!small) input.Handles = Handholds.Tideglass(input.Position + forward * .78f, Harbor.GripHeight, yaw);
                }
                var pose = motion.Step(input, 1f / 30);
                if (tick % 9 != 0) continue;
                rig.Solve(pose);
                foreach (float b in rig.Bones) Require(Rules.Finite(b), "a bone left the world");
                for (int i = 0; i < at.Length; i++) Dressed.Skin(rig, level.Corners[i], out at[i], out _);
                for (int i = 0; i < level.Faces.Length; i++)
                {
                    int a = level.Faces[i], b = level.Faces[i % 3 == 2 ? i - 2 : i + 1];
                    float grown = Vector3.Distance(at[a], at[b]) - 1.15f * Vector3.Distance(level.Corners[a].At, level.Corners[b].At);
                    // A skirt opens between the legs with every stride.
                    if ((Leg(level.Corners[a].Bones) | Leg(level.Corners[b].Bones)) == 3) { skirt = MathF.Max(skirt, grown); continue; }
                    if (grown <= worst) continue;
                    worst = grown;
                    where = $"{(Stuff)(level.Corners[a].Kind >> 8 & 255)} on {(Joint)(level.Corners[a].Bones & 255)} and {(Joint)(level.Corners[b].Bones & 255)}, {level.Corners[a].At.X:F2} {level.Corners[a].At.Y:F2} {level.Corners[a].At.Z:F2} to {level.Corners[b].At.X:F2} {level.Corners[b].At.Y:F2} {level.Corners[b].At.Z:F2} m, tick {tick}";
                }
            }
            return worst;
        }

        static void CheckDrench()
        {
            var clothes = new Drench();
            for (int i = 0; i < 60; i++) clothes.Observe(1, .4f, 1 / 60f);
            Require(clothes.Amount == 1 && clothes.Line > 1 && clothes.Line < 1.1f, "wading left the clothes dry");
            for (int i = 0; i < 60 * 30; i++) clothes.Observe(0, 5, 1 / 60f);
            Require(clothes.Amount > .4f && clothes.Amount < .8f && clothes.Line > 5.6f && clothes.Line < 5.7f, "the tide mark did not stay on the clothes");
            for (int i = 0; i < 60 * 60; i++) clothes.Observe(0, 5, 1 / 60f);
            Require(clothes.Amount == 0 && clothes.Line < -100, "wet cloth never dried");
        }
    }
}
