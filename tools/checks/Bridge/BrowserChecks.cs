using System;
using System.IO;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.Tests.Journey;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Chart coordinates in the observer process only. No destination or
        // progress messages are sent to the island, server or Unity player.
        static object LandingCourse(IIsland island, bool inland)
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
            if (args.Length == 3 && args[1] == "--index")
            {
                int count = 0;
                ReadPages(args[2], _ => true, (island, _) =>
                {
                    LandingCourse(island, true);
                    count++;
                });
                Require(count > 0, "No capture courses checked");
                Console.WriteLine($"Planned {count} walks to market and the first lock. No browser input.");
                return;
            }
            bool market = args.Length == 3 && args[2] is "market" or "ruins";
            Require(args.Length == 2 || market, "Expected browser-frames SEED [market|ruins] or --index ISLANDS_INDEX");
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
            var harbor = new Harbor(charts.First.Port.Landing);
            object course = market ? LandingCourse(charts.First, args[2] == "ruins") : null;
            using var welcome = RoomWire.Reader(Record(RoomLimits.Message));
            var frame = RoomWire.ReadFrame(welcome);
            var offers = new PlayOffer[Rules.Crew][];
            while (true)
            {
                var view = SnapshotCodec.Read(frame, charts, offers);
                var captain = view.Crew[0];
                var guest = view.Crew[1];
                var offset = harbor.Boat(view.Phase) - captain.Position;
                float toPan = view.Ballast.At.Distance(view.Island.Works.Pan);
                Console.WriteLine(JsonSerializer.Serialize(new {
                    tick = frame.Tick, ack = frame.Ack, run = frame.Run,
                    periodic = frame.Tick != 0 && frame.Tick % RoomLimits.SaveEveryTicks == 0,
                    digest = RoomBytes.Key(RoomBytes.Hash(frame.Bytes)),
                    captain = captain.Online, guest = guest.Online,
                    x = captain.Position.X, z = captain.Position.Z,
                    guestX = guest.Position.X, guestZ = guest.Position.Z,
                    yaw = captain.Yaw, pitch = captain.Pitch, call = captain.Voice,
                    ahead = offset.Z, bearing = MathF.Atan2(offset.X, offset.Z),
                    aboard = harbor.OnBoat(captain.Position, view.Phase),
                    course, selected = captain.Selected, gear = (byte)captain.Gear,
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
                    phase = view.Phase, landed = view.Phase == Harbor.Journey
                }));
                course = null;
                byte[] packet = Record(RoomLimits.Message, end: true);
                if (packet == null) return;
                Require(RoomDelta.TryRead(packet, frame, out var next), "Different browser baseline");
                frame = next;
            }
        }
    }
}
