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
            var owners = new List<object>();
            int probes = 0, failures = 0;
            void Probe(Point p, int x, int z, bool coordinate = true, bool show = false)
            {
                probes++;
                int expected = (uint)x < Chunks && (uint)z < Chunks ? z * Chunks + x : -1;
                int actual = Owner(p);
                if (show) owners.Add(new { x = p.X, z = p.Z, expected, actual });
                if (coordinate && actual == expected && (expected < 0 || Owns(p, actual))) return;
                if (++failures <= 8) examples.Add(new { x = p.X, z = p.Z, expected, actual, coordinate });
            }
            for (int i = 0; i < Count; i++)
            {
                Point p = At(i);
                int x = i % Side * Step, z = i / Side * Step;
                Probe(p, x / Chunk, z / Chunk, Index(p) == i && p.Equals(Terrain.At(i)) &&
                    p.Equals(new Point(x - Span, z - Span)));
            }
            for (int i = 0; i < Chunks * Chunks; i++)
            {
                int x = i % Chunks, z = i / Chunks;
                Probe(Corner(i), x, z, Corner(i).Equals(new Point(x * Chunk - Span, z * Chunk - Span)));
            }
            // Include the first and last samples, shared corners and the nearest
            // representable float on each side, even immediately west of zero.
            static float[] Around(int edge) =>
                new[] { MathF.BitDecrement(edge), (float)edge, MathF.BitIncrement(edge) };
            // Nearest survey node changes half a step before the node itself.
            // The geographic owner is unchanged on either side of this tie.
            for (int i = 0; i < Side - 1; i++)
            {
                float[] positions = Around(i * Step - Span + Step / 2);
                for (int j = 0; j < positions.Length; j++)
                {
                    int cell = i + (j == 0 ? 0 : 1), chunk = i * Step / Chunk;
                    var east = new Point(positions[j], 0);
                    var north = new Point(0, positions[j]);
                    Probe(east, chunk, Span / Chunk, Index(east) == SurveyGrid.Half * Side + cell);
                    Probe(north, Span / Chunk, chunk, Index(north) == cell * Side + SurveyGrid.Half);
                }
            }
            for (int z = 0; z <= Chunks; z++)
            for (int x = 0; x <= Chunks; x++)
            {
                float[] xs = Around(x * Chunk - Span), zs = Around(z * Chunk - Span);
                for (int dz = 0; dz < 3; dz++)
                for (int dx = 0; dx < 3; dx++)
                    Probe(new Point(xs[dx], zs[dz]), dx == 0 ? x - 1 : x, dz == 0 ? z - 1 : z,
                          show: dz == 1 && dx < 2 && zs[dz] == 0 && (xs[1] == 0 || xs[1] == Chunk || xs[1] == Span));
            }
            Program.Report(new { type = "grid", probes, failures, owners, examples });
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

        Bank Layer<T>(LayerMap<T> layer, IReadOnlyList<Colony> homes = null, int? prefix = null) where T : struct
        {
            List(layer.Cells);
            int sites = prefix ?? layer.Sites.Count;
            writer.Write(sites);
            for (int i = 0; i < sites; i++) Value(layer.Sites[i]);
            if (homes != null) List(homes);
            return Finish(sites, homes?.Count ?? 0);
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

            banks["occupation"] = Occupied(island.Ground);
            banks["district"] = District(island, island.Site);
            banks["households"] = Households((ISettlement)island);
            writer.Write(island.Rejections.Count);
            foreach (string rejection in island.Rejections) writer.Write(rejection);
            banks["rejections"] = Finish();
            return banks;
        }

        Bank Occupied(Occupation ground)
        {
            var tiles = ground.Tiles;
            writer.Write(tiles.Count);
            foreach (int key in tiles.Keys.OrderBy(k => k)) { writer.Write(key); List(tiles[key]); }
            return Finish();
        }

        Bank District(SurveyedIsland island, Offer site)
        {
            Value(island.Frame); Value(site); Value(island.Offers);
            List(island.Bays); List(island.Bands);
            Value(island.Port); Value(island.Farm); Value(island.Works);
            List(island.Plots); List(island.Walls); List(island.FinishedWalls);
            List(island.Road); List(island.Trees); List(island.History);
            return Finish();
        }

        // Repeated surveys must agree on both the proposed and the fitted
        // bridge. Only the latter is sealed. ReadDistrict uses that span
        // when reconstructing the offer, so check that projection on mount.
        internal void CompareMount(SurveyedIsland island, Dictionary<string, Bank> generated, SurveyedIsland mounted)
        {
            var s = island.Site;
            var stored = new Offer(s.Frame, s.Landing, s.Wheel, island.Port.Bridge, s.Id, s.Score,
                                   s.Fisheries, s.Shelter, s.Power, s.Gap, s.Harbor.Bays, s.Harbor.Davits);
            var expected = new Dictionary<string, Bank>(generated) { ["district"] = District(island, stored) };
            Compare(expected, Capture(mounted), "mount");
        }

        Bank Households(ISettlement settlement)
        {
            Value(settlement.Drive); List(settlement.Homes); Value(settlement.Attendant);
            List(settlement.ToCounter); Value(settlement.FarmTrailhead); List(settlement.Grazing);
            return Finish();
        }

        internal static void Compare(Dictionary<string, Bank> before, Dictionary<string, Bank> after, string operation)
        {
            foreach (string name in before.Keys.Union(after.Keys))
                if (!before.TryGetValue(name, out var a) || !after.TryGetValue(name, out var b) || a != b)
                    throw new InvalidDataException($"{name} changed during {operation}");
        }

        internal static object Roots(SurveyedIsland island, List<string> errors)
        {
            int checkedRoots = 0, differentSourceChunk = 0, failures = 0;
            double closest = double.PositiveInfinity;
            object example = null, crossChunk = null;
            void Root(string kind, int index, Point p, int source)
            {
                checkedRoots++;
                int owner = Owner(p);
                if (!Spatial.Owns(p, owner))
                {
                    if (++failures <= 4)
                        errors.Add($"Island {island.Seed}: {kind}[{index}] ({p.X:R},{p.Z:R}) outside owner {owner}");
                    return;
                }
                if ((uint)source < Count && Owner(At(source)) != owner)
                {
                    differentSourceChunk++;
                    crossChunk ??= new { kind, index, x = p.X, z = p.Z, owner, source, sourceOwner = Owner(At(source)) };
                }
                var sw = Corner(owner);
                double distance = Math.Min(Math.Min((double)p.X - sw.X, sw.X + Chunk - (double)p.X),
                                           Math.Min((double)p.Z - sw.Z, sw.Z + Chunk - (double)p.Z));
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
            return new { checkedRoots, failures, differentSourceChunk, example, crossChunk };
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
                    throw new InvalidDataException($"Bank {name} differs from its handoff at the accepted fit");
            }

            ulong seed = island.Seed;
            var terrain = Stage("watershed", () => Watershed.Build(seed, island.Land.Scale, 1, _ => { }, default));
            Check("terrain", Bare(terrain));
            var land = Stage("geology", () => Geology.Measure(terrain, default));
            Check("land", Layer(land));
            var plants = Stage("plants", () => Succession.Grow(seed, land, null, null, default));
            Check("plants", Layer(plants));
            var animals = Stage("animals", () => FoodWeb.Settle(seed, land, plants, null, default));
            Check("animals", Population(animals));
            var reserve = Stage("reservation", () => Reservation.Find(terrain, default));
            var offers = Stage("coast", () => Coast.Rank(terrain, reserve, default));
#if GROUPED_INLETS
            var routes = Stage("access", () => Approach.Find(offers, land, plants, animals));
            var route = routes.Single(r => r.Inlet.Frame.North.Equals(island.Frame.North));
            var site = route.Inlet;
#else
            var site = offers.Single(o => o.Id == island.Site.Id);
#endif
            var early = new Plan(terrain, reserve, site, offers.Count, new List<string>());
            var ancients = Stage("ancients", () => BeforeTime.Raise(early, land, plants, animals, default));
            Check("ancients", Layer(ancients));
            var ruins = Stage("ruins", () => AfterTime.Age(early, land, plants, animals, ancients, default));
            Check("ruins", Layer(ruins));
            var regrowth = Stage("regrowth", () => Succession.Grow(seed, land, plants, ruins, default));
            Check("regrowth", Layer(regrowth));
            var wildlife = Stage("wildlife", () => FoodWeb.Settle(seed, land, regrowth, ruins, default));
            Check("wildlife", Population(wildlife));
#if GROUPED_INLETS
            Bank Works()
            {
                Value(early.Works); List(early.Walls);
                return Occupied(early.Ground);
            }
            var original = Works();
            var shores = Stage("shores", () => route.ForSettlement(land, regrowth, wildlife, ruins));
            var shore = shores.Single(o => o.Id == island.Site.Id);
            var plan = Stage("settle", () => early.Settle(shore));
#else
            var plan = early;
#endif
            var town = Stage("town", () => Landfall.Occupy(plan, land, regrowth, wildlife, ancients, ruins, default));
#if TOWN_QUARRIES
            if (!AfterTime.CrossingsHold(plan, ruins, plants))
                throw new InvalidDataException("Founding undermined a crossing");
            var founded = Layer(town);
            var opened = Stage("quarries", () => Quarry.Open(plan, land, ancients, town));
            if (opened.Sites.Count < founded.sites || Layer(town) != founded ||
                Layer(opened, prefix: founded.sites) != founded)
                throw new InvalidDataException("Quarrying changed the town grid or an existing site");
            town = opened;
#endif
            Check("town", Layer(town));
#if GROUPED_INLETS
            if (original != Works()) throw new InvalidDataException("Settlement overwrote the earlier works");
#endif
            plan.Atlas = new IslandAtlas(land, plants, animals, ancients, ruins, regrowth, wildlife, town);
            // Read the same buffers again after the last consumer. This
            // isolated fit has no preceding search history of its own.
            foreach (var bank in Capture(new SettledIsland(plan)))
                if (bank.Key != "rejections" && bank.Value != final[bank.Key])
                    throw new InvalidDataException($"Bank {bank.Key} changed after its handoff");
            return costs;
        }
    }
}
