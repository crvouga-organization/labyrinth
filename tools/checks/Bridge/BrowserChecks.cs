using System;
using System.IO;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.Tests.Journey;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // Use precisely the survey's fixed station. The captain must still
        // walk there and confirm the view with the room's own eye and tilt.
        internal sealed class BrowserSight
        {
            readonly Approach observer;
            internal readonly Point Station, Forward;

            internal BrowserSight(IIsland island)
            {
                observer = new Approach(island, Woods.For(island));
                var best = observer.Walk().Best;
                Program.Require(best.Open, $"No confirmed station on {island.Seed}");
                Station = best.At;
                Forward = best.Forward;
            }

            internal object Read(Sailor sailor)
            {
                if (!sailor.Active || sailor.Position.Distance(Station) > 10) return null;
                float eye = sailor.Y + 1.60f;
                var view = observer.Observe(sailor.Position, Point.Forward(sailor.Yaw), eye, sailor.Pitch, out _);
                return new { eye, rays = view.Rays, adjacent = view.Run, open = view.Open };
            }
        }
    }

    internal static partial class Program
    {
        // Chart coordinates in the observer process only. No destination or
        // progress messages are sent to the island, server or Unity player.
        static object LandingCourse(IIsland island, bool inland, WorldSuite.BrowserSight sight = null)
        {
            static object At(Point p) => new { x = p.X, z = p.Z };
            var port = island.Port;
            var map = Passages.Port(island);
            var walk = map.Route(port.Landing, port.Counter);
            walk.Insert(0, port.Landing);
            var path = walk.ConvertAll(At);
            var seller = At(port.Seller);
            if (!inland) return new { path, seller };

            var street = map.Route(port.Counter, port.Exit);
            var road = island.Road;
            int exit = 0;
            while (exit < road.Count && !road[exit].Equals(port.Exit)) ++exit;
            Require(exit < road.Count - 1, "Missing exit from the village");
            var works = island.Works;
            var country = new System.Collections.Generic.List<object>();
            if (sight != null)
            {
                Point p = sight.Station, forward = sight.Forward;
                for (int i = exit + 1; i < road.Count; i++)
                {
                    Point leg = road[i] - road[i - 1];
                    float along = (p - road[i - 1]).Dot(forward);
                    if (leg.Unit.Dot(forward) > 0.9999f && along >= 0 && along <= leg.Length &&
                        (road[i - 1] + forward * along).Distance(p) < 0.01f)
                    {
                        // Include an uninterrupted walk through the view, without cutting a bend.
                        if (along > 4) country.Add(At(p - forward * 4));
                        country.Add(At(p));
                        return new {
                            path, seller, street = street.ConvertAll(At), country,
                            // A distant aim keeps the heading within one mouse pixel
                            // of the road tangent even after a 0.58 m stopping error.
                            station = At(p), yaw = forward.Yaw, pitch = 0f, look = At(p + forward * 500),
                            beyond = At(p + forward * MathF.Min(4, p.Distance(road[i])))
                        };
                    }
                    country.Add(At(road[i]));
                }
                throw new InvalidDataException("Sight station was off the approach road");
            }
            for (int i = exit + 1; i < road.Count - 1; i++) country.Add(At(road[i]));
            country.Add(At(works.Entrance.Along(-3)));
            var inside = works.Entrance.Along(3);
            var axis = (works.Pan - works.Ballast).Unit;
            var court = Passages.District(island, 0.5f, Mechanics.SailorRadius + 0.35f)
                .Route(inside, works.Ballast - axis * 1.55f);
            return new {
                path, seller, street = street.ConvertAll(At), country, inside = At(inside),
                court = court.ConvertAll(At), ballast = At(works.Ballast),
                pan = At(works.Pan), gate = At(works.Lock.Center)
            };
        }

        // The browser probe sends the public chart, initial RoomFrame (without
        // the welcome's seat and ticket) and subsequent reply packets. Each
        // record is length-prefixed. Use the real guest decoder on a separate
        // stream for each peer, including after a reconnect.
        static void BrowserFrames(string[] args)
        {
            if (args.Length == 3 && args[1] is "--index" or "--return-index")
            {
                int count = 0;
                ReadPages(args[2], _ => true, (island, _) =>
                {
                    LandingCourse(island, true);
                    if (args[1] == "--return-index") ReturnCourse(island);
                    count++;
                });
                Require(count > 0, "No capture courses checked");
                string end = args[1] == "--return-index" ? "through the shortcut and back aboard" : "to market and the first lock";
                Console.WriteLine($"Planned {count} walks {end}. No browser input.");
                return;
            }
            if (args.Length is 3 or 4 && args[1] == "--sight")
            {
                ulong seed = Rules.ParseSeed(args[2]);
                IIsland island = args.Length == 4
                    ? RoomCharts.Read(seed, RoomFiles.Read(args[3], Rules.ChartLimit)).First
                    : World.Surveyor.Survey(seed, 1, null, default);
                Console.WriteLine(JsonSerializer.Serialize(LandingCourse(island, true, new WorldSuite.BrowserSight(island))));
                return;
            }
            bool voyage = args.Length == 3 && args[2] == "voyage";
            bool market = voyage || args.Length == 3 && args[2] is "market" or "ruins" or "sight" or "sight-plan";
            Require(args.Length == 2 || market,
                "Expected browser-frames SEED [market|ruins|voyage|sight|sight-plan], --sight SEED [CHART] or --[return-]index ISLANDS_INDEX");
            using var input = new BinaryReader(Console.OpenStandardInput());
            byte[] Record(int limit, bool end = false)
            {
                int size = input.ReadInt32();
                if (end && size == 0) return null;
                Require(size > 0 && size <= limit, "Invalid browser record size");
                byte[] bytes = input.ReadBytes(size);
                Require(bytes.Length == size, "Truncated browser record");
                return bytes;
            }
            var charts = RoomCharts.Read(Rules.ParseSeed(args[1]), Record(Rules.ChartLimit), false);
            var harbor = charts.First.Port.Harbor;
            var observer = market && args[2] is "sight" or "sight-plan" ? new WorldSuite.BrowserSight(charts.First) : null;
            object course = market ? LandingCourse(charts.First, args[2] != "market", observer) : null;
            // These are observation targets for the hands on the keyboard.
            // Neither the authority nor the Web player sees the route.
            static object At(Point p) => new { x = p.X, z = p.Z };
            object tender = !harbor.Davits ? null : new
            {
                approach = At(harbor.Ship + new Point(-1, 2.16f)),
                entry = At(harbor.Ship + new Point(-1.02f, Tender.Station)),
                boat = At(harbor.Boat(0)), view = At(harbor.Berth)
            };
            object trip = voyage ? ReturnCourse(charts.First) : null;
            // Walk an older player to the same point without attributing new geometry to it.
            if (market && args[2] == "sight-plan") observer = null;
            using var welcome = RoomWire.Reader(Record(RoomLimits.Message));
            var frame = RoomWire.ReadFrame(welcome);
            var offers = new PlayOffer[Rules.Crew][];
            while (true)
            {
                var view = SnapshotCodec.Read(frame, charts, offers);
                var captain = view.Crew[0];
                var guest = view.Crew[1];
                var pose = harbor.Passage(view.Phase);
                var offset = pose.Center - captain.Position;
                var footing = pose.Local(captain.Position);
                float toPan = view.Ballast.At.Distance(view.Island.Works.Pan);
                Console.WriteLine(JsonSerializer.Serialize(new {
                    tick = frame.Tick, ack = frame.Ack, run = frame.Run,
                    periodic = frame.Tick != 0 && frame.Tick % RoomLimits.SaveEveryTicks == 0,
                    digest = RoomBytes.Key(RoomBytes.Hash(frame.Bytes)),
                    captain = captain.Online, guest = guest.Online,
                    x = captain.Position.X, z = captain.Position.Z,
                    guestX = guest.Position.X, guestZ = guest.Position.Z,
                    yaw = captain.Yaw, pitch = captain.Pitch, call = captain.Voice,
                    ahead = -footing.Z, across = footing.X, bearing = MathF.Atan2(offset.X, offset.Z),
                    aboard = harbor.OnBoat(captain.Position, view.Phase),
                    course, trip, tender, state = voyage ? ReturnObservations(view) : null,
                    huntMarket = market && view.Hunt != null ? HuntMarketState(view) : null,
                    huntCourse = course != null && view.Hunt != null ? HuntMarketCourse(view.Island, view.HuntPlan) : null,
                    sight = observer?.Read(captain), selected = captain.Selected, gear = (byte)captain.Gear,
                    job = (byte)captain.Commission, purse = captain.Purse,
                    offer = market && offers[0].Length > 0 ? offers[0][0].Kind.ToString() : null,
                    price = market && offers[0].Length > 0 ? offers[0][0].Price : 0,
                    toPan,
                    // The bearing is fixed. Its depression field is always
                    // zero. Measure the centre of the weight and both lifts.
                    overPan = toPan <= Mechanics.PanHalf - Mechanics.BallastHalf,
                    open = view.Gate >= Mechanics.LockTravel - Mechanics.Bevel &&
                           view.Shortcut >= Mechanics.LockTravel - Mechanics.Bevel,
                    canSail = Array.Exists(offers[0], offer => offer.Kind == OfferKind.Ashore),
                    phase = view.Phase, landed = view.Phase == harbor.Crossing
                }));
                tender = null;
                course = null;
                trip = null;
                byte[] packet = Record(RoomLimits.Message, end: true);
                if (packet == null) return;
                Require(RoomDelta.TryRead(packet, frame, out var next), "Different browser baseline");
                frame = next;
            }
        }
    }
}
