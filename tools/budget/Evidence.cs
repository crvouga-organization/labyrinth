using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Security.Cryptography;
using Labyrinth.Contracts;
using Labyrinth.World;
using static Labyrinth.Contracts.SurveyGrid;

namespace Labyrinth.Budget
{
    // The check uses half-open geographic bounds directly, independent of the
    // game's conversion from a geographic point to a chunk number.
    internal static class Spatial
    {
        internal static bool Owns(Point p, int owner)
        {
            if (!p.Finite || (uint)owner >= Chunks * Chunks) return false;
            int west = owner % Chunks * Chunk - Span, south = owner / Chunks * Chunk - Span;
            return west <= p.X && p.X < west + Chunk && south <= p.Z && p.Z < south + Chunk;
        }

        internal static int Check()
        {
            var examples = new List<object>();
            int probes = 0, failures = 0;
            void Probe(Point p, int x, int z)
            {
                probes++;
                int expected = (uint)x < Chunks && (uint)z < Chunks ? z * Chunks + x : -1;
                int actual = Owner(p);
                if (actual == expected && (expected < 0 || Owns(p, actual))) return;
                if (++failures <= 8) examples.Add(new { x = p.X, z = p.Z, expected, actual });
            }
            for (int i = 0; i < Count; i++)
            {
                Point p = At(i);
                if (Index(p) != i || !p.Equals(Terrain.At(i)))
                    throw new InvalidDataException($"Inconsistent survey node {i}");
                Probe(p, i % Side * Step / Chunk, i / Side * Step / Chunk);
            }
            for (int i = 0; i < Chunks * Chunks; i++)
                Probe(Corner(i), i % Chunks, i / Chunks);
            // Include the first and last samples, shared corners and the nearest
            // representable float on each side, even immediately west of zero.
            static float[] Around(int edge) =>
                new[] { MathF.BitDecrement(edge), (float)edge, MathF.BitIncrement(edge) };
            for (int z = 0; z <= Chunks; z++)
            for (int x = 0; x <= Chunks; x++)
            {
                float[] xs = Around(x * Chunk - Span), zs = Around(z * Chunk - Span);
                for (int dz = 0; dz < 3; dz++)
                for (int dx = 0; dx < 3; dx++)
                    Probe(new Point(xs[dx], zs[dz]), dx == 0 ? x - 1 : x, dz == 0 ? z - 1 : z);
            }
            Program.Report(new { type = "grid", probes, failures, examples });
            return failures;
        }
    }

    // Compile one scalar writer per value type. Sort by ordinal field name,
    // descend through nested values (including Points), preserve enum widths
    // and every float bit. Never copy a struct's alignment or tail padding.
    internal static class Fields<T> where T : struct
    {
        internal static readonly Action<BinaryWriter, T> Write = Build();

        static Action<BinaryWriter, T> Build()
        {
            var writer = Expression.Parameter(typeof(BinaryWriter));
            var item = Expression.Parameter(typeof(T));
            var writes = new List<Expression>();
            void Visit(Expression value)
            {
                if (value.Type.IsEnum)
                    value = Expression.Convert(value, Enum.GetUnderlyingType(value.Type));
                if (value.Type.IsPrimitive)
                {
                    var method = typeof(BinaryWriter).GetMethod("Write", new[] { value.Type });
                    writes.Add(Expression.Call(writer, method, value));
                    return;
                }
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                if (!value.Type.IsValueType || value.Type.GetFields(flags).Length == 0)
                    throw new InvalidDataException($"No canonical scalar representation for {value.Type}");
                foreach (var field in value.Type.GetFields(flags).OrderBy(f => f.Name, StringComparer.Ordinal))
                    Visit(Expression.Field(value, field));
            }
            Visit(item);
            return Expression.Lambda<Action<BinaryWriter, T>>(Expression.Block(writes), writer, item).Compile();
        }
    }

    internal record Bank(string sha256, int bytes, int sites = 0, int colonies = 0);

    internal sealed class Evidence
    {
        readonly MemoryStream buffer = new MemoryStream(4 * 1024 * 1024);
        readonly BinaryWriter writer;

