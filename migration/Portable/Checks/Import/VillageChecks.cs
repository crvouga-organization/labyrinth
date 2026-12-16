using System;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Migration.Checkpoints;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckImportedVillage(CheckpointTransfer saved, Life.Village village, string name)
        {
            Require(village.Clock == saved.Clock && village.Tick == saved.Tick && village.Events.IsEmpty &&
                    village.Stock == saved.Crossing.Stores && village.Crop == saved.District.CropTicks, "clock " + name);
            Require(village.MatchesGrowth(saved), "pasture capacity, quantity or harvest timer " + name);
            Point Shift(Xz at) => new Point(at.X, at.Z) +
                new Point(saved.Reconstruction.TownShift.X, saved.Reconstruction.TownShift.Z);
            if (saved.Village != null)
            {
                foreach (var r in saved.Village.Residents)
                {
                    var person = village.Residents[r.Id];
                    var site = saved.Reconstruction.Placements.Single(p => p.Role == "resident/" + r.Id);
                    var p = r.Body.Position;
                    var expected = site.Origin == Origin.Field ? new Point(p.X, p.Z) : Shift(p);
                    Require(person.Position.Equals(expected) && person.Y == r.Body.Y && person.Yaw == r.Body.Yaw &&
                            person.Phase == r.Phase && person.Job.ToString() == r.Job.ToString() &&
                            person.LoadKg == r.LoadKg, "resident " + r.Id + " " + name);
                }
                if (saved.Village.Stores != null)
                {
                    int kg = 0;
                    foreach (Life.Errand site in Enum.GetValues<Life.Errand>())
                        if (site >= Life.Errand.Well && site <= Life.Errand.Serve)
                            for (int goods = 1; goods <= (int)Life.Goods.Fish; goods++)
                                kg += village.Inventory(site, (Life.Goods)goods);
                    Require(kg == saved.Village.Stores.Quantities.Sum(q => q.Water + q.Grain + q.Meal + q.Fish),
                            "goods balance " + name);
                }
            }
            if (saved.Herd != null)
            {
                Require(village.Sheep.Length == saved.Herd.Sheep.Length &&
                    village.FodderGrams == saved.Herd.FodderGrams, "livestock " + name);
                for (int i = 0; i < village.Sheep.Length; i++)
                {
                    var before = saved.Herd.Sheep[i];
                    var now = village.Sheep[i];
                    Require(now.Position.Equals(new Point(before.Position.X, before.Position.Z)) &&
                            now.Yaw == before.Yaw && now.Hunger == before.Hunger && now.Thirst == before.Thirst &&
                            now.Fatigue == before.Fatigue, "sheep " + i + " " + name);
                }
            }
            if (saved.Flock == null) return;
            Require(village.LooseKernels == saved.Flock.Grain.Sum(g => (long)g.Kernels), "spilled grain " + name);
            for (int i = 0; i < village.Birds.Length; i++)
            {
                var before = saved.Flock.Birds[i];
                var now = village.Birds[i];
                Require(now.Position.Equals(Shift(before.Position)) && now.Y == before.Y && now.Yaw == before.Yaw &&
                        now.Climb == before.Climb && now.Airborne == before.Airborne && now.Singing == before.Singing,
                        "bird " + i + " " + name);
            }
        }
    }
}

namespace Labyrinth.Life
{
    // Read-only assertions on the fields of the independently reopened
    // instance. No extra inspection surface enters the player.
    public sealed partial class Village
    {
        internal bool MatchesGrowth(CheckpointTransfer source)
        {
            if (source.Village?.Stores != null && source.Village.Stores.Ripening != ripening) return false;
            if (source.Herd == null) return true;
            if (source.Herd.Patches.Length != grass.Length) return false;
            for (int i = 0; i < grass.Length; i++)
            {
                var old = source.Herd.Patches[i];
                if (old.Capacity != grass[i].Capacity || old.Grams != grass[i].Grams ||
                    old.Growth != grass[i].Growth) return false;
            }
            return true;
        }
    }
}
