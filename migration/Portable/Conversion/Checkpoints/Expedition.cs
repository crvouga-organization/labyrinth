using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Labyrinth.Contracts;

namespace Labyrinth.Migration.Checkpoints
{
    public static partial class CheckpointConverter
    {
        public const int Schema = 1;
        public const int LocalLimit = 32 << 20;

        public static Conversion Decode(ReadOnlyMemory<byte> checkpoint, Func<ulong, CheckpointChart> chart,
            int byteLimit = Rules.SaveLimit) => Decode(checkpoint, chart, byteLimit, null);

        private static Conversion Decode(ReadOnlyMemory<byte> checkpoint, Func<ulong, CheckpointChart> chart,
            int byteLimit, string expectedDigest)
        {
            if (byteLimit <= 0 || byteLimit > LocalLimit || checkpoint.IsEmpty || checkpoint.Length > byteLimit)
                throw new InvalidDataException("Checkpoint exceeds the import budget or is empty.");
            ArgumentNullException.ThrowIfNull(chart);
            // The public boundary is a copy. The digest and complete parse
            // always refer to the same bytes, even with a pooled input.
            byte[] snapshot = checkpoint.ToArray();
            string digest = Digest(snapshot);
            if (expectedDigest != null && digest != expectedDigest)
                throw new InvalidDataException("Changed checkpoint.");
            return new Reader(snapshot).Read(chart, digest);
        }

        internal static string Digest(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

        internal static bool Hex(string s, int width) => s?.Length == width &&
            s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    }

    internal sealed partial class Reader
    {
        private Layout ReadLayout()
        {
            float bend = F32(), side = F32(), width = F32();
            var walls = ReadArray(Count(20, 8192), () => new Wall(Point(), Point(), F32()));
            Check(width > 0 && walls.Length > 0 && walls.All(w => w.Half.X > 0 && w.Half.Z > 0),
                "saved layout");
            return new Layout(bend, side, width, walls, Point(), Point(), Point(), Point(), Point(),
                Point(), Point(), Point(), F32());
        }

        private Actor ReadActor() => new Actor(Point(), F32(), F32(), Bool(), Bool());
        private Seat ReadSeat(int id)
        {
            var seat = new Seat(id, ReadActor(), Bool(), (Condition)Variant(3), U64(),
                ReadArray(Rules.Slots, Bool), U8(), Bool(), U8(), F32(), false, 0, 0, 5, 0);
            Check(seat.Selected < Rules.Slots && seat.Voice <= 100 && Math.Abs(seat.Pitch) <= 1.55f,
                "sailor controls");
            return seat;
        }

