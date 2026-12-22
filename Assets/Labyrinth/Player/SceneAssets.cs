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
    // Built from an admitted view on a loading worker. All Unity object
    // creation and uploads happen later, on the presentation thread.
    internal sealed class SceneAssets
    {
        public readonly IIsland Island;
        public readonly uint Run;
        public readonly PlayerAssets Game;
        public readonly IReadOnlyList<Chunk> Chunks;
        public readonly WildBatch Wildlife;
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
                           DistrictModels models = null, WaterDrawing water = null)
        {
            token.ThrowIfCancellationRequested();
            Island = snapshot.Island;
            Run = snapshot.Run;
            Game = game;
            Plan = snapshot.HuntPlan;
            if (Plan != null) Cast = new HuntCast(Plan);
            if (Plan != null) Maze = (maze ?? new MazeDrawing(Plan, Island)).Finish();
            Water = (water ?? new WaterDrawing(Island, Plan)).Finish();
            var residents = new Dictionary<int, Outfit>();
            foreach (var actor in snapshot.Actors)
            {
                if (actor.Kind != ActorKind.Resident) continue;
                token.ThrowIfCancellationRequested();
                if (!(actor.Appearance is ResidentAppearance who))
                    throw new InvalidDataException("Missing resident appearance.");
                var body = BodyShape.Resident(who.Face, who.Height);
                var clothes = Wardrobe.For(who.Face, who.People, who.Age, who.Complexion, who.Occupation);
                residents.Add(actor.Id, new Outfit(body, clothes));
            }
            var chunks = new List<Chunk>();
            foreach (var chunk in district)
            {
                token.ThrowIfCancellationRequested();
                chunks.Add(chunk);
            }
            if (chunks.Count == 0) throw new InvalidDataException("Missing island geometry.");
            Models = (models ?? new DistrictModels(Island, game.Library)).Finish(chunks, Maze);
            routes ??= WildlifeRoutes.For(Island, token);
            // Picking must use the exact journeys already being drawn. A
            // first click should never rebuild the island's wildlife routes.
            Inspector = new AtlasWildlife(routes, supports);
            if (routes.Ranges.Count != 0)
                Wildlife = new WildBatch(Island.Frame, routes, token, supports);
            Guardians = GuardianActor.Prepare(Island, token, chunks);
            SpearSpace = new SpearSpace(Island, token);
            Chunks = chunks;
            Residents = residents;
        }
    }
}
