using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Player;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        internal Chunk PavedHome(WildRange range, WildSupports fitted, float rise, float grade = .08f)
        {
            stand = new PlantCut((ILayeredIsland)island);
            supports = fitted;
            var home = range.Food[0];
            V start = At(home.At, home.Y);
            V Corner(float x, float z) => start + new V(x, rise + grade * x, z);
            V a = Corner(-1, -1), b = Corner(-1, 1), c = Corner(1, 1), d = Corner(1, -1);
            RegisterFlag(a, b, c);
            RegisterFlag(a, c, d);
            HomeSign(range, start, V.Normalize(new V(-grade, 1, 0)), 0);
            CrossFlags(range);
            return Take();
        }
    }
}

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckTreads(IIsland island, WildlifeRoutes routes, WildPose raw)
        {
            var ant = routes.Ranges[0];
            var fitted = new WildSupports();
            var home = ant.Food[0];
            const float rise = .024f;
            var mesh = new Workshop(island).PavedHome(ant, fitted, rise);
            Require(mesh.Indices.Length != 0, "lost the burrow under a tread");
            foreach (var v in mesh.Vertices)
                Require(v.Y > home.Y + rise + (v.X - home.At.X) * .08f, "entrance crossed the sloping stone");

            var lower = new WildSupports();
            new Workshop(island).PavedHome(ant, lower, -.06f);
            Require(lower.Place(ant, raw).Y == raw.Y, "lowered paving moved the ant");

            // A bee searching for a lost bloom can land on a second
            // stone, beyond the influence of the burrow. The rise must
            // continue into the first fraction of the return flight.
            var bee = GuideForm(Creature.Bee);
            var swarm = ant.Colony;
            swarm.Species = bee.Id;
            var tip = home.At + new Point(.78f, 0);
            var flight = new WildTrail(new List<TrailPoint>
            {
                home, new TrailPoint(tip, home.Y + .45f, WildSupport.Air, .9f),
                new TrailPoint(tip, home.Y, WildSupport.Ground, 1.35f)
            }, TrailEnd.Missing);
            var returning = new WildRange(1, swarm, ant.Site, bee, ant.Facing, flight, ant.Water, TrailEnd.Resource);
            new Workshop(island).PavedHome(returning, fitted, rise, .013f);
            var search = new WildPose(tip, home.Y, ant.Facing, 0, 0, 0, WildAction.Search, WildSupport.Ground, 0);
            var first = new WildPose(tip, home.Y + .005f, ant.Facing, 0, .1f, 0, WildAction.Return, WildSupport.Air, 0);
            var perched = fitted.Place(returning, search);
            var leaving = fitted.Place(returning, first);
            Require(perched.Y > home.Y + rise + .78f * .013f && leaving.Y > perched.Y &&
                    leaving.Y < perched.Y + .006f, "landing or lift-off cut through the flags");

            // A wader can build a level cup across a causeway sloping
            // sharply down to the river. The low rim, splayed twigs
            // and underside all have to stay above the same stone.
            var species = GuideForm(Creature.Waterbird);
            var colony = ant.Colony;
            colony.Home = Refuge.Nest;
            colony.Species = species.Id;
            var site = ant.Site;
            site.Radius = .53f;
            var bird = new WildRange(0, colony, site, species, ant.Facing, ant.Food, ant.Water, TrailEnd.Resource);
            var nest = new Workshop(island).PavedHome(bird, fitted, rise, .52f);
            var root = new WildPose(home.At, home.Y, ant.Facing, 0, 0, 0, WildAction.Rest, WildSupport.Ground, 0);
            float y = fitted.Place(bird, root).Y;
            int floors = 0;
            foreach (var v in nest.Vertices)
            {
                Require(v.Y > home.Y + rise + (v.X - home.At.X) * .52f, "nest cuts the causeway");
                if (v.Y == y && v.X == home.At.X && v.Z == home.At.Z) ++floors;
            }
            Require(floors > 0 && y > fitted.Place(ant, root).Y, "wader lost its lining");

            // Compare interpolated forward and return poses with the stone
            // itself at each point, including both sides of the final edge.
            int outward = 0, inward = 0;
            bool far = false;
            float last = 0;
            for (int i = 0; i < Rules.Day * 2; ++i)
            {
                if (!ant.ObserveSlot(i * .5f, 0, out _, out var p)) { last = 0; continue; }
                var q = fitted.Place(ant, p);
                float d = p.At.Distance(home.At);
                if (d < .99f)
                {
                    Require(q.Y >= home.Y + rise + (q.At.X - home.At.X) * .08f, "ant sank below the tread");
                    if (q.Action == WildAction.Outward) ++outward;
                    if (q.Action == WildAction.Return) ++inward;
                }
                if (d > 2 && q.Y == p.Y) far = true;
                Require(q.At.Equals(p.At) && q.Forward.Equals(p.Forward) && q.Travel == p.Travel &&
                        q.Action == p.Action && q.Speed == p.Speed, "height changed the journey");
                float delta = q.Y - p.Y;
                if (last != 0) Require(Abs(delta - last) < .003f, "step in the middle of a tread");
                last = delta;
            }
            Require(outward > 0 && inward > 0 && far, "unexercised entrance and return");

            var raised = fitted.Place(ant, raw);
            var batch = new WildBatch(island.Frame, routes, supports: fitted);
            var inspector = new AtlasWildlife(routes, fitted);
            void Show() => batch.Show(raw.At, raw.Y + 1.58f, 0, -1.5f, 30, 1, .56f);
            Show();
            var hit = new AtlasHit(raw.At, raw.Y, AtlasSurface.Animal, "Wildlife");
            var pick = inspector.Resolve(hit, batch.Frames[0].At, 30, 1);
            Require(raised.Y > raw.Y && pick.Pose.HasValue && pick.Pose.Value.Y == raised.Y,
                    "picker and animal stand on different surfaces");
            Require(MeasuredBytes(Show) == 0, "measuring a fitted support allocated");
            var wing = new WildPose(raw.At, 1, raw.Forward, 0, 0, 0, WildAction.Rest, WildSupport.Air, 0, .6f, pivot: 2);
            var drink = new WildPose(raw.At, 1, raw.Forward, 0, 0, 0, WildAction.Drink,
                                     WildSupport.Ground, 1, waterline: .08f, pivot: 2);
            var turn = new WildPose(raw.At, 1, raw.Forward, 0, 0, 0, WildAction.Rest,
                                    WildSupport.Ground, .4f, .6f, waterline: .08f, pivot: -2);
            var swim = new WildPose(raw.At, 1, raw.Forward, 0, 0, 0, WildAction.Rest,
                                    WildSupport.Water, 0, .6f, waterline: .08f, pivot: 2);
            Require(wing.Pivot == 0 && drink.Pivot == 0 && swim.Pivot == 0 && swim.Roost == 0 &&
                    float.IsNaN(swim.Waterline) && turn.WithHeight(2).Pivot == -2 && turn.Roost == 0 &&
                    float.IsNaN(turn.Waterline), "pose confused the turning arc with another contact");
            Require(wing.WithHeight(2).Roost == wing.Roost &&
                    Abs(drink.WithHeight(1.03f).Waterline - .05f) < .00001f, "changed an absolute contact");
        }
    }
}
