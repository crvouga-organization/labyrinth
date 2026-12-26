using System;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.Rendering;
using static System.MathF;

namespace Labyrinth.Art
{
    public sealed partial class WildBody
    {
        internal int FlipperTip(int side)
        {
            int last = -1;
            for (int i = 0; i < bind.Length; i++)
                if (bind[i].Joint == Leg + 2 * side + 1 && (last < 0 ||
                    Abs(bind[i].At.X) > Abs(bind[last].At.X))) last = i;
            return last;
        }
    }
}

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        sealed class TurtleSea : TrailIsland, ILayeredIsland
        {
            readonly IslandAtlas chart;
            IslandAtlas ILayeredIsland.Atlas => chart;

            internal TurtleSea(AnimalSpecies turtle)
                : base(turtle, population: 1, landing: new Point(-24, -20), pool: Harbor.Sea)
            {
                var bed = new LandCell[SurveyGrid.Count];
                short datum = (short)Round(100 * Harbor.Sea);
                Array.Fill(bed, new LandCell { Form = Landform.Sea, BedCm = (short)(datum - 100), WaterCm = datum });
                chart = new IslandAtlas(new LayerMap<LandCell>(bed), null, null, Atlas.Ancients,
                                        Atlas.Ruins, Atlas.Regrowth, Atlas.Wildlife, Atlas.Town);
            }
        }

        static void CheckSeaFiltering()
        {
            // A point between frames and across the wrapping texture edge.
            const int side = WaterTiles.Side;
            var slopes = new ushort[2 * side * side];
            var heaves = new ushort[slopes.Length];
            float Frame(int n)
            {
                WaterTiles.Slice(n, slopes, heaves);
                float At(int i, int j) => (float)BitConverter.UInt16BitsToHalf(heaves[2 * (j * side + i)]);
                float Row(int j) => .75f * At(side - 1, j) + .25f * At(0, j);
                return .25f * Row(68) + .75f * Row(69);
            }
            float blended = .75f * Frame(17) + .25f * Frame(18);
            var wind = new Point(4.999f, -.001f);
            var at = new Swell.Place(0, 4, 1, 1);
            var p = new Point(side - .25f, 69.25f) * (WaterTiles.Tile / side);
            float t = 17.75f / WaterTiles.Frames * (4 * Sqrt(.6405f * WaterTiles.Tile));
            float expected = blended * 6.667f * WaterTiles.Rise * WaterTiles.Tile * (.018f + .0072f * wind.Length);
            float wave = Swimmers.WindSea(p, at, wind, t);
            Require(Abs(expected - wave) < .0006f, "the swimmer missed the drawn wind wave");
        }

        static void CheckWaveBearing(IIsland island, WildPose pose, AnimalSpecies species)
        {
            var mild = Swimmers.On(island, new Point(2, 1), 0);
            var windy = Swimmers.On(island, new Point(8, 4), 0);
            var turned = new WildPose(pose.At, pose.Y, pose.Forward * (-1), 0, pose.Speed, pose.Travel,
                                      pose.Action, pose.Support, pose.Effort);
            float change = 0, slope = 0;
            for (int i = 0; i < 160; i++)
            {
                float t = i / 16f;
                var a = mild.Place(pose, species, t, out _);
                var b = windy.Place(pose, species, t, out var up);
                var c = windy.Place(turned, species, t, out var down);
                var u = up.Attitude;
                var v = down.Attitude;
                Require(Abs(b.Y - c.Y) < .0001f && Abs(u.Pitch + v.Pitch) < .0001f &&
                        Abs(u.Roll + v.Roll) < .0001f && b.WithHeight(pose.Y).Equals(pose),
                        "a reversed swimmer rode a different wave");
                change = Max(change, Abs(b.Y - a.Y));
                slope = Max(slope, Abs(u.Pitch) + Abs(u.Roll));
            }
            Require(change > .005f && slope > .025f, "a change in wind or water slope was lost");
        }

        static void CheckShellSupport(AnimalSpecies turtle)
        {
            // A real measured swim with a known smooth slope, then the same
            // journey under a falling tide. A dry visitor never reads it.
            var island = new TurtleSea(turtle);
            var routes = new WildlifeRoutes(island);
            var range = routes.Ranges[0];
            Require(range.HomeStatus == TrailEnd.Resource && range.Food.End == TrailEnd.Resource,
                    "missing the sea passage");
            int reads = 0;
            float rise = .26f;
            Ride Swell(Waters sea, in WildPose pose, float length, float seconds, Point wind,
                       float rain, in Water water)
            {
                reads++;
                return new Ride(rise, .12f, -.17f);
            }
            var surface = new WildSurface(island, default, 0, Swell);
            const int when = 120;
            Require(range.Observe(when, 0, out var p) && p.Support == WildSupport.Water,
                    "left the measured waterline");
            CheckWaveBearing(island, p, turtle);
            var up = surface.Place(p, turtle, 4, out var motion);
            Require(reads == 1 && motion.Attitude.Pitch == .12f && motion.Attitude.Roll == -.17f &&
                    Abs(motion.Depth - 1.26f) < .001f && up.WithHeight(p.Y).Equals(p),
                    "the tide changed the route or left the shell flat");
            var batch = new WildBatch(island.Frame, routes);
            var eye = p.At + new Point(0, -7);
            batch.Show(eye, p.Y + 1.58f, PI, -.18f, when, 4, .7f, surface: surface);
            Require(reads == 1 && batch.Bodies == 0, "a hidden shell was still fitted");
            batch.Show(eye, p.Y + 1.58f, 0, -.18f, when, 4, .7f, surface: surface);
            Require(reads == 2 && batch.Bodies == 1, "missing a visible swimmer");
            var live = Swimmers.On(island, new Point(4, 2), .25f);
            void Draw()
            {
                for (int k = 0; k < 96; k++)
                    batch.Show(eye, p.Y + 1.58f, 0, -.18f, when, k / 12f, .7f, surface: live);
            }
            Draw();
            long bytes = MeasuredBytes(Draw);
            Require(bytes == 0, $"a moving sea allocated {bytes} bytes");
            batch.Show(eye, p.Y + 1.58f, 0, -.18f, when, 4, .7f, surface: surface);
            var trace = new AtlasWildlife(routes);
            var hit = new AtlasHit(p.At, p.Y, AtlasSurface.Animal, "Wildlife");
            var tip = batch.Frames[0].At;
            var report = trace.Resolve(hit, tip, when, 4, surface: surface);
            Require(report.Colony == range.Index + 1 && report.Member == 1 &&
                    trace.Resolve(hit, tip, when, 4).Colony == 0, "the atlas saw a different sea");
            rise = -.96f;
            var shoal = surface.Place(p, turtle, 4, out var grounded);
            float draft = WildTrail.Immersion(turtle.Form) * turtle.Length;
            Require(grounded.Attitude.Pitch == 0 && grounded.Attitude.Roll == 0 && grounded.Depth < draft &&
                    Abs(shoal.Y - draft - island.Sample(p.At).Y) < .001f,
                    "the shell rolled through a shoal");
            var dry = new WildPose(p.At, p.Y, p.Forward, 0, 0, 0, WildAction.Rest, WildSupport.Ground, 0);
            int old = reads;
            Require(surface.Place(dry, turtle, 4, out _).Equals(dry) && reads == old,
                    "the swell lifted a dry animal");
        }

        sealed class TurtleBank : TrailIsland, IIsland
        {
            internal TurtleBank(AnimalSpecies species) : base(species, population: 1) { }
            // The starboard side crosses a sloping spit while the port
            // side remains in open water.
            Surface IIsland.Sample(Point p) =>
                new Surface(-.38f + .37f * Max(0, p.X), 0, .3f, .5f, 0, .8f, 0, default);
        }

        static void CheckRidley()
        {
            var species = Enumerable.Range(1, FieldGuide.AnimalCount).Select(i => FieldGuide.Animal(i))
                .First(a => a.Form == Creature.Turtle && (a.Habitat & Rooting.Sea) != 0);
            CheckSeaFiltering();
            CheckShellSupport(species);
            IIsland bank = new TurtleBank(species);
            float length = species.Length, draft = WildTrail.Immersion(species.Form) * length;
            var moving = new WildPose(default, 0, new Point(0, 1), 0, .19f, 0, WildAction.Outward, WildSupport.Water, 0);
            var resting = new WildPose(default, 0, moving.Forward, 0, 0, 0, WildAction.Rest, WildSupport.Water, 0);
            foreach (bool fine in new[] { true, false })
            {
                var body = new WildBody(species, fine);
                var mesh = new AnimalSkin.Frame[body.Coat.Length];
                int left = body.FlipperTip(0), right = body.FlipperTip(1), rear = body.FlipperTip(3);
                body.Pose(moving, 0, 0, mesh);
                float peak = float.MinValue;
                int ridge = 0;
                for (int i = 0; i < mesh.Length; i++)
                    if (mesh[i].At.Y > peak) { ridge = i; peak = mesh[i].At.Y; }
                Require(peak > .052f && peak < .080f && mesh[right].At.X > 1.7f * mesh[rear].At.X,
                        "shell or flipper proportions lost");
                float forward = -1, back = 1, lifted = -1, dipped = 1;
                float gap = 1, offset = 0;
                for (int k = 0; k < 96; k++)
                {
                    float t = k / 24f;
                    var swim = new WildPose(default, 0, moving.Forward, 0, moving.Speed, moving.Speed * t,
                                            moving.Action, moving.Support, 0);
                    body.Pose(swim, t, 0, mesh);
                    var a = mesh[left].At;
                    var b = mesh[right].At;
                    Require(Abs(a.Y - b.Y) < .001f && Abs(a.Z - b.Z) < .001f && Abs(a.X + b.X) < .001f,
                            "foreflippers lost their paired stroke");
                    forward = Max(forward, b.Z);
                    back = Min(back, b.Z);
                    lifted = Max(lifted, b.Y);
                    dipped = Min(dipped, b.Y);
                    var water = new Buoyancy(default, .38f, bank);
                    body.Pose(swim, t, 0, mesh, floating: water);
                    Require(mesh[left].At == a, "a sandbank on one side raised both foreflippers");
                    offset = Max(offset, mesh[right].At.Y - b.Y);
                    foreach (var vertex in mesh)
                    {
                        var q = vertex.At;
                        gap = Min(gap, q.Y - bank.Sample(new Point(q.X, q.Z)).Y);
                    }
                }
                Console.WriteLine($"Flipper at a bank {gap:F4} m, lifted {offset:F4} m");
                Require(gap >= -.001f && offset > .03f, "a shallow stroke crossed a sloping bed");
                Require(forward - back > .22f && lifted - dipped > .12f && lifted <= 0,
                        "the front foil merely turned or rose clear of the water");

                // The same joints settle onto a bed just below the surface.
                body.Pose(moving, 1, 0, mesh, floating: new Buoyancy(default, draft));
                float belly = float.MaxValue;
                foreach (var p in mesh) belly = Min(belly, p.At.Y);
                Require(Abs(belly + draft) < .004f, "a grounding swimmer cut through the bed");

                // A slope rotates the original shell about its waterline.
                body.Pose(resting, .3f, 0, mesh);
                var keel = mesh[ridge].At;
                float still = mesh[right].At.Y;
                body.Pose(resting, 1.5f, 0, mesh);
                Require(Abs(mesh[right].At.Y - still) > .018f && mesh[ridge].At == keel,
                        "the resting swimmer froze or pumped its shell");
                body.Pose(resting, .3f, 0, mesh, floating: new Buoyancy(new Ride(0, .17f, .14f), 1));
                Require(mesh[ridge].At.X > keel.X && mesh[ridge].At.Z < keel.Z &&
                        mesh[left].At.Y > mesh[right].At.Y + .06f, "shell roll or pitch reversed");
            }
        }
    }
}
