using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using Labyrinth.Contracts;
using Labyrinth.Life;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckPasture(IIsland island, Village village, bool boundaries = false)
        {
            // At initial settlement the path buffers have no bends. Keep the
            // field sizes independent of the writer to check the section layout.
            const int header = 85, stores = 10 * 5 * 4, household = 323, record = 12;
            byte[] bytes = village.Save();
            int first = header + stores + household * village.Residents.Length;
            Require(village.Tick == 0 && BinaryPrimitives.ReadUInt32LittleEndian(bytes) == 0x4546494c &&
                    BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4)) == 2 &&
                    BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(8)) == island.Seed &&
                    village.Grazing.Length == 6, "pasture section header");
            for (int i = 0; i < village.Grazing.Length; i++)
            {
                var block = bytes.AsSpan(first + record * i, record);
                var patch = village.Grazing[i];
                Require(BinaryPrimitives.ReadInt32LittleEndian(block) == patch.Capacity &&
                        BinaryPrimitives.ReadInt32LittleEndian(block[4..]) == patch.Grams &&
                        BinaryPrimitives.ReadSingleLittleEndian(block[8..]) == patch.Growth &&
                        patch.Grams == patch.Capacity && patch.Growth == 0, "initial forage record");
            }

            byte[] WithGrass(int capacity, int grams, float growth)
            {
                var changed = (byte[])bytes.Clone();
                var patch = changed.AsSpan(first + record * 5, record);
                BinaryPrimitives.WriteInt32LittleEndian(patch, capacity);
                BinaryPrimitives.WriteInt32LittleEndian(patch[4..], grams);
                BinaryPrimitives.WriteSingleLittleEndian(patch[8..], growth);
                SHA256.HashData(changed.AsSpan(0, changed.Length - 32)).CopyTo(changed, changed.Length - 32);
                return changed;
            }

            if (village.Farmer < 0)
            {
                Require(village.Grazing[5].Capacity == 0, "grass without a holding");
                Reject(() => Village.Restore(island, WithGrass(90, 0, 0)), "unoccupied forage");
                Reject(() => Village.Restore(island, WithGrass(0, 0, 0.5f)), "unoccupied growth");
                return;
            }
            byte[] pasture = WithGrass(182, 182, 0.25f);
            var resumed = Village.Restore(island, pasture);
            var tuft = resumed.Grazing[5];
            Require(tuft.At.Equals(village.Grazing[5].At) && tuft.Capacity == 182 && tuft.Grams == 182 &&
                    tuft.Growth == 0.25f && resumed.Save().AsSpan().SequenceEqual(pasture),
                    "standing grass or yield changed on reload");
            if (!boundaries) return;
            Reject(() => Village.Restore(island, WithGrass(89, 0, 0)), "sparse grass below capacity bounds");
            Reject(() => Village.Restore(island, WithGrass(271, 0, 0)), "dense grass above capacity bounds");
            Reject(() => Village.Restore(island, WithGrass(178, 182, 0)), "grass above saved capacity");
            Reject(() => Village.Restore(island, WithGrass(182, -1, 0)), "negative grass");
            Reject(() => Village.Restore(island, WithGrass(182, 80, 1)), "whole gram in growth remainder");
            Reject(() => Village.Restore(island, WithGrass(182, 80, float.NaN)), "nonfinite growth");
            var sparse = Village.Restore(island, WithGrass(90, 60, 0.25f));
            var dense = Village.Restore(island, WithGrass(270, 60, 0.25f));
            for (int t = 0; t < Rules.Hz; t++)
            {
                LifeTick(island, sparse, Array.Empty<Sailor>());
                LifeTick(island, dense, Array.Empty<Sailor>());
            }
            Require(sparse.Grazing[5].Growth == 0.75f && dense.Grazing[5].Growth == 0.75f &&
                    dense.Grazing[5].Grams == sparse.Grazing[5].Grams + 1 &&
                    dense.Grazing[4].Equals(sparse.Grazing[4]), "recovery ignored stored pasture capacity");
            Console.WriteLine("Pasture retained 182 g. Sparse and dense regrowth differed by 1 g in one second.");
        }
    }
}
