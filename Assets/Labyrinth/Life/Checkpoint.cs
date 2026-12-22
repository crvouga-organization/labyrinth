using System;
using System.IO;
using System.Security.Cryptography;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    public sealed partial class Village
    {
        // Explicit little-endian section. The outer checkpoint still binds
        // the island's full chart digest and the authority tick. Never retain
        // ECS handles, per-tick crew observations, events or search scratch.
        const int Version = 2, Families = 3, DigestSize = 32; // 3 with whole households
        const uint Magic = 0x4546494c; // LIFE

        public byte[] Save()
        {
            using var bytes = new MemoryStream();
            using var w = new BinaryWriter(bytes);
            w.Write(Magic);
            w.Write(people.Length == households ? Version : Families);
            w.Write(island.Seed);
            w.Write(SurveyId());
            w.Write(Tick);
            w.Write(Clock);
            w.Write(Claimant);
            w.Write(Stock);
            w.Write(Crop);
            w.Write(FodderGrams);
            w.Write(StoredHayKg);
            w.Write(Harvests);
            w.Write(ReapedKg);
            w.Write(Meals);
            w.Write(GroundKg);
            w.Write(GardenHarvests);
            w.Write(WheelPhase);
            w.Write(WheelRadiansPerSecond);
            w.Write(ripening);
            Transfer(new Record(w));
            w.Flush();
            if (bytes.Length + DigestSize > Rules.SaveLimit) throw new InvalidDataException("Village exceeds save limit");
            using var sha = SHA256.Create();
            w.Write(sha.ComputeHash(bytes.GetBuffer(), 0, (int)bytes.Length));
            return bytes.ToArray();
        }

        public static Village Restore(IIsland island, byte[] data)
        {
            if (data == null || data.Length <= DigestSize || data.Length > Rules.SaveLimit)
                throw new InvalidDataException("Invalid village section length");
            int length = data.Length - DigestSize;
            using var sha = SHA256.Create();
            if (!data.AsSpan(length).SequenceEqual(sha.ComputeHash(data, 0, length)))
                throw new InvalidDataException("Village integrity check failed");
            using var bytes = new MemoryStream(data, 0, length, false);
            using var r = new BinaryReader(bytes);
            int form = 0;
            if (r.ReadUInt32() != Magic || !((form = r.ReadInt32()) == Version || form == Families) || r.ReadUInt64() != island.Seed)
                throw new InvalidDataException("Incompatible village section");
            var v = new Village(island, form == Families);
            // Families are only ever written when there are any.
            if (form == Families && v.people.Length == v.households) throw new InvalidDataException("Incompatible village section");
            if (r.ReadUInt64() != v.SurveyId()) throw new InvalidDataException("Changed village survey");
            v.Tick = r.ReadUInt64();
            v.Clock = Bound(r.ReadInt32(), Rules.Day - 1);
            v.Claimant = Bound(r.ReadInt32(), v.people.Length - 1, -1);
            v.Stock = (byte)Bound(r.ReadByte(), island.Port.Stock);
            v.Crop = Bound(r.ReadInt32(), Rules.Day);
            v.FodderGrams = Bound(r.ReadInt32(), 2000);
            v.StoredHayKg = Bound(r.ReadInt32());
            v.Harvests = Bound(r.ReadInt32());
            v.ReapedKg = Bound(r.ReadInt32());
            v.Meals = Bound(r.ReadInt32());
            v.GroundKg = Bound(r.ReadInt32());
            v.GardenHarvests = Bound(r.ReadInt32());
            v.WheelPhase = Finite(r.ReadSingle());
            v.WheelRadiansPerSecond = Finite(r.ReadSingle());
            v.ripening = Bound(r.ReadInt32(), ushort.MaxValue);
            v.Weather = new Conditions(island.Seed, island.Climate, v.relief, v.Tick);
            v.Transfer(new Record(r));
            if (bytes.Position != length) throw new InvalidDataException("Trailing village data");
            return v;
        }

        // IIsland has no chart byte accessor. Guard the facts used to derive
        // addresses, routes, duties and roosts here as well as the room digest.
        ulong SurveyId()
        {
            ulong id = Rules.Stream(island.Seed, Rules.Generator);
            void Sample(float n) => id = Rules.Stream(id, unchecked((uint)BitConverter.SingleToInt32Bits(n)));
            void PointId(Point p) { Sample(p.X); Sample(p.Z); }
            void BlockId(Block b) { PointId(b.Center); PointId(b.Half); Sample(b.Top); }
            void Station(Point p)
            {
                PointId(p);
                Surface s = island.Sample(p);
                Sample(s.Y); Sample(s.Water); Sample(s.Moisture); Sample(s.Fertility);
                Sample(s.Flood); Sample(s.Cover); Sample(s.Wear); PointId(s.Flow);
            }
            PointId(island.Frame.Origin); PointId(island.Frame.North);
            Climate c = island.Climate;
            Sample(c.RainMm); Sample(c.Latitude); Sample(c.DaylightHours); Sample(c.Humidity); Sample(c.HeatC);
            Port p = island.Port;
            Station(p.Center); Station(p.Landing); Station(p.Well); Station(p.Seller); Station(p.Exit);
            Station(p.Counter); Station(p.Wheel); Station(p.Market); BlockId(p.Bridge);
            Sample(p.Abandoned ? 1 : 0); Sample(p.Stock); Sample(p.Price); Sample((int)p.Supplier);
            Farm f = island.Farm;
            Sample(Farmer);
            if (Farmer >= 0)
            {
                Station(f.Gate); Station(f.Near); Station(f.Crop); Station(f.Far);
                Station(f.Shelter); Station(f.Pasture); Station(f.Drink); Station(f.Water); PointId(f.Outward);
            }
            Sample(island.Plots.Count);
            foreach (Plot lot in island.Plots) { BlockId(lot.Walls); Station(lot.Door); Sample((int)lot.Use); }
            if (settlement != null)
            {
                MillDrive d = settlement.Drive;
                PointId(d.Center); PointId(d.Flow); Sample(d.Axle); Sample(d.Radius); Sample(d.HalfSpan);
                Sample(d.RadiansPerSecond); Sample(d.Entry); Sample(d.Exit); Sample(d.Start); Sample(d.Paddles);
                Sample(settlement.Attendant); PointId(settlement.FarmTrailhead);
                foreach (var at in settlement.Grazing) PointId(at);
                foreach (var at in settlement.ToCounter) PointId(at);
                foreach (var h in settlement.Homes)
                {
                    Sample(h.Plot); PointId(h.Approach); PointId(h.Door); PointId(h.Outward);
                    PointId(h.Bed); PointId(h.Workplace); Sample(h.Sill); Sample(h.Floor);
                    Sample((int)h.Work); Sample(h.Founded); Sample(h.Residents); Sample(h.WorkMetres);
                    Sample(h.Income); Sample(h.Shortfall); Sample(h.Stores); Sample(h.Trips);
                }
            }
            Sample(island.Walls.Count);
            foreach (Block wall in island.Walls) BlockId(wall);
            Sample(island.Trees.Count);
            foreach (Stem tree in island.Trees) { PointId(tree.At); Sample(tree.Height); id = Rules.Stream(id, tree.Identity); }
            return id;
        }

        static int Bound(int value, int maximum = int.MaxValue, int minimum = 0)
        {
            if (value < minimum || value > maximum) throw new InvalidDataException("Invalid village value");
            return value;
        }

        static float Finite(float value)
        {
            if (!Rules.Finite(value)) throw new InvalidDataException("Invalid village measurement");
            return value;
        }

        // One field order for reading and writing. Array sizes come solely
        // from the mounted census and bounded path buffers.
        sealed class Record
        {
            readonly BinaryReader reader;
            readonly BinaryWriter writer;
            public Record(BinaryReader r) { reader = r; }
            public Record(BinaryWriter w) { writer = w; }

            public void Number(ref int n, int max = int.MaxValue, int min = 0)
            {
                if (reader == null) writer.Write(n); else n = Bound(reader.ReadInt32(), max, min);
            }
            public void Time(ref ulong n)
            {
                if (reader == null) writer.Write(n); else n = reader.ReadUInt64();
            }
            public void Value(ref float f)
            {
                if (reader == null) writer.Write(f); else f = Finite(reader.ReadSingle());
            }
            public void Flag(ref bool b)
            {
                if (reader == null) writer.Write(b); else b = Bound(reader.ReadByte(), 1) == 1;
            }
            public void At(ref Point p)
            {
                if (reader == null) { writer.Write(p.X); writer.Write(p.Z); }
                else
                {
                    p = new Point(Finite(reader.ReadSingle()), Finite(reader.ReadSingle()));
                    if (p.Squared > 1e12f) throw new InvalidDataException("Position outside survey");
                }
            }
            public byte Code(byte code, byte max)
            {
                if (reader != null) return (byte)Bound(reader.ReadByte(), max);
                writer.Write(code);
                return code;
            }

            public void Route(Footpath path)
            {
                At(ref path.Goal); Value(ref path.Gait);
                Number(ref path.Count, path.Points.Length); Number(ref path.Index, path.Count);
                Number(ref path.Retry, Hz); Number(ref path.Stalled); Number(ref path.Replan, Hz);
                for (int j = 0; j < path.Count; j++) At(ref path.Points[j]);
            }

            public void Body(ref Motion m)
            {
                At(ref m.Position); At(ref m.Velocity); At(ref m.Gaze);
                Value(ref m.Y); Value(ref m.Yaw); Value(ref m.Phase); Value(ref m.RiseSpeed);
                Value(ref m.Slope); Value(ref m.Wetness); Value(ref m.Effort); Value(ref m.Pressure);
                m.Surface = (Footing)Code((byte)m.Surface, (byte)Footing.Mud);
                if (m.Phase < 0 || m.Phase >= 1 || m.Wetness < 0 || m.Wetness > 1 || m.Speed > 3)
                    throw new InvalidDataException("Invalid resolved contact");
            }
        }

        void Transfer(Record a)
        {
            for (int i = 0; i < Places; i++)
            for (int j = 0; j <= (int)Goods.Fish; j++) a.Number(ref stores[i, j]);
            for (int i = 0; i < people.Length; i++)
            {
                ref Resident r = ref people[i];
                Mind m = minds[i];
                a.Body(ref r.Motion);
                r.Job = (Job)a.Code((byte)r.Job, (byte)Job.Angle);
                r.Errand = (Errand)a.Code((byte)r.Errand, (byte)Errand.Pastime);
                r.Load = (Goods)a.Code((byte)r.Load, (byte)Goods.Tideglass);
                a.At(ref r.Destination);
                a.Number(ref r.LoadKg, (int)Harbor.CargoKg);
                a.Number(ref r.Meals); a.Number(ref r.Deliveries); a.Number(ref r.DelayedTicks); a.Number(ref r.Misses);
                a.Value(ref r.Hunger); a.Value(ref r.Fatigue); a.Value(ref r.Metres);
                a.Route(m.Path);
                a.Time(ref m.Random); a.Time(ref m.Cooldown); a.Time(ref m.LastAlarm);
                a.Time(ref m.LastSeen); a.Time(ref m.Caution);
                a.Number(ref m.Hunger, 65535); a.Number(ref m.Fatigue, 65535);
                a.Number(ref m.Wake, (i < households ? 10 : 60) * Hz); a.Number(ref m.Work); a.Number(ref m.Trips);
                a.Number(ref m.Glance, 60); a.Number(ref m.FieldDone); a.Number(ref m.Unload, 2 * Hz);
                a.Number(ref m.Familiar, people.Length + Rules.Crew - 1, -1);
                a.Number(ref m.Partner, people.Length + Rules.Crew - 1, -1);
                a.Flag(ref m.Up); a.Flag(ref m.Visit); a.Flag(ref m.Cut); a.Flag(ref m.Alarm);
                a.Flag(ref m.Interrupted); a.Flag(ref m.Pursuing); a.Flag(ref m.Missed);
                a.At(ref m.Attention); a.At(ref m.Spot); a.At(ref m.Treasure);
                for (int j = 0; j < Places; j++) { a.Number(ref m.Since[j], 65535); a.Number(ref m.Seen[j], int.MaxValue, -1); }
                if (i >= households)
                {
                    a.Number(ref m.Haunt, haunts.Count - 1, -1);
                    if ((r.Errand == Errand.Pastime) != (m.Haunt >= 0) || r.Errand > Errand.Return && r.Errand != Errand.Pastime)
                        throw new InvalidDataException("Inconsistent day of a household");
                }
                else if (r.Errand == Errand.Pastime || r.Job > Job.Startled) throw new InvalidDataException("A householder without work");
                if ((r.Load == Goods.None) != (r.LoadKg == 0) || (m.Glance > 0 && m.Partner < 0) ||
                    (r.Errand >= Errand.ToFarm && r.Errand <= Errand.ToMill && i != Farmer) ||
                    r.Errand == Errand.Claim || (r.Job == Job.Sleep && !r.InBed) ||
                    (r.Errand == Errand.Close && counter == null) ||
                    ((r.Errand == Errand.Serve || r.Errand == Errand.Close) &&
                     (i != Attendant || counter != null && !counter.Index.ContainsKey(r.Destination))))
                    throw new InvalidDataException("Inconsistent household state");
            }
            for (int k = 0; k < grass.Length; k++)
            {
                // The standing crop and the yield of this particular tuft
                // travel together. Soil samples only initialise a new pasture.
                ref GrazingPatch patch = ref grass[k];
                a.Number(ref patch.Capacity, Farmer < 0 ? 0 : DenseGrass, Farmer < 0 ? 0 : SparseGrass);
                a.Number(ref patch.Grams, patch.Capacity);
                a.Value(ref patch.Growth);
                if (patch.Growth < 0 || patch.Growth >= 1 || (Farmer < 0 && patch.Growth != 0))
                    throw new InvalidDataException("Invalid pasture regrowth");
            }
            for (int i = 0; i < sheep.Length; i++)
            {
                ref Sheep s = ref sheep[i];
                Ewe e = flock[i];
                a.Body(ref s.Motion);
                s.Pose = (SheepPose)a.Code((byte)s.Pose, (byte)SheepPose.Bleat);
                a.At(ref s.Destination);
                a.Value(ref s.Hunger); a.Value(ref s.Thirst); a.Value(ref s.Fatigue); a.Value(ref s.Metres);
                a.Number(ref s.Drinks); a.Number(ref s.GrazedGrams); a.Number(ref s.FedGrams);
                a.Route(e.Path);
                e.Goal = (Goal)a.Code((byte)e.Goal, (byte)Goal.Away);
                a.Number(ref e.Patch, grass.Length - 1); a.Number(ref e.Chew); a.Number(ref e.Browse);
                a.Number(ref e.Memory); a.Number(ref e.Worry); a.Number(ref e.Calling); a.Number(ref e.Quiet);
                a.Time(ref e.Random);
            }
            for (int i = 0; i < birds.Length; i++)
            {
                ref Bird b = ref birds[i];
                Habit h = habits[i];
                a.Number(ref b.KernelsEaten); a.At(ref b.Position); a.At(ref b.Velocity);
                a.Value(ref b.Y); a.Value(ref b.Yaw); a.Value(ref b.Phase); a.Value(ref b.Climb);
                a.Flag(ref b.Airborne); a.Flag(ref b.Feeding); a.Flag(ref b.Singing);
                a.Time(ref h.Random); a.Number(ref h.Wait); a.Number(ref h.Flight);
                a.Number(ref h.Hunger, MaxHunger); a.Number(ref h.Alarm); a.Number(ref h.Searches);
                a.Value(ref h.Height); a.At(ref h.Aim); a.At(ref h.FledFrom);
            }
            for (int i = 0; i < spills.Length; i++) { a.At(ref spills[i].At); a.Number(ref spills[i].Kernels); }
        }
    }
}