        internal Evidence() { writer = new BinaryWriter(buffer); }

        void Value<T>(T item) where T : struct => Fields<T>.Write(writer, item);

        void List<T>(IReadOnlyList<T> items) where T : struct
        {
            writer.Write(items.Count);
            for (int i = 0; i < items.Count; i++) Value(items[i]);
        }

        Bank Finish(int sites = 0, int colonies = 0)
        {
            int length = checked((int)buffer.Length);
            var digest = SHA256.HashData(buffer.GetBuffer().AsSpan(0, length));
            buffer.SetLength(0);
            return new Bank(Convert.ToHexString(digest), length, sites, colonies);
        }

        Bank Bare(Terrain terrain)
        {
            // Exclude the ID itself so that aliasing two seeds is observable.
            Value(terrain.Scale); Value(terrain.Climate); Value(terrain.Wind); List(terrain.Cells);
            return Finish();
        }

        Bank Layer<T>(LayerMap<T> layer, IReadOnlyList<Colony> homes = null) where T : struct
        {
            List(layer.Cells);
            List(layer.Sites);
            if (homes != null) List(homes);
            return Finish(layer.Sites.Count, homes?.Count ?? 0);
        }

        Bank Population(AnimalMap animals) => Layer(animals.Map, animals.Homes);

        internal Dictionary<string, Bank> Capture(SurveyedIsland island)
        {
            buffer.SetLength(0);
            var banks = new Dictionary<string, Bank> { ["terrain"] = Bare(island.Land) };
            var atlas = island.Atlas;
            if (atlas != null)
            {
                banks["land"] = Layer(atlas.Land);
                banks["plants"] = Layer(atlas.Plants);
                banks["animals"] = Population(atlas.Animals);
                banks["ancients"] = Layer(atlas.Ancients);
                banks["ruins"] = Layer(atlas.Ruins);
                banks["regrowth"] = Layer(atlas.Regrowth);
                banks["wildlife"] = Population(atlas.Wildlife);
                banks["town"] = Layer(atlas.Town);
            }

            var tiles = island.Ground.Tiles;
            writer.Write(tiles.Count);
            foreach (int key in tiles.Keys.OrderBy(k => k)) { writer.Write(key); List(tiles[key]); }
            banks["occupation"] = Finish();

            Value(island.Frame); Value(island.Site); Value(island.Offers);
            List(island.Bays); List(island.Bands);
            Value(island.Port); Value(island.Farm); Value(island.Works);
            List(island.Plots); List(island.Walls); List(island.FinishedWalls);
            List(island.Road); List(island.Trees); List(island.History);
            banks["district"] = Finish();

            writer.Write(island.Rejections.Count);
            foreach (string rejection in island.Rejections) writer.Write(rejection);
            banks["rejections"] = Finish();

            var settlement = (ISettlement)island;
            Value(settlement.Drive); List(settlement.Homes); Value(settlement.Attendant);
            List(settlement.ToCounter); Value(settlement.FarmTrailhead); List(settlement.Grazing);
            banks["households"] = Finish();
            return banks;
        }

        internal static void Compare(Dictionary<string, Bank> before, Dictionary<string, Bank> after, string operation)
        {
            foreach (string name in before.Keys.Union(after.Keys))
                if (!before.TryGetValue(name, out var a) || !after.TryGetValue(name, out var b) || a != b)
                    throw new InvalidDataException($"{name} changed during {operation}");
        }

        internal static object Roots(SurveyedIsland island)
        {
            int checkedRoots = 0, differentSourceChunk = 0;
            float closest = float.PositiveInfinity;
            object example = null;
            void Root(string kind, int index, Point p, int source)
            {
                int owner = Owner(p);
                if (!Spatial.Owns(p, owner))
                    throw new InvalidDataException($"{kind}[{index}] ({p.X:R},{p.Z:R}) outside owner {owner}");
                checkedRoots++;
                if ((uint)source < Count && Owner(At(source)) != owner) differentSourceChunk++;
                Point offset = p - Corner(owner);
                float distance = Math.Min(Math.Min(offset.X, Chunk - offset.X), Math.Min(offset.Z, Chunk - offset.Z));
                if (distance >= closest) return;
                closest = distance;
                example = new { kind, index, x = p.X, z = p.Z, owner, source, seamMetres = distance };
            }
            void Sites(string name, IReadOnlyList<SiteRecord> sites)
            {
                for (int j = 0; j < sites.Count; j++) Root(name, j, sites[j].At, sites[j].Source);
            }
            void Homes(string name, IReadOnlyList<Colony> homes)
            {
                for (int j = 0; j < homes.Count; j++) Root(name, j, homes[j].Root, homes[j].Cell);
            }

