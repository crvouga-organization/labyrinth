using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Labyrinth.Migration.Checkpoints;

namespace Labyrinth.Checks
{
    // Binding for the sanitized catalogue fixtures only. Generated rooms
    // supply their own verified chart SHA and 88-byte survey signature.
    internal sealed class FixtureCharts
    {
        private readonly string digest, signature;
        private readonly Dictionary<ulong, CheckpointChart> loaded = new();
        private readonly byte[] growth = Banks.Read("regrowth", "MILLk002");

        public FixtureCharts()
        {
            using var order = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            ulong Tag(string name)
            {
                string path = Path.Combine("content", "current", name);
                using var receipt = JsonDocument.Parse(File.ReadAllBytes(path + ".json"));
                using var pack = File.OpenRead(path + ".pack");
                byte[] sha = SHA256.HashData(pack);
                Program.Require(pack.Length == receipt.RootElement.GetProperty("bytes").GetInt64() &&
                    Convert.ToHexStringLower(sha) == receipt.RootElement.GetProperty("sha256").GetString(),
                    "damaged chart input " + name);
                order.AppendData(sha);
                pack.Position = pack.Length - 32;
                Span<byte> footer = stackalloc byte[8];
                pack.ReadExactly(footer);
                return BinaryPrimitives.ReadUInt64LittleEndian(footer);
            }
            ulong[] words = {
                Tag("worlds"), Tag("inlet") ^ Tag("biome"), Tag("town") ^ Tag("commerce"),
                Tag("basin"), Tag("haven"), Tag("valley"), Tag("tracks"), Tag("grove"),
                Tag("regrowth"), Tag("lanes") ^ Tag("husbandry"), Tag("millrace")
            };
            var bytes = new byte[88];
            for (int i = 0; i < words.Length; ++i) BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(i * 8), words[i]);
            signature = Convert.ToHexStringLower(bytes);
            digest = Convert.ToHexStringLower(order.GetHashAndReset());
        }

        public CheckpointChart Bind(ulong seed)
        {
            if (!loaded.TryGetValue(seed, out var chart))
            {
                var port = LegacyIsland.Load(seed).Port;
                loaded.Add(seed, chart = new CheckpointChart(seed, digest, signature,
                    new Xz(port.Landing.X, port.Landing.Z), new Xz(port.Market.X, port.Market.Z), port.Stock,
                    rock => Matches(seed, rock)));
            }
            return chart;
        }

        // Resolve the immutable model, scale and world pose independently
        // from the verified placement bank, including the tile-local index.
        private bool Matches(ulong seed, Rock rock)
        {
            const int side = 36, tiles = side * side;
            int x = rock.TileX + side / 2, z = rock.TileZ + side / 2;
            if ((uint)x >= side || (uint)z >= side) return false;
            int page = 0;
            while (LegacyIsland.Seeds[page] != seed) ++page;
            var bank = new Banks.Cursor(growth);
            bank.Take(8 * 12); // form bounds
            for (int i = 3; i < 8; i++)
            {
                int vertices = bank.U16(), triangles = bank.U16();
                bank.Take(12 * vertices + 6 * triangles);
            }
            var index = new Banks.Cursor(bank.Take(4 * (tiles * LegacyIsland.Seeds.Count + 1)));
            index.Take(4 * (page * tiles + z * side + x));
            uint start = index.U32(), stop = index.U32();
            if (start + rock.Instance >= stop) return false;
            bank.Take(checked(16 * (int)(start + rock.Instance)));
            float px = bank.F32(), pz = bank.F32(), py = bank.F32();
            float angle = -bank.U16() * (MathF.PI / 65536);
            var q = rock.Pose.Rotation;
            return bank.Byte() == rock.Sixteenths && bank.Byte() == rock.Model &&
                   rock.Pose.Position == new Xyz(px, py, pz) &&
                   Math.Abs(MathF.Sin(angle) * q.Y + MathF.Cos(angle) * q.W) > 0.999999f;
        }
    }
}
