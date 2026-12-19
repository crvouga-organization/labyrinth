using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Voyage
{
    // A measured test yard, independent of the survey compiler. One way in and two
    // individually shuttered gaps through the retaining wall. Distances are metres.
    internal sealed class MeasuredIsland : IIsland
    {
        readonly float east;
        readonly Point origin;
        readonly List<Block> walls = new List<Block>();
        public ulong Seed { get; }
        public Geography Frame => new Geography(origin, new Point(0, 1));
        public Port Port { get; }
        public IReadOnlyList<Plot> Plots { get; }
        public IReadOnlyList<Block> Walls => walls;
        public IReadOnlyList<Stem> Trees { get; }
        public IReadOnlyList<Point> Road { get; }
        public Works Works { get; }
        public Farm Farm => default;
        public Climate Climate => new Climate(105, 0.4f, 12, 0.61f, 19);
        public Point At(float x, float z) => origin + new Point(east * x, z);
        public Point Side(float x) => new Point(east * x, 0);
        public Point Local(Point q) => new Point(east * (q.X - origin.X), q.Z - origin.Z);

        public MeasuredIsland(ulong seed, Point landing, Supplier channel, bool mirror = false, byte stock = 1,
                              byte price = 3, bool eastCourt = false)
        {
            Seed = seed; east = mirror ? -1 : 1; origin = landing;
            Block bridge = new Block(At(-12, 6), new Point(1.8f, 3), Harbor.Deck);
            Port = new Port(At(0, 6), origin, At(-18, 0), At(-14, 6), At(3, 9), At(3, 6),
                At(0, 12), bridge, At(2, 6), At(3.4f, 6), channel, price, stock, channel == Supplier.TradingBoat);
            Plots = Port.Abandoned ? Array.Empty<Plot>() : new[]
            {
                new Plot(new Block(At(6, 6), new Point(1, 2), 0), At(5, 6), Trade.Market)
            };
            Trees = new[] { new Stem(At(11, 37), 6.5f, 1) };
            var forward = new Point(0, 1);
            Portal Door(float x, float z) => new Portal(At(x, z), forward, 0);
            var sluice = eastCourt ? new Portal(At(40, 132), Side(1), 0) : Door(0, 155);
            Point across = eastCourt ? new Point(0, -1) : Side(1);
            Point Court(float x, float z) => sluice.Along(z) + across * x;
            Works = new Works(Door(0, 60), Door(28, 88), Door(0, 88), At(21, 82), At(21, 76),
                sluice, Court(4, -6), Court(4, -11), Court(-5, -10), Court(10, -6), Court(-11, -6),
                Court(1.2f, 2), Court(0, 8));
            Road = new[] { origin, Port.Exit, Works.Entrance.Center };
            void Wall(float left, float right, float z) =>
                walls.Add(new Block(At((left + right) / 2, z), new Point((right - left) / 2, 0.45f), 7));
            foreach (int side in new[] { -1, 1 })
                walls.Add(new Block(At(side * 58, 116), new Point(0.5f, 56.5f), 7));
            Wall(-58, -2, 60); Wall(2, 58, 60);
            Wall(-58, -2, 88); Wall(2, 26, 88); Wall(30, 58, 88);
            if (eastCourt)
            {
                walls.Add(new Block(At(40, 109), new Point(0.45f, 21), 7));
                walls.Add(new Block(At(40, 153), new Point(0.45f, 19), 7));
            }
            else { Wall(-58, -2, 155); Wall(2, 58, 155); }
            Wall(-58, 58, 172);
        }

        public Surface Sample(Point p)
        {
            Point d = Local(p);
            float y = d.Z < 0 ? MathF.Max(-10, Harbor.Deck + 2 * d.Z)
                              : MathF.Min(0, Harbor.Deck + MathF.Max(0, d.Z - 10) * 0.136f);
            if (d.X < -9 && d.X > -20 && d.Z > 4 && d.Z < 8) y = Harbor.Sea - 1.8f;
            return new Surface(y, Harbor.Sea, 0.2f, 0.5f, 0, 0, 0, new Point(0.15f, 0));
        }
    }

    // The fixture adapter is the sole stock owner. Only its public sale and time APIs
    // are invoked by the production simulation. No changes to cargo, clock or players.
    internal sealed class BenchVillage : IVoyageLife, IVoyageSpeakers, IVoyageWeather, IVoyageCounter,
                                         IVoyageCargoObserver
    {
        IIsland island;
        public byte Stock { get; private set; }
        public ulong Steps { get; private set; }
        public bool Disposed { get; private set; }
        public float Daylight = 12;
        public float Rain = 0.1f;
        public bool WantsGlass;
        public Body Resident;
        public Body Seen { get; private set; }
        public Grip Grip { get; private set; }
        public int Carrier { get; private set; }
        bool observed;

        public void Bind(IIsland site, byte[] saved)
        {
            island = site;
            Stock = site.Port.Stock; Steps = 0;
            Seen = Resident = default;
            WantsGlass = observed = false;
            Daylight = 12;
            if (saved == null) return;
            using var r = new BinaryReader(new MemoryStream(saved));
            Stock = r.ReadByte(); Steps = r.ReadUInt64(); Daylight = r.ReadSingle(); WantsGlass = r.ReadBoolean();
            Resident = new Body(new Point(r.ReadSingle(), r.ReadSingle()), r.ReadSingle(), r.ReadSingle(),
                                active: r.ReadBoolean());
            if (Stock > site.Port.Stock || r.BaseStream.Position != saved.Length)
                throw new InvalidDataException("Village stock");
        }

        public byte[] Save()
        {
            using var data = new MemoryStream();
            using var w = new BinaryWriter(data);
            w.Write(Stock); w.Write(Steps); w.Write(Daylight); w.Write(WantsGlass);
            w.Write(Resident.Position.X); w.Write(Resident.Position.Z); w.Write(Resident.Y);
            w.Write(Resident.Yaw); w.Write(Resident.Active);
            return data.ToArray();
        }

        public Air At(uint run, ulong tick, int clock) => new Air(Daylight, Rain, 0.2f);

        public bool AtCounter(Sailor buyer, out OfferStatus status)
        {
            status = OfferStatus.None;
            Port port = island.Port;
            Point d = port.Seller - buyer.Position;
            if (!buyer.Active || buyer.Position.Distance(port.Counter) > 1.12f || d.Length > 2.25f ||
                d.Unit.Dot(Point.Forward(buyer.Yaw)) < 0.22f) return false;
            if (Stock == 0) status = OfferStatus.SoldOut;
            else if (buyer.Provisions != 0) status = OfferStatus.Packed;
            else if (buyer.Purse < port.Price) status = OfferStatus.TooDear;
            return true;
        }

        public bool CanBuy(Sailor buyer) => AtCounter(buyer, out var status) && status == OfferStatus.None;

        public bool TryBuy(int seat, ref Sailor buyer)
        {
            if (!CanBuy(buyer)) return false;
            buyer.Purse -= island.Port.Price;
            buyer.Provisions = 120;
            Stock--;
            return true;
        }

        public void ObserveCargo(Body cargo, Grip grip, int carrier)
        {
            Program.Require(!observed, "duplicate cargo observation");
            Seen = cargo; Grip = grip; Carrier = carrier;
            observed = true;
        }

        public void Step(ulong tick, int clock, ReadOnlySpan<Sailor> crew, ReadOnlySpan<Command> intents)
        {
            Program.Require(observed && ++Steps == tick && crew.Length == Rules.Crew && intents.Length == Rules.Crew,
                            "village order or checkpoint");
            observed = false;
        }

        public int ResidentCount => 3;
        public bool CanAnswer(int id, Sailor visitor) => id == 2 && Resident.Active;
        public void Answer(int id, int seat, Point at) => Program.Require(id == 2 && Resident.Active, "speaker");

        public bool TryCarrier(int id, out Body resident)
        {
            resident = Resident;
            return id == 2 && Resident.Active;
        }
        public bool TryClaim(in ExpeditionSnapshot observation, out int id)
        {
            Program.Require(Seen.Active && Seen.Position.Equals(observation.Cargo.Position) &&
                            Grip == observation.Grip && Carrier == observation.Carrier,
                            "resident received a different item");
            id = 2;
            return WantsGlass;
        }

        public void Dispose() => Disposed = true;
    }
}
