using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Rendering;

namespace Labyrinth.Player
{
    // Give the loading page a quarter of a 60 Hz frame. When each
    // redraw costs more than a tenth of a second, leave room for
    // several updates between them. Keep polling input on every update.
    internal struct LoadingBudget
    {
        const int Threshold = 7;
        public const int Interval = 4;
        int late, ordinary, delayed;
        bool Boost => late == Threshold;
        // If even the updates without a redraw stay slow, restore
        // the loading display. Keep the extra preparation time.
        public bool Sparse => Boost && delayed < Interval;

        public double Seconds(double seconds)
        {
            if (!(seconds > 0 && seconds < 2)) this = default;
            else if (seconds > .1)
            {
                if (Boost) delayed = Math.Min(Interval, delayed + 1);
                else ++late;
                ordinary = 0;
            }
            else if (!Boost) late = Math.Max(0, late - 2);
            // Wait for two whole groups of updates. The skipped
            // redraws alone can account for three quick callbacks.
            else
            {
                delayed = 0;
                if (++ordinary >= 2 * Interval) this = default;
            }
            return Boost && seconds > .1 ? 1.75 / 60 : .75 / 60;
        }
    }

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
        public WildBatch Wildlife { get; private set; }
        public AnimalField Animals { get; private set; }
        public AtlasWildlife Inspector { get; private set; }
        public GuardianActor[] Guardians { get; private set; }
        public SpearSpace SpearSpace { get; private set; }
        public readonly IReadOnlyDictionary<int, Outfit> Residents;
        public readonly RunPlan Plan;       // null outside a hunt
        public readonly HuntCast Cast;
        public readonly MazeDrawing Maze;  // null outside a hunt
        public readonly DistrictModels Models;
        public readonly WaterDrawing Water;

        public static SceneAssets Load(PlaySnapshot snapshot, PlayerAssets game, IEnumerable<Chunk> district,
            CancellationToken token, WildlifeRoutes routes = null, WildSupports supports = null) =>
            Steps(snapshot, game, district, token, routes, supports).Last();

        SceneAssets(PlaySnapshot snapshot, PlayerAssets game, IEnumerable<Chunk> district, CancellationToken token,
                    MazeDrawing maze, DistrictModels models, Dressing dressed, WaterDrawing water)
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
            Chunks = chunks;
            Residents = dressed.Residents;
        }

        // Nothing can observe a half-fitted island. The browser can yield
        // between complete fields, using the same routes, supports and chunks.
        internal static IEnumerable<SceneAssets> Steps(PlaySnapshot snapshot, PlayerAssets game, IEnumerable<Chunk> district,
            CancellationToken token, WildlifeRoutes routes = null, WildSupports supports = null, MazeDrawing maze = null,
            DistrictModels models = null, Dressing dressed = null, WaterDrawing water = null)
        {
            var scene = new SceneAssets(snapshot, game, district, token, maze, models, dressed, water);
            var island = scene.Island;
            var plan = scene.Plan;
            routes ??= WildlifeRoutes.For(island, token);
            if (plan != null) _ = plan.Walks;
            // Picking must reuse the journeys that are drawn.
            scene.Inspector = new AtlasWildlife(routes, supports);
            var yard = Apiary.For(island, plan);
            if (routes.Ranges.Count != 0 || yard?.Flights.Count > 0)
                scene.Wildlife = new WildBatch(island.Frame, routes, token, supports, species => AnimalWild.Knows(species, out _), yard);
            yield return null;
            token.ThrowIfCancellationRequested();
            foreach (var _ in AnimalSheet.Prepare()) token.ThrowIfCancellationRequested();
            scene.Animals = new AnimalField(island, plan, routes, supports, AnimalField.Lamps(scene.Chunks), token);
            yield return null;
            token.ThrowIfCancellationRequested();
            scene.Guardians = GuardianActor.Prepare(island, token, scene.Chunks);
            yield return null;
            token.ThrowIfCancellationRequested();
            scene.SpearSpace = new SpearSpace(island, token);
            yield return scene;
        }
    }
}
