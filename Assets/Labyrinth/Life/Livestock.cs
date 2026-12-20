using System;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    public struct GrazingPatch
    {
        public Point At;
        public int Capacity, Grams;
        public float Growth;
    }

    public sealed partial class Village
    {
        enum Goal : byte { Graze, Rack, Bank, Rejoin, Bed, Away }

        sealed class Ewe
        {
            public readonly Footpath Path = new Footpath();
            public Goal Goal;
            public int Patch, Chew, Browse, Memory, Worry, Calling, Quiet;
            public ulong Random;
        }

        const int SparseGrass = 90, DenseGrass = 270;
        readonly GrazingPatch[] grass = new GrazingPatch[6];
        public ReadOnlySpan<GrazingPatch> Grazing => grass;
        readonly bool[] alarmed = new bool[Ewes];

        void GrazeSites()
        {
            Farm f = island.Farm;
            int rotation = (int)(Rules.Stream(island.Seed, 0x5348454550) % 6);
            for (int k = 0; k < grass.Length; k++)
            {
                Point direction = Point.Forward(f.Outward.Yaw + k * MathF.PI / 3);
                Point q = settlement == null ? ground.Stand(f.Pasture + direction * 2.3f, -direction, Hip, 2)
                                             : settlement.Grazing[k];
                Surface s = island.Sample(q);
                int grams = (int)(SparseGrass + 140 * Rules.Clamp(s.Moisture, 0, 1) + 40 * Rules.Clamp(s.Fertility, 0, 1));
                grass[k] = new GrazingPatch { At = q, Grams = grams, Capacity = grams };
            }
            for (int i = 0; i < sheep.Length; i++)
            {
                ulong random = Rules.Stream(island.Seed, 0x45574500 + (ulong)i);
                int k = (2 * i + rotation) % grass.Length;
                Point p = grass[k].At;
                flock[i] = new Ewe
                {
                    Patch = k, Random = random, Chew = (int)(Rules.Stream(random, 3) % Hz),
                    Browse = (18 + (int)(random % 21)) * Hz
                };
                sheep[i] = new Sheep
                {
                    Id = i, Size = 0.84f + 0.22f * Rules.Unit(random, 8),
                    Destination = p, Bed = Ground.Bedding(f, i),
                    Motion = new Motion { Position = p, Yaw = (p - f.Pasture).Yaw, Gaze = p },
                    Hunger = 0.30f + (random % 31) * 0.01f,
                    Thirst = 0.15f + (Rules.Stream(random, 1) % 48) * 0.01f,
                    Fatigue = (Rules.Stream(random, 2) % 38) * 0.01f
                };
                Support(ref sheep[i].Motion, default, 0);
            }
        }

        void Husbandry()
        {
            if (Clock < Rules.Dusk && Tick % Hz == 0)
            {
                for (int i = 0; i < grass.Length; i++)
                {
                    ref GrazingPatch patch = ref grass[i];
                    if (patch.Grams >= patch.Capacity) continue;
                    patch.Growth += patch.Capacity / 180f;
                    patch.Grams = Math.Min(patch.Capacity, patch.Grams + (int)patch.Growth);
                    patch.Growth = Wrap(patch.Growth);
                }
            }
            bool delivered = false;
            foreach (LifeEvent e in Events) if (e.Cue == LifeCue.Rack) delivered = true;
            Point rack = Ground.Manger(island.Farm);
            for (int i = 0; i < sheep.Length; i++) alarmed[i] = flock[i].Worry > Hz && flock[i].Calling > 0;
            for (int i = 0; i < sheep.Length; i++)
            {
                ref Sheep s = ref sheep[i];
                Ewe e = flock[i];
                e.Memory = Math.Max(0, e.Memory - 1);
                e.Worry = Math.Max(0, e.Worry - 1);
                e.Calling = Math.Max(0, e.Calling - 1);
                e.Quiet = Math.Max(0, e.Quiet - 1);
                float awake = s.Pose == SheepPose.Rest ? 0.12f : 1;
                s.Hunger = MathF.Min(1, s.Hunger + Dt * (0.005f * awake + 0.001f * s.Speed));
                s.Thirst = MathF.Min(1, s.Thirst + Dt * (0.004f * awake + 0.001f * s.Speed));
                if (s.Pose != SheepPose.Rest && Tick % 6 == 0)
                {
                    float gust = Weather.GustAt(s.Position);
                    float effort = 0.003f + 0.002f * s.Speed + 0.004f * gust * gust + Weather.Rain * 0.001f;
                    s.Fatigue = MathF.Min(1, s.Fatigue + 6 * Dt * effort);
                }
                if (delivered || (Tick + (ulong)i) % 6 == 0 || HeardCall(s.Position))
                {
                    float d = s.Position.Distance(rack);
                    if ((delivered && d < 18) || d < 2.5f)
                        e.Memory = FodderGrams > 0 ? 36 * Hz : 0;
                    SheepSenses(ref s, e);
                    ChooseGrazing(ref s, e);
                }

                bool worried = e.Worry > 0;
                float pace = worried ? 2.6f : 1.13f + 0.04f * i;
                bool arrived = Travel(Source.Sheep, i, ref s.Motion, e.Path, s.Destination, 0.032f,
                                      pace, s.Size * 0.92f, urgent: worried);
                s.Metres += s.Position.Distance(priorSheep[i].Position);
                s.Pose = worried || e.Path.Stalled > 0 ? SheepPose.Alert : SheepPose.Walk;
                if (e.Calling > 0) s.Pose = SheepPose.Bleat;
                else if (arrived) AtForage(ref s, e);
            }
        }

        bool HeardCall(Point at)
        {
            for (int i = 0; i < visitors.Length; i++)
                if (calls[i] && at.Distance(visitors[i].Position) < 9) return true;
            return false;
        }

        void Bleat(Sheep s, Ewe e)
        {
            if (e.Quiet != 0) return;
            e.Calling = 18;
            e.Quiet = (14 + (int)(e.Random % 12)) * Hz;
            Cue(Source.Sheep, s.Id, LifeCue.Bleat, s.Motion, s.Size);
        }

        void SheepSenses(ref Sheep s, Ewe e)
        {
            Point threat = default;
            float strongest = 0;
            for (int i = 0; i < visitors.Length; i++)
            {
                Sailor sailor = visitors[i];
                if (!sailor.Active || MathF.Abs(s.Y - sailor.Y) > 3) continue;
                bool loud = calls[i] || sailor.Voice >= 65;
                float radius = loud ? 9 : sailor.Moving ? 4.6f : 1.65f;
                float risk = 1 - s.Position.Distance(sailor.Position) / radius;
                if (risk <= strongest) continue;
                if (!ground.Visible(s.Position, s.Y + 0.74f, sailor.Position, sailor.Y + 0.9f) &&
                    (!loud || risk < 0.55f)) continue;
                threat = sailor.Position;
                strongest = risk;
            }
            if (strongest > 0)
            {
                if (e.Worry == 0) Bleat(s, e);
                e.Worry = 2 * Hz;
                Point away = (s.Position - threat).Unit;
                if (away.Squared < 0.1f) away = Point.Forward(s.Yaw);
                // A frightened animal needs somewhere to put its feet.
                // Leave room for the next ewe even on a straight drill
                // where all three hear the same call at once.
                var neighbours = Nearby(Source.Sheep, s.Id, s.Motion, Hip);
                Point best = s.Position;
                for (int i = 0; i < 5; i++)
                {
                    float yaw = away.Yaw + (i % 2 == 0 ? -i : i + 1) * MathF.PI / 8;
                    for (float d = 2.8f; d >= 0.7f; d *= 0.5f)
                    {
                        Point q = s.Position + Point.Forward(yaw) * d;
                        if (q.Distance(threat) > best.Distance(threat) &&
                            Neighbour.Clear(neighbours, s.Position, q, PedestrianSearch.Extra) &&
                            ground.Clear(s.Position, q, Hip))
                        {
                            best = q;
                            break;
                        }
                    }
                }
                Aim(ref s, e, Goal.Away, best);
                return;
            }
            if (e.Worry > 0) return;
            float nearest = float.PositiveInfinity;
            foreach (var peer in priorSheep)
            {
                if (peer.Id == s.Id) continue;
                float distance = s.Position.Distance(peer.Position);
                nearest = MathF.Min(distance, nearest);
                if (distance < 5 && alarmed[peer.Id])
                {
                    e.Worry = Hz;
                    Aim(ref s, e, Goal.Away, s.Position);
                    Face(ref s.Motion, peer.Position, 6);
                    return;
                }
            }
            if (nearest > 16 && s.Pose != SheepPose.Rest) Bleat(s, e);
        }

        static void Aim(ref Sheep s, Ewe e, Goal goal, Point target)
        {
            if (e.Goal == goal && s.Destination.Equals(target)) return;
            e.Goal = goal;
            s.Destination = target;
            e.Path.Reset();
            e.Chew = 0;
            e.Browse = (18 + (int)(e.Random % 21)) * Hz;
        }

        void ChooseGrazing(ref Sheep s, Ewe e)
        {
            Farm f = island.Farm;
            if (e.Worry > 0 || (e.Goal == Goal.Rejoin && s.Position.Distance(f.Pasture) > 3.5f)) return;
            bool bankFree = true, rackFree = true;
            foreach (var peer in priorSheep)
            {
                if (peer.Id == s.Id) continue;
                Goal claim = flock[peer.Id].Goal;
                if (claim == Goal.Bank || claim == Goal.Rejoin || peer.Position.Distance(s.Position) > 14)
                    bankFree = false;
                if (claim == Goal.Rack && peer.Position.Distance(s.Position) < 14) rackFree = false;
            }
            bool night = Clock >= Rules.Dusk;
            Resident worker = people[Farmer];
            bool splash = worker.Job == Job.Tend && worker.Position.Distance(f.Drink) < 1.2f &&
                          worker.Position.Distance(s.Position) < 14;
            bool thirsty = s.Thirst > (splash ? 0.38f : 0.67f);
            if (e.Path.Stalled >= 4 * Hz && e.Goal != Goal.Bed)
            {
                Aim(ref s, e, Goal.Rejoin, f.Pasture);
                return;
            }
            if ((e.Goal == Goal.Bank && s.Thirst > 0.05f) || (thirsty && bankFree && (!night || s.Thirst > 0.92f)))
            {
                Aim(ref s, e, Goal.Bank, f.Drink);
                return;
            }
            if (e.Memory > 0 && s.Hunger > (e.Goal == Goal.Rack ? 0.08f : 0.24f) && rackFree)
            {
                Aim(ref s, e, Goal.Rack, f.Shelter + f.Outward.Right * 0.21f);
                return;
            }
            if (night || s.Fatigue > 0.78f || (e.Goal == Goal.Bed && s.Fatigue > 0.09f))
            {
                Aim(ref s, e, Goal.Bed, s.Bed);
                return;
            }
            if (e.Goal == Goal.Graze && grass[e.Patch].Grams >= 8 && e.Browse > 0) return;
            int choice = e.Patch;
            float best = float.NegativeInfinity;
            for (int k = 0; k < grass.Length; k++)
            {
                float nearby = float.PositiveInfinity;
                bool taken = false;
                foreach (var peer in priorSheep)
                {
                    if (peer.Id == s.Id) continue;
                    Ewe other = flock[peer.Id];
                    if (other.Goal == Goal.Graze && other.Patch == k) taken = true;
                    nearby = MathF.Min(nearby, grass[k].At.Distance(peer.Position));
                }
                if (taken) continue;
                float score = grass[k].Grams - 3 * s.Position.Distance(grass[k].At) - 6 * MathF.Abs(nearby - 2.2f)
                              - (e.Goal == Goal.Graze && e.Patch == k ? 200 : 0);
                if (score > best) { choice = k; best = score; }
            }
            e.Patch = choice;
            Aim(ref s, e, Goal.Graze, grass[choice].At);
        }

        void AtForage(ref Sheep s, Ewe e)
        {
            Farm f = island.Farm;
            s.Pose = SheepPose.Stand;
            switch (e.Goal)
            {
                case Goal.Bank:
                    if (Face(ref s.Motion, f.Water, 3.6f) > 0.16f) return;
                    if (!WaterInReach(s.Position)) { Aim(ref s, e, Goal.Rejoin, f.Pasture); return; }
                    s.Pose = SheepPose.Drink;
                    s.Thirst -= 0.18f * Dt;
                    if (s.Thirst <= 0.05f)
                    {
                        s.Thirst = 0;
                        s.Drinks++;
                        Cue(Source.Sheep, s.Id, LifeCue.Drink, s.Motion, 0.42f);
                        Aim(ref s, e, Goal.Rejoin, f.Pasture);
                    }
                    return;
                case Goal.Bed:
                    Face(ref s.Motion, s.Position - f.Outward.Right, 3.6f);
                    if (priorSheep[s.Id].Pose != SheepPose.Rest) Cue(Source.Sheep, s.Id, LifeCue.Shelter, s.Motion);
                    s.Pose = SheepPose.Rest;
                    s.Fatigue = MathF.Max(0, s.Fatigue - 0.065f * Dt);
                    return;
                case Goal.Rack:
                    Point rack = Ground.Manger(f);
                    if (Face(ref s.Motion, rack, 3.6f) > 0.16f || s.Position.Distance(rack) > 1.07f ||
                        !ground.Visible(s.Position, s.Y + 0.60f, rack, ground.Height(rack) + 0.49f)) return;
                    int eaten = Bite(ref s, e, FodderGrams);
                    FodderGrams -= eaten;
                    s.FedGrams += eaten;
                    return;
                case Goal.Graze:
                    e.Browse = Math.Max(0, e.Browse - 1);
                    if (s.Hunger <= 0.08f) return;
                    int grams = Bite(ref s, e, grass[e.Patch].Grams);
                    grass[e.Patch].Grams -= grams;
                    s.GrazedGrams += grams;
                    return;
                default: s.Pose = SheepPose.Alert; return;
            }
        }

        int Bite(ref Sheep s, Ewe e, int left)
        {
            if (left == 0) return 0;
            if (e.Chew == 0)
            {
                e.Random = Rules.Stream(e.Random, 2);
                e.Chew = 34 + (int)(e.Random % 18);
            }
            if (--e.Chew >= 12) s.Pose = SheepPose.Graze;
            if (e.Chew != 15) return 0;
            int grams = Math.Min(8, left);
            s.Hunger = MathF.Max(0, s.Hunger - grams * 0.006f);
            Cue(Source.Sheep, s.Id, LifeCue.Graze, s.Motion, 0.17f, grams, Goods.Hay);
            return grams;
        }
    }
}
