using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Migration.Import;
using Labyrinth.Persistence;
using Labyrinth.Session;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckCatalogueMembership(RoomChart room)
        {
            // The guest receives exactly the room bytes. No content directory
            // is available to the reader or to any of the membership tests.
            byte[] bytes = room.Bytes.ToArray();
            int length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4));
            var index = IslandIndex.Read(bytes.AsSpan(8, length).ToArray());
            var pair = RoomCharts.Read(room.Seed, bytes, installed: true);
            var first = pair.First;
            var second = pair.Second;
            Require(first.Seed == 7 && second.Seed == 12 && index.Next(12, 1) == 0 &&
                    index.Seeds.Count == 38 && first is IIslandCatalogue && second is IIslandCatalogue,
                    "authenticated room catalogue");
            Require(bytes.Length == 8 + length + index.PageSize(first.Seed) + index.PageSize(second.Seed),
                    "unexpected staged geometry");
            Require(index.Seeds.All(id => index.Contains(id) && IslandCatalogue.Contains(first, second, id)),
                    "lost display membership");
            ulong missing = 0;
            while (index.Contains(missing)) missing++;
            Require(!IslandCatalogue.Contains(first, second, missing), "unverified display ID");
            int offset = 8 + length;
            var bare = IslandArchive.Read(bytes.AsSpan(offset, index.PageSize(first.Seed)).ToArray(), first.Seed);
            Require(!(bare is IIslandCatalogue) && IslandCatalogue.Contains(bare, second, first.Seed) &&
                    IslandCatalogue.Contains(bare, second, second.Seed) && !IslandCatalogue.Contains(bare, second, 0),
                    "unmounted or second-page catalogue leak");
            bytes[8 + length - 1] ^= 1;
            Reject(() => RoomCharts.Read(room.Seed, bytes), "damaged room index");
            Require(IslandCatalogue.Contains(first, second, 0), "mutable guest index");

            // A two-page archive built from the same geography still has
            // just two attested IDs. The broader installed set cannot leak in.
            var builder = new IslandIndex.Builder(first.Seed);
            var pages = new Dictionary<ulong, byte[]>();
            foreach (ulong id in new[] { first.Seed, Rules.Successor(first.Seed) })
            {
                var site = (ISettlement)LegacyIsland.Study(id);
                pages.Add(id, IslandArchive.Write(site));
                Require(!(builder.Add(pages[id], id, site) is IIslandCatalogue), "unsealed builder membership");
            }
            var isolated = new RoomChart(first.Seed, ArchivePair.Write(builder.Write(), id => pages[id]));
            var limited = RoomCharts.Read(isolated.Seed, isolated.Bytes.ToArray());
            Require(IslandCatalogue.Contains(limited.First, limited.Second, 7) &&
                    IslandCatalogue.Contains(limited.First, limited.Second, 8) &&
                    !IslandCatalogue.Contains(limited.First, limited.Second, 12), "guest used a foreign catalogue");
            Reject(() => new CheckpointImport(isolated, Convert.ToHexStringLower(isolated.Digest.Span),
                    new string('0', 64), () => new SurveyContacts()), "mismatched two-page provenance");
        }
    }
}
