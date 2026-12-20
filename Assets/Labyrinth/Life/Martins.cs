using System;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    public sealed partial class Village
    {
        const int Hop = 8, Kernel = 7 * Hz, MaxHunger = 8 * Kernel;
        const float Feather = 0.14f, Peck = 0.42f, Cruise = 3.65f;
        struct SpillSite
        {
            public Point At;
            public int Kernels;
        }
        sealed class Habit
        {
            public ulong Random;
            public int Wait, Flight, Hunger, Alarm, Searches;
            public float Height;
            public Point Aim, FledFrom;
            public int Draw(int choices)
            {
                Random = Rules.Stream(Random, 91);
                return (int)(Random % (ulong)choices);
            }
        }

        readonly SpillSite[] spills = new SpillSite[16];
        readonly bool[] birdAlarm = new bool[Martins];

        public long LooseKernels
        {
            get
            {
                long total = 0;
                foreach (var s in spills) total += s.Kernels;
                return total;
            }
        }

        // One gram represents 25 kernels. No bird hears about a spill remotely.
        public bool Spill(Point at, int grams)
        {
            if (grams <= 0 || grams > ushort.MaxValue || !at.Finite || !ground.Dry(at, 0)) return false;
            int slot = 0;
            for (int i = 0; i < spills.Length; i++)
            {
                ref SpillSite s = ref spills[i];
                if (s.Kernels > 0 && s.At.Distance(at) < Peck * 0.5f)
                {
                    s.Kernels = (int)Math.Min(int.MaxValue, (long)s.Kernels + grams * 25);
                    return true;
                }
                if (s.Kernels < spills[slot].Kernels) slot = i;
            }
            spills[slot] = new SpillSite { At = at, Kernels = grams * 25 };
            return true;
        }

        void Perch()
        {
            bool surveyed = SurveyMartins();
            Point yard = sites[(int)Errand.Market];
            for (int i = 0; i < birds.Length; i++)
            {
                ulong random = Rules.Stream(island.Seed, (ulong)i + 831);
                Habit h = habits[i] = new Habit
                {
                    Random = random, Hunger = (int)(Rules.Stream(random, 92) % MaxHunger),
                    Searches = 4 + (int)(Rules.Stream(random, 93) % 12)
                };
                if (i >= martinCount) continue;
                if (surveyed) yard = martinHomes[i];
                h.Wait = Hop + h.Draw(48);
                float yaw = h.Draw(628) * 0.01f;
                bool clear = false;
                for (int j = 0; j < 144; j++)
                {
                    Point p = yard + Point.Forward((i + j * 7) * 2.4f) * (1.05f + j * 0.07f);
                    if (!ground.Dry(p, surveyed ? WingRadius : Feather)) continue;
                    if (surveyed && MartinBlocked(p, p, ground.Height(p), true)) continue;
                    clear = true;
                    for (int k = 0; k < i; k++)
                        if (birds[k].Position.Distance(p) < 0.39f) clear = false;
                    if (!clear) continue;
                    if (surveyed) martinHomes[i] = p;
                    birds[i] = new Bird { Id = i, Position = p, Y = ground.Height(p), Yaw = yaw };
                    h.Aim = p + Point.Forward(yaw);
                    break;
                }
                // A lost roost reduces the supported group. It cannot
                // invalidate a playable survey or substitute a market bird.
                if (!clear && surveyed) martinCount = i;
                else if (!clear) throw new ArgumentException("No dry market roost near the measured frontage");
            }
        }

        Point Disturbance(Point at, float y)
        {
            float risk = 0;
            Point away = default;
            for (int i = 0; i < visitors.Length + people.Length; i++)
            {
                bool sailor = i < visitors.Length;
                int id = i - visitors.Length;
                if (sailor && !visitors[i].Active) continue;
                bool loud = sailor && (calls[i] || visitors[i].Voice >= 65);
                float surface = sailor ? visitors[i].Y : people[id].Y;
                float head = martinHomes == null ? 1.6f : sailor ? 2.22f : people[id].Identity.Height + .46f;
                if (!loud && y - surface > head) continue;
                bool moving = sailor ? visitors[i].Moving : people[id].Moving;
                Point source = sailor ? visitors[i].Position : people[id].Position;
                Point d = at - source;
                if (d.Squared > (loud ? 49 : martinHomes == null ? 4 : 9)) continue;
                float radius = loud ? 7 : moving ? sailor ? 1.32f :
                    Rules.Clamp(1.32f + people[id].Pressure * 0.1f - 0.15f * Weather.Rain, 1, 1.65f) : 0.48f;
                if (martinHomes != null && !loud) radius = MathF.Max(radius, moving ? 2.2f : 1.16f);
                float strength = 1 - d.Length / radius;
                if (strength <= risk || !ground.Visible(at, y + 0.45f, source, surface + 0.5f)) continue;
                risk = strength;
                away = d.Squared < 0.00001f ? new Point(0, 1) : d.Unit;
            }
            return away;
        }

        bool FindGrain(ref Bird b, Habit h)
        {
            bool hungry = h.Hunger >= (b.Feeding ? Kernel : 3 * Kernel);
            b.Feeding = false;
            if (!hungry) return false;
            float sight = 3 + 4 * h.Hunger / (float)MaxHunger;
            int best = -1;
            float cost = float.PositiveInfinity;
            for (int i = 0; i < spills.Length; i++)
            {
                ref SpillSite p = ref spills[i];
                if (p.Kernels == 0 || (h.Alarm > 0 && h.FledFrom.Distance(p.At) < 2)) continue;
                float distance = p.At.Distance(b.Position);
                if (distance > sight + 2) continue;
                int crowd = 0;
                foreach (var other in priorBirds.AsSpan(0, martinCount))
                    if (other.Id != b.Id && other.Feeding && other.Position.Distance(p.At) < Peck &&
                        ground.Visible(b.Position, b.Y + 0.15f, other.Position, other.Y + 0.15f)) crowd++;
                float weight = distance + crowd * 0.9f - Math.Min(25, p.Kernels) / 25f;
                if (weight >= cost || (distance > sight && crowd == 0)) continue;
                float level = ground.Height(p.At);
                if (!ground.Visible(b.Position, b.Y + 0.15f, p.At, level + 0.03f) ||
                    Disturbance(p.At, level).Squared > 0) continue;
                best = i;
                cost = weight;
            }
            if (best < 0) return false;
            ref SpillSite patch = ref spills[best];
            h.Aim = patch.At;
            float rise = ground.Height(h.Aim) - b.Y;
            if (MathF.Abs(rise) < 0.17f && (h.Aim - b.Position).Squared + rise * rise <= Peck * Peck)
            {
                patch.Kernels--;
                h.Hunger -= Kernel;
                b.Feeding = true;
                b.KernelsEaten++;
                Sound(Source.Bird, b.Id, LifeCue.Peck, b.Position, b.Y, 0.12f, 1);
            }
            return true;
        }

        void Launch(ref Bird b, Habit h)
        {
            h.Flight = (int)Rules.Clamp((h.Aim.Distance(b.Position) - 2) / (Cruise * Dt), 10, 55);
            h.Height = 1.65f + 0.01f * h.Draw(112);
            h.Searches = 8 + h.Draw(12);
            b.Feeding = false;
            b.Airborne = true;
            b.Climb = 3.25f;
            Sound(Source.Bird, b.Id, LifeCue.TakeOff, b.Position, b.Y, 0.50f);
        }

        void Forage()
        {
            Point home = sites[(int)Errand.Market];
            Array.Copy(birds, priorBirds, martinCount);
            for (int i = 0; i < martinCount; i++) birdAlarm[i] = habits[i].Alarm > 0;
            for (int i = 0; i < martinCount; i++)
            {
                if (martinHomes != null) home = martinHomes[i];
                ref Bird b = ref birds[i];
                Habit h = habits[i];
                b.Singing = false;
                h.Hunger = Math.Min(MaxHunger, h.Hunger + (b.Airborne ? 2 : 1));
                h.Alarm = Math.Max(0, h.Alarm - 1);
                float clearance = b.Y - ground.AirFloor(b.Position);
                Point danger = Disturbance(b.Position, b.Y);
                Point separation = default, together = default;
                int peers = 0;
                bool busy = false;
                foreach (var other in priorBirds.AsSpan(0, martinCount))
                {
                    if (other.Id == i || MathF.Abs(other.Y - b.Y) > 1.35f) continue;
                    Point d = other.Position - b.Position;
                    float distance = d.Length;
                    if (distance > 4.8f) continue;
                    if (distance < 0.22f && MathF.Abs(other.Y - b.Y) < 0.45f) busy = true;
                    float spacing = b.Airborne ? 0.86f : 0.5f;
                    if (distance < spacing) separation -= d.Unit * (1 - distance / spacing);
                    if (!b.Airborne && h.Wait > 0 && !birdAlarm[other.Id]) continue;
                    if (!ground.Visible(b.Position, b.Y + 0.32f, other.Position, other.Y + 0.32f)) continue;
                    if (birdAlarm[other.Id] && other.Climb > 2 && distance < 0.96f &&
                        !b.Airborne && danger.Squared == 0) danger = -d.Unit;
                    if (other.Airborne != b.Airborne) continue;
                    together += d * 0.26f + other.Velocity * 0.24f;
                    peers++;
                }
                together *= 1f / Math.Max(1, peers);
                if (danger.Squared > 0)
                {
                    if (!b.Airborne || h.Alarm == 0)
                    {
                        h.FledFrom = b.Position;
                        Point across = home - b.Position;
                        across -= danger * across.Dot(danger);
                        h.Aim = b.Position + (danger + across * 0.19f).Unit * 4.5f;
                        if (!b.Airborne) Launch(ref b, h);
                    }
                    h.Alarm = 5 * Hz;
                    h.Flight = Math.Max(h.Flight, 18);
                }
                else if (b.Airborne && h.Flight == 0 && !ground.Dry(b.Position, Feather))
                {
                    h.Aim = home;
                    h.Flight = Hz / 2;
                }
                else if (b.Airborne && h.Flight == 0 && clearance < 0.35f && busy)
                {
                    h.Aim = b.Position + (Point.Forward(b.Yaw) + separation).Unit * 2.5f;
                    h.Flight = Hz / 3;
                }
                else if (!b.Airborne && h.Wait == 0)
                {
                    bool food = FindGrain(ref b, h);
                    if (!food)
                    {
                        float yaw = b.Yaw + (h.Draw(201) - 100) * 0.012f;
                        Point course = Point.Forward(yaw) + together + (home - b.Position) * 0.19f;
                        h.Aim = b.Position + course.Unit * 4;
                    }
                    if ((food && h.Aim.Distance(b.Position) > 2.3f) || (!food && h.Hunger >= 3 * Kernel && --h.Searches == 0))
                        Launch(ref b, h);
                    else
                    {
                        h.Wait = b.Feeding ? Hop + 8 + h.Draw(18) : Hop + 11 + h.Draw(43);
                        b.Singing = !b.Feeding && Clock < Rules.Dusk && Rules.Stream(h.Random, 94) % 5 == 0;
                        if (b.Singing) Sound(Source.Bird, i, LifeCue.Sing, b.Position, b.Y, 0.42f);
                    }
                }
                Point steer = (h.Aim - b.Position).Unit + separation * 2.6f;
                if (b.Airborne)
                {
                    steer += danger.Squared > 0 ? danger * 3.1f : together * 0.45f;
                    h.Flight = Math.Max(0, h.Flight - 1);
                    float speed = h.Flight > 0 ? Cruise : MathF.Min(Rules.Clamp(clearance * 2, 0.45f, 3),
                                                                   3 * b.Position.Distance(h.Aim));
                    Point desired = steer.Unit * speed + Weather.WindAt(b.Position) * 0.028f;
                    Fly(ref b, b.Velocity + (desired - b.Velocity) * (7.5f * Dt));
                    float floor = ground.AirFloor(b.Position);
                    float climb = Rules.Clamp((floor + (h.Flight > 0 ? h.Height : 0) - b.Y) * 4, -2.65f, 3.6f);
                    b.Climb += (climb - b.Climb) * (11 * Dt);
                    b.Y = MathF.Max(floor, b.Y + b.Climb * Dt);
                    b.Phase = Wrap(b.Phase + 6.8f * Dt);
                    if (h.Flight == 0 && b.Y < floor + 0.045f && !busy && ground.Dry(b.Position, Feather))
                    {
                        b.Airborne = false;
                        b.Y = floor;
                        b.Velocity = default;
                        b.Climb = 0;
                        h.Wait = Hop + 12 + h.Draw(35);
                        Sound(Source.Bird, i, LifeCue.Land, b.Position, b.Y, 0.24f);
                    }
                }
                else
                {
                    if (h.Wait <= Hop && !b.Feeding)
                    {
                        if (h.Wait == Hop) b.Yaw = steer.Yaw;
                        Fly(ref b, Point.Forward(b.Yaw) * 1.18f);
                    }
                    else b.Velocity = default;
                    h.Wait--;
                    float u = b.Feeding ? 0 : Math.Min(h.Wait, Hop) / (float)Hop;
                    float level = ground.Height(b.Position) + 0.36f * u * (1 - u);
                    b.Phase = Wrap(1 - u);
                    b.Climb = (level - b.Y) * Hz;
                    b.Y = level;
                }
            }
        }

        void Fly(ref Bird b, Point velocity)
        {
            Point to = b.Position + velocity * Dt;
            if (b.Airborne && MartinPath(b.Position, b.Position + velocity * 0.29f, b.Y, true))
            {
                Point side = velocity.Right;
                if (MartinPath(b.Position, b.Position + side * 0.12f, b.Y, true)) side = -side;
                velocity = (velocity + side * 1.42f).Unit * velocity.Length;
                to = b.Position + velocity * Dt;
            }
            b.Velocity = default;
            if (ground.Blocked(b.Position, to, martinHomes != null && b.Airborne ? WingRadius : Feather) ||
                (martinHomes != null && MartinBlocked(b.Position, to, b.Y, b.Airborne)) ||
                (b.Airborne ? ground.AirFloor(to) > b.Y + 3.6f * Dt :
                 !ground.Dry(to, Feather) || MathF.Abs(ground.Height(to) - ground.Height(b.Position)) > 0.055f))
                return;
            foreach (var peer in priorBirds.AsSpan(0, martinCount))
            {
                if (peer.Id == b.Id || MathF.Abs(b.Y - peer.Y) >= 0.45f) continue;
                float gap = to.Distance(peer.Position);
                if (gap < 0.22f && gap < b.Position.Distance(peer.Position)) return;
            }
            b.Position = to;
            b.Velocity = velocity;
            if (velocity.Squared > 0.0001f) b.Yaw = velocity.Yaw;
        }
    }
}
