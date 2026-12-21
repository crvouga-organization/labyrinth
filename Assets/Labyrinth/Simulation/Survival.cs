using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        static readonly float[] Turns = { 0, 0.55f, -0.55f, 1.1f, -1.1f, 1.7f, -1.7f, 2.4f, -2.4f, MathF.PI };

        void RecoverStrikes()
        {
            if (HunterStun > 0) HunterStun--;
            for (int i = 0; i < Rules.Crew; i++)
            {
                ref Sailor p = ref crew.Mutable(i);
                if (p.StrikeTicks > 0) p.StrikeTicks--;
            }
        }

        bool CanStrike(int seat, int recovery)
        {
            Sailor p = crew[seat];
            Body cat = this[BodyId.Hunter];
            // A fresh stun invalidates competing offers in the same step.
            if (!p.Active || !cat.Active || HunterStun - recovery == Rules.HunterStun || p.StrikeTicks > recovery ||
                p.Selected != Outfitter.SpearSlot || (p.Gear & Gear.Spear) == 0 ||
                Holder == seat || HeldBy(seat) || ReachingSeat == seat) return false;

            Point forward = Point.Forward(p.Yaw);
            var arm = new CrewReach((ulong)seat);
            Point shoulder = arm.StandingShoulder(p.Position, p.Y, forward, 1, out float y);
            float target = cat.Y + Outfitter.HunterShoulder, rise = target - y;
            float length = arm.ArmReach + Outfitter.SpearLength;
            Point d = cat.Position - p.Position;
            // A forward thrust can angle about 35 degrees either side of aim.
            float ahead = forward.Dot(d);
            float aim = ahead * MathF.Cos(p.Pitch) + rise * MathF.Sin(p.Pitch);
            return ahead > 0 && aim >= 0.82f * MathF.Sqrt(d.Squared + rise * rise) &&
                (cat.Position - shoulder).Squared + rise * rise <= length * length &&
                contacts.Clear(p.Position, p.Y + 1.6f, cat.Position, target) &&
                contacts.Clear(shoulder, y, cat.Position, target, 0.025f);
        }

        void Strike(int seat)
        {
            // Act has rechecked the contested offer against current hands and sight.
            Body cat = this[BodyId.Hunter];
            crew.Mutable(seat).StrikeTicks = Rules.StrikeDuration;
            // Estimate impact sound from the arms and shaft (8 kg at 7.5 m/s).
            Notify(VoyageEventKind.Thrust, cat.Position, seat, (int)BodyId.Hunter, 8 * 7.5f, cat.Y + Outfitter.HunterShoulder);
            HunterHealth--;
            if (HunterHealth > 0) HunterStun = Rules.HunterStun;
            else
            {
                HunterStun = 0;
                bodies[(int)BodyId.Hunter] = default;
                RefreshLoads();
            }
        }

        static float FootfallGain(in Sailor p) => (p.Gear & Gear.Wraps) != 0 ? 0.5f : 1;

        static float Angle(float arc) => MathF.Atan2(MathF.Sin(arc), MathF.Cos(arc));

        static Body Seek(Body b, Point target, float speed, bool alarmed = false)
        {
            Point d = target - b.Position;
            float rate = alarmed ? 7 : speed == 0 ? 3.2f : speed < 1 ? 1.35f : 5.2f;
            float turn = rate * Rules.Seconds;
            float yaw = d.Length < 0.01f ? b.Yaw : Angle(b.Yaw + Rules.Clamp(Angle(d.Yaw - b.Yaw), -turn, turn));
            Point facing = Point.Forward(yaw);
            float aligned = Rules.Clamp((facing.Dot(d.Unit) - 0.55f) / 0.45f, 0, 1);
            float pace = d.Length > 0.14f ? MathF.Min(speed, d.Length * 5) : 0;
            Point v = alarmed ? d.Unit * pace : (facing + d.Unit).Unit * (pace * aligned);
            return new Body(b.Position, b.Y, yaw, v, b.Vertical, b.Support);
        }

        Point Range(Body animal, Point center, float radius)
        {
            float best = float.NegativeInfinity;
            Point target = animal.Position, nose = Point.Forward(animal.Yaw);
            float reach = MathF.Min(radius / 2, 1.45f);
            foreach (float turn in Turns)
            {
                Point dir = Point.Forward(animal.Yaw + turn);
                Point q = animal.Position + dir * reach;
                float excess = MathF.Max(0, q.Distance(center) - radius * 0.72f) / reach;
                float score = nose.Dot(dir) - 2.4f * excess;
                if (score <= best || q.Distance(this[BodyId.Barrel].Position) < 1 ||
                    !contacts.Clear(animal.Position, animal.Y + 0.55f, q, animal.Y + 0.55f, 0.38f)) continue;
                best = score; target = q;
            }
            return target;
        }

        Body? Notice(Body animal, float range, float field, float height)
        {
            Body? nearest = null;
            for (int i = 0; i < Rules.Crew; i++)
            {
                Sailor sailor = crew[i];
                if (!sailor.Active) continue;
                Body visitor = this[(BodyId)i];
                Point d = visitor.Position - animal.Position;
                float r = d.Length;
                bool heard = sailor.Moving && visitor.Support != Support.None && r < 4 * FootfallGain(sailor);
                if (r >= range || !(r < 1.8f || heard ||
                    d.Dot(Point.Forward(animal.Yaw)) > field * r) ||
                    !contacts.Clear(animal.Position, animal.Y + height, visitor.Position, visitor.Y + height)) continue;
                range = r; nearest = visitor;
            }
            return nearest;
        }

        int SoundAt(Body animal)
        {
            int strongest = 0;
            for (int i = 0; i < Rules.Crew; i++)
            {
                Command c = crew.Intent(i);
                int level = c.Action == Verb.Call ? 100 : Math.Min(100, (int)c.Loud);
                if (level <= strongest || !crew[i].Active || crew[i].Position.Distance(animal.Position) >= 7 ||
                    !contacts.Clear(animal.Position, animal.Y + 0.8f, crew[i].Position, crew[i].Y + 1.5f)) continue;
                strongest = level;
            }
            return strongest;
        }

        void DecideAnimals(out Body grazer, out Body hunter)
        {
            var w = Island.Works;
            bool evening = Clock >= Rules.Dusk;
            Body goat = this[BodyId.Grazer], cat = this[BodyId.Hunter];
            Point court = (w.Den + w.Pen) * 0.5f;
            Point between = goat.Position - cat.Position;
            bool nearby = goat.Active && cat.Active && between.Length < 8.5f &&
                contacts.Clear(cat.Position, cat.Y + 0.8f, goat.Position, goat.Y + 0.8f);
            grazer = goat;
            if (goat.Active)
            {
                int noise = SoundAt(goat);
                Body? visitor = Notice(goat, 7, noise >= 41 ? -1.01f : -0.85f, 0.8f);
                bool snatched = Feeding && !Fruit.HasValue && visitor.HasValue &&
                    visitor.Value.Position.Distance(goat.Position) < 2.5f;
                bool hunting = nearby && evening && HunterStun == 0 && cat.Moving && between.Length < 5.5f &&
                    Point.Forward(cat.Yaw).Dot(between.Unit) > 0.45f;
                int before = fear;
                fear = noise >= 65 || hunting ? 5 * Rules.Hz : snatched ? 2 * Rules.Hz : Math.Max(0, fear - 1);
                if (before == 0 && Scared) Notify(VoyageEventKind.Startled, goat.Position, value: noise, y: goat.Y);
                Point fruit = Fruit.GetValueOrDefault();
                float distance = goat.Position.Distance(fruit);
                bool eating = !evening && !Scared && Fruit.HasValue && distance <= 10 &&
                    contacts.Clear(goat.Position, goat.Y + 0.42f, fruit, FruitBottom + Mechanics.FruitHeight * .5f);
                if (!Feeding && eating && distance < 0.54f) Notify(VoyageEventKind.Feeding, goat.Position, y: goat.Y);
                Feeding = eating && distance < 0.54f;
                if (eating) grazer = Seek(goat, fruit, Feeding ? 0 : 1.7f);
                else if (Scared || evening || visitor.HasValue)
                {
                    Point watch = visitor?.Position ?? (nearby ? cat.Position : court);
                    grazer = goat.Position.Distance(w.Pen) < 0.18f ? Seek(goat, watch, 0)
                           : Seek(goat, w.Pen, Scared ? 2.72f : 1.7f, Scared);
                }
                else grazer = Seek(goat, Range(goat, w.Pen, 1.62f), 0.51f);
            }

            if (run != null && cat.Active)
            {
                hunter = Prowl(cat);
                return;
            }
            if (!cat.Active || HunterStun > 0)
            {
                hunter = cat;
                return;
            }
            Body? prey = Notice(cat, evening ? 24 : 11, -0.12f, Outfitter.HunterShoulder);
            if (evening && prey.HasValue)
                hunter = Seek(cat, prey.Value.Position, 2.6f);
            else if (evening && nearby && goat.Moving && between.Length > 3.5f)
                hunter = Seek(cat, goat.Position, 1.45f);
            else if (evening)
                hunter = Seek(cat, Range(cat, w.Den + (court - w.Den) * 0.78f, 2.98f), 2.05f);
            else if (cat.Position.Distance(w.Den) > 2.04f || prey.HasValue)
                hunter = cat.Position.Distance(w.Den) < 0.18f ? Seek(cat, prey?.Position ?? court, 0)
                                                             : Seek(cat, w.Den, 2.6f);
            else hunter = Seek(cat, Range(cat, w.Den + (court - w.Den) * 0.1f, 1.36f), 0.52f);
        }

        bool Hunting(int recovery) => Clock >= Rules.Night && HunterHealth > 0 && HunterStun <= recovery;
        bool WithinPounce(Sailor p) => this[BodyId.Hunter].Position.Distance(p.Position) < 1.05f;

        void Survive(ReadOnlySpan<int> helpers)
        {
            if (run != null) { SurviveRun(helpers); return; }
            int awake = 0, sleeping = 0;
            bool absentSurvivor = false;
            for (int i = 0; i < Rules.Crew; i++)
            {
                ref Sailor p = ref crew.Mutable(i);
                if (!p.Online)
                {
                    absentSurvivor |= p.Occupied && p.Life != Condition.Dead;
                    continue;
                }
                // Resolve aid against this very step's contacts. A hunter
                // still on the casualty interrupts aid without buying time.
                bool caught = Hunting(0) && report.Touched(i) && WithinPounce(p);
                if (p.Life == Condition.Down && helpers[i] >= 0 && !caught)
                {
                    p.Life = Condition.Awake;
                    bleed[i] = 0;
                    Notify(VoyageEventKind.Rescued, p.Position, helpers[i], i, y: p.Y);
                }
                if (p.Life == Condition.Awake && caught)
                {
                    p.Life = Condition.Down; bleed[i] = 20 * Rules.Hz;
                    Release(i);
                    Notify(VoyageEventKind.Down, p.Position, i, y: p.Y);
                }
                if (p.Life == Condition.Down && --bleed[i] == 0)
                {
                    p.Life = Condition.Dead; p.Moving = false;
                    bodies[i] = default;
                    Notify(VoyageEventKind.Dead, p.Position, i, y: p.Y);
                    RefreshLoads();
                }
                if (p.Life == Condition.Asleep) sleeping++;
                else if (p.Life != Condition.Dead) awake++;
            }
            if (!Won && awake + sleeping == 0 && !absentSurvivor)
            {
                Wipe = true;
                NotifyBody(VoyageEventKind.Wipe, BodyId.Hunter);
                return;
            }
            if (Clock != 0 && !(awake == 0 && sleeping > 0)) return;
            crew.Dawn();
            Notify(VoyageEventKind.Dawn, Harbor.Landing);
            for (int i = 0; i < Rules.Crew; i++)
            {
                ref Sailor p = ref crew.Mutable(i);
                if (!p.Occupied) continue;
                if (p.Life == Condition.Dead)
                {
                    p.Position = Harbor.Landing + new Point(i == 1 ? -0.8f : i == 2 ? 0.8f : 0, i == 3 ? -0.9f : 0);
                    p.Y = Floor(p.Position) + 0.02f;
                    bodies[i] = default;
                }
                p.Life = Condition.Awake;
                bleed[i] = 0;
            }
        }
    }
}
