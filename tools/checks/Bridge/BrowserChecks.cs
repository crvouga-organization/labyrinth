using System;
using System.IO;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Tests.Journey;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The browser probe sends the public chart, initial RoomFrame (without
        // the welcome's seat and ticket) and subsequent reply packets. Each
        // record is length-prefixed. Use the real guest decoder on a separate
        // stream for each peer, including after a reconnect.
        static void BrowserFrames(string[] args)
        {
            bool market = args.Length == 3 && args[2] == "market";
            Require(args.Length == 2 || market, "Expected browser-frames SEED [market]");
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
            // This course only drives keyboard/mouse input in the capture
            // process. The server and the installed player never see a path.
            object course = null;
            if (market)
            {
                var port = charts.First.Port;
                var path = Passages.Port(charts.First).Route(port.Landing, port.Counter);
                path.Insert(0, port.Landing);
                course = new {
                    path = path.ConvertAll(p => new { x = p.X, z = p.Z }),
                    seller = new { x = port.Seller.X, z = port.Seller.Z }
                };
            }
            using var welcome = RoomWire.Reader(Record(RoomLimits.Message));
            var frame = RoomWire.ReadFrame(welcome);
            var offers = new PlayOffer[Rules.Crew][];
            while (true)
            {
                var view = SnapshotCodec.Read(frame, charts, offers);
                var captain = view.Crew[0];
                var guest = view.Crew[1];
                var offset = harbor.Boat(view.Phase) - captain.Position;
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