            Root("landing", 0, island.Frame.ToGeographic(island.Port.Landing), -1);
            IslandAtlas a = island.Atlas;
            if (a != null)
            {
                if (ReferenceEquals(a.Plants.Cells, a.Regrowth.Cells) ||
                    ReferenceEquals(a.Animals.Map.Cells, a.Wildlife.Map.Cells))
                    throw new InvalidDataException("Natural and renewed cells share a bank");
                for (int i = 0; i < Count; i++)
                    if (a.Land[i].BedCm != island.Land.Cells[i].Bed)
                        throw new InvalidDataException($"Bedrock changed at node {i}");
                Sites("land", a.Land.Sites); Sites("plants", a.Plants.Sites);
                Sites("animals", a.Animals.Map.Sites); Homes("colonies", a.Animals.Homes);
                Sites("ancients", a.Ancients.Sites); Sites("ruins", a.Ruins.Sites);
                Sites("regrowth", a.Regrowth.Sites); Sites("wildlife", a.Wildlife.Map.Sites);
                Homes("renewedColonies", a.Wildlife.Homes); Sites("town", a.Town.Sites);
            }
            return new { checkedRoots, differentSourceChunk, example };
        }

        // Repeat only the accepted fit, without the rejected predecessors.
        // Snapshot each bank at its handoff, before a consumer can change it.
        // The independent replay is excluded from the creation budget.
        internal List<Cost> Replay(SurveyedIsland island, Dictionary<string, Bank> final)
        {
            var costs = new List<Cost>();
            T Stage<T>(string phase, Func<T> run)
            {
                var start = Stamp.Now();
                var result = run();
                costs.Add(start.Until(Stamp.Now(), phase));
                return result;
            }
            void Check(string name, Bank original)
            {
                if (original != final[name])
                    throw new InvalidDataException($"{name} differs from its handoff at the accepted fit");
            }

            ulong seed = island.Seed;
            var terrain = Stage("watershed", () => Watershed.Build(seed, island.Land.Scale, 1, _ => { }, default));
            var land = Stage("geology", () => Geology.Measure(terrain, default));
            Check("terrain", Bare(terrain)); Check("land", Layer(land));
            var plants = Stage("plants", () => Succession.Grow(seed, land, null, null, default));
            Check("plants", Layer(plants));
            var animals = Stage("animals", () => FoodWeb.Settle(seed, land, plants, null, default));
            Check("animals", Population(animals));
            var reserve = Stage("reservation", () => Reservation.Find(terrain, default));
            var offers = Stage("coast", () => Coast.Rank(terrain, reserve, default));
            var site = offers.Single(o => o.Id == island.Site.Id);
            var plan = new Plan(terrain, reserve, site, offers.Count, new List<string>());
            var ancients = Stage("ancients", () => BeforeTime.Raise(plan, land, plants, animals, default));
            Check("ancients", Layer(ancients));
            var ruins = Stage("ruins", () => AfterTime.Age(plan, land, plants, animals, ancients, default));
            Check("ruins", Layer(ruins));
            var regrowth = Stage("regrowth", () => Succession.Grow(seed, land, plants, ruins, default));
            Check("regrowth", Layer(regrowth));
            var wildlife = Stage("wildlife", () => FoodWeb.Settle(seed, land, regrowth, ruins, default));
            Check("wildlife", Population(wildlife));
            var town = Stage("town", () => Landfall.Occupy(plan, land, regrowth, wildlife, ancients, ruins, default));
            Check("town", Layer(town));
            return costs;
        }
    }
}
