using System;
using System.IO;
using System.Security.Cryptography;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        const uint Magic = 0x31505956; // VYP1, little endian
        // Keep VYP1 and VYP2 (pending reach) byte-identical for existing crews.
        // VYP3 inserts a fixed record before the bodies. Its flag indicates
        // whether the usual pending reach follows the doors.
        const uint ReachingMagic = 0x32505956;
        const uint ProgressMagic = 0x33505956;
        // VYP4 uses the VYP3 layout for the other support at the
        // stored XZ (beneath a solid roof or on a fallen trunk).
        // Earlier saves used the bank or river bed respectively.
        const uint AlternateBedMagic = 0x34505956;
        // VYP5 wraps the previous layout with an active wildlife
        // record after the reach. Keep its original validation intact.
        const uint EncounterMagic = 0x35505956;
        // VYP6 puts a run in front of the layout it needs.
        const uint HuntMagic = 0x36505956;
        // VYP7 adds the edition of the plan. Runs saved without one are the first.
        const uint EditionMagic = 0x37505956;
        const int DigestSize = 32;

        static bool Hunted(byte[] saved) => saved.Length > 4 && BitConverter.ToUInt32(saved, 0) is HuntMagic or EditionMagic;

        // The production session supplies the verified chart SHA-256. The geometry
        // fingerprint also binds stand-alone measured fixtures to the ordered sites.
        static byte[] ChartIdentity(IIsland a, IIsland b, byte[] digest)
        {
            if (digest != null && digest.Length != DigestSize) throw new ArgumentException("Invalid chart digest");
            using var sha = SHA256.Create();
            using var hash = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write);
            using var w = new BinaryWriter(hash);
            w.Write(Rules.Schema); w.Write(Rules.Generator);
            w.Write(digest != null);
            if (digest != null) w.Write(digest);
            foreach (var island in new[] { a, b })
            {
                w.Write(island.Seed);
                Write(w, island.Frame.Origin); Write(w, island.Frame.North);
                var p = island.Port;
                Write(w, p.Landing); Write(w, p.Center); Write(w, p.Beacon); Write(w, p.Wheel);
                Write(w, p.Well); Write(w, p.Market); Write(w, p.Exit); Write(w, p.Bridge);
                Write(w, p.Counter); Write(w, p.Seller); w.Write((byte)p.Supplier);
                w.Write(p.Stock); w.Write(p.Price); w.Write(p.Abandoned);
                var m = island.Works;
                foreach (var portal in new[] { m.Entrance, m.Lock, m.Shortcut, m.Sluice })
                {
                    Write(w, portal.Center); Write(w, portal.Outward); w.Write(portal.Base); w.Write(portal.HalfWidth);
                }
                foreach (var q in new[] { m.Ballast, m.Pan, m.Barrel, m.Plate, m.Fruit, m.Pen, m.Den, m.Latch, m.Chest })
                {
                    Write(w, q); w.Write(island.Sample(q).Y);
                }
                var c = island.Climate;
                w.Write(c.DaylightHours); w.Write(c.Latitude); w.Write(c.RainMm); w.Write(c.Humidity); w.Write(c.HeatC);
                if (digest != null) continue;
                var farm = island.Farm;
                w.Write(farm.Farmer);
                Write(w, farm.Gate); Write(w, farm.Near); Write(w, farm.Crop); Write(w, farm.Far);
                Write(w, farm.Pasture); Write(w, farm.Shelter); Write(w, farm.Drink);
                Write(w, farm.Water); Write(w, farm.Outward);
                w.Write(island.Walls.Count);
                foreach (var wall in island.Walls) Write(w, wall);
                w.Write(island.Trees.Count);
                foreach (var tree in island.Trees) { Write(w, tree.At); w.Write(tree.Height); w.Write(tree.Identity); }
                w.Write(island.Plots.Count);
                foreach (var plot in island.Plots) { Write(w, plot.Walls); Write(w, plot.Door); w.Write((byte)plot.Use); }
                w.Write(island.Road.Count);
                foreach (var q in island.Road) { Write(w, q); w.Write(island.Sample(q).Y); }
            }
            w.Flush();
            hash.FlushFinalBlock();
            return sha.Hash;
        }

        public byte[] Checkpoint()
        {
            if (disposed) throw new ObjectDisposedException(nameof(Expedition));
            using var data = new MemoryStream();
            using var w = new BinaryWriter(data);
            bool progress = ValidateProgress();
            if (run != null)
            {
                // A run of the first edition is still written the way it was read.
                w.Write(plan.Edition == RunPlan.First ? HuntMagic : EditionMagic); w.Write(Run);
                if (plan.Edition != RunPlan.First) w.Write(plan.Edition);
                run.Save(w);
            }
            if (!Encounters.IsEmpty) w.Write(EncounterMagic);
            w.Write(alternateFruitBed ? AlternateBedMagic : progress ? ProgressMagic : ReachingSeat < 0 ? Magic : ReachingMagic);
            w.Write(chartIdentity);
            w.Write(tuning.GrazerKg); w.Write(tuning.BarrelKg);
            w.Write(Run); w.Write(Island.Seed); w.Write(Tick); w.Write(Clock); w.Write(Phase); w.Write(eventSequence);
            w.Write(Lid); w.Write(Stock); w.Write(Holder); w.Write(Carrier); w.Write((byte)Grip);
            w.Write(Found); w.Write(Wipe); w.Write(Latched); w.Write(Feeding); w.Write(fear);
            w.Write(Fruit.HasValue);
            if (Fruit.HasValue) Write(w, Fruit.Value);
            w.Write(PaidMask); w.Write(hold.Count);
            for (int i = 0; i < hold.Visible; i++) w.Write(hold[i]);
            for (int i = 0; i < Rules.Crew; i++)
            {
                Sailor p = crew[i];
                w.Write(p.Occupied); w.Write(p.Online); w.Write(p.Moving); w.Write((byte)p.Life);
                w.Write(p.Ack); w.Write(p.Pitch); w.Write(p.Selected); w.Write(p.Voice);
                w.Write(p.Items); w.Write(p.Purse); w.Write(p.Provisions); w.Write(p.WorkTicks);
                w.Write(p.Trophies); w.Write(bleed[i]); w.Write(stride[i]);
            }
            if (progress || alternateFruitBed)
            {
                w.Write(ReachingSeat >= 0); w.Write(HunterHealth); w.Write(HunterStun);
                for (int i = 0; i < Rules.Crew; i++)
                {
                    var p = crew[i];
                    w.Write((byte)p.Gear); w.Write((byte)p.Commission); w.Write(p.Credit); w.Write(p.StrikeTicks);
                }
            }
            for (int i = 0; i < bodies.Length; i++)
            {
                var b = this[(BodyId)i];
                Write(w, b.Position); w.Write(b.Y); w.Write(b.Yaw);
                Write(w, b.Velocity); w.Write(b.Vertical); w.Write((ushort)b.Support); w.Write(b.Active);
            }
            foreach (var d in doors) { w.Write(d.Lift); w.Write(d.Speed); w.Write(d.Stop); w.Write(d.Load); }
            if (ReachingSeat >= 0)
            {
                w.Write((byte)reachAction); w.Write((byte)ReachingSeat); w.Write((byte)ReachTicks);
                w.Write(reachSource); w.Write(reachCommand);
            }
            if (!Encounters.IsEmpty) WildRecords.Write(w, Encounters);
            byte[] village = life.Save();
            Valid(village != null && village.Length <= Rules.SaveLimit - data.Length - sizeof(int) - DigestSize,
                  "village size");
            w.Write(village.Length); w.Write(village);
            using var sha = SHA256.Create();
            w.Write(sha.ComputeHash(data.GetBuffer(), 0, (int)data.Length));
            return data.ToArray();
        }

        public static Expedition Restore(byte[] saved, IIsland first, IIsland second, IVoyageContacts contacts,
                                         IVoyageLife life, VoyageTuning? tuning = null, byte[] chartDigest = null)
        {
            return new Expedition(first, second, contacts, life, tuning, chartDigest, saved, true);
        }

        void ReadCheckpoint(byte[] bytes)
        {
            Valid(bytes.Length >= 2 * DigestSize + sizeof(uint) && bytes.Length <= Rules.SaveLimit, "size");
            int size = bytes.Length - DigestSize;
            using var sha = SHA256.Create();
            Valid(bytes.AsSpan(size).SequenceEqual(sha.ComputeHash(bytes, 0, size)), "checksum");
            using var data = new MemoryStream(bytes, 0, size, false);
            using var r = new BinaryReader(data);
            uint magic = r.ReadUInt32();
            if (magic is HuntMagic or EditionMagic)
            {
                // Run parity picks the island, and the island sets the layout.
                Run = r.ReadUInt32();
                byte edition = magic == HuntMagic ? RunPlan.First : r.ReadByte();
                Valid(edition >= RunPlan.First && edition <= RunPlan.Latest, "edition of the run");
                var saved = RunPlan.For(Island, Run, edition);
                Valid(saved != null, "run without a maze");
                BeginRun(RunState.Load(r, saved), saved);
                magic = r.ReadUInt32();
            }
            bool disturbed = magic == EncounterMagic;
            if (disturbed) magic = r.ReadUInt32();
            Valid((magic == Magic || magic == ReachingMagic || magic == ProgressMagic || magic == AlternateBedMagic) &&
                  r.ReadBytes(DigestSize).AsSpan().SequenceEqual(chartIdentity),
                  "revision or chart");
            Valid(r.ReadSingle() == tuning.GrazerKg && r.ReadSingle() == tuning.BarrelKg, "body masses");
            uint voyage = r.ReadUInt32();
            Valid(run == null || voyage == Run, "run");
            Run = voyage;
            Valid(r.ReadUInt64() == Island.Seed, "landfall");
            crew = new Crew(Island.Port.Harbor);
            crew.Restore(r.ReadUInt64(), r.ReadInt32(), r.ReadInt32());
            eventSequence = r.ReadUInt64();
            Valid(eventSequence < ulong.MaxValue - (ulong)events.Length, "event sequence");
            Valid(Tick < ulong.MaxValue && (uint)Clock < Rules.Day && (uint)Phase < 2 * Harbor.Crossing, "clock");
            Lid = r.ReadInt32(); byte stock = r.ReadByte();
            Holder = r.ReadInt32(); Carrier = r.ReadInt32(); Grip = (Grip)r.ReadByte();
            Found = Flag(r); Wipe = Flag(r); Latched = Flag(r); Feeding = Flag(r); fear = r.ReadInt32();
            Fruit = Flag(r) ? ReadPoint(r) : (Point?)null;
            PaidMask = r.ReadByte();
            uint count = r.ReadUInt32();
            Valid(count <= (ulong)Run + (Won ? 1u : 0u), "hold count");
            for (int i = 0; i < Math.Min(count, 5u); i++)
            {
                ulong seed = r.ReadUInt64();
                Valid(IslandCatalogue.Contains(first, second, seed), "unknown trophy");
                hold.Bank(seed);
            }
            hold.RestoreCount(count);
            int apples = Fruit.HasValue ? 1 : 0;
            for (int i = 0; i < Rules.Crew; i++)
            {
                ref Sailor p = ref crew.Mutable(i);
                p.Occupied = Flag(r); p.Online = Flag(r); p.Moving = Flag(r); p.Life = (Condition)r.ReadByte();
                p.Ack = r.ReadUInt64(); p.Pitch = r.ReadSingle(); p.Selected = r.ReadByte(); p.Voice = r.ReadByte();
                p.Items = r.ReadByte(); p.Purse = r.ReadByte(); p.Provisions = r.ReadByte(); p.WorkTicks = r.ReadByte();
                p.Trophies = r.ReadUInt32(); bleed[i] = r.ReadInt32(); stride[i] = r.ReadSingle();
                Valid(stride[i] >= 0 && stride[i] < Cycle, "foot phase");
                Valid((!p.Online || p.Occupied) && (!p.Moving || p.Online) && p.Life <= Condition.Asleep &&
                    (p.Occupied || (p.Life == Condition.Awake && p.Items == 0)) &&
                    MathF.Abs(p.Pitch) <= 1.55f && p.Selected < Rules.Slots && p.Voice <= 100 &&
                    p.Purse <= 5 && p.Provisions <= 120 && p.WorkTicks < Rules.Hz &&
                    (p.Provisions > 0 || p.WorkTicks == 0) && p.Trophies <= count &&
                    p.Items < 1 << Rules.Slots && (p.Items & (p.Items - 1)) == 0 &&
                    (p.Life == Condition.Down ? bleed[i] > 0 && bleed[i] <= (run == null ? 20 * Rules.Hz : RunRules.Bleed) : bleed[i] == 0), "crew");
                if (p.Items != 0) apples++;
            }
            Valid(apples == 1 && (!Fruit.HasValue || ValidPoint(Fruit.Value)), "fruit ownership");
            alternateFruitBed = magic == AlternateBedMagic;
            if (alternateFruitBed)
                Valid(Fruit is Point at && FruitBed(at, null, out _, out bool changed) && changed, "missing alternate fruit bed");
            bool reaching = magic == ReachingMagic;
            if (magic == ProgressMagic || alternateFruitBed)
            {
                reaching = Flag(r); HunterHealth = r.ReadByte(); HunterStun = r.ReadByte();
                for (int i = 0; i < Rules.Crew; i++)
                {
                    ref Sailor p = ref crew.Mutable(i);
                    p.Gear = (Gear)r.ReadByte(); p.Commission = (Commission)r.ReadByte();
                    p.Credit = r.ReadByte(); p.StrikeTicks = r.ReadByte();
                }
            }
            else HunterHealth = Rules.HunterHealth;
            for (int i = 0; i < bodies.Length; i++)
            {
                var b = new Body(ReadPoint(r), r.ReadSingle(), r.ReadSingle(), ReadPoint(r),
                                 r.ReadSingle(), (Support)r.ReadUInt16(), Flag(r));
                bool enabled = (BodyId)i switch
                {
                    BodyId.Hunter => HunterHealth > 0,
                    BodyId.Grazer => tuning.GrazerKg > 0,
                    _ => i >= Rules.Crew || (crew[i].Online && crew[i].Life != Condition.Dead)
                };
                Valid(b.Active == enabled && b.Finite && ValidPoint(b.Position) && MathF.Abs(b.Y) < 4096 &&
                      MathF.Abs(b.Yaw) <= 10000 && b.Velocity.Length <= 256 && MathF.Abs(b.Vertical) <= 256 &&
                      (int)b.Support < 1024 && (b.Active || b.Support == Support.None ||
                      (i < Rules.Crew && crew[i].Occupied && !crew[i].Online && b.Support == Support.Boat &&
                       Harbor.OnBoat(b.Position, Phase, -0.32f, -0.32f))), "body");
                ValidateSupport(b);
                bodies[i] = b;
                if (i >= Rules.Crew) continue;
                ref Sailor p = ref crew.Mutable(i);
                p.Position = b.Position; p.Y = b.Y; p.Yaw = b.Yaw;
            }
            for (int i = 0; i < doors.Length; i++)
                doors[i] = new Shutter(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

            if (magic == ProgressMagic || alternateFruitBed)
                Valid(ValidateProgress() || alternateFruitBed, "empty progress record");
            if (reaching)
            {
                reachAction = (UseAction)r.ReadByte(); ReachingSeat = r.ReadByte(); ReachTicks = r.ReadByte();
                reachSource = r.ReadInt32(); reachCommand = r.ReadUInt64();
                int sender = reachAction == UseAction.Pass ? reachSource : ReachingSeat;
                Valid((uint)sender < Rules.Crew && ReachingSeat < Rules.Crew &&
                      ReachTicks > 0 && ReachTicks < Harbor.ReachDuration && (ulong)ReachTicks <= Tick &&
                      reachCommand > 0 && reachCommand <= crew[sender].Ack, "pending command");
            }

            var waiting = disturbed ? WildRecords.Read(r, Island) : null;
            int remaining = r.ReadInt32();
            Valid(remaining >= 0 && remaining == size - data.Position, "village length or trailing bytes");
            ValidateManifest();
            life.Bind(Island, r.ReadBytes(remaining));
            Valid(life.Stock == stock, "village stock");
            earlyEvening = run != null && plan.Edition >= 3 && run.Awake && Clock < Rules.Dusk &&
                life is IVoyageCalendar hours && hours.Clock == Rules.Dusk;
            Weather = Conditions();
            BindContacts(waiting);
            if (reaching) Valid(ReachValid(), "unreachable pending grip");
            if (Grip == Grip.Player || Grip == Grip.Stowing || Grip == Grip.Resident)
                Valid(TryCarrier(out Body who) && Reach(who, this[BodyId.Tideglass], Harbor.Reach + 0.16f) &&
                      (Grip != Grip.Stowing || Aboard(who) && who.Position.Distance(Harbor.Cradle) < 1.78f),
                      "unreachable grip");
        }

        // Credit follows an absent account across islands. Equipment and the
        // waterworks commission belong only to participants in this expedition.
        bool ValidateProgress()
        {
            Valid(Rules.ValidHunter(HunterHealth, HunterStun), "hunter");
            bool progress = HunterHealth != Rules.HunterHealth;
            for (int i = 0; i < Rules.Crew; i++)
            {
                var p = crew[i];
                bool local = p.Gear != Gear.None || p.Commission != Commission.None;
                Valid(Outfitter.ValidKit(p) && (p.Commission != Commission.Reported || CommissionReady), "sailor progress");
                progress |= local || p.Credit != 0;
            }
            return progress;
        }

        // A support reaction belongs to the preceding solve. Allow a full step of
        // motion off an edge, but never accept a remote or airborne load on restore.
        void ValidateSupport(Body b)
        {
            float pad = Mechanics.BallastHalf + 0.08f + b.Velocity.Length * Rules.Seconds;
            float rise = 0.18f + MathF.Abs(b.Vertical) * Rules.Seconds;
            if (b.On(Support.Boat))
                Valid(Harbor.OnBoat(b.Position, Phase, -pad, -pad) &&
                      MathF.Abs(b.Y - Harbor.BoatStanding(b.Position, Phase)) <= rise, "launch support");
            if (b.On(Support.Cradle))
                Valid(b.Position.Distance(Harbor.Cradle) < Mechanics.CradleRadius + pad &&
                      MathF.Abs(b.Y - Harbor.Deck - Harbor.Lip) <= rise, "cradle support");
            if (!b.On(Support.Pan | Support.Plate)) return;
            Works w = Island.Works;
            bool pan = b.On(Support.Pan);
            Point center = pan ? w.Pan : w.Plate;
            float half = pan ? Mechanics.PanHalf : Mechanics.PlateHalf;
            float top = (pan ? w.Lock.Base : Island.Sample(w.Plate).Y) + Mechanics.PanLip;
            Valid(!(pan && b.On(Support.Plate)) && MathF.Abs(b.Position.X - center.X) <= half + pad &&
                  MathF.Abs(b.Position.Z - center.Z) <= half + pad && MathF.Abs(b.Y - top) <= rise,
                  "loaded platform");
        }

        void ValidateManifest()
        {
            Valid((uint)Lid <= Harbor.Open && Grip <= Grip.Secured &&
                (Lid == Harbor.Open || (!Found && Grip == Grip.Free)) &&
                (uint)fear <= 5 * Rules.Hz && (!Feeding || (!Scared && tuning.GrazerKg > 0)), "district");
            Valid(Holder == -1 || ((uint)Holder < Rules.Crew && crew[Holder].Active && !HeldBy(Holder)), "barrel");
            switch (Grip)
            {
                case Grip.Resident:
                    Valid((uint)Carrier <= ushort.MaxValue && !Island.Port.Abandoned, "resident");
                    break;
                case Grip.Player:
                case Grip.Stowing:
                    Valid(Found && (uint)Carrier < Rules.Crew && crew[Carrier].Active, "carrier");
                    break;
                default: Valid(Carrier == -1, "free grip"); break;
            }
            var item = this[BodyId.Tideglass];
            Valid(!Won ? PaidMask == 0 : Phase == 0 && !Wipe && Found && PaidMask > 0 && PaidMask < 1 << Rules.Crew &&
                hold.Count > 0 && hold[hold.Visible - 1] == Island.Seed && item.On(Support.Cradle) &&
                item.Position.Distance(Harbor.Cradle) < Mechanics.SeatTolerance &&
                MathF.Abs(item.Y - Harbor.Deck - Harbor.Lip) < 0.025f && item.Velocity.Squared == 0 &&
                item.Vertical == 0, "banked prize");
            Valid(Lid == Harbor.Open || item.Position.Distance(Island.Works.Chest) < 0.8f, "coffer");

            for (int i = 0; i < doors.Length; i++)
            {
                var id = (DoorId)i;
                Shutter d = doors[i];
                float top = Mechanics.Drive(id, Island.Works, d, GateOpen, Caught, false).Maximum;
                Valid(d.Lift >= 0 && d.Lift <= top && MathF.Abs(d.Speed) <= 60 && d.Stop >= 0 &&
                    d.Stop <= d.Lift + Mechanics.Bevel + 0.0001f && d.Stop <= top &&
                    (id == DoorId.Lock ? d.Stop == 0 || Caught :
                     id == DoorId.Sluice && Latched ? d.Stop % Mechanics.Tooth == 0 : d.Stop == 0), "guide");
                float load = 0;
                var surface = id == DoorId.Lock ? Support.Pan : id == DoorId.Sluice ? Support.Plate : Support.None;
                for (int j = 0; j < bodies.Length; j++)
                    if (bodies[j].On(surface)) load += Mass((BodyId)j);
                Valid(load == d.Load, "support reaction");
            }
        }

        static void Write(BinaryWriter w, Point p) { w.Write(p.X); w.Write(p.Z); }
        static void Write(BinaryWriter w, Block b) { Write(w, b.Center); Write(w, b.Half); w.Write(b.Top); }
        static Point ReadPoint(BinaryReader r) => new Point(r.ReadSingle(), r.ReadSingle());
        static bool ValidPoint(Point p) => p.Finite && MathF.Abs(p.X) < 1000000 && MathF.Abs(p.Z) < 1000000;
        static bool Flag(BinaryReader r)
        {
            byte v = r.ReadByte(); Valid(v <= 1, "boolean"); return v != 0;
        }

        static void Valid(bool ok, string field)
        {
            if (!ok) throw new InvalidDataException("Invalid voyage " + field);
        }
    }
}
