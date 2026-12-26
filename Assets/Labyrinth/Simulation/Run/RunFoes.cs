using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        const int HunterIndex = 0, WardenIndex = 1;
        readonly int[] trailBack = new int[512], trailQueue = new int[512];

        void Enter(ref Foe f, FoeState state, int ticks)
        {
            f.State = state;
            f.Timer = (short)ticks;
            f.Hits = 0;
        }

        // Dawn, and the first landing. What the crew cleared yesterday has
        // been refilled, and by something a little stronger.
        void Rouse()
        {
            int count = 0;
            for (int i = 0; i < Rules.Crew; i++) if (crew[i].Occupied) count++;
            float strength = RunRules.FoeHealth(run.Threat, Math.Max(1, count));
            Foe Fresh(FoeKind kind, Point at, int home, bool woken, float yaw = float.NaN) => new Foe
            {
                Kind = kind, At = at, Anchor = at, Y = Floor(at), Home = (short)home, Target = -1, Woken = woken,
                Yaw = float.IsNaN(yaw) ? Rules.Unit(Island.Seed, (ulong)(home + 77) + (ulong)kind) * 6.28f : yaw,
                Health = (short)MathF.Ceiling(Foes.Card(kind).Health * (kind is FoeKind.Hunter ? 1 : Foes.Boss(kind) && home != plan.Maze.Heart ? strength * FoeRules.Lesser : strength))
            };
            if (run.FoeCount == 0)
            {
                run.Foes[HunterIndex] = Fresh(FoeKind.Hunter, Island.Works.Den, plan.Maze.Find(Island.Works.Den), false);
                run.Foes[WardenIndex] = Fresh(plan.Boss, plan.Arena, plan.Maze.Heart, false);
                run.FoeCount = 2;
                // A crowded visit can exceed the old eight-slot margin.
                // Keep the camp, all five companion places and the original
                // order of the job guards even on those islands.
                int limit = plan.Edition < 3 ? RunState.MostFoes - 8 :
                    RunState.MostFoes - Mates.Party - (plan.Supply == null ? 0 : 1);
                foreach (var lair in plan.Lairs)
                {
                    if (lair.Woken || run.FoeCount >= limit) continue;
                    var f = Fresh(lair.Kind, lair.At, lair.Bay, false, lair.Yaw);
                    if (plan.Edition < 3 && lair.Threat > run.Threat) f.State = FoeState.Dead;
                    run.Foes[run.FoeCount] = f;
                    Nest(run.FoeCount++);
                }
                // Only at the start of an expedition. Existing checkpoints
                // keep every index and never acquire an unseen traveller.
                if (plan.Supply is Scavenger supplies && run.FoeCount < RunState.MostFoes - Mates.Party)
                {
                    Point at = supplies.Turns[0].At;
                    int k = run.FoeCount++;
                    run.Foes[k] = Fresh(FoeKind.Rival, at, Scavenger.Camp, false, (supplies.Turns[1].At - at).Yaw);
                    run.Minds[k].Step = 1;
                }
                foreach (var den in plan.Dens)
                {
                    run.Foes[run.FoeCount] = Fresh(den.Kind, den.At, den.Bay, false, den.Yaw);
                    Nest(run.FoeCount++);
                }
                return;
            }
            // A new day does not refill an occupied expedition.
            if (plan.Edition >= 3) return;
            int n = 2;
            foreach (var lair in plan.Lairs)
            {
                if (lair.Woken) continue;
                if (n >= run.FoeCount) break;
                ref Foe f = ref run.Foes[n++];
                if (f.Alive || lair.Threat > run.Threat || Foes.Boss(lair.Kind) || Watched(lair.At, 24)) continue;
                f = Fresh(lair.Kind, lair.At, lair.Bay, false, lair.Yaw);
                run.Minds[n - 1] = default;
                Nest(n - 1);
            }
        }

        // The mechanism wakes. Occupants of the present island are
        // already here. The noise and sight of the carrier can reach
        // them through the very same openings as on the walk in.
        void Wake()
        {
            run.Awake = true;
            run.AwakeTicks = 1;
            Notify(VoyageEventKind.Woke, plan.Arena, target: (int)plan.Curse);
            if (plan.Edition >= 3)
            {
                if (run.Knows(Mark.DaskPaid)) LadderDown();
                return;
            }
            float strength = RunRules.FoeHealth(run.Threat, 1);
            int party = 0, due = 0, risen = 0;
            for (int i = 0; i < Rules.Crew; i++) if (Quarry(i)) party++;
            foreach (var lair in plan.Lairs)
            {
                if (!lair.Woken || Watched(lair.At, 13)) continue;
                // As many as there are hands to meet them. Most lie across the
                // way out, where they can be seen and gone round. Only some
                // come for the treasure by themselves.
                bool seeks = true;
                if (plan.Edition > 1)
                {
                    if (!RunRules.Rises(due++, party)) continue;
                    seeks = risen++ % RunRules.Seekers(party) == 1;
                }
                int slot = Vacant();
                if (slot < 0) break;
                run.Foes[slot] = new Foe
                {
                    Kind = lair.Kind, At = lair.At, Anchor = lair.At, Y = Floor(lair.At), Home = lair.Bay, Target = -1,
                    Woken = seeks, State = seeks ? FoeState.Prowl : FoeState.Rest, Health = (short)MathF.Ceiling(Foes.Card(lair.Kind).Health * strength)
                };
                Chain(slot);
            }
            if (plan.Edition > 1) WakeFolk();
            ref Foe cat = ref run.Foes[HunterIndex];
            cat.Health = (short)(Foes.Card(FoeKind.Hunter).Health + 3 * Scars);
            if (plan.Edition < 2) { Enter(ref cat, FoeState.Notice, 90); return; }
            // The bell frightens it as well. It goes to its den first, and is
            // heard coming back.
            cat.Target = -1;
            Enter(ref cat, FoeState.Flee, RunRules.HunterStart);
            Tell(VoyageEventKind.Growl, cat.At, cat.Y + 1, target: HunterIndex, value: 95);
        }

        int Vacant()
        {
            if (run.FoeCount < RunState.MostFoes) return run.FoeCount++;
            for (int i = 2; i < run.FoeCount; i++)
                if (!run.Foes[i].Alive && !(Scavenger.Is(run.Foes[i]) && run.Minds[i].Laden)) { run.Minds[i] = default; return i; }
            return -1;
        }

        bool Watched(Point at, float range)
        {
            for (int i = 0; i < Rules.Crew; i++)
                if (crew[i].Active && crew[i].Position.Distance(at) < range) return true;
            return false;
        }

        // Three rats, and the wall behind him turns out to be a friend.
        void Betray(in Spot host)
        {
            int spawned = 0;
            Point face = host.Facing;
            for (int i = 0; i < 3; i++)
            {
                int slot = Vacant();
                if (slot < 0) return;
                var kind = i == 0 ? FoeKind.Acolyte : FoeKind.Rat;
                Point at = i == 0 ? host.At : host.At + face.Right * (i == 1 ? 1.4f : -1.4f);
                run.Foes[slot] = new Foe
                {
                    Kind = kind, At = at, Anchor = at, Y = Floor(at), Home = (short)plan.Maze.Find(at), Target = -1,
                    Health = Foes.Card(kind).Health, State = FoeState.Notice, Timer = (short)(24 + 8 * spawned++)
                };
            }
            Tell(VoyageEventKind.Growl, host.At, host.Y + 1.5f, value: 70);
        }

        bool FindPorter(out int index)
        {
            for (index = 0; index < run.FoeCount; index++)
                if (run.Foes[index].Kind == FoeKind.Porter && run.Foes[index].Alive &&
                    (plan.Edition < 2 || run.Mated(index) is var m && m >= 0 && run.Party[m].Kind == MateKind.Bram)) return true;
            index = -1;
            return false;
        }

        void HirePorter(in Spot at, int seat)
        {
            int slot = Vacant();
            if (slot < 0) return;
            Point p = at.At + at.Facing.Right * 1.6f;
            run.Foes[slot] = new Foe
            {
                Kind = FoeKind.Porter, At = p, Anchor = p, Y = Floor(p), Home = -1, Target = (sbyte)seat,
                Health = Foes.Card(FoeKind.Porter).Health, State = FoeState.Chase
            };
        }

        void StepFoes()
        {
            Hear();
            StepHut();
            StepCarts();
            for (int i = 1; i < run.FoeCount; i++)
            {
                ref Foe f = ref run.Foes[i];
                if (Scavenger.Is(f) && plan.Supply != null)
                {
                    Provision(ref f, ref run.Minds[i], i);
                    continue;
                }
                if (!f.Alive) { if (f.Timer < 300) f.Timer++; continue; }
                if (f.Timer > 0) f.Timer--;
                if (f.Kind == FoeKind.Porter) { if (plan.Edition < 2) Follow(ref f); else Attend(ref f, i); continue; }
                if ((plan.Edition >= 3 || !f.Woken) && !Watched(f.At, RunRules.NearFoes) &&
                    !(plan.Edition >= 3 && f.Home == Walker))
                {
                    if (plan.Edition >= 3) ReturnToDen(ref f, i);
                    else if (f.State != Home(f.Kind)) { f.At = f.Anchor; f.Target = -1; Nest(i); }
                    // A boss mends however far away they went to rest.
                    if (plan.Edition > 1 && Foes.Boss(f.Kind) && run.Ticks % 45 == 0 && f.Health < Whole(f, i)) f.Health++;
                    continue;
                }
                switch (f.Kind)
                {
                    case FoeKind.Warden: Guard(ref f); break;
                    case FoeKind.Rootmother: case FoeKind.Weaver: case FoeKind.PaleMother: case FoeKind.Carillon: case FoeKind.BlindKing:
                        Rule(ref f, i);
                        break;
                    case FoeKind.Moth: Flutter(ref f, i); break;
                    case FoeKind.Pilferer: Pilfer(ref f, i); break;
                    case FoeKind.Tethered: Haul(ref f, i); break;
                    case FoeKind.Listener: Listen(ref f, i); break;
                    case FoeKind.Lurker: Lurk(ref f, i); break;
                    case FoeKind.Crawler: Crawl(ref f, i); break;
                    case FoeKind.Crier: Wail(ref f, i); break;
                    case FoeKind.Doorward: Ward(ref f, i); break;
                    case FoeKind.FeverSac: Swell(ref f, i); break;
                    case FoeKind.FalseCoffer: Gape(ref f, i); break;
                    default: Stalk(ref f, i); break;
                }
            }
            StepMissiles();
            StepSpikes();
            StepPerils();
        }

        // Losing the trail does not bring the den any closer. Use the
        // same passages and body contacts as a hunt, even out of sight.
        void ReturnToDen(ref Foe f, int index)
        {
            int mate = run.Minds[index].Mate;
            if (f.State is FoeState.Recover or FoeState.Stunned && f.Timer > 0) return;
            if (f.Kind == FoeKind.Pilferer && f.State == FoeState.Flee)
            {
                Pilfer(ref f, index);
                return;
            }
            if (f.Kind == FoeKind.Tethered && (f.State == FoeState.Fallen ||
                mate > 0 && run.Foes[mate].State == FoeState.Fallen))
            {
                // Leaving a court cannot lift the fallen or break a rescue.
                if (f.State is not (FoeState.Fallen or FoeState.Raise)) Enter(ref f, FoeState.Prowl, 0);
                Haul(ref f, index);
                return;
            }
            if (f.State == Home(f.Kind)) return;
            f.Target = -1;
            if (Foes.Boss(f.Kind))
            {
                BackToSeat(ref f, index);
                return;
            }
            var card = Foes.Card(f.Kind);
            if (f.Kind == FoeKind.Crawler)
            {
                // Finish a fall or make for the actual ledge before climbing.
                if (f.State is not (FoeState.Leap or FoeState.Flee))
                    Enter(ref f, FoeState.Flee, 200);
                Crawl(ref f, index);
                return;
            }
            if (card.Pace <= 0 || f.At.Distance(f.Anchor) <= 2 * card.Radius)
            {
                Enter(ref f, Home(f.Kind), 0);
                return;
            }
            // A blocked approach is worth trying again when the way opens.
            if (f.State == FoeState.Prowl && f.Timer > 0) return;
            Enter(ref f, FoeState.Prowl, 0);
            if (!Pace(ref f, f.Home < 0 ? f.Anchor : Waypoint(f.At, f.Anchor), card.Pace * .5f, mate: mate))
                f.Timer = Rules.Hz;
        }

        // A colony in the open defends the stores around its nest. A
        // summoned rat and the ones hunting in the courts have no such
        // refuge. The anchor is the actual starting place, in the save.
        bool Nesting(in Foe f) => plan.Edition > 1 && f.Kind == FoeKind.Rat && f.Home == -1 && !f.Woken;

        static bool NearNest(in Foe f, Point at)
        {
            // Let a rat already committed to a chase follow one more
            // striking distance before giving up the pursuit.
            float reach = Foes.Card(f.Kind).Reach;
            return at.Distance(f.Anchor) <= reach * (f.State == FoeState.Chase ? 4 : 3);
        }

        bool Sees(in Foe f, int seat, float range, bool witness = false)
        {
            Sailor p = crew[seat];
            if (!Quarry(seat) || Harbor.OnBoat(p.Position, Phase) || Harbor.OnShip(p.Position)) return false;
            Point d = p.Position - f.At;
            float gap = d.Length;
            bool nesting = Nesting(f);
            if (nesting && !NearNest(f, p.Position)) return false;
            Vital v = Of(seat);
            if (plan.Edition > 1 && (range = Veil(f, seat, range, witness)) <= 0) return false;
            if (v.Lit && Clock >= Rules.Dusk) range *= 1.3f;
            if (HeldBy(seat) && plan.Curse == Curse.Burning) range *= 2;
            // The Hunter hears the singing relic through the route between
            // the courts. A sound alone never gives it a clear strike.
            if (plan.Edition < 3 && !nesting && (plan.Edition < 2 || f.Kind != FoeKind.Hunter) &&
                HeldBy(seat) && plan.Curse == Curse.Singing && gap < 42) return true;
            if (p.Moving && crew.Intent(seat).Walk.Length <= 1 && gap > 3) range *= .85f;
            if (gap > 3.5f && d.Dot(Point.Forward(f.Yaw)) < -.1f * gap) range *= .45f;
            range = MathF.Min(range, 60);
            return gap < range && MathF.Abs(p.Y - f.Y) < 7 && (plan.Edition < 3 || !Walled(f.At, p.Position)) &&
                contacts.Clear(f.At, f.Y + MathF.Min(1.5f, Foes.Card(f.Kind).Height * .85f), p.Position, p.Y + 1.35f);
        }

        // A lookout has to get back to the shelter they are guarding.
        // They will leave it about as far as they could still make it
        // out on a clear day. Once committed they get one more reach.
        // A direct attack can still be met on the way back.
        bool Defends(in Foe f, Point source)
        {
            if (plan.Edition < 3 || f.Home != Hiding) return true;
            var card = Foes.Card(f.Kind);
            float sight = card.Sight;
            if (f.State == FoeState.Chase) sight += card.Reach;
            return source.Distance(f.Anchor) <= sight || source.Distance(f.At) <= card.Reach;
        }

        int Notice(in Foe f, float range)
        {
            int best = -1;
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                float gap = crew[seat].Position.Distance(f.At);
                if (gap >= range * 2.7f && gap > 42 || best >= 0 && gap >= crew[best].Position.Distance(f.At) ||
                    !Sees(f, seat, range) || !Defends(f, crew[seat].Position)) continue;
                best = seat;
            }
            return best;
        }

        // One footfall, call or scrape can pass between two turns of
        // the head. Keep the place it came from, not a live bearing.
        int Overheard(in Foe f)
        {
            if (Peaceful(f) || Kin(f)) return -1;
            float loudest = 0;
            int heard = -1;
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                if (din[seat] <= loudest) continue;
                float left = Carries(f.At, f.Y, seat, 1);
                if (left <= loudest || !Defends(f, crew[seat].Position)) continue;
                loudest = left;
                heard = seat;
            }
            return heard;
        }

        Point LastKnown(in Foe f, int index)
        {
            var position = crew[f.Target].Position;
            if (plan.Edition < 3) return position;
            if (Sees(f, f.Target, Foes.Card(f.Kind).Sight) || Carries(f.At, f.Y, f.Target, 1) > 0)
                run.Minds[index].Aim = position;
            return run.Minds[index].Aim;
        }

        // Eyes on it, near enough to matter and with light enough to see.
        bool Pinned(in Foe f)
        {
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                Sailor p = crew[seat];
                Point d = f.At - p.Position;
                float gap = d.Length;
                if (!p.Active || gap > 24 || d.Dot(Point.Forward(p.Yaw)) < .62f * gap ||
                    Clock >= Rules.Night && !Of(seat).Lit && gap > 7) continue;
                if (contacts.Clear(p.Position, p.Y + 1.6f, f.At, f.Y + 1.5f)) return true;
            }
            return false;
        }

        static void Face(ref Foe f, Point to, float rate)
        {
            Point d = to - f.At;
            if (d.Squared < .0004f) return;
            float turn = rate * Rules.Seconds;
            f.Yaw = Angle(f.Yaw + Rules.Clamp(Angle(d.Yaw - f.Yaw), -turn, turn));
        }

        // A short step, sliding round whatever is in the way.
        bool Pace(ref Foe f, Point goal, float speed, bool lunging = false, int mate = 0)
        {
            Point d = goal - f.At;
            if (d.Squared < .01f) return true;
            Point led = lunging ? goal : Lead(f.At, goal);
            d = led - f.At;
            var card = Foes.Card(f.Kind);
            float heading = d.Yaw, step = MathF.Min(speed * Ford(f.At, card.Height) * Rules.Seconds, d.Length);
            // There is room as far as that, if it draws its shoulders in.
            if (!led.Equals(goal) && Tread(ref f, card, Point.Forward(heading), step, .35f, false, mate)) return true;
            foreach (float turn in lunging ? Straight : Turns)
                if (Tread(ref f, card, Point.Forward(heading + turn), step, card.Radius + .15f, lunging, mate)) return true;
            // A leap can end where its shoulders have no room to turn. It
            // backs out towards the middle of the court, narrow as a body.
            int bay = lunging || plan.Edition < 2 ? -1 : plan.Maze.Find(f.At);
            Point middle = bay < 0 ? default : plan.Maze.Bays[bay].At - f.At;
            if (bay < 0) return false;
            foreach (float turn in Turns)
                if (middle.Squared > 1 && Tread(ref f, card, Point.Forward(middle.Yaw + turn), step, .35f, false, mate)) return true;
            return Shift(ref f, card, step, mate);
        }

        // One that swoops down on the chest, or rises out of the slime beside
        // it, touches it already, and then every way counts as shut. It
        // steps off to the nearest place with room for it.
        bool Shift(ref Foe f, in FoeCard card, float step, int mate)
        {
            float knee = MathF.Min(.7f, card.Height * .6f), girth = MathF.Min(card.Radius * .6f, .3f);
            Point hair = new Point(.01f, 0);
            if (contacts.Clear(f.At, f.Y + knee, f.At + hair, f.Y + knee, girth)) return false;
            for (int i = 0; i < 32; i++)
            {
                Point way = Point.Forward(i * MathF.PI / 4), to = f.At + way * ((i / 8 + 1) * .4f);
                float y = Floor(to);
                if (MathF.Abs(y - f.Y) > .7f || !contacts.Clear(to, y + knee, to + hair, y + knee, girth) ||
                    i >= 16 && !contacts.Clear(f.At, f.Y + 1.5f, to, y + 1.5f)) continue; // no wall is thin enough to be crossed in less
                if (BlockedByCompanion(f, f.At + way * step, mate, card.Radius)) continue;
                f.At += way * step;
                f.Y = Floor(f.At);
                Face(ref f, to, 9);
                return true;
            }
            return false;
        }

        bool Tread(ref Foe f, in FoeCard card, Point way, float step, float shoulders, bool lunging, int mate)
        {
            float knee = f.Y + MathF.Min(.7f, card.Height * .6f);
            Point probe = f.At + way * (step + shoulders), at = f.At + way * step;
            float y = Floor(at);
            if (BlockedByCompanion(f, at, mate, card.Radius)) return false;
            if (f.Kind == FoeKind.Porter && plan.Edition > 1 && CrowdsCrew(f, at, y, card.Radius)) return false;
            var bed = Island.Sample(at);
            // Deep water stops them. A bridge over it does not.
            if (MathF.Abs(y - f.Y) > .45f || bed.Depth > .7f && y < bed.Y + .4f || Walled(f.At, probe) || Barring(f.At, probe) || Boxed(f.At, probe) || Boulder(f.At, at, f.Y, card.Radius) ||
                f.Kind == FoeKind.Hound && Freezing && y == Ice(at) && f.Y != Ice(f.At) || // wolves know better
                f.Kind != FoeKind.Porter && !Scavenger.Is(f) && Sheltered(at) && !Sheltered(f.At) ||
                !contacts.Clear(f.At, knee, probe, Floor(probe) + knee - f.Y, MathF.Min(card.Radius * .6f, .3f))) return false;
            f.At = at;
            f.Y = y;
            if (!lunging) Face(ref f, f.At + way, 9);
            return true;
        }
        static readonly float[] Straight = { 0 };

        // The next place to walk towards. Inside, the bays give the way.
        // Outside, the road does.
        Point Waypoint(Point from, Point goal)
        {
            var maze = plan.Maze;
            int a = maze.Find(from), b = maze.Find(goal);
            Portal door = Island.Works.Entrance;
            if (a < 0 && b < 0) return Road(from, goal);
            if (a < 0) return from.Distance(door.Center) < 14 ? Threshold(from, door, true) : Road(from, door.Center);
            if (b < 0)
            {
                if (a == maze.Entry) return Threshold(from, door, false);
                b = maze.Entry;
            }
            if (a == b) return goal;
            int next = NextBay(a, b);
            if (next < 0) return goal;
            Point here = maze.Bays[a].At, there = maze.Bays[next].At, edge = (here + there) * .5f, axis = (there - here).Unit;
            // Keep to the middle of an opening until through it.
            float off = MathF.Abs((from - edge).Dot(axis.Right)), before = (edge - from).Dot(axis);
            return off > 2.5f && before > .5f ? edge - axis * 1.5f : there;
        }

        static Point Threshold(Point from, Portal door, bool inward)
        {
            float side = (from - door.Center).Dot(door.Outward);
            float target = side > 0 ? (inward ? -5 : 9) : (inward ? 5 : -9);
            return door.Center + door.Outward * target;
        }

        Point Road(Point from, Point goal)
        {
            if (from.Distance(goal) < 16) return goal;
            var road = Island.Road;
            int a = 0, b = 0;
            for (int i = 1; i < road.Count; i++)
            {
                if (road[i].Distance(from) < road[a].Distance(from)) a = i;
                if (road[i].Distance(goal) < road[b].Distance(goal)) b = i;
            }
            if (a == b) return goal;
            return road[a].Distance(from) > 4 ? road[a] : road[a + Math.Sign(b - a)];
        }

        int NextBay(int from, int to)
        {
            var maze = plan.Maze;
            int n = maze.Bays.Count, tail = 1;
            Array.Fill(trailBack, -1, 0, n);
            trailQueue[0] = to;
            trailBack[to] = to;
            for (int head = 0; head < tail; head++)
            {
                int i = trailQueue[head];
                for (int d = 0; d < 4; d++)
                {
                    if (!maze.Open(i, d)) continue;
                    int k = maze.Beside(i, d);
                    if (trailBack[k] >= 0 || Closed(i, d)) continue;
                    trailBack[k] = i;
                    if (k == from) return i;
                    trailQueue[tail++] = k;
                }
            }
            return -1;
        }

        // An opening nobody gets through just now, whatever it is that fills it.
        bool Closed(int bay, int way)
        {
            int next = plan.Maze.Beside(bay, way);
            return run.AwakeTicks >= 45 && plan.Fallen(bay, next) || run.Risen(bay, next) || Shut(bay, way);
        }

        bool Shut(int bay, int way)
        {
            int bar = plan.Bar(bay, plan.Maze.Beside(bay, way));
            if (bar >= 0 && run.Barred(bar)) return true;
            if ((plan.Maze.Bays[bay].Gates & 1 << way) == 0) return false;
            Point edge = plan.Maze.Bays[bay].At + Maze.Ways[way] * (Maze.Pitch * .5f);
            var w = Island.Works;
            var id = edge.Distance(w.Entrance.Center) < 1 ? DoorId.Entrance : edge.Distance(w.Lock.Center) < 1 ? DoorId.Lock :
                     edge.Distance(w.Shortcut.Center) < 1 ? DoorId.Shortcut : DoorId.Sluice;
            return this[id].Lift < 1.6f;
        }

        bool Colony(in Foe f) => f.Kind == FoeKind.Rat && plan.Edition >= 3;

        // The first nose at the gap keeps it. Feet, the body during a
        // lunge, and the line of a bite all pass the same live neighbours.
        // AcrossMate ignores a zero offset, including the mover itself.
        bool BlockedByCompanion(in Foe f, Point to, int mate, float radius)
        {
            if (mate > 0) return AcrossMate(f, to, mate, radius);
            if (plan.Edition < 3 || f.Kind is not (FoeKind.Rat or FoeKind.Hound)) return false;
            float near = radius + Foes.Card(f.Kind).Radius + f.At.Distance(to);
            for (int i = 1; i < run.FoeCount; i++)
            {
                ref readonly var other = ref run.Foes[i];
                if (other.Kind == f.Kind && other.Alive && (other.At - f.At).Squared <= near * near &&
                    AcrossMate(f, to, i, radius)) return true;
            }
            return false;
        }

        // A nearby animal can feel the flank ahead before planting its
        // front feet. Keep to its open side. The normal toe and body tests
        // still decide whether the next step fits, including at a wall.
        bool SlipPast(in Foe f, int index, Point prey, in FoeCard card, out Point goal)
        {
            goal = default;
            Point forward = (prey - f.At).Unit, across = forward.Right;
            float span = 2 * card.Radius;
            float nearest = MathF.Min(card.Reach + span, prey.Distance(f.At));
            int front = -1;
            for (int i = 1; i < run.FoeCount; i++)
            {
                ref readonly var other = ref run.Foes[i];
                if (i == index || other.Kind != f.Kind || !other.Alive) continue;
                Point d = other.At - f.At;
                float along = d.Dot(forward);
                if (along < 0 || along >= nearest || MathF.Abs(d.Dot(across)) >= span ||
                    MathF.Abs(other.Y - f.Y) > card.Height ||
                    !contacts.Clear(f.At, f.Y + card.Height * .5f, other.At, other.Y + card.Height * .5f)) continue;
                front = i;
                nearest = along;
            }
            if (front < 0) return false;
            Point shoulder = run.Foes[front].At;
            float side = (f.At - shoulder).Dot(across);
            float sign = side == 0 ? (index < front ? -1 : 1) : MathF.Sign(side);
            goal = shoulder + across * (sign * 1.35f * span);
            return true;
        }

        // Everything that hits with its body: it sees, closes, winds up,
        // strikes along the line it chose and is slow to recover.
        void Stalk(ref Foe f, int index, int mate = 0)
        {
            var card = Foes.Card(f.Kind);
            float pace = card.Pace * RunRules.FoePace(run.Threat);
            bool night = Clock >= Rules.Dusk || plan.Edition < 3 && run.Awake ||
                plan.Edition > 1 && (plan.Card.Cold || run.Since(Dawn.Hounds));
            bool nesting = Nesting(f);
            bool listens = plan.Edition >= 3 && !Colony(f);
            if (plan.Edition > 1 && (!nesting || NearNest(f, run.BirdAt)) && Stray(ref f, index, pace, mate)) return;
            if (f.Kind == FoeKind.Hound && !night && f.State == FoeState.Rest &&
                (plan.Edition < 3 || f.At.Distance(f.Anchor) < .75f) && !Watched(f.At, 4)) return;
            if (f.Kind == FoeKind.Sentinel && (f.State == FoeState.Chase || f.State == FoeState.Windup) && Pinned(f))
            {
                // Caught with an arm up, it has to begin again, tell and all.
                if (f.State == FoeState.Windup) Enter(ref f, FoeState.Chase, 180);
                return;
            }
            if (f.Target >= 0 && !Quarry(f.Target)) { f.Target = -1; if (f.State == FoeState.Chase) Enter(ref f, FoeState.Prowl, 0); }
            if ((nesting || Colony(f) && !f.Woken) && f.State is (FoeState.Notice or FoeState.Chase) &&
                (f.Target < 0 || !Sees(f, f.Target, card.Sight)))
            {
                f.Target = -1;
                Enter(ref f, FoeState.Prowl, 0);
            }
            switch (f.State)
            {
                case FoeState.Rest:
                case FoeState.Prowl:
                    // A price paid at the toll and the red thread hold
                    // until this person sees somebody carrying the prize.
                    if (plan.Edition >= 3 && (run.Ticks + index) % 5 == 0 && Grip == Grip.Player &&
                        (Kin(f) || Peaceful(f) && !run.Knows(Mark.Truce)) &&
                        Sees(f, Carrier, card.Sight, witness: true)) f.Woken = true;
                    int seat = (run.Ticks + index) % 5 == 0 ? Notice(f, card.Sight) : -1;
                    if (seat < 0 && listens) seat = Overheard(f);
                    if (seat >= 0)
                    {
                        f.Target = (sbyte)seat;
                        if (listens) run.Minds[index].Aim = crew[seat].Position;
                        Enter(ref f, FoeState.Notice, f.Kind == FoeKind.Rat ? 8 : 15);
                        Tell(VoyageEventKind.Growl, f.At, f.Y + (Colony(f) ? .04f : .8f), target: index, value: 45);
                        break;
                    }
                    if (plan.Edition < 3 && f.Woken && Quarry(out Point quarry)) Pace(ref f, Waypoint(f.At, quarry), pace * .72f, mate: mate);
                    else if (Beat(f, index, out Point post)) { f.State = FoeState.Prowl; Pace(ref f, Waypoint(f.At, post), pace * .45f, mate: mate); }
                    else if (plan.Edition >= 3 && f.Home == Walker) f.State = FoeState.Rest;
                    else if (f.At.Distance(f.Anchor) > (nesting ? card.Radius : 1.5f))
                        Pace(ref f, nesting ? f.Anchor : Waypoint(f.At, f.Anchor), pace * .5f, mate: mate);
                    else f.State = FoeState.Rest;
                    break;
                case FoeState.Notice:
                    if (f.Target >= 0) Face(ref f, listens ? LastKnown(f, index) : crew[f.Target].Position, 7);
                    if (f.Timer == 0) Enter(ref f, FoeState.Chase, 180);
                    break;
                case FoeState.Chase:
                    if (f.Target < 0 || f.Timer == 0) { f.Target = -1; Enter(ref f, FoeState.Prowl, 0); break; }
                    bool clear = Sees(f, f.Target, listens ? MathF.Max(12, card.Sight * 1.5f) : 60);
                    bool sensed = clear || listens && Carries(f.At, f.Y, f.Target, 1) > 0;
                    if (sensed)
                    {
                        f.Timer = 180;
                        if (listens) run.Minds[index].Aim = crew[f.Target].Position;
                    }
                    Point prey = listens ? run.Minds[index].Aim : crew[f.Target].Position;
                    float gap = prey.Distance(f.At);
                    if ((listens && !sensed && gap < 1) || !Defends(f, prey))
                    {
                        f.Target = -1;
                        Enter(ref f, FoeState.Prowl, 0);
                        break;
                    }
                    if (f.Kind == FoeKind.Acolyte) { Sling(ref f, index, prey, gap, clear, pace); break; }
                    if (Colony(f) && clear && SlipPast(f, index, prey, card, out var flank))
                    {
                        Pace(ref f, flank, pace);
                        break;
                    }
                    if (mate > 0 && clear && gap < card.Reach + 2 * card.Radius &&
                        AcrossMate(f, prey, mate, card.Radius))
                    {
                        // Close on the open shoulder of the same quarry.
                        // The first to get there keeps their line.
                        Point across = (prey - f.At).Unit.Right;
                        float side = (f.At - run.Foes[mate].At).Dot(across);
                        float sign = side == 0 ? (index < mate ? -1 : 1) : MathF.Sign(side);
                        Pace(ref f, run.Foes[mate].At + across * (sign * 2.5f * card.Radius), pace, mate: mate);
                        break;
                    }
                    if (clear && gap < card.Reach && MathF.Abs(crew[f.Target].Y - f.Y) < 1.6f)
                    {
                        Face(ref f, prey, 9);
                        if ((prey - f.At).Unit.Dot(Point.Forward(f.Yaw)) < .8f) break;
                        Enter(ref f, FoeState.Windup, card.Windup);
                        Tell(VoyageEventKind.Tell, f.At, f.Y + (Colony(f) ? card.Height * .65f : .8f), target: index, value: 50);
                        break;
                    }
                    Pace(ref f, clear && gap < 12 ? prey : Waypoint(f.At, prey), pace, mate: mate);
                    break;
                case FoeState.Windup:
                    if (f.Target >= 0 && f.Timer > card.Windup / 3 &&
                        (!nesting && !listens || Sees(f, f.Target, card.Sight)))
                    {
                        if (listens) run.Minds[index].Aim = crew[f.Target].Position;
                        Face(ref f, crew[f.Target].Position, 4);
                    }
                    if (f.Timer > 0) break;
                    if (f.Kind == FoeKind.Acolyte) { Loose(ref f, index); Enter(ref f, FoeState.Recover, card.Recover); }
                    else Enter(ref f, FoeState.Strike, card.Strike);
                    break;
                case FoeState.Strike:
                    if (card.Lunge > 0 && plan.Edition > 1) Lunge(ref f, card, mate);
                    else if (card.Lunge > 0) Pace(ref f, f.At + Point.Forward(f.Yaw) * 2, card.Lunge * Rules.Hz / card.Strike, true);
                    Maul(ref f, card.Radius + Mechanics.SailorRadius + (card.Lunge > 0 ? .35f : .9f), card.Harm, mate: mate);
                    if (f.Timer == 0) Enter(ref f, FoeState.Recover, card.Recover);
                    break;
                case FoeState.Recover:
                case FoeState.Stunned:
                    if (f.Timer == 0) Enter(ref f, FoeState.Chase, 180);
                    break;
                default:
                    if (f.Timer == 0) Enter(ref f, FoeState.Prowl, 0);
                    break;
            }
        }

        // Acolytes walk a round of two courts and stand a while in each, so
        // that there is a moment to slip by for whoever waits and looks.
        bool Beat(in Foe f, int index, out Point post)
        {
            post = f.Anchor;
            if (plan.Edition >= 3 && f.Home == Walker)
            {
                plan.WatchPost(f.Anchor, Clock, out post);
                return f.At.Distance(post) > .6f;
            }
            if (f.Kind != FoeKind.Acolyte || f.Home < 0 || f.Home == plan.Maze.Heart) return false;
            if ((run.Ticks / (14 * Rules.Hz) + index) % 2 != 0)
                for (int k = 0; k < 4; k++)
                {
                    int way = (k + index) % 4;
                    if (!plan.Maze.Open(f.Home, way) || Shut(f.Home, way)) continue;
                    post = plan.Maze.Bays[plan.Maze.Beside(f.Home, way)].At;
                    break;
                }
            return f.At.Distance(post) > .8f;
        }

        // Whoever has the treasure, or the treasure itself.
        bool Quarry(out Point at)
        {
            at = this[BodyId.Tideglass].Position;
            return !Harbor.OnBoat(at, Phase) && !Harbor.OnShip(at);
        }

        void Maul(ref Foe f, float reach, int harm, float arc = .1f, int mate = 0)
        {
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                Sailor p = crew[seat];
                Point d = p.Position - f.At;
                float gap = d.Length;
                if ((f.Hits & 1 << seat) != 0 || !p.Active || gap > reach || MathF.Abs(p.Y - f.Y) > 2.2f ||
                    gap > .5f && d.Dot(Point.Forward(f.Yaw)) < arc * gap) continue;
                if (BlockedByCompanion(f, p.Position, mate, 0)) continue;
                if (gap > .5f && !contacts.Clear(f.At, f.Y + MathF.Min(1.2f, Foes.Card(f.Kind).Height * .7f), p.Position, p.Y + 1.1f)) continue;
                if (Hurt(seat, harm, (byte)f.Kind, f.At)) f.Hits |= (byte)(1 << seat);
            }
        }

        void Sling(ref Foe f, int index, Point prey, float gap, bool clear, float pace)
        {
            var card = Foes.Card(f.Kind);
            Face(ref f, prey, 6);
            if (clear && gap < card.Reach && gap > 2.2f)
            {
                Enter(ref f, FoeState.Windup, card.Windup);
                Tell(VoyageEventKind.Tell, f.At, f.Y + 1.4f, target: index, value: 50);
                return;
            }
            if (gap <= 2.2f)
            {
                Point yaw = f.At - prey;
                Pace(ref f, f.At + yaw.Unit * 3, pace);
                Face(ref f, prey, 20);
            }
            else Pace(ref f, Waypoint(f.At, prey), pace);
        }

        void Loose(ref Foe f, int index)
        {
            if (f.Target >= 0)
                for (int i = 0; i < run.Missiles.Length; i++)
                {
                    if (run.Missiles[i].Kind != 0) continue;
                    Sailor p = crew[f.Target];
                    bool visible = plan.Edition < 3 || Sees(f, f.Target, Foes.Card(f.Kind).Sight);
                    Point to = visible ? p.Position : run.Minds[index].Aim;
                    Point from = f.At + Point.Forward(f.Yaw) * .5f, d = to - from;
                    float time = MathF.Max(.15f, d.Length / 9.5f);
                    run.Missiles[i] = new Missile
                    {
                        Kind = 1, Owner = -1, Life = 60, At = from, Y = f.Y + 1.5f,
                        Velocity = d.Unit * 9.5f, Rise = ((visible ? p.Y : Floor(to)) + 1.1f - f.Y - 1.5f) / time
                    };
                    break;
                }
        }

        void Flutter(ref Foe f, int index)
        {
            var card = Foes.Card(f.Kind);
            float wave = MathF.Sin(run.Ticks * .19f + index);
            switch (f.State)
            {
                case FoeState.Flee:
                    Pace(ref f, f.At + Point.Forward(f.Yaw) * 4, card.Pace * 1.2f);
                    if (f.Timer == 0) Enter(ref f, FoeState.Prowl, 0);
                    return;
                case FoeState.Windup:
                    if (f.Timer > 0) return;
                    if (f.Target >= 0 && crew[f.Target].Position.Distance(f.At) < 1.7f &&
                        Hurt(f.Target, card.Harm, (byte)f.Kind, f.At))
                    {
                        Vital v = Of(f.Target);
                        v.Lit = false;
                        v.Oil = (ushort)Math.Max(0, v.Oil - 20 * Rules.Hz);
                    }
                    f.Yaw = Angle(f.Yaw + MathF.PI);
                    Enter(ref f, FoeState.Flee, 60);
                    return;
                case FoeState.Stunned: if (f.Timer == 0) Enter(ref f, FoeState.Prowl, 0); return;
            }
            int lit = -1;
            for (int seat = 0; seat < Rules.Crew; seat++)
                if (crew[seat].Active && (Of(seat).Lit || HeldBy(seat) && plan.Curse == Curse.Burning) &&
                    Sees(f, seat, card.Sight) && (lit < 0 || crew[seat].Position.Distance(f.At) < crew[lit].Position.Distance(f.At))) lit = seat;
            f.Target = (sbyte)lit;
            if (lit < 0)
            {
                f.State = FoeState.Prowl;
                Point round = f.Anchor + new Point(MathF.Sin(run.Ticks * .021f + index), MathF.Cos(run.Ticks * .017f + index)) * 2.6f;
                Pace(ref f, round, 1.4f);
                return;
            }
            f.State = FoeState.Chase;
            Point prey = crew[lit].Position, d = prey - f.At;
            if (d.Length < card.Reach) { Enter(ref f, FoeState.Windup, card.Windup); return; }
            Pace(ref f, f.At + (d.Unit + d.Unit.Right * (wave * .8f)) * 2, card.Pace * RunRules.FoePace(run.Threat));
        }

        // Bram keeps close, hits what comes near and lifts whoever falls. Once.
        void Follow(ref Foe f)
        {
            var card = Foes.Card(f.Kind);
            int down = -1, lead = -1;
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                if (!crew[seat].Online) continue;
                if (crew[seat].Life == Condition.Down) down = seat;
                if (crew[seat].Active && (lead < 0 || seat == f.Target)) lead = seat;
            }
            if (down >= 0 && run.Aid)
            {
                Point at = crew[down].Position;
                if (f.At.Distance(at) < 1.5f)
                {
                    if (f.State != FoeState.Summon) Enter(ref f, FoeState.Summon, 60);
                    else if (f.Timer == 0) { run.Aid = false; StandUp(down, -1, f.At, f.Y); Enter(ref f, FoeState.Chase, 0); }
                }
                else Pace(ref f, Waypoint(f.At, at), card.Pace);
                return;
            }
            if (f.State == FoeState.Summon) Enter(ref f, FoeState.Chase, 0);
            if (f.State is FoeState.Windup or FoeState.Strike or FoeState.Recover)
            {
                if (f.Timer > 0) return;
                if (f.State == FoeState.Windup)
                {
                    int near = Nearest(f.At, card.Reach + .9f);
                    if (near > 0) Wound(near, card.Harm, lead);
                    Enter(ref f, FoeState.Recover, card.Recover);
                }
                else Enter(ref f, FoeState.Chase, 0);
                return;
            }
            if (lead < 0) return;
            Point ahead = crew[lead].Position;
            int prey = Nearest(f.At, 7);
            if (prey > 0 && f.At.Distance(ahead) < 14)
            {
                Point at = run.Foes[prey].At;
                Face(ref f, at, 9);
                if (f.At.Distance(at) < card.Reach + Foes.Card(run.Foes[prey].Kind).Radius) Enter(ref f, FoeState.Windup, card.Windup);
                else Pace(ref f, at, card.Pace);
                return;
            }
            float gap = f.At.Distance(ahead);
            if (gap > 60 || Harbor.OnBoat(ahead, Phase) || Harbor.OnShip(ahead)) return;
            if (gap > 2.6f) Pace(ref f, gap < 9 && contacts.Clear(f.At, f.Y + .7f, ahead, crew[lead].Y + .7f, .3f) ? ahead : Waypoint(f.At, ahead),
                                 gap > 7 ? 6.6f : card.Pace);
        }

        int Nearest(Point at, float range)
        {
            int best = -1;
            for (int i = 0; i < run.FoeCount; i++)
            {
                ref Foe f = ref run.Foes[i];
                if (!f.Alive || f.Kind is FoeKind.Porter or FoeKind.Hunter || f.State is FoeState.Rest or FoeState.Prowl) continue;
                float gap = f.At.Distance(at) - Foes.Card(f.Kind).Radius;
                if (gap >= range) continue;
                range = gap;
                best = i;
            }
            return best;
        }
    }
}
