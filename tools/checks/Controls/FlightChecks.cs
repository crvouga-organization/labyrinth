using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.Rendering;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.Tests.Journey;
using Labyrinth.World;
using static System.MathF;
using Vector3 = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Separate from short control checks. Refit each district once, using
        // the same ingredient library and wildlife routes as the Web player.
        static void FlightChecks(string[] args)
        {
            int start = Array.IndexOf(args, "--seed"), count = Array.IndexOf(args, "--count");
            int assets = Array.IndexOf(args, "--assets");
            ulong seed = start < 0 ? 0 : Rules.ParseSeed(args[start + 1]);
            int n = count < 0 ? 1 : int.Parse(args[count + 1]);
            Require(n > 0 && n <= 10000, "Invalid flight count");
            try
            {
                new AtlasPilot(1, new ControlIsland(), null, Array.Empty<Chunk>());
                throw new InvalidDataException("Accepted a chart without a survey");
            }
            catch (InvalidOperationException) { }
            if (Array.IndexOf(args, "--bank") >= 0) CheckBankPages(seed);
            IngredientLibrary library = assets < 0 ? null :
                IngredientLibrary.Open(file => File.ReadAllBytes(Path.Combine(args[assets + 1], file)), args[assets + 2]);
            Console.WriteLine(library == null ? "Portable mesh study" : "Web ingredient and section study");
            for (int i = 0; i < n; i++, seed = Rules.Successor(seed))
            {
                var island = Surveyor.Survey(seed, 1, null, default);
                var routes = new WildlifeRoutes(island);
                var mesh = (library == null ? District.Build(island) :
                    District.Build(island, library, groupByStreet: true, wildlife: routes))
                    .SelectMany(District.VisibleSections).ToArray();
                CheckFlightSweeps(island, mesh);
                for (int chapter = 1; chapter <= 6; chapter++) Fly(chapter, island, routes, mesh);
            }
        }

        // Apply the renderer's transforms independently. A protruding oar
        // or shaft can lie outside a nominal hull or paddle footprint.
        static void CheckFlightSweeps(IIsland island, Chunk[] mesh)
        {
            Require(Mechanics.EntranceTravel <= GateSize.Outer.Height &&
                Mechanics.LockTravel <= GateSize.Grille.Height && Mechanics.SluiceTravel <= GateSize.Sluice.Height,
                "Gate travel exceeds the reserved leaf height");
            var harbor = island.Port.Harbor;
            var wheel = District.Wheel(island);
            var axle = new Vector3(wheel.Center.X, wheel.Axle, wheel.Center.Z);
            var axis = new Vector3(wheel.Axis.X, 0, wheel.Axis.Z);
            foreach (var chunk in mesh)
            {
                if (chunk.Group != 1 && chunk.Group != 3) continue;
                var surface = new AtlasPilot.Clearance(chunk.Group == 1 ? harbor.Berth : wheel.Center);
                surface.Read(chunk, harbor, wheel);
                if (chunk.Davit != TenderPart.None)
                {
                    // Both legs, going into the water, heaving in the
                    // swell, reaching across the pins and taking the load.
                    var sea = Waters.For(island);
                    for (int t = 0; t <= 2 * harbor.Crossing; t += 3)
                    {
                        var pose = harbor.Passage(t);
                        var ride = sea.Aboard(harbor, pose, t / (float)Rules.Hz, 1);
                        var frame = TenderRig.Frame(chunk.Davit, harbor, pose, ride);
                        foreach (var v in chunk.Vertices)
                        {
                            var p = frame.Position(new Vector3(v.X, v.Y, v.Z));
                            float top = surface.At(new Point(p.X, p.Z), false);
                            if (!Rules.Finite(top) || top + .001f < p.Y)
                                throw new InvalidDataException($"Uncovered {chunk.Davit} at {p} phase {t}");
                        }
                    }
                    continue;
                }
                for (int step = 0; step <= 4; step++)
                {
                    var rotation = System.Numerics.Quaternion.CreateFromAxisAngle(axis, step * 1.3f);
                    var boat = harbor.Boat(step * harbor.Crossing / 4);
                    foreach (var v in chunk.Vertices)
                    {
                        var p = chunk.Group == 1 ? new Vector3(v.X + boat.X, v.Y, v.Z + boat.Z) :
                            axle + Vector3.Transform(new Vector3(v.X, v.Y, v.Z) - axle, rotation);
                        float top = surface.At(new Point(p.X, p.Z), false);
                        Require(Rules.Finite(top) && top + .001f >= p.Y, "Incomplete flight sweep");
                    }
                }
            }
        }

        // Observe the normal two-seat validation journey, including the
        // transfer. Read the public snapshot on both sides of each bank.
        static void CheckBankPages(ulong seed)
        {
            var chart = Surveyor.Create(seed, null, default);
            var charts = RoomCharts.Read(seed, chart.Encode(), false);
            int done = 0;
            void Observe(JourneyOperation op, int seat, ReadOnlySpan<Command> commands, Expedition game,
                         VillageLife life, string stage)
            {
                if (op != JourneyOperation.Step || game.Tick == 0 || game.Run * 2 + (game.Won ? 1 : 0) != done)
                    return;
                var before = game.Checkpoint();
                using var bytes = new MemoryStream();
                using var sink = new BinaryWriter(bytes);
                SnapshotCodec.Write(sink, game, life.Village, new ContactHistory(), new ActorSamples());
                var frame = new RoomFrame(game.Tick, game[0].Ack, game.Run, bytes.ToArray());
                var snapshot = SnapshotCodec.Read(frame, charts, new PlayOffer[Rules.Crew][]);
                Require(game.Won == snapshot.Won, "Lost bank in voyage snapshot");
                var atlas = ((ILayeredIsland)snapshot.Island).Atlas;
                for (int i = 0; i < 8; i++)
                {
                    var map = new AtlasMap(atlas, (AtlasPage)i, !snapshot.Won);
                    Require(map.Page == (AtlasPage)i && map.Regional == (!game.Won && i >= 3) &&
                        map.Pixels.Length == SurveyGrid.Count, "Incorrect hosted page after transfer");
                }
                Require(before.AsSpan().SequenceEqual(game.Checkpoint()), "Book changed voyage");
                done++;
                Console.WriteLine($"Survey {game.Island.Seed}, leg {game.Run}, tick {game.Tick}, won {game.Won}, pages 1–8");
            }
            JourneyDriver.Run(chart, life => new SurveyContacts(), Observe);
            Require(done == 4, "Missed a survey before or after stow");
        }

        // Project the ordinary renderer's posed bodies into a 16:9 lens.
        // Stagger the time of arrival without moving a refuge or an animal.
        static void WildlifeDetail(AtlasPilot pilot, IIsland island, WildlifeRoutes routes)
        {
            var batch = new WildBatch(island.Frame, routes);
            int seen = 0, total = 0;
            float vertical = Tan(FrameFacts.VerticalFov / 2), horizontal = vertical * 16 / 9;
            float cone = .95f / Sqrt(1 + vertical * vertical + horizontal * horizontal);
            for (int offset = 6; offset <= 18; offset += 4)
            for (int t = 12; t <= 24; t += 2)
            {
                var p = pilot.At(t);
                int seconds = t + offset;
                batch.Show(p.Eye, p.Height, p.Yaw, p.Pitch, seconds * Rules.Hz, seconds, cone);
                total++;
                Point forward = Point.Forward(p.Yaw);
                for (int i = 0; i < batch.Count; i++)
                {
                    var point = batch.Frames[i].At;
                    Point delta = new Point(point.X, point.Z) - p.Eye;
                    float ahead = delta.Dot(forward), dy = point.Y - p.Height;
                    float depth = ahead * Cos(p.Pitch) + dy * Sin(p.Pitch);
                    if (depth < .052f || depth > 12 || Abs(delta.Dot(forward.Right)) > horizontal * depth ||
                        Abs(dy * Cos(p.Pitch) - ahead * Sin(p.Pitch)) > vertical * depth) continue;
                    seen++;
                    break;
                }
            }
            Console.WriteLine($"Wildlife {island.Seed}, near detail in frustum {seen}/{total} samples before occlusion");
            Require(seen != 0, "No nearby wildlife projected at any arrival time");
        }

        static void Fly(int chapter, IIsland island, WildlifeRoutes routes, Chunk[] mesh)
        {
            var timer = Stopwatch.StartNew();
            AtlasPilot.Clearance surface = null;
            var pilot = new AtlasPilot(chapter, island, routes, mesh, c => surface = c);
            timer.Stop();
            var seat = new ViewFrame(OnDeck(island, 19), OnDeck(island, 20), .5f, new Controls(), new Preferences());
            var before = pilot.At(0);
            float low = float.PositiveInfinity, ground = low, speed = 0, turn = 0, distance = 0, pitch = 0;
            const int rate = 120;
            for (int step = 1; step <= rate * AtlasPilot.Duration; step++)
            {
                var p = pilot.At(step / (float)rate);
                var view = new ViewFrame(seat, p);
                Require(view.EyeSeat == -1 && seat.EyeSeat == 0 && view.Current == seat.Current &&
                    view.Previous == seat.Previous && view.Clock == seat.Clock && view.Seconds == seat.Seconds &&
                    view.Boat.Equals(seat.Boat) && view.Cargo.Equals(seat.Cargo) && view.Roll == 0 &&
                    seat.Eye.Equals(island.Port.Harbor.Seat(0)), "Flight changed the seated view");
                // Independent camera-space projection. The subject is centred,
                // forward of the near plane and well within the ordinary far clip.
                Point delta = p.Target - view.Eye, forward = Point.Forward(view.Yaw);
                float ahead = delta.Dot(forward), dy = p.Level - view.Height;
                float depth = ahead * Cos(view.Pitch) + dy * Sin(view.Pitch);
                float x = delta.Dot(forward.Right), y = dy * Cos(view.Pitch) - ahead * Sin(view.Pitch);
                float half = depth * Tan(FrameFacts.VerticalFov / 2);
                Require(depth > .052f && depth < 1650 && Abs(x) < .001f * half &&
                    Abs(y) < .001f * half, "Subject left the lens");
                var soil = island.Sample(view.Eye);
                ground = Min(ground, view.Height - Max(soil.Y, soil.Water));
                low = Min(low, view.Height - surface.At(view.Eye, false));
                float rise = view.Height - before.Height;
                float length = Sqrt(rise * rise + (view.Eye - before.Eye).Squared);
                speed = Max(speed, rate * length);
                distance += length;
                float angle = view.Yaw - before.Yaw;
                float pan = Atan2(Sin(angle), Cos(angle));
                turn = Max(turn, rate * Max(Abs(pan), Abs(view.Pitch - before.Pitch)));
                pitch = Max(pitch, Abs(view.Pitch));
                before = p;
            }

            // Apply the only change in a private copy of the measured surface.
            // The curves may climb or choose a different bearing. Neither may
            // select a different subject, edit the chart or depend on cadence.
            var detail = pilot.At(24);
            Point pad = new Point(.6f, .6f);
            var blocked = new AtlasPilot(chapter, island, routes, mesh, map =>
                map.Cover(detail.Eye - pad, detail.Eye + pad, detail.Height + 2));
            var changed = blocked.At(24);
            Require(changed.Eye.Distance(detail.Eye) > .6f || changed.Height > detail.Height + 2,
                "Lens ignored an added obstacle");
            Require(changed.Target.Equals(detail.Target) && changed.Level == detail.Level &&
                pilot.At(24).Eye.Equals(detail.Eye), "Obstruction changed the survey");
            foreach (int hz in new[] { 15, 60, 144 })
            {
                for (int i = 0; i < 24 * hz; i++) pilot.At(i / (float)hz);
                var again = pilot.At(24);
                Require(again.Eye.Equals(detail.Eye) && again.Height == detail.Height &&
                    again.Yaw == detail.Yaw && again.Pitch == detail.Pitch, "Frame dependent pilot");
            }
            Console.WriteLine(FormattableString.Invariant(
                $"Flight {island.Seed}/{chapter:D2} prepare {timer.Elapsed.TotalMilliseconds:F1} ms, path {distance:F1} m, mesh {low:F2} m, ground {ground:F2} m, peak {speed:F2} m/s, turn {turn * 180 / PI:F1} deg/s, pitch {pitch * 180 / PI:F1} deg"));
            Require(ground > .35f && low > .7f, "Lens struck the terrain or occupied geometry");
            Require(distance > 20 && speed < 16 && turn < .55f, "Discontinuous flight");
            if (chapter == 3) WildlifeDetail(pilot, island, routes);
        }
    }
}
