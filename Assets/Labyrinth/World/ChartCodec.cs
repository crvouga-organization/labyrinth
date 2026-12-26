using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    // Little endian. Fixed order and explicit counts. Each landfall owns its
    // terrain, wear, district and household banks. No runtime object graph, type
    // names, native struct layout, timestamps or installation paths are stored.
    internal static partial class ChartCodec
    {
        const ulong Magic = 0x313054524843424CUL; // LBCHRT01
        const uint Bare = 0x45524142, Use = 0x31455355, Town = 0x4E574F54;
        const int HashSize = 32, NaturalBytes = Terrain.Length * 16 + 29;
        const int MaxTiles = 1024, UseBytes = 4 + MaxTiles * (4 + Occupation.TileArea * 6);
        const uint Homes = 0x454D4F48;
        const int DistrictBytes = 512 * 1024, HouseholdBytes = 8192;
        internal const int MaxBytes = 512 + 2 * (NaturalBytes + UseBytes + DistrictBytes + HouseholdBytes + AtlasBytes) + 128;
        static readonly Encoding Text = new UTF8Encoding(false, true);

        // Revision of the actual fitting rules and units. Bump together with
        // the generator when a new rule changes the compiled spatial facts.
        static readonly byte[] Recipe = Encoding.ASCII.GetBytes(
            "Labyrinth/World/v1/g2;fold-2;flood-d8-1;soil-1;reserve-8m-1;shore-32-1;" +
            "history-8-1;holding-1;stone-12m-4;freight-1;wood-1;earth-cm-1;delta-cm-1;homes-1;millrace-1");

        static readonly byte[] LayerRecipe = Encoding.ASCII.GetBytes(
            "Labyrinth/World/v1/g2;epochs-1;survey-4m-1;delta-water-1;chunks-64m-1;ecology-1");
        static readonly byte[] JointedRecipe = Encoding.ASCII.GetBytes(
            "Labyrinth/World/v1/g2;epochs-1;survey-4m-1;delta-water-1;chunks-64m-1;ecology-1;joints-1");
        static readonly byte[] BankRecipe = Encoding.ASCII.GetBytes(
            "Labyrinth/World/v1/g2;epochs-1;survey-4m-2;delta-water-1;chunks-64m-1;ecology-1");
        static readonly byte[] JointedBanks = Encoding.ASCII.GetBytes(
            "Labyrinth/World/v1/g2;epochs-1;survey-4m-2;delta-water-1;chunks-64m-1;ecology-1;joints-1");
        static readonly byte[] BeddedBanks = Encoding.ASCII.GetBytes(
            "Labyrinth/World/v1/g2;epochs-1;survey-4m-2;delta-water-1;chunks-64m-1;ecology-1;joints-2");

        static readonly byte[] RiverPorts = Encoding.ASCII.GetBytes(
            "Labyrinth/World/v1/g2;epochs-1;survey-4m-2;delta-water-1;chunks-64m-1;ecology-1;joints-2;river-ports-1");

        const string Quays = "Labyrinth/World/v1/g2;epochs-1;survey-4m-2;delta-water-1;chunks-64m-1;ecology-1;joints-2;river-ports-1;wharves-1";
        static readonly byte[] Wharves = Encoding.ASCII.GetBytes(Quays);
        static readonly byte[] SideDavits = Encoding.ASCII.GetBytes(Quays + ";davits-1;stands-1;headwaters-1");

        // Issued charts keep their precise banks and applicable checks.
        static readonly byte[] StoneCourts = Convert.FromBase64String(
            "gPXQmy2hQkIo0uwjv8W9k+/752sQx6Y7AciAIBuhZog=");
        static readonly byte[] UpperWorks = Convert.FromBase64String(
            "Y666dxbRvUh7tJwckF2mpCNleOhZQ28Wq23tHNxz5UQ=");
        static readonly byte[] RetainingCourses = Convert.FromBase64String(
            "0tOGNw02ROY0RaswG1/5YwJzeLkjO+MrOTXismDKblI=");
        static readonly byte[] MillSettlements = Convert.FromBase64String(
            "3U/A7p+FoWWkGARvvhbQWMmULbn4XCu+oU0foC99F2Y=");

        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidDataException("Invalid chart. " + reason);
        }

        internal static byte[] Encode(SurveyedIsland first, SurveyedIsland second)
        {
            bool layered = first.Atlas != null;
            Check(layered == (second.Atlas != null), "Mismatched landfall recipes");
            // Two measured landfalls with both successions usually seal to
            // 18–19 MiB. Avoid copying a growing stream before the final seal.
            using var stream = new MemoryStream(2 * NaturalBytes + (layered ? 16 : 1) * 1024 * 1024);
            using var w = new BinaryWriter(stream, Text, true);
            using var sha = SHA256.Create();
            w.Write(Magic);
            w.Write(Rules.Schema);
            w.Write(Rules.Generator);
            w.Write(first.Seed);
            w.Write(second.Seed);
            Check(first.Atlas?.JointedRock == second.Atlas?.JointedRock, "Mismatched rock surfaces");
            Check(first.Atlas?.BeddedRock == second.Atlas?.BeddedRock, "Mismatched rock bedding");
            Check(first.Land.ChannelBanks == second.Land.ChannelBanks, "Mismatched bank surfaces");
            byte[] recipe = Recipe;
            if (first.Atlas?.BeddedRock == true)
            {
                Check(first.Land.ChannelBanks, "Rock bedding requires resolved channels");
                Check(first.Atlas.RegionalFlora == second.Atlas.RegionalFlora, "Mismatched recruitment rules");
                bool extended = first.Port.Harbor.Bays != Harbor.IssuedBays;
                Check(extended == (second.Port.Harbor.Bays != Harbor.IssuedBays), "Mismatched pier recipes");
                bool davits = first.Port.Harbor.Davits;
                Check(davits == first.Atlas.StandHistory && davits == second.Atlas.StandHistory, "Mismatched stand history");
                Check(davits == second.Port.Harbor.Davits && (!davits || extended), "Mismatched launch fittings");
                recipe = davits ? SideDavits : extended ? Wharves : first.Atlas.RegionalFlora ? RiverPorts : BeddedBanks;
            }
            else if (layered)
                recipe = first.Land.ChannelBanks
                    ? (first.Atlas.JointedRock ? JointedBanks : BankRecipe)
                    : (first.Atlas.JointedRock ? JointedRecipe : LayerRecipe);
            w.Write(sha.ComputeHash(recipe));
            foreach (var island in new[] { first, second })
            {
                void Bank(uint kind, int budget, Action write)
                {
                    w.Write(kind);
                    w.Write(island.Seed);
                    w.Write(0);
                    long start = stream.Position;
                    write();
                    int length = checked((int)(stream.Position - start));
                    Check(length <= budget, "Bank too large");
                    stream.Position = start - 4;
                    w.Write(length);
                    stream.Position = start + length;
                    w.Write(sha.ComputeHash(stream.GetBuffer(), (int)start, length));
                }
                Bank(Bare, NaturalBytes, () => WriteNatural(w, island.Land));
                Bank(Use, UseBytes, () => WriteOccupation(w, island.Ground, layered));
                Bank(Town, DistrictBytes, () => WriteDistrict(w, island));
                if (layered) Bank(Epochs, AtlasBytes, () => WriteAtlas(w, island.Land, island.Atlas));
                Bank(Homes, HouseholdBytes, () => WriteHouseholds(w, (ISettlement)island));
            }
            w.Write(sha.ComputeHash(stream.GetBuffer(), 0, (int)stream.Position));
            Check(stream.Length <= Math.Min(MaxBytes, Rules.ChartLimit), "Chart too large");
            return stream.ToArray();
        }

        static bool Equal(byte[] source, int offset, byte[] expected)
        {
            for (int i = 0; i < expected.Length; i++)
                if (source[offset + i] != expected[i]) return false;
            return true;
        }

        // The chart keeps its file, so it reads from a copy of its own.
        internal static Chart Read(byte[] input, ulong? expectedSeed)
        {
            Bounded(input);
            byte[] bytes = (byte[])input.Clone();
            var (first, second) = Islands(bytes, expectedSeed);
            return new Chart(first, second, bytes);
        }

        static void Bounded(byte[] input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            Check(input.Length >= 2 * NaturalBytes && input.Length <= Math.Min(MaxBytes, Rules.ChartLimit),
                  "Size outside the two-landfall budget");
        }

        // The islands alone keep nothing of the file: every bank is unpacked
        // into arrays of its own. The caller leaves the bytes alone meanwhile.
        internal static (SurveyedIsland First, SurveyedIsland Second) Islands(byte[] bytes, ulong? expectedSeed)
        {
            Bounded(bytes);
            try
            {
                int end = bytes.Length - HashSize;
                using var sha = SHA256.Create();
                Check(Equal(bytes, end, sha.ComputeHash(bytes, 0, end)), "Whole-chart digest mismatch");
                using var stream = new MemoryStream(bytes, 0, end, false);
                using var reader = new BinaryReader(stream, Text);
                Check(reader.ReadUInt64() == Magic && reader.ReadUInt16() == Rules.Schema &&
                      reader.ReadUInt32() == Rules.Generator, "Incompatible schema or revision");
                ulong first = reader.ReadUInt64(), second = reader.ReadUInt64();
                Check((!expectedSeed.HasValue || expectedSeed.Value == first) && second == Rules.Successor(first),
                      "Unexpected landfall order");
                bool Match(byte[] recipe) => Equal(bytes, (int)stream.Position, sha.ComputeHash(recipe));
                bool davits = Match(SideDavits);
                bool wharves = davits || Match(Wharves);
                bool ports = wharves || Match(RiverPorts);
                bool bedded = ports || Match(BeddedBanks);
                bool both = bedded || Match(JointedBanks);
                bool jointed = both || Match(JointedRecipe);
                bool channels = both || Match(BankRecipe);
                bool layered = jointed || channels || Match(LayerRecipe);
                bool households = layered || Equal(bytes, (int)stream.Position, sha.ComputeHash(Recipe)) ||
                                  Equal(bytes, (int)stream.Position, RetainingCourses) ||
                                  Equal(bytes, (int)stream.Position, MillSettlements);
                bool checkArea = households || Equal(bytes, (int)stream.Position, UpperWorks);
                Check(checkArea || Equal(bytes, (int)stream.Position, StoneCourts), "Different survey rules");
                stream.Position += HashSize;

                T Bank<T>(uint kind, ulong id, int budget, Func<BinaryReader, T> decode)
                {
                    Check(reader.ReadUInt32() == kind && reader.ReadUInt64() == id, "Wrong bank or island");
                    int count = reader.ReadInt32(), at = (int)stream.Position;
                    Check(count > 0 && count <= budget && count <= end - at - HashSize, "Invalid bank length");
                    Check(Equal(bytes, at + count, sha.ComputeHash(bytes, at, count)), "Bank digest mismatch");
                    using var slice = new MemoryStream(bytes, at, count, false);
                    using var part = new BinaryReader(slice, Text);
                    T result = decode(part);
                    Check(slice.Position == slice.Length, "Trailing bank data");
                    stream.Position = at + count + HashSize;
                    return result;
                }

                SurveyedIsland Mount(ulong id)
                {
                    Terrain land = Bank(Bare, id, NaturalBytes, r => ReadNatural(r, id, layered, davits));
                    Occupation use = Bank(Use, id, UseBytes, r => ReadOccupation(r, layered));
                    var plan = Bank(Town, id, DistrictBytes, r => ReadDistrict(r, land, use, ports, wharves, davits));
                    if (layered) plan.Atlas = Bank(Epochs, id, AtlasBytes,
                        r => ReadAtlas(r, land, jointed, channels, bedded, ports, davits));
                    // The receiver graph selects the bank triangles. Wait for it
                    // before checking any clearance above the mounted surface.
                    foreach (var wall in plan.Walls)
                        Check(wall.Top > plan.Sample(wall.Center).Y + 3, "Invalid stone height");
                    SurveyedIsland island = households
                        ? Bank(Homes, id, HouseholdBytes, r => ReadHouseholds(r, plan))
                        : new SurveyedIsland(plan);
                    Proof.Verify(island, CancellationToken.None, checkArea);
                    return island;
                }
                var a = Mount(first);
                var b = Mount(second);
                Check(stream.Position == end, "Unexpected banks");
                return (a, b);
            }
            catch (Exception e) when (e is EndOfStreamException || e is ArgumentException ||
                                      e is OverflowException || e is SiteRejected)
            {
                throw new InvalidDataException("Malformed chart. " + e.Message, e);
            }
        }

        static void WriteNatural(BinaryWriter w, Terrain land)
        {
            w.Write((byte)land.Scale);
            var c = land.Climate;
            w.Write(c.RainMm); w.Write(c.Latitude); w.Write(c.DaylightHours); w.Write(c.Humidity); w.Write(c.HeatC);
            Write(w, land.Wind);
            foreach (var e in land.Cells)
            {
                w.Write(e.Rock); w.Write(e.Bed); w.Write(e.Stage); w.Write(e.Catchment);
                w.Write(e.Resistance); w.Write(e.Exposure); w.Write(e.Moisture); w.Write(e.Fertility);
                w.Write(e.Flood); w.Write(e.Cover); w.Write(e.Vx); w.Write(e.Vz);
            }
        }

        static Terrain ReadNatural(BinaryReader r, ulong seed, bool layered, bool headwaters)
        {
            int scale = r.ReadByte();
            Climate climate = new Climate(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            Point wind = PointAt(r);
            Check(scale <= (layered ? Surveyor.LastScale : 2) && MathF.Abs(wind.Length - 1) <= 0.0001f,
                  "Bad climate or scale");
            var land = new Terrain(seed, scale, climate, wind);
            for (int i = 0; i < Terrain.Length; i++)
            {
                ref Earth e = ref land.Cells[i];
                e.Rock = r.ReadInt16(); e.Bed = r.ReadInt16(); e.Stage = r.ReadInt16();
                e.Catchment = r.ReadUInt16();
                e.Resistance = r.ReadByte(); e.Exposure = r.ReadByte(); e.Moisture = r.ReadByte();
                e.Fertility = r.ReadByte(); e.Flood = r.ReadByte(); e.Cover = r.ReadByte();
                e.Vx = r.ReadSByte(); e.Vz = r.ReadSByte();
                Check(e.Bed >= -8000 && e.Bed <= 16000 && e.Rock >= -8000 && e.Rock <= 16000 &&
                      e.Stage >= Terrain.Tide && e.Stage <= 16000 &&
                      (!e.Running || (e.Wet && e.Catchment >= (headwaters ? Drainage.MinimumSource : 360))) &&
                      (e.Catchment != 0 || (e.Bed <= Terrain.Tide && e.Stage == Terrain.Tide)),
                      "Inconsistent drainage");
            }
            return land;
        }

        static void WriteOccupation(BinaryWriter w, Occupation ground, bool layered)
        {
            var keys = new List<int>(ground.Tiles.Keys);
            keys.Sort();
            Check(keys.Count <= MaxTiles, "Too many occupied tiles");
            w.Write(keys.Count);
            foreach (int key in keys)
            {
                w.Write(key);
                foreach (var change in ground.Tiles[key])
                {
                    w.Write(change.Rise); w.Write(change.Wear); w.Write(change.Clear);
                    if (layered) w.Write(change.WaterRise);
                    else Check(change.WaterRise == 0, "Missing water history");
                }
            }
        }

        static Occupation ReadOccupation(BinaryReader r, bool layered)
        {
            var ground = new Occupation();
            int tiles = Count(r, 1, MaxTiles), previous = -1;
            for (int i = 0; i < tiles; i++)
            {
                int key = r.ReadInt32();
                Check(key > previous && key < 65536, "Repeated or invalid occupied tile");
                previous = key;
                var tile = new Change[Occupation.TileArea];
                for (int j = 0; j < tile.Length; j++)
                {
                    tile[j].Rise = r.ReadInt16();
                    Check(tile[j].Rise >= -1400 && tile[j].Rise <= 1400, "Earthwork beyond budget");
                    tile[j].Wear = r.ReadByte();
                    tile[j].Clear = r.ReadByte();
                    if (layered)
                    {
                        tile[j].WaterRise = r.ReadInt16();
                        Check(tile[j].WaterRise >= -18000 && tile[j].WaterRise <= 18000,
                              "Water change beyond budget");
                    }
                }
                ground.Tiles.Add(key, tile);
            }
            return ground;
        }
    }
}
