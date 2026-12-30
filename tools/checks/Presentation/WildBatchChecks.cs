using System;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Player;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckTidalSupport()
        {
            var turtle = GuideForm(Creature.Turtle);
            float draft = WildTrail.Immersion(turtle.Form)*turtle.Length;
            var swim = new WildPose(new Point(3,4), Harbor.Sea, new Point(0,1), 0, .13f, 7,
                                    WildAction.Outward, WildSupport.Water, 0);
            var walk = new WildPose(swim.At, Harbor.Sea, swim.Forward, 0, .13f, 7,
                                    WildAction.Outward, WildSupport.Ground, 0);
            var wave = new Water(Harbor.Sea+.23f, Harbor.Sea-1, default, 0, true);
            var ebb = new Water(Harbor.Sea-.18f, wave.Bed, default, 0, true);
            var shoal = new Water(ebb.Level, ebb.Level-.4f*draft, default, 0, true);
            var pool = new Water(wave.Level, wave.Bed, default, 0, false);
            var crest = WildBatch.Afloat(swim,draft,wave);
            Require(crest.Y == wave.Level && WildBatch.Afloat(swim,draft,ebb).Y == ebb.Level &&
                    MathF.Abs(WildBatch.Afloat(swim,draft,shoal).Y-shoal.Bed-draft) < .00001f &&
                    crest.WithHeight(swim.Y).Equals(swim), "swimming body left the swell, seabed or route");
            Require(WildBatch.Afloat(swim,draft,pool).Equals(swim) && WildBatch.Afloat(walk,draft,wave).Equals(walk) &&
                    WildBatch.Afloat(swim,0,wave).Equals(swim), "swell lifted a river, dry or submerged body");
        }

        static void CheckWildBuffers()
        {
            var buffers = new WildBuffers();
            const int most = 20480;
            bool Fit(int count, int indices) => buffers.Fit(count, indices, most, most * 6);
            Require(!Fit(0, 0) && Fit(282, 1452) && buffers.Vertices == 512 &&
                    buffers.Indices >= 1452, "two visitors uploaded the whole colony");
            Require(!Fit(300, 1800) && Fit(513, 2100) && buffers.Vertices == 1024,
                    "wildlife failed to grow at a vertex boundary");
            for (int i = 0; i < 400; i++)
                Require(!Fit(512 + i % 2, 2100), "camera turn churned the wildlife buffers");
            Require(Fit(1000, 6147) && buffers.Indices >= 6147, "wildlife indices overran their page");
            Require(Fit(most, most * 6) && buffers.Vertices == most && buffers.Indices == most * 6,
                    "wildlife lost the largest shoal or exceeded the island's allocation");
            for (int i = 1; i < 180; i++) Require(!Fit(282, 1452), "a passing gap dropped the shoal");
            Require(Fit(282, 1452) && buffers.Vertices == 512 && !Fit(0, 0) && !Fit(282, 1452),
                    "small wildlife view did not settle after the shoal passed");
            buffers = default;
            Require(buffers.Fit(40, 51, 40, 240) && buffers.Vertices == 40 && buffers.Indices == 240,
                    "a tiny island reserved a full wildlife page");
        }

        static void CheckWildBatch()
        {
            CheckWildBuffers();
            CheckTidalSupport();
            CheckFlyby();
            CheckRidley();
            var island = new TrailIsland(GuideForm(Creature.Deer), population: 23);
            CheckDistance(island.Frame);
            var routes = new WildlifeRoutes(island);
            var route = routes.Ranges[0];
            var batch = new WildBatch(island.Frame, routes);
            var visitors = new bool[route.Colony.Population];
            int active = 0, peak = 0, when = 0;
            for (int tick = 0; tick < Rules.Day; tick += 11)
            {
                // An indexed departure and an individual observer must
                // identify the same member in a crowded group.
                int count = 0;
                for (int i = 0; i < route.Slots; ++i)
                {
                    bool visible = route.ObserveSlot(tick, i, out int member, out var pose);
                    Require(route.Observe(tick, member, out var other) == visible &&
                            pose.At.Equals(other.At) && pose.Y == other.Y && pose.Travel == other.Travel &&
                            pose.Action == other.Action && pose.Forward.Equals(other.Forward),
                            "departure and individual journey disagree");
                    if (visible)
                    {
                        visitors[member] = true;
                        ++count;
                    }
                }
                int direct = 0;
                for (int i = 0; i < route.Colony.Population; ++i)
                    if (route.Observe(tick, i, out _)) ++direct;
                Require(count == direct, "two animals departed from the same slot");
                if (count > peak) { peak = count; when = tick; }
            }
            foreach (var member in visitors) if (member) ++active;
            Require(peak > 1 && active > route.Slots && route.Slots < route.Colony.Population, "visitors failed to rotate");

            Point near = new Point(2, -3), distant = new Point(2, -48);
            void Draw(Point eye, float yaw, float ticks)
            {
                batch.Show(eye, 3.2f, yaw, 0, ticks, ticks / Rules.Hz, .52f);
            }
            Draw(near, 0, when);
            Require(batch.Changed && batch.Detailed == peak && batch.Bodies == peak &&
                    batch.IndexCount > 0 && batch.Omitted == 0, "missed close visitors");
            var before = (AnimalSkin.Frame[])batch.Frames.Clone();
            int n = batch.Count;
            Draw(near, 0, when);
            Require(!batch.Changed, "stable silhouettes resubmitted their indices");
            for (int j = 0; j < batch.IndexCount; ++j)
                Require(batch.Indices[j] < n, "wildlife batch crossed its live vertex range");
            for (int j = 0; j < n; ++j)
            {
                var p = before[j].At;
                Require(Vector3.Min(p, batch.Minimum) == batch.Minimum && Vector3.Max(p, batch.Maximum) == batch.Maximum,
                        "visible limb outside the upload bounds");
            }
            Draw(distant, 0, when);
            int far = batch.Count;
            Require(batch.Changed && batch.Bodies == peak && batch.Detailed == 0 && far < n,
                    "distant colony lost or uploaded a detailed body");
            Draw(distant, MathF.PI, when);
            Require(batch.Count == 0 && batch.IndexCount == 0, "uploaded a whole flock behind the eye");
            Draw(near, 0, when);
            Require(batch.Count == n && batch.Changed, "re-entered a chunk with old topology");
            for (int j = 0; j < n; ++j)
                Require(batch.Frames[j].At == before[j].At && batch.Frames[j].Normal == before[j].Normal,
                        "the camera restarted a trip");
            // At adult eye height, ant legs project to a fraction
            // of a pixel. Match exactly the same visitor on a lean-in.
            var colony = new TrailIsland(GuideForm(Creature.Ant), population: 1);
            var ants = new WildlifeRoutes(colony);
            var line = new WildBatch(colony.Frame, ants);
            var worker = ants.Ranges[0];
            Require(worker.Observe(30, 0, out var at), "missing forager on departure");
            line.Show(at.At, at.Y + 1.58f, 0, -1.5f, 30, 1, .56f);
            int tiny = line.Count;
            Require(line.Bodies == 1 && tiny > 0 && tiny <= 28, "subpixel feet displaced a distant insect");
            // The picker stores a flat 15-bit vertex ID. Any corner
            // of a drawn triangle must identify the same journey.
            CheckTreads(colony, ants, at);
            var trace = new AtlasWildlife(ants);
            var hit = new AtlasHit(at.At, at.Y, AtlasSurface.Animal, "Wildlife");
            Require(line.Frames.Length <= 32768, "wildlife vertex escaped the survey key");
            for (int i = 0; i < tiny; ++i)
            {
                var note = trace.Resolve(hit, line.Frames[i].At, 30, 1);
                Require(note.Colony == worker.Index + 1 && note.Member == 1 &&
                        note.Pose.HasValue && note.Pose.Value.At.Equals(at.At),
                        "visible insect lost its measured colony");
            }
            var miss = trace.Resolve(hit, line.Frames[0].At + new Vector3(.0001f, .0002f, .0003f), 30, 1);
            Require(miss.Colony == 0, "nearby ground assigned to a walking ant");
            line.Show(at.At, at.Y + .27f, 0, -1.5f, 30, 1, .56f);
            Require(line.Bodies == 1 && line.Count > tiny && line.Changed && line.Detailed == 0,
                    "missing middle-distance arthropod gait");

            static int Run(WildBatch b)
            {
                int total = 0;
                for (int tick = 0; tick < 120; ++tick)
                {
                    float t = tick * 31;
                    b.Show(new Point(2, -3), 3.2f, .001f * tick, 0, t, t / Rules.Hz, .52f);
                    total += b.Count;
                }
                return total;
            }
            int expected = Run(batch);
            int result = 0;
            long bytes = MeasuredBytes(() => result = Run(batch));
            Require(expected == result && result > 0, "wildlife batch diverged");
            Require(bytes == 0, $"wildlife batch allocated {bytes} bytes");
            Console.WriteLine($"Wildlife batch {active} visitors through {route.Slots} slots, peak {peak} bodies, " +
                              $"{n}/{far} vertices, {bytes} B per 120 observations");
        }
    }
}
