using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Rendering;

namespace Labyrinth.Player
{
    // Everybody who can be met on this island, dressed one at a time. A
    // browser has one thread and a loading page to keep alive.
    internal sealed class Dressing
    {
        public readonly Dictionary<int, Outfit> Residents = new Dictionary<int, Outfit>();
        public readonly HuntCast Cast;
        readonly Queue<ActorPose> waiting = new Queue<ActorPose>();
        readonly Figure figure;

        public Dressing(PlaySnapshot snapshot, PlayerAssets game)
        {
            figure = game.Figure;
            if (snapshot.HuntPlan != null) Cast = new HuntCast(snapshot.HuntPlan, figure);
            foreach (var actor in snapshot.Actors) if (actor.Kind == ActorKind.Resident) waiting.Enqueue(actor);
        }

        // Dresses the next person. False when there is nobody left.
        public bool Step()
        {
            if (waiting.Count == 0) return Cast != null && Cast.Step();
            var actor = waiting.Dequeue();
            if (!(actor.Appearance is ResidentAppearance who)) throw new InvalidDataException("Missing resident appearance.");
            var clothes = Wardrobe.For(who.Face, who.People, who.Age, who.Complexion, who.Occupation);
            Residents.Add(actor.Id, Outfit.Resident(figure, BodyShape.Resident(who.Face, who.Height), clothes).Packed());
            return true;
        }
    }

    // Built from an admitted view on a loading worker. All Unity object
    // creation and uploads happen later, on the presentation thread.
    internal sealed class SceneAssets
    {
        public readonly IIsland Island;
        public readonly uint Run;
        public readonly PlayerAssets Game;
        public readonly IReadOnlyList<Chunk> Chunks;
        public readonly WildBatch Wildlife;
        public readonly AnimalField Animals;
        public readonly AtlasWildlife Inspector;
        public readonly GuardianActor[] Guardians;
        public readonly SpearSpace SpearSpace;
        public readonly IReadOnlyDictionary<int, Outfit> Residents;
        public readonly RunPlan Plan;       // null outside a hunt
        public readonly HuntCast Cast;
        public readonly MazeDrawing Maze;  // null outside a hunt
        public readonly DistrictModels Models;
        public readonly WaterDrawing Water;

        public SceneAssets(PlaySnapshot snapshot, PlayerAssets game, IEnumerable<Chunk> district, CancellationToken token,
                           WildlifeRoutes routes = null, WildSupports supports = null, MazeDrawing maze = null,
                           DistrictModels models = null, Dressing dressed = null, WaterDrawing water = null)
        {
            token.ThrowIfCancellationRequested();
            Island = snapshot.Island;
            Run = snapshot.Run;
            Game = game;
            Plan = snapshot.HuntPlan;
            dressed ??= new Dressing(snapshot, game);
            while (dressed.Step()) token.ThrowIfCancellationRequested();
            Cast = dressed.Cast;
            if (Plan != null) Maze = (maze ?? new MazeDrawing(Plan, Island)).Finish();
            Water = (water ?? new WaterDrawing(Island, Plan)).Finish();
            var chunks = new List<Chunk>();
            foreach (var chunk in district)
            {
                token.ThrowIfCancellationRequested();
                chunks.Add(chunk);
            }
            if (chunks.Count == 0) throw new InvalidDataException("Missing island geometry.");
            Models = (models ?? new DistrictModels(Island, game.Library)).Finish(chunks, Maze);
            routes ??= WildlifeRoutes.For(Island, token);
            if (Plan != null) _ = Plan.Walks;
            // Picking must use the exact journeys already being drawn. A
            // first click should never rebuild the island's wildlife routes.
            Inspector = new AtlasWildlife(routes, supports);
            var yard = Apiary.For(Island, Plan);
            if (routes.Ranges.Count != 0 || yard?.Flights.Count > 0)
                Wildlife = new WildBatch(Island.Frame, routes, token, supports, species => AnimalWild.Knows(species, out _), yard);
            foreach (var _ in AnimalSheet.Prepare()) token.ThrowIfCancellationRequested();
            Animals = new AnimalField(Island, Plan, routes, supports, AnimalField.Lamps(chunks), token);
            Guardians = GuardianActor.Prepare(Island, token, chunks);
            SpearSpace = new SpearSpace(Island, token);
            Chunks = chunks;
            Residents = dressed.Residents;
        }
    }
}
