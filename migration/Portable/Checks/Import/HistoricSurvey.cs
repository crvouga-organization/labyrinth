using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Migration.Checkpoints;
using static Labyrinth.Migration.Import.CheckpointImport;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Optional evidence from the last version-seven checkout. Read blobs
        // directly. Never run that binary or check out an old working tree.
        const string PreVoyage = "4dcf0758defbcfd04a8a9e0d5fb3ed42b56c4993";

        static byte[] FrozenBank(string name, int length, string sha)
        {
            var info = new ProcessStartInfo("git") {
                ArgumentList = { "--no-replace-objects", "cat-file", "blob", PreVoyage + ":content/current/" + name + ".pack" },
                RedirectStandardOutput = true, UseShellExecute = false
            };
            info.Environment["GIT_NO_LAZY_FETCH"] = "1";
            using var proc = Process.Start(info);
            byte[] bytes = new byte[length];
            var input = proc.StandardOutput.BaseStream;
            input.ReadExactly(bytes);
            Require(input.ReadByte() == -1 && Sha(bytes) == sha, "v7 bank digest " + name);
            proc.WaitForExit();
            Require(proc.ExitCode == 0, "unavailable v7 survey " + name);
            return bytes;
        }

        static void CheckV7Survey(CheckpointTransfer old)
        {
            var basin = FrozenBank("basin", 10116584, "b53afc835492be30f9f6a2c768eac7d80c6f4a5d80eae9b761f1468c20e37ce9");
            FrozenBank("haven", 283336, "c8cb5a8df3099f95e497fe814887064aa563dc68227301398fdd6c28cfd6a51e");
            FrozenBank("grove", 558299, "900a1611c54e10364a6ac6d21010150ddd2ac32dec6b53c8f199635804e0d1cf");
            var valley = FrozenBank("valley", 631456, "392bfc1056ee1435de1e504ff28dbc831d909682a8c5125dac86ede3fdf97839");
            int page = checked((int)old.Seed);
            Require(page < 32 &&
                BinaryPrimitives.ReadUInt64LittleEndian(basin.AsSpan(8 + page * (8 + 193 * 273 * 6))) == old.Seed,
                "v7 basin address");
            // wire/src/valley.rs at PreVoyage. Four fixed gates plus the
            // first two of the page's three outer exits have moving slabs.
            Point[] gates = { new Point(0, 8.9f), new Point(376, -344), new Point(0, -696),
                new Point(-376, -344), default, default };
            using var reader = new BinaryReader(new MemoryStream(valley, false));
            reader.BaseStream.Position = 8;
            for (int p = 0; p <= page; p++)
            {
                reader.BaseStream.Position += 8;
                for (int exit = 0; exit < 3; exit++)
                {
                    var point = new Point(reader.ReadInt16(), reader.ReadInt16());
                    if (exit < 2) gates[4 + exit] = point;
                    Require(reader.ReadInt16() is >= 2 and <= 6, "v7 exit width");
                }
                short count = reader.ReadInt16();
                Require(count is > 0 and <= 2500, "v7 wall count");
                reader.BaseStream.Position += 10 * count;
            }
            var m = old.Mechanisms;
            for (int i = 0; i < gates.Length; i++)
            {
                var gate = m.Constraints.Single(c => c.Role == "perimeter/" + i);
                Require(At(gate.Anchor.Position).Equals(gates[i]) && gate.Stop.Maximum == 5 && gate.Anchor.Position.Y == 3,
                        "v7 portal mismatch");
            }
            Require(!m.Bodies.Any(b => b.Role is "launch" or "lid" or "tideglass") && m.Cradle == null,
                    "unexpected shipping fixtures");
            var candidate = LegacyIsland.Study(old.Seed);
            var start = new Point(-4, -69 - 288);
            Require(At(old.Layout.Refuge).Equals(start) && (candidate.Port.Landing - start).Equals(At(old.Reconstruction.LandingShift)),
                    "v7 landing");
            // The 0.5 m town grid used its own slope within the basin.
            float worst = old.Crew.Max(s => MathF.Abs(OldSlope(At(s.Actor.Position)) - s.Actor.Y));
            Require(worst < 0.01f, "v7 footing");
            var bodies = new[] { old.District.Barrel, old.District.Grazer, old.District.Hunter };
            Require(bodies.All(a => MathF.Abs(a.Y - 2.8f) < 0.005f && a.Position.Z >= 24), "v7 district floor");
            float buried = bodies.Min(a => candidate.Sample(At(a.Position)).Y - a.Y);
            Require(buried > 1, "changed survey no longer differs");
            Console.WriteLine($"v7 candidate {PreVoyage[..7]} has 6 matching gates and 4 seats within {worst:F4} m of " +
                              $"their original slope. Current seed {old.Seed} buries all 3 district actors by at least {buried:F3} m.");
        }

        static float OldSlope(Point at)
        {
            // wire/src/terrain.rs at PreVoyage. Only evaluate the four
            // archived positions on the grade above the original mill.
            float Sample(float x, float z)
            {
                z += 288;
                Require(z >= -72 && z <= -68, "out of archived grade");
                float grade = 1.78f * Rules.Ease((-z - 42) / 11) + 3.66f * Rules.Ease((-z - 55) / 15);
                float bank = Rules.Ease((MathF.Abs(x) - 4) / 10) * Rules.Ease((-z - 42) / 12);
                return grade + bank * (1.84f + 1.62f * MathF.Cos(z * 0.24f + x * 0.18f));
            }
            float x = MathF.Floor(at.X * 2) / 2, z = MathF.Floor(at.Z * 2) / 2;
            float u = (at.X - x) * 2, v = (at.Z - z) * 2;
            float h = Sample(x,z), far = Sample(x + 0.5f, z + 0.5f);
            return u > v ? h * (1 - u) + (u - v) * Sample(x + 0.5f, z) + v * far
                         : h * (1 - v) + (v - u) * Sample(x, z + 0.5f) + u * far;
        }
    }
}
