using System;
using System.Linq;
using Labyrinth.Contracts;
using Saved = Labyrinth.Migration.Checkpoints;
using static Labyrinth.Migration.Import.CheckpointImport;

namespace Labyrinth.Life
{
    // Only this offline tool sees the old records. Populate the actual village
    // so its writer, survey binding and reader stay the sole owners of LIFE.
    public sealed partial class Village
    {
        internal void ImportState(Saved.CheckpointTransfer state)
        {
            Tick = state.Tick;
            Clock = checked((int)state.Clock);
            Weather = new Conditions(island.Seed, island.Climate, relief, Tick);
            if (settlement != null) WheelPhase = (float)settlement.Drive.Phase(Tick / (double)Hz);
            Stock = state.Crossing.Stores;
            Crop = Farmer < 0 ? 0 : state.District.CropTicks;
            var r = state.Reconstruction;
            var shift = At(r.TownShift);
            if (state.Village != null)
            {
                var v = state.Village;
                Require(v.Residents.Length <= people.Length &&
                        (r.FillMissingResidents || v.Residents.Length == people.Length), "incompatible census");
                if (v.Stores != null) ImportStores(v.Stores);
                foreach (var person in v.Residents)
                {
                    var site = r.Placements.Single(p => p.Role == "resident/" + person.Id);
                    bool carrying = state.Cargo.Grip == Grip.Resident && state.Cargo.Owner == person.Id;
                    ImportResident(person, site.Origin == Saved.Origin.Field ? default : shift, shift, carrying);
                }
            }
            if (state.Flock != null) ImportBirds(state.Flock, shift);
            if (state.Herd != null) ImportHerd(state.Herd);
            else Require(r.InitializeHerd || sheep.Length == 0, "missing livestock");
        }

        static Errand WorkplaceAt(int site) => site switch
        {
            0 => Errand.Market, 1 => Errand.Well, 2 => Errand.Mill, 3 => Errand.Quay,
            4 => Errand.Inn, 8 => Errand.Garden, _ => Errand.Return
        };

        void ImportStores(Saved.Stores source)
        {
            Array.Clear(stores);
            for (int k = 0; k < source.Quantities.Length; k++)
            {
                var q = source.Quantities[k];
                int site = (int)WorkplaceAt(k);
                Require(site != (int)Errand.Return || (q.Water | q.Grain | q.Meal | q.Fish) == 0,
                        "goods left at an unmapped workplace");
                stores[site, (int)Goods.Water] = q.Water;
                stores[site, (int)Goods.Grain] = q.Grain;
                stores[site, (int)Goods.Meal] = q.Meal;
                stores[site, (int)Goods.Fish] = q.Fish;
            }
            ripening = source.Ripening;
            Meals = checked((int)source.EatenKg);
        }

