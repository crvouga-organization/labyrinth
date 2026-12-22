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
            var scene = Task.Run(() => new SceneAssets(view, game, district, default)).GetAwaiter().GetResult();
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
            Reject(() => new SceneAssets(view, game, Array.Empty<Chunk>(), default), "empty island");
            try
            {
                new SceneAssets(view, game, district, new CancellationToken(true));
                throw new InvalidDataException("A cancelled scene reached presentation.");
            }
            catch (OperationCanceledException) { }
            var missing = new PlaySnapshot { Island = island, Actors = new[] {
                new ActorPose(people[0].Id, ActorKind.Resident, default, default, default)
            } };
            Reject(() => new SceneAssets(missing, game, district, default), "missing resident identity");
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
            var library = IngredientLibrary.Open(Read, args[2]);
            Require(reads == 1 && library.Entries.Count == 13, "mount only the ingredient index");
            foreach (var info in library.Entries)
                Require(ReferenceEquals(library.Load(info.Family), library.Load(info.Family)), "reuse the decoded parts");
            Require(reads == 1 + library.Entries.Count, "one read per family");
            WeatheringChecks.Run(library);
            Require(reads == 1 + library.Entries.Count, "preloaded textures are served from memory");
            var root = Path.GetFullPath(args[1]);
            var game = PlayerAssets.Load(root, args[2], CancellationToken.None);
            CheckHands(game.Crew);
            DistrictChecks.Run(library, (island, chunks) => CheckScene(game, island, chunks));
            Require(reads == 1 + library.Entries.Count, "fitting a district reopened shared content");
            Reject(() => PlayerAssets.Load(root, new string('0', 64), default), "wrong packaged art digest");
            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                try
                {
                    PlayerAssets.Load(root, null, cancellation.Token);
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
            var fixedHull = library.Load("flagship").Model("schooner").Geometry;
            Require(first[0].Indices.SequenceEqual(fixedHull.Indices), "preserve hull triangles");
            for (int i = 0; i < first[0].Vertices.Length; i++)
            {
                var a = first[0].Vertices[i];
                var b = second[0].Vertices[i];
                var source = fixedHull.Vertices[i];
                Require(a.X == at.Ship.X + source.X && a.Z == at.Ship.Z + source.Z &&
                        b.X == moved.Ship.X + source.X && b.Z == moved.Ship.Z + source.Z &&
                        a.Y == b.Y && a.Y == source.Y && a.Material == b.Material &&
                        a.R == source.R && a.G == source.G && a.B == source.B, "move only the surveyed berth");
            }
            var people = library.Load("people");
            for (int i = 0; i < 4; i++)
            {
                var profile = BodyShape.For((ulong)i);
                var fitted = new Tailor(profile, Wardrobe.For(profile.Identity));
                var model = people.Model("crew-" + i);
                var suit = game.Crew[i];
                Reject(() => new Outfit((i + 1) % Rules.Crew, model), "outfit for another crew member");
                Require(suit.Shape.Identity == (ulong)i && suit.Count == fitted.Vertices.Count &&
                        suit.Indices.SequenceEqual(fitted.Indices), "packaged skin topology");
                Require(model.Identity == profile.Identity && model.Height == profile.Height &&
                        model.JointCount == (int)Bone.Count && model.Joints.Length == fitted.Vertices.Count &&
                        model.Geometry.Indices.SequenceEqual(fitted.Indices), "body and rig match the outfit");
                for (int j = 0; j < fitted.Vertices.Count; j++)
                {
                    var v = model.Geometry.Vertices[j];
                    var sample = fitted.Vertices[j];
                    var worn = suit[j];
                    Require(worn.At.Equals(sample.At) && worn.Normal.Equals(sample.Normal) &&
                            worn.Dye == sample.Dye && worn.Kind == sample.Kind && worn.Joint == sample.Joint,
                            "player rig, joint-local geometry and colours");
                    Require(sample.At.X == v.X && sample.At.Y == v.Y && sample.At.Z == v.Z &&
                            sample.Normal.X == v.NX && sample.Normal.Y == v.NY && sample.Normal.Z == v.NZ &&
                            (byte)sample.Joint == model.Joints[j] && sample.Kind == v.Material,
                            "joint-local position, normal and binding");
                }
            }
            Require(library.Load("cumulus").Tile("clouds").Linear &&
                    library.Load("glazes").Tile("timber").Linear &&
                    !library.Load("pigments").Tile("wetness").Linear, "correct colour spaces");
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
            Console.WriteLine($"Verified {library.Entries.Count} reusable families, two landings, four crew rigs and cache isolation.");
        }
    }
}