        internal Conversion Read(Func<ulong, CheckpointChart> chart, string digest)
        {
            uint version = U32();
            Check(version >= 1 && version <= 13, "expedition revision");
            ulong draw = U64(), seed = version < 12 ? draw % 32 : draw;
            var layout = ReadLayout();
            var rules = new Parameters(F32(), F32(), F32(), U8(), F32(), F32(), F32(), F32(), F32(),
                U16(), F32(), F32(), F32());
            Check(rules.HalfM == layout.HalfPlate && rules.HalfM > 0 && rules.ThresholdKg > 0 &&
                  rules.TravelTicks > 0 && rules.WeightKg >= 0 && rules.GrazerKg >= 0, "physical rules");
            var physics = ReadPhysics(version);

            ulong tick = U64();
            uint clock = U32();
            Check(clock < Rules.Day, "time of day");
            var crew = new Seat[Rules.Crew];
            for (int i = 0; i < crew.Length; i++) crew[i] = ReadSeat(i);
            float load = F32(), gate = F32();
            bool latched = Bool();
            var barrel = ReadActor();
            byte? holder = Bool() ? U8() : null;
            var fruit = OptionalPoint();
            var grazer = ReadActor();
            var hunter = ReadActor();
            // The same view slot carried victory, then the seal, then
            // first pickup. Only a physical cargo state can represent payment.
            bool milestone = Bool(), wipe = Bool();
            uint run = U32();
            bool scared = Bool(), feeding = Bool();
            ushort crop = U16(), fear = U16();
            Check(gate >= 0 && gate <= 1 && load >= 0 && (version < 6 || crop <= Rules.Day), "district state");
            var district = new District(load, gate, latched, barrel, holder, fruit, grazer, hunter, wipe,
                scared, feeding, version < 6 ? (ushort)Rules.Day : crop, fear);
            for (int i = 0; i < crew.Length; i++) crew[i] = crew[i] with { Bleed = U16() };
            for (int i = 0; i < crew.Length; i++) crew[i] = crew[i] with { Participated = Bool() };

            var village = ReadVillage(version);
            var flock = ReadFlock(version);
            bool won = version >= 6 && Bool();
            var grip = version >= 8 ? (Grip)Variant(4) : Grip.Free;
            byte? owner = grip is Grip.Player or Grip.Resident or Grip.Stowing ? U8() : null;
            var cargo = new Cargo(grip, owner, version >= 8 && milestone, version >= 8 && won);
            string signature = version >= 12 ? Convert.ToHexStringLower(Take(88)) : null;

            Crossing crossing = null;
            Herd herd = null;
            Hold hold;
            if (version >= 13)
            {
                crossing = new Crossing(U16(), U8(), U8());
                for (int i = 0; i < crew.Length; i++) crew[i] = crew[i] with { Provisions = U8() };
                for (int i = 0; i < crew.Length; i++) crew[i] = crew[i] with { Purse = U8() };
                uint count = U32();
                ulong[] last = ReadArray(5, U64);
                int unused = last.Length - (int)Math.Min(count, 5u);
                Check(last.Take(unused).All(x => x == 0), "unused trophy mount");
                hold = new Hold(count, last[unused..]);
                herd = ReadHerd();
                for (int i = 0; i < crew.Length; i++) crew[i] = crew[i] with { Spent = U8() };
            }
            else
            {
                // A sealed physical prize is already paid. Supply the missing
                // display, never an award event. Older seals were booleans.
                hold = cargo.Won ? new Hold(1, new[] { seed }) : new Hold(0, Array.Empty<ulong>());
            }
            Check(Done, "trailing or incomplete extension");

            var binding = chart(seed);
            Check(binding != null && binding.Seed == seed && CheckpointConverter.Hex(binding.Sha256, 64) &&
                  CheckpointConverter.Hex(binding.Signature, 176) && (signature == null || signature == binding.Signature) &&
                  Finite(binding.Landing) && Finite(binding.Market) && binding.InitialStores > 0,
                  "chart identity or survey signature");
            crossing ??= new Crossing((ushort)Math.Min(tick, Harbor.Journey), Harbor.Open, binding.InitialStores);
            var landing = new Xz(binding.Landing.X - layout.Refuge.X, binding.Landing.Z - layout.Refuge.Z);
            var town = version >= 11 ? landing : new Xz(binding.Market.X + 3.8f, binding.Market.Z + 342);
            var reconstruction = new Reconstruction(version < 13, landing, town, version < 8,
                village == null || village.Residents.Length < Households, flock == null,
                version < 13 && (version < 9 || village.Residents.Any(r => r.Body.Alive)),
                version < 4 || !physics.Constraints.Any(c => c.Role == "sluice"),
                version is 6 or 7 ? milestone : null, version < 6 ? milestone : version < 8 ? won : null,
                version < 6 ? crop : null, null);
            double years = (run % 12) / 12.0 + tick / (365.2425 * Rules.Day);
            ulong air = seed ^ Rules.Stream(run, 0x57454154);
            float Pressure(ulong span, ulong tag)
            {
                ulong i = tick / span;
                float a = 2 * Rules.Unit(air, tag ^ i) - 1, b = 2 * Rules.Unit(air, tag ^ (i + 1)) - 1;
                return a + (b - a) * Rules.Ease((tick % span) / (float)span);
            }
            var weather = new WeatherClock(air, (float)(years % 1),
                Pressure(127 * Rules.Hz, 0x706573), Pressure(19 * Rules.Hz, 0x67757374));
            var transfer = new CheckpointTransfer(CheckpointConverter.Schema, seed, binding.Sha256,
                tick, clock, run, weather, layout, rules, crew, district, crossing, cargo, hold,
                village, flock, herd, physics, reconstruction);
            Validate(transfer, binding);
            transfer = transfer with {
                Reconstruction = reconstruction with { Placements = Locate(transfer, binding, version >= 11) }
            };
            return new Conversion(version, draw, digest, signature, transfer);
        }
    }
}