        void ImportResident(Saved.Resident source, Point shift, Point townShift, bool carrying)
        {
            int i = source.Id;
            ref Resident person = ref people[i];
            Mind mind = minds[i];
            var old = source.Body;
            Require(old.Alive, "inactive resident at an occupied home");
            person.Job = Enum.Parse<Job>(source.Job.ToString());
            person.LoadKg = source.LoadKg;
            mind.Work = source.WorkTicks;
            mind.Cooldown = source.Cooldown;
            mind.Up = person.Job != Job.Sleep;
            if (source.Attention != null) mind.Attention = At(source.Attention) + townShift;
            // A glance needs a verified target in this simulation. Avoid
            // attributing the old animation to an arbitrary newly assigned ID.
            if (source.Glance != 0 && source.Rounds?.PreviousSlot is byte slot)
            {
                mind.Partner = people.Length + slot;
                mind.Glance = source.Glance;
            }

            var n = source.Needs;
            if (carrying)
            {
                // The claim resolves after village movement. On the exact
                // pickup tick the public burden has not changed yet.
                Require(n?.Load == null && (source.LoadKg == 0 || source.LoadKg == Harbor.CargoKg),
                        "resident carrying both goods and cargo");
                if (source.LoadKg != 0) person.Load = Goods.Tideglass;
            }
            if (n != null)
            {
                mind.Hunger = n.Hunger;
                mind.Fatigue = n.Fatigue;
                mind.Random = n.Random;
                mind.Trips = checked((int)n.Trips);
                mind.Path.Stalled = n.Blocked;
                mind.LastAlarm = n.LastAlarm;
                mind.Alarm = n.Alarmed;
                mind.Caution = n.Caution;
                if (n.Interrupted != null)
                {
                    mind.Interrupted = true;
                    mind.Spot = At(n.Interrupted) + townShift;
                }
                if (n.LastObject != null)
                {
                    mind.LastSeen = n.LastObject.Tick;
                    mind.Treasure = At(n.LastObject.At) + townShift;
                }
                for (int j = 0; j < n.Observed.Length; j++)
                {
                    int site = (int)WorkplaceAt(j);
                    if (site == (int)Errand.Return) continue;
                    mind.Seen[site] = n.Observed[j];
                    mind.Since[site] = n.Since[j];
                }
                person.Hunger = Rules.Clamp(mind.Hunger / (85f * Hz), 0, 1);
                person.Fatigue = Rules.Clamp(mind.Fatigue / 18000f, 0, 1);
                if (n.Load != null)
                {
                    person.Load = Enum.Parse<Goods>(n.Load.Goods.ToString());
                    Require(person.LoadKg == n.Load.Kg, "resident load");
                }
            }

            var trip = n?.Trip;
            var job = trip?.Errand switch
            {
                Saved.Errand.Threshold => mind.Up ? Errand.Leave : Errand.Bed,
                Saved.Errand.Returning => Errand.Return,
                Saved.Errand.Leaving => Errand.Leave,
                Saved.Errand.ToField => Errand.ToFarm,
                Saved.Errand.Out => Errand.Gate,
                Saved.Errand.Back => Errand.Back,
                Saved.Errand.Unloading => Errand.ToMill,
                Saved.Errand.Reaping => Errand.Reap,
                Saved.Errand.Trading => Errand.Serve,
                Saved.Errand.CloseShop => Errand.Close,
                Saved.Errand.Field => trip.Shift.Task switch
                {
                    Saved.TaskAtFarm.Drill => Errand.Drill, Saved.TaskAtFarm.Reap => Errand.Reap,
                    Saved.TaskAtFarm.Fodder => Errand.Pasture, Saved.TaskAtFarm.Fold => Errand.Fold,
                    Saved.TaskAtFarm.Water => Errand.Bank, _ => Errand.Back
                },
                _ => WorkplaceAt(n?.Load?.Destination ?? n?.Goal ?? source.Rounds?.Stop ?? 0)
            };
            person.Errand = job;
            if (trip?.Shift != null)
            {
                mind.Cut = trip.Shift.Cutting;
                mind.Work = trip.Shift.Effort;
                if (trip.Shift.Bundle) person.Load = Goods.Hay;
            }
            var at = At(old.Position) + shift;
            person.Destination = job switch
            {
                Errand.Leave or Errand.Return => person.Home.Approach,
                Errand.Bed => person.Home.Bed,
                Errand.ToFarm => Trail(at),
                Errand.ToMill => sites[(int)Errand.Mill],
                Errand.Serve or Errand.Close => CounterDestination(trip),
                >= Errand.Gate => FieldSite(job),
                _ => sites[(int)job]
            };
            person.Motion = new Motion
            {
                Position = at, Yaw = old.Yaw, Phase = source.Phase,
                Velocity = Point.Forward(old.Yaw) * (source.Speed ?? 0),
                Gaze = source.Glance == 0 ? person.Destination : mind.Attention
            };
            Support(ref person.Motion, person.Home, person.LoadKg);
            person.Motion.Y = old.Y;
        }

        Point CounterDestination(Saved.Trip trip)
        {
            if (counter == null) return island.Port.Seller;
            int i = trip.Leg ?? 0;
            Require(i < counter.Steps.Count, "seller walk index");
            return counter.Steps[i];
        }
    }
}
