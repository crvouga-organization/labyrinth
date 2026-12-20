using System;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    public sealed partial class Village
    {
        public int Crop { get; private set; }
        public int FodderGrams { get; private set; }
        public int StoredHayKg { get; private set; }
        public int Harvests { get; private set; }
        public int ReapedKg { get; private set; }

        static readonly Errand[] Tasks = { Errand.Pasture, Errand.Fold, Errand.Bank, Errand.Drill, Errand.Reap };

        // A village's inland road may head away from the holding. Only join
        // that road when the trailhead is on the way to or from the drills.
        Point Trail(Point town)
        {
            if (settlement != null) return settlement.FarmTrailhead;
            Point exit = island.Port.Exit, gate = island.Farm.Gate;
            return town.Distance(exit) + exit.Distance(gate) < 1.25f * town.Distance(gate) + 4 ? exit : gate;
        }

        bool CanFarm(Resident r, Mind m)
        {
            Farm f = island.Farm;
            Point mill = sites[(int)Errand.Mill], start = Trail(r.Position), end = Trail(mill);
            float metres = r.Position.Distance(start) + start.Distance(f.Gate) + 2 * f.Gate.Distance(f.Crop) +
                           f.Gate.Distance(end) + end.Distance(mill) + mill.Distance(r.Home.Approach);
            return (Rules.Dusk - Clock) * Dt > metres / (m.Pace * m.Tempo) + 45;
        }

        Point FieldSite(Errand task)
        {
            Farm f = island.Farm;
            return task switch
            {
                Errand.Drill => f.Near,
                Errand.Reap => f.Crop,
                Errand.Pasture => f.Pasture,
                Errand.Bank => f.Drink,
                Errand.Fold => f.Shelter,
                _ => f.Gate
            };
        }

        static bool Done(Mind m, Errand task) => (m.FieldDone & (1 << (int)task)) != 0;

        void ChooseTask(ref Resident r, Mind m)
        {
            // The day's budget includes the carry back to town. An expensive
            // detour or a late start can leave real work for tomorrow.
            Farm f = island.Farm;
            Point mill = sites[(int)Errand.Mill];
            float pace = m.Pace * m.Tempo;
            Point end = Trail(mill);
            float left = (Rules.Dusk - Clock) * Dt - (f.Gate.Distance(end) +
                         end.Distance(mill) + mill.Distance(r.Home.Approach)) / pace;
            float best = float.NegativeInfinity;
            Errand choice = Errand.Back;
            foreach (Errand task in Tasks)
            {
                if (Done(m, task) || (task == Errand.Fold && r.Load != Goods.Hay) ||
                    (r.Load == Goods.Hay && task != Errand.Fold) || r.Load == Goods.Grain) continue;
                Point site = FieldSite(task);
                float to = r.Position.Distance(site);
                float after = site.Distance(f.Gate);
                if (task != Errand.Fold && (to + after) / pace + 10 > left) continue;
                // A full grain basket commits the carrier to the mill.
                // Take care of the flock first while the daylight allows.
                if (task == Errand.Reap && (!Done(m, Errand.Drill) || choice != Errand.Back)) continue;
                float priority = task == Errand.Fold ? 12 : 0;
                float score = priority - to - 0.60f * (to + after - r.Position.Distance(f.Gate));
                if (score > best) { best = score; choice = task; }
            }
            if (choice == Errand.Back && !Done(m, Errand.Reap)) Miss(ref r, m);
            if (choice == Errand.Drill && !Done(m, Errand.Gate)) choice = Errand.Gate;
            Assign(ref r, m, choice, FieldSite(choice));
        }

        void Grow(bool cutting)
        {
            if (cutting) Crop = Math.Max(0, Crop - (Rules.Day + 7 * Hz - 1) / (7 * Hz));
            else if (Clock < Rules.Dusk && Crop < Rules.Day) Crop++;
        }

        void Field(ref Resident r, Mind m, ref bool cutting)
        {
            Errand task = r.Errand;
            Farm f = island.Farm;
            bool crossing = task == Errand.ToFarm || task == Errand.Gate ||
                            task == Errand.Back || task == Errand.ToMill;
            float reach = crossing ? 0.175f : task == Errand.Fold ? 0.19f : 0.39f;
            if (!ApproachWork(ref r, m, r.Destination, reach, task == Errand.Pasture || task == Errand.Reap))
            {
                m.Unload = 0;
                if (m.Path.Stalled >= 10 * Hz && r.LoadKg == 0 && task != Errand.Back && task != Errand.ToMill)
                {
                    Miss(ref r, m);
                    if (crossing) Assign(ref r, m, Errand.Return);
                    else { m.FieldDone |= 1 << (int)task; ChooseTask(ref r, m); }
                }
                return;
            }
            switch (task)
            {
                case Errand.ToFarm: ChooseTask(ref r, m); return;
                case Errand.Gate:
                    m.FieldDone |= 1 << (int)task;
                    Assign(ref r, m, Errand.Drill, f.Near);
                    return;
                case Errand.Back:
                    Point end = Trail(sites[(int)Errand.Mill]);
                    if (end.Equals(f.Gate)) Assign(ref r, m, Errand.Mill);
                    else Assign(ref r, m, Errand.ToMill, end);
                    return;
                case Errand.ToMill: Assign(ref r, m, Errand.Mill); return;
            }
            Point aim = task == Errand.Bank ? f.Water : task == Errand.Fold ? Ground.Manger(f) : r.Destination;
            if (!Contact(r, r.Destination, reach))
            {
                m.Unload = 0;
                Pause(ref r, m, Job.Rest, aim);
                return;
            }
            if (m.Work == 0) Cue(Source.Resident, r.Id, LifeCue.Work, r.Motion, 0.44f, r.LoadKg, r.Load);
            Pause(ref r, m, Job.Tend, aim);
            m.Work++;
            switch (task)
            {
                case Errand.Drill:
                    if (m.Work < 5 * Hz) return;
                    break;
                case Errand.Pasture:
                    if (m.Work < 4 * Hz) return;
                    r.LoadKg = 1;
                    r.Load = Goods.Hay;
                    Cue(Source.Resident, r.Id, LifeCue.Collect, r.Motion, 0.54f, 1, Goods.Hay);
                    break;
                case Errand.Fold:
                    // Dropping the armful requires uninterrupted two-sided
                    // contact. A call halfway through restarts just the lift.
                    if (r.Load == Goods.Hay)
                    {
                        if (!Contact(r, Ground.Manger(f), 1.55f)) { m.Unload = 0; return; }
                        if (++m.Unload < 2 * Hz) return;
                        if (FodderGrams <= 1000)
                        {
                            FodderGrams += 1000;
                            Cue(Source.Resident, r.Id, LifeCue.Rack, r.Motion, 0.77f, 1000, Goods.Hay);
                        }
                        else StoredHayKg++;
                        r.Load = Goods.None;
                        r.LoadKg = 0;
                    }
                    if (m.Work < 4 * Hz) return;
                    break;
                case Errand.Bank:
                    if (m.Work < 4 * Hz) return;
                    if (!WaterInReach(r.Position)) Miss(ref r, m);
                    break;
                case Errand.Reap:
                    if (!m.Cut && Crop >= Rules.Day * 9 / 10)
                    {
                        m.Cut = true;
                        Cue(Source.Resident, r.Id, LifeCue.Cut, r.Motion, 0.62f);
                    }
                    if (m.Cut)
                    {
                        cutting = true;
                        if (Crop > 0) return;
                        m.Cut = false;
                        Harvests++;
                        Surface soil = island.Sample(f.Crop);
                        float yieldFactor = 0.40f + 0.36f * soil.Fertility + 0.24f * soil.Moisture +
                                      0.24f * MathF.Min(1, island.Climate.RainMm / 145) - 0.4f * soil.Flood;
                        r.LoadKg = Math.Min(r.CapacityKg, Math.Max(1, (int)(r.CapacityKg * yieldFactor)));
                        ReapedKg += r.LoadKg;
                        r.Load = Goods.Grain;
                        Cue(Source.Resident, r.Id, LifeCue.Collect, r.Motion, 0.76f, r.LoadKg, Goods.Grain);
                    }
                    else
                    {
                        // A return on the next day may find the rows still
                        // green. Inspect them without cutting a second crop.
                        if (m.Site != null && m.Work < 3 * Hz) return;
                        Miss(ref r, m);
                    }
                    break;
            }
            m.FieldDone |= 1 << (int)task;
            ChooseTask(ref r, m);
        }

        bool WaterInReach(Point from)
        {
            Point water = island.Farm.Water;
            Surface bank = island.Sample(water);
            return bank.Depth > 0 && from.Distance(water) <= 1.45f &&
                   MathF.Abs(ground.Height(from) - bank.Water) < 0.90f &&
                   ground.Visible(from, ground.Height(from) + 0.50f, water, bank.Water + 0.03f);
        }
    }
}
