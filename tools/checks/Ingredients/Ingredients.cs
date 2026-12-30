using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Player;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckScene(PlayerAssets game, IIsland island, IReadOnlyList<Chunk> district)
        {
            var village = new Life.Village(island);
            var people = new List<ActorPose>();
            foreach (ref readonly var person in village.Residents)
            {
                var who = person.Identity;
                people.Add(new ActorPose(person.Id, ActorKind.Resident,
                    new PropPose(person.Position, person.Y, person.Yaw), person.Velocity, person.Gaze,
                    appearance: new ResidentAppearance(who.Face, who.People, who.Age,
                        who.Height, who.Complexion, person.Occupation)));
            }
            Require(people.Count > 0, "inhabited port for the loading check");
            var view = new PlaySnapshot { Island = island, Run = 3, Actors = people };
            var scene = Task.Run(() =>
            {
                SceneAssets ready = null;
                int pauses = 0;
                foreach (var step in SceneAssets.Steps(view, game, district, default))
                {
                    Require(ready == null, "the scene became visible before its last step");
                    if (step == null) ++pauses;
                    ready = step;
                }
                Require(ready != null && pauses >= 3 && ready.Inspector != null && ready.Animals != null &&
                        ready.SpearSpace != null, "partly fitted scene");
                return ready;
            }).GetAwaiter().GetResult();
            Require(ReferenceEquals(scene.Island, island) && ReferenceEquals(scene.Game, game) &&
                    scene.Run == view.Run && scene.Residents.Count == people.Count, "admitted scene");
            Require(scene.Chunks.Count == district.Count &&
                    scene.Chunks.Zip(district, ReferenceEquals).All(same => same), "reuse prepared geometry");
            foreach (ref readonly var person in village.Residents)
            {
                var outfit = scene.Residents[person.Id];
                Require(outfit.Shape.Identity == person.Identity.Face &&
                        outfit.Shape.Height == person.Identity.Height, "resident body from the measured home");
            }
            Reject(() => SceneAssets.Load(view, game, Array.Empty<Chunk>(), default), "empty island");
            try
            {
                SceneAssets.Load(view, game, district, new CancellationToken(true));
                throw new InvalidDataException("A cancelled scene reached presentation.");
            }
            catch (OperationCanceledException) { }
            var missing = new PlaySnapshot { Island = island, Actors = new[] {
                new ActorPose(people[0].Id, ActorKind.Resident, default, default, default)
            } };
            Reject(() => SceneAssets.Load(missing, game, district, default), "missing resident identity");
        }

        static void IngredientChecks(string[] args)
        {
            Require(args.Length == 3, "Expected ingredients STREAMING_ASSETS INDEX_SHA256");
            int reads = 0;
            byte[] Read(string relative)
            {
                reads++;
                var file = new FileInfo(Path.Combine(args[1], relative));
                int limit = relative == IngredientLibrary.IndexPath ? IngredientLibrary.IndexLimit :
                    IngredientLibrary.FamilyLimit;
                Require(file.Exists && file.Length > 0 && file.Length <= limit, "ingredient size");
                return File.ReadAllBytes(file.FullName);
            }
            var interrupted = IngredientLibrary.Open(Read, args[2]);
            using (var parts = interrupted.LoadSteps("flagship").GetEnumerator())
                Require(parts.MoveNext() && parts.Current == null && parts.MoveNext() && parts.Current == null,
                    "pay for the ship and its first model separately");
            var ship = interrupted.LoadSteps("flagship").Last();
            Require(ship != null && reads == 3 && ReferenceEquals(ship, interrupted.Load("flagship")) && reads == 3,
                "discard a partial family and publish a complete one exactly once");
            reads = 0;
            var library = IngredientLibrary.Open(Read, args[2]);
            Require(reads == 1 && library.Entries.Count == 13, "mount only the ingredient index");
            foreach (var info in library.Entries)
                Require(ReferenceEquals(library.LoadSteps(info.Family).Last(), library.Load(info.Family)), "reuse the decoded parts");
            Require(reads == 1 + library.Entries.Count, "one read per family");
            WeatheringChecks.Run(library);
            Unpacking.Run(library);
            Require(reads == 1 + library.Entries.Count, "preloaded textures are served from memory");
            var root = Path.GetFullPath(args[1]);
            using (var stop = new CancellationTokenSource())
            using (var steps = PlayerAssets.Steps(library, PeopleBytes, stop.Token).GetEnumerator())
            {
                for (int i = 0; i < Rules.Crew; i++)
                    Require(steps.MoveNext() && steps.Current == null, "published a crew during fitting");
                stop.Cancel();
                try
                {
                    steps.MoveNext();
                    throw new InvalidDataException("Kept fitting a cancelled crew.");
                }
                catch (OperationCanceledException) { }
            }
            var game = PlayerAssets.Load(root, args[2], PeopleBytes, CancellationToken.None);
            for (int seat = 0; seat < Rules.Crew; seat++)
                foreach (var armour in new[] { Ware.None, Ware.Jerkin, Ware.Mail })
                    Require(game.Crew(seat, armour).Figure == game.Figure, "missing crew equipment");
            DistrictChecks.Run(library, (island, chunks) => CheckScene(game, island, chunks));
            Require(reads == 1 + library.Entries.Count, "fitting a district reopened shared content");
            Reject(() => PlayerAssets.Load(root, new string('0', 64), PeopleBytes, default), "wrong packaged art digest");
            CheckBakedFoes(game.Library);
            CheckRefusals(root, args[2]);
            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                try
                {
                    PlayerAssets.Load(root, null, PeopleBytes, cancellation.Token);
                    throw new InvalidDataException("Cancelled loading still opened game content");
                }
                catch (OperationCanceledException) { }
            }
            foreach (var entry in game.Library.Entries)
                Require(ReferenceEquals(game.Library.Load(entry.Family), game.Library.Load(entry.Family)),
                        "repeat scene reuses " + entry.Family);

            var at = new Harbor(new Point(17, 50));
            var moved = new Harbor(new Point(-19, 107));
            var first = library.Fleet(at).ToArray();
            var second = library.Fleet(moved).ToArray();
            Require(first.Length == 2 && first[0].Group == 0 && first[1].Group == 1, "ship and launch frames");
            Require(ReferenceEquals(first[1], second[1]), "launch retains its boat frame");
            var gear = library.HaulWheel();
            Require(gear.Group == 1 && gear.HaulWheel && !first[1].HaulWheel &&
                gear.Vertices.Length > 0 && gear.Indices.Length > 0, "missing launch drive");
            Require(MathF.Abs(LaunchLayout.Stage + LaunchLayout.HalfHull - Harbor.BoatHalfLength) < .001f &&
                MathF.Abs(at.Ship.Z + LaunchLayout.Quay - QuayFitting.Station(at,-1,0).Z) < .001f,
                "launch and terminal alignment");
            // Run every contact through both directions. The wheel changes
            // sign with travel while both the ship and the pier remain fixed.
            Point bow = at.Ship, toe = at.Toe;
            float prior = LaunchLayout.Turn(at, at.Boat(0));
            for (int step = 1; step <= 2*Harbor.Journey; ++step)
            {
                Point p = at.Boat(step % (2*Harbor.Journey));
                float spin = LaunchLayout.Turn(at, p);
                Require(MathF.Abs((spin-prior)*LaunchLayout.Pitch - (p.Z-at.Boat(step-1).Z)) < .00001f &&
                    bow.Equals(at.Ship) && toe.Equals(at.Toe), "wire slip or moving ferry terminal");
                prior = spin;
            }
            var fixedHull = library.Load("flagship").Model("schooner").Geometry;
            Require(first[0].Indices.SequenceEqual(fixedHull.Indices), "preserve hull triangles");
            for (int i = 0; i < first[0].Vertices.Length; i++)
            {
                var a = first[0].Vertices[i];
                var b = second[0].Vertices[i];
                var source = fixedHull.Vertices[i];
                Require(a.X == at.Ship.X + source.X && a.Z == at.Ship.Z + source.Z &&
                        b.X == moved.Ship.X + source.X && b.Z == moved.Ship.Z + source.Z &&
                        a.Y == b.Y && a.Y == MathF.Max(source.Y, ShipLayout.Keel(at)) && a.Material == b.Material &&
                        a.R == source.R && a.G == source.G && a.B == source.B, "move only the surveyed berth");
            }
            // The hold is a second rigid batch. A deeper berth permits
            // a deeper keel but leaves all bunks and cabin fittings at the
            // same heights. The launch still uses its own frame.
            var offshore = new Harbor(at.Landing, Harbor.WorkingBays);
            var deep = library.Fleet(offshore).First();
            var interior = library.Quarters(at);
            var shifted = library.Quarters(offshore);
            Require(first[0].Vertices.Min(v => v.Y) == ShipLayout.Keel(at) &&
                    deep.Vertices.Min(v => v.Y) == ShipLayout.Keel(offshore) &&
                    ShipLayout.Keel(offshore) < ShipLayout.Keel(at) &&
                    first[0].Indices.SequenceEqual(deep.Indices), "keel clearance");
            Require(interior.Group == 0 && interior.Indices.SequenceEqual(shifted.Indices) &&
                    interior.Vertices.Length == shifted.Vertices.Length, "ship interior ownership");
            for (int i = 0; i < interior.Vertices.Length; i++)
            {
                Vertex a = interior.Vertices[i], b = shifted.Vertices[i];
                Require(a.Y == b.Y && a.X == b.X && MathF.Abs(a.Z - b.Z - (at.Ship.Z - offshore.Ship.Z)) < .0001f,
                        "moving the berth rearranged the hold");
            }
            Require(!library.Load("pigments").Tile("wetness").Linear, "correct colour spaces");
            Require(library.Load("timbres").Sound("bell").Mono.Length > 4 * 48000, "preserve the ship bell tail");
            CheckContactTimbres(library.Load("timbres"));
            Reject(() => IngredientLibrary.Open(Read, new string('0', 64)), "mismatched ingredient identity");
            byte[] Damaged(string name)
            {
                var bytes = Read(name);
                if (name != IngredientLibrary.IndexPath) bytes[bytes.Length - 1] ^= 1;
                return bytes;
            }
            var broken = IngredientLibrary.Open(Damaged, args[2]);
            Reject(() => broken.Load("flagship"), "damaged ship");
            Reject(() => broken.Load("flagship"), "damaged ship reused");
            Console.WriteLine($"Verified {library.Entries.Count} reusable families, two landings and cache isolation.");
        }
    }
}
