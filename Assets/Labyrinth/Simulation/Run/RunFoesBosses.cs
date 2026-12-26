using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // The five that may sit at the heart in the Warden's place, and the
    // smaller one that keeps a court on the way. Each has two or three
    // phases and a pattern that can be learned. All of them stay behind when
    // somebody walks away, and mend.
    public sealed partial class Expedition
    {
        int Hands() { int n = 0; for (int i = 0; i < Rules.Crew; i++) if (crew[i].Occupied) n++; return Math.Max(1, n); }

        int Whole(in Foe f, int index) => Math.Max((int)f.Health, RunState.Whole(f.Kind, run.Threat, Hands(), index == WardenIndex));

        // The court it holds. Beyond it, nobody is any business of his.
        bool Holds(in Foe f, int index, Point p)
        {
            if (index == WardenIndex) return InHeart(p);
            return f.Anchor.Distance(p) < Maze.Pitch * .5f + 1.4f || plan.Maze.Find(p) == f.Home;
        }

        // One of those in the court. The nearest, or now and then another.
        int Challenger(in Foe f, int index, int turn)
        {
            int best = -1, count = 0;
            for (int i = 0; i < Rules.Crew; i++)
            {
                if (!Quarry(i) || MathF.Abs(crew[i].Y - f.Y) > 6 || !Holds(f, index, crew[i].Position)) continue;
                count++;
                if (best < 0 || crew[i].Position.Distance(f.At) < crew[best].Position.Distance(f.At)) best = i;
            }
            if (count < 2 || turn % 2 == 0) return best;
            int pick = turn / 2 % count;
            for (int i = 0; i < Rules.Crew; i++)
                if (Quarry(i) && Holds(f, index, crew[i].Position) && pick-- == 0) return i;
            return best;
        }

        ulong Whim(int index) => Rules.Stream(Island.Seed + (ulong)index, (ulong)run.Ticks) % 100;

        // Keep the same seat, pace and altitude limits when the last
        // sailor leaves the court and when the whole court goes quiet.
        void BackToSeat(ref Foe f, int index)
        {
            bool warden = f.Kind == FoeKind.Warden;
            if (!warden) run.Minds[index].Step = 0;
            if (f.State != FoeState.Rest && f.State != FoeState.Prowl)
            {
                if (!warden && plan.Edition < 3) f.Y = Floor(f.At);
                Enter(ref f, FoeState.Prowl, 0);
            }
            if (!warden && plan.Edition >= 3)
            {
                float floor = Floor(f.At);
                f.Y = MathF.Max(floor, f.Y - 9 * Rules.Seconds);
                if (f.Y > floor) return;
            }
            if (f.Kind != FoeKind.Rootmother && f.At.Distance(f.Anchor) > (warden ? 1 : .5f))
                Pace(ref f, f.Anchor, warden ? 1.6f : 1.8f);
            else f.State = FoeState.Rest;
        }

        void Rule(ref Foe f, int index)
        {
            ref Mind mind = ref run.Minds[index];
            if (index == WardenIndex) { if (run.Wary > 0) run.Wary--; }
            else if (mind.Clock > 0) mind.Clock--;
            int full = Whole(f, index), seat = f.Target;
            if (seat < 0 || !Quarry(seat) || !Holds(f, index, crew[seat].Position)) seat = Challenger(f, index, 0);
            f.Target = (sbyte)seat;
            if (seat < 0)
            {
                // Leaving is allowed. It mends while nobody is watching.
                BackToSeat(ref f, index);
                if (run.Ticks % 45 == 0 && f.Health < full) f.Health++;
                return;
            }
            byte phase = (byte)(f.Health * 3 > full * 2 ? 1 : f.Health * 3 > full || index != WardenIndex ? 2 : 3);
            if (f.State is FoeState.Rest or FoeState.Prowl)
            {
                mind.Phase = phase;
                Enter(ref f, FoeState.Notice, 70);
                Tell(VoyageEventKind.Growl, f.At, f.Y + 2, target: index, value: 100);
                return;
            }
            if (phase > mind.Phase && f.State is FoeState.Chase or FoeState.Recover)
            {
                // It draws itself up before it begins to fight differently.
                mind.Phase = phase;
                Enter(ref f, FoeState.Notice, 48);
                Tell(VoyageEventKind.Growl, f.At, f.Y + 2, target: index, value: 115);
                return;
            }
            Point prey = crew[seat].Position;
            float haste = mind.Phase <= 1 ? 1 : mind.Phase == 2 ? .86f : .74f;
            switch (f.State)
            {
                case FoeState.Notice:
                    Face(ref f, prey, 2.4f);
                    if (f.Timer == 0) Rove(ref f, index, haste);
                    return;
                case FoeState.Sweep:
                case FoeState.Slam:
                    var blow = Foes.Blow(f.Kind, f.State);
                    if (f.Timer > 10) Face(ref f, prey, 2.2f);
                    if (f.Timer == BossBlow.Lands)
                    {
                        Maul(ref f, blow.Reach, blow.Harm, blow.Arc);
                        bool heavy = f.State == FoeState.Slam;
                        Tell(heavy ? VoyageEventKind.Impact : VoyageEventKind.Thrust, f.At, f.Y + (heavy ? 0 : 1.4f), target: index, value: heavy ? 150 : 90);
                        if (heavy && f.Kind == FoeKind.PaleMother) Leave(PerilKind.Slime, f.Kind, f.At + Point.Forward(f.Yaw) * 2.2f, f.Y);
                    }
                    if (f.Timer == 0) Enter(ref f, FoeState.Recover, (int)(blow.Recover * haste));
                    return;
                case FoeState.Recover:
                case FoeState.Exposed:
                case FoeState.Stunned:
                    if (f.Y > Floor(f.At) + .05f) f.Y = MathF.Max(Floor(f.At), f.Y - 9 * Rules.Seconds);
                    if (f.Timer == 0) Rove(ref f, index, haste);
                    return;
            }
            if (f.State == FoeState.Chase && !contacts.Clear(f.At, f.Y + 1.3f, prey, crew[seat].Y + 1.3f))
            {
                // Stone is between them. It goes round, or if it is rooted it waits.
                if (f.Timer < 14) f.Timer = 14;
                if (f.Kind == FoeKind.Rootmother && mind.Phase < 3) Face(ref f, prey, 1.9f);
                else
                {
                    // Now and then from the middle of the court, so that no corner holds it.
                    int bay = plan.Maze.Find(f.At);
                    Pace(ref f, bay >= 0 && run.Ticks / 40 % 3 == 0 ? plan.Maze.Bays[bay].At : Waypoint(f.At, prey), MathF.Max(2, Foes.Card(f.Kind).Pace));
                }
                return;
            }
            switch (f.Kind)
            {
                case FoeKind.Rootmother: Root(ref f, index, ref mind, prey, haste); break;
                case FoeKind.Weaver: Weave(ref f, index, ref mind, prey, haste); break;
                case FoeKind.PaleMother: Ooze(ref f, index, ref mind, prey, haste); break;
                case FoeKind.Carillon: Toll(ref f, index, ref mind, prey, haste); break;
                default: Dive(ref f, index, ref mind, prey, haste); break;
            }
        }

        // Between two attacks. A new quarry may be chosen here and nowhere else.
        void Rove(ref Foe f, int index, float haste)
        {
            f.Target = (sbyte)Challenger(f, index, (int)Whim(index));
            int wait = f.Kind switch { FoeKind.Rootmother => 18, FoeKind.PaleMother or FoeKind.BlindKing or FoeKind.Weaver => 21, _ => 32 };
            Enter(ref f, FoeState.Chase, (int)((wait + (int)Whim(index + 9) % wait) * haste));
            // Hits says that it has made up its mind to do something other than
            // strike. Standing close does not keep it from its other habits.
            f.Hits = (byte)(Whim(index + 5) < 62 ? 0 : 1);
        }

        void Show(ref Foe f, int index, FoeState state, float ticks)
        {
            Enter(ref f, state, (int)ticks);
            Tell(VoyageEventKind.Tell, f.At, f.Y + 1.8f, target: index, value: 85);
        }

        bool Before(in Foe f, Point prey, float cosine = .75f) =>
            prey.Distance(f.At) < 1 || (prey - f.At).Unit.Dot(Point.Forward(f.Yaw)) > cosine;

        // How far something runs over the ground from there before stone stops it.
        float Clearance(Point from, float y, Point way, float most)
        {
            float far = 1;
            while (far < most && contacts.Clear(from, y + .6f, from + way * (far + .5f), y + .6f, .1f)) far += .5f;
            return far;
        }

        int Brood(FoeKind kind, int home)
        {
            int n = 0;
            for (int i = 2; i < run.FoeCount; i++) if (run.Foes[i].Alive && run.Foes[i].Kind == kind && run.Foes[i].Home == home) n++;
            return n;
        }

        void Spawn(FoeKind kind, Point at, int home, int seat, int wait)
        {
            int slot = Vacant();
            if (slot < 0) return;
            run.Minds[slot] = default;
            run.Foes[slot] = new Foe
            {
                Kind = kind, At = at, Anchor = at, Y = Floor(at), Home = (short)home, Target = (sbyte)seat, Woken = true,
                Health = Foes.Card(kind).Health, State = FoeState.Notice, Timer = (short)wait
            };
        }

        // ------------------------------------------------------------ the Rootmother: lanes of thorn

        void Root(ref Foe f, int index, ref Mind mind, Point prey, float haste)
        {
            float gap = prey.Distance(f.At);
            switch (f.State)
            {
                case FoeState.Cast:
                    if (f.Timer > 12) Face(ref f, prey, 3);
                    if (f.Timer == 8)
                        for (int seat = 0; seat < Rules.Crew; seat++)
                            if (Quarry(seat) && Holds(f, index, crew[seat].Position)) Furrow(f, crew[seat].Position, mind.Phase);
                    if (f.Timer == 0) Enter(ref f, FoeState.Recover, 50 * haste >= 1 ? (int)(50 * haste) : 1);
                    return;
                case FoeState.Summon:
                    if (f.Timer > 0) return;
                    for (int i = 0; i < 2; i++)
                    {
                        Point at = f.At + Maze.Ways[((int)Whim(index) + i * 2) % 4] * 3.6f;
                        if (Holds(f, index, at) && contacts.Clear(f.At, f.Y + .5f, at, Floor(at) + .5f, .3f)) Spawn(FoeKind.Briar, at, f.Home, f.Target, 30 + 12 * i);
                    }
                    Enter(ref f, FoeState.Recover, 24);
                    return;
            }
            Face(ref f, prey, 1.9f);
            // At the last she tears herself loose.
            if (mind.Phase == 3 && gap > 3.6f) { float yaw = f.Yaw; Pace(ref f, prey, Foes.Card(f.Kind).Pace); f.Yaw = yaw; }
            if (f.Hits == 0 && gap < 4.1f && f.Timer < 20 && Before(f, prey, .5f)) { Show(ref f, index, FoeState.Sweep, Foes.Blow(f.Kind, FoeState.Sweep).Windup); return; }
            if (f.Timer > 0) return;
            if (mind.Phase > 1 && Whim(index) < 34 && Brood(FoeKind.Briar, f.Home) < 2) Show(ref f, index, FoeState.Summon, 42);
            else Show(ref f, index, FoeState.Cast, 34);
        }

        // One lane at everybody. Later a fan of them, and then a second fan
        // through the gaps of the first.
        void Furrow(in Foe f, Point prey, int phase)
        {
            float to = (prey - f.At).Yaw;
            for (int wave = 0; wave < (phase == 3 ? 2 : 1); wave++)
                for (int i = phase == 1 || wave > 0 ? 0 : -1; i <= (phase == 1 ? 0 : 1); i++)
                {
                    float yaw = to + (wave > 0 ? i * .62f - .31f : i * .62f);
                    Point way = Point.Forward(yaw), from = f.At + way * 1.2f;
                    Leave(PerilKind.Lane, f.Kind, from, Floor(from), yaw, Clearance(from, f.Y, way, 11), wave * 24);
                }
        }

        // ------------------------------------------------------------ the Weaver: walls, webs and one long leap

        void Weave(ref Foe f, int index, ref Mind mind, Point prey, float haste)
        {
            var card = Foes.Card(f.Kind);
            float gap = prey.Distance(f.At);
            switch (f.State)
            {
                case FoeState.Cast:
                    Face(ref f, prey, 5);
                    if (f.Timer > 0) return;
                    for (int seat = 0; seat < Rules.Crew; seat++)
                        if (Quarry(seat) && Holds(f, index, crew[seat].Position) && Hanging(PerilKind.Web) < 7)
                            Leave(PerilKind.Web, f.Kind, crew[seat].Position, crew[seat].Y);
                    if (f.Y > Floor(f.At) + 1) { mind.Step--; Enter(ref f, FoeState.Cling, 26); }
                    else Enter(ref f, FoeState.Recover, 18);
                    return;
                case FoeState.Windup:
                    if (f.Timer > 9) { Face(ref f, prey, 6); mind.Aim = prey; }
                    if (f.Timer > 0) return;
                    // Her forelegs come down either side of them, not all of her on top.
                    mind.Aim = Short(f.At, mind.Aim, Touch(f.Kind));
                    Point d = mind.Aim - f.At;
                    if (d.Length > card.Lunge) mind.Aim = f.At + d.Unit * card.Lunge;
                    Enter(ref f, FoeState.Leap, 12);
                    Tell(VoyageEventKind.Thrust, f.At, f.Y + 1, target: index, value: 90);
                    return;
                case FoeState.Leap:
                    Fly(ref f, mind.Aim, 2.1f, 12);
                    if (f.Timer > 1) return;
                    if (f.Timer == 1) { Maul(ref f, 2.3f, 5, -2); return; }
                    f.Y = Floor(f.At);
                    Tell(VoyageEventKind.Impact, f.At, f.Y, target: index, value: 120);
                    // Later it leaps twice, and at the last three times.
                    if (mind.Step + 1 < mind.Phase) { mind.Step++; Enter(ref f, FoeState.Windup, 21); Tell(VoyageEventKind.Tell, f.At, f.Y + 1, target: index, value: 85); }
                    else { mind.Step = 0; Enter(ref f, FoeState.Recover, (int)(58 * haste)); }
                    return;
                case FoeState.Flee:
                    // To the foot of a wall, and up it.
                    if (f.At.Distance(mind.Aim) > .4f && f.Timer > 0 && Pace(ref f, mind.Aim, 5.4f)) return;
                    Face(ref f, prey, 9);
                    f.Y += 4.2f * Rules.Seconds;
                    if (f.Y >= Floor(f.At) + 3) { mind.Step = (byte)(mind.Phase == 3 ? 3 : 2); Enter(ref f, FoeState.Cling, 24); }
                    return;
                case FoeState.Cling:
                    Face(ref f, prey, 6);
                    if (f.Timer > 0) return;
                    if (mind.Step > 0) Show(ref f, index, FoeState.Cast, 22);
                    else Show(ref f, index, FoeState.Windup, 28);
                    return;
            }
            // It keeps its distance and goes round you.
            Face(ref f, prey, 5);
            if (f.Timer > 0)
            {
                Point round = (f.At - prey).Unit, side = round.Right * (index % 2 == 0 ? 1 : -1);
                Point goal = prey + round * 5 + side * 2.4f;
                float yaw = f.Yaw;
                if (!Holds(f, index, goal) || !Pace(ref f, goal, card.Pace)) Pace(ref f, f.Anchor, card.Pace);
                f.Yaw = yaw;
                if (gap < 2.8f && f.Timer < 24 && Before(f, prey, .6f)) Show(ref f, index, FoeState.Sweep, Foes.Blow(f.Kind, FoeState.Sweep).Windup);
                return;
            }
            ulong whim = Whim(index);
            mind.Step = 0;
            if (mind.Phase > 1 && whim < 24 && Wall(f, index, prey, out Point foot)) { mind.Aim = foot; Enter(ref f, FoeState.Flee, 90); }
            else if (gap < 2.8f) Show(ref f, index, FoeState.Sweep, Foes.Blow(f.Kind, FoeState.Sweep).Windup);
            else if (whim < 48 && Hanging(PerilKind.Web) < 6) Show(ref f, index, FoeState.Cast, 24);
            else Show(ref f, index, FoeState.Windup, 27 * haste + 3);
        }

        int Hanging(PerilKind kind)
        {
            int n = 0;
            foreach (var h in run.Perils) if (h.Kind == kind) n++;
            return n;
        }

        // The foot of a shut wall of its court, away from whoever it is fighting.
        bool Wall(in Foe f, int index, Point prey, out Point foot)
        {
            foot = default;
            int bay = plan.Maze.Find(f.At);
            float best = 2;
            for (int way = 0; way < 4 && bay >= 0; way++)
            {
                if (plan.Maze.Open(bay, way)) continue;
                Point from = plan.Maze.Bays[bay].At, dir = Maze.Ways[way];
                float far = Clearance(from, f.Y, dir, 6);
                Point at = from + dir * (far - .7f);
                if (far > 5.8f || !Holds(f, index, at) || at.Distance(prey) < best) continue;
                best = at.Distance(prey);
                foot = at;
            }
            return best > 2;
        }

        // Along an arc to a place, over so many ticks.
        void Fly(ref Foe f, Point to, float rise, int span)
        {
            Point step = (to - f.At) * (1f / (f.Timer + 1));
            if (contacts.Clear(f.At, f.Y + .8f, f.At + step, f.Y + .8f, .3f) && !Boxed(f.At, f.At + step)) f.At += step;
            float u = 1 - f.Timer / (float)span, floor = Floor(f.At);
            float drop = f.Y - floor;
            // From a perch it only comes down.
            f.Y = drop > 2.4f && u > .1f ? floor + drop * f.Timer / (f.Timer + 1f) : MathF.Max(floor + rise * 4 * u * (1 - u), f.Timer > 1 ? f.Y - .4f : floor);
        }

        // ------------------------------------------------------------ the Pale Mother: the ground turns against you

        void Ooze(ref Foe f, int index, ref Mind mind, Point prey, float haste)
        {
            var card = Foes.Card(f.Kind);
            float gap = prey.Distance(f.At);
            switch (f.State)
            {
                case FoeState.Cast:
                    if (f.Timer > 10) Face(ref f, prey, 3);
                    if (f.Timer == 6)
                    {
                        for (int seat = 0; seat < Rules.Crew; seat++)
                            if (Quarry(seat) && Holds(f, index, crew[seat].Position)) Leave(PerilKind.Drop, f.Kind, crew[seat].Position, crew[seat].Y);
                        for (int i = 1; i <= mind.Phase; i++)
                        {
                            // The others fall where you would like to run.
                            Point at = prey + Point.Forward((int)Whim(index + i) * .0628f) * 2.6f;
                            if (Holds(f, index, at) && contacts.Clear(prey, f.Y + 1, at, f.Y + 1)) Leave(PerilKind.Drop, f.Kind, at, Floor(at), delay: 8 * i);
                        }
                    }
                    if (f.Timer == 0) Enter(ref f, FoeState.Recover, (int)(36 * haste));
                    return;
                case FoeState.Sunk:
                    // Under the slime she is quick. A shadow shows where she will rise.
                    if (f.Timer > 34) { float yaw = f.Yaw; Pace(ref f, prey, 4.6f); f.Yaw = yaw; mind.Aim = prey; }
                    if (f.Timer == 34)
                    {
                        if (mind.Aim.Distance(f.At) > 4) mind.Aim = f.At + (mind.Aim - f.At).Unit * 4;
                        Leave(PerilKind.Drop, f.Kind, mind.Aim, Floor(mind.Aim), size: 2.3f);
                        Tell(VoyageEventKind.Tell, mind.Aim, Floor(mind.Aim), target: index, value: 90);
                    }
                    if (f.Timer > 0) return;
                    f.At = mind.Aim;
                    f.Y = Floor(f.At);
                    Enter(ref f, FoeState.Recover, (int)(50 * haste));
                    return;
                case FoeState.Summon:
                    if (f.Timer > 0) return;
                    Point beside = f.At - Point.Forward(f.Yaw) * 1.6f;
                    Spawn(FoeKind.FeverSac, contacts.Clear(f.At, f.Y + .6f, beside, Floor(beside) + .6f, .3f) ? beside : f.At, f.Home, f.Target, 24);
                    Enter(ref f, FoeState.Recover, 24);
                    return;
            }
            Face(ref f, prey, 2);
            if (gap > 2.4f) Pace(ref f, prey, card.Pace * (2 - haste));
            if ((run.Ticks + index) % 34 == 0 && Hanging(PerilKind.Slime) < 9) Leave(PerilKind.Slime, f.Kind, f.At, f.Y);
            if (f.Hits == 0 && gap < 3.7f && f.Timer < 26 && Before(f, prey, .5f))
            {
                var blow = Whim(index) < 50 ? FoeState.Slam : FoeState.Sweep;
                Show(ref f, index, blow, Foes.Blow(f.Kind, blow).Windup);
                return;
            }
            if (f.Timer > 0) return;
            ulong whim = Whim(index);
            if (mind.Phase > 1 && whim < 36) Show(ref f, index, FoeState.Sunk, 78);
            else if (mind.Phase == 3 && whim < 56 && Brood(FoeKind.FeverSac, f.Home) < 2) Show(ref f, index, FoeState.Summon, 40);
            else Show(ref f, index, FoeState.Cast, 32);
        }

        // ------------------------------------------------------------ the Carillon: rings of sound

        void Toll(ref Foe f, int index, ref Mind mind, Point prey, float haste)
        {
            var card = Foes.Card(f.Kind);
            float gap = prey.Distance(f.At);
            if (f.State == FoeState.Cast)
            {
                // It strikes itself, once in the first phase, twice, then three times.
                if (f.Timer == 3)
                {
                    Leave(PerilKind.Wave, f.Kind, f.At, f.Y);
                    Tell(VoyageEventKind.Chimed, f.At, f.Y + 2.4f, target: 3, value: 110);
                    if (mind.Phase == 3)
                        for (int seat = 0; seat < Rules.Crew; seat++)
                            if (Quarry(seat) && Holds(f, index, crew[seat].Position)) Leave(PerilKind.Drop, f.Kind, crew[seat].Position, crew[seat].Y, delay: 6);
                }
                if (f.Timer > 0) return;
                if (++mind.Step < mind.Phase) { Enter(ref f, FoeState.Cast, 27); return; }
                mind.Step = 0;
                Enter(ref f, FoeState.Recover, (int)(48 * haste));
                return;
            }
            Face(ref f, prey, 2.4f);
            if (gap > 2.6f) Pace(ref f, prey, card.Pace * (2 - haste));
            if (f.Hits == 0 && gap < 3.5f && f.Timer < 24 && Before(f, prey, .6f))
            {
                var blow = Whim(index) < 45 ? FoeState.Slam : FoeState.Sweep;
                Show(ref f, index, blow, Foes.Blow(f.Kind, blow).Windup);
                return;
            }
            if (f.Timer > 0) return;
            mind.Step = 0;
            Show(ref f, index, FoeState.Cast, 38);
        }

        // ------------------------------------------------------------ the Blind King: dives at what he hears

        void Dive(ref Foe f, int index, ref Mind mind, Point prey, float haste)
        {
            var card = Foes.Card(f.Kind);
            // He knows only where the last noise came from.
            float best = 0;
            for (int seat = 0; seat < Rules.Crew; seat++)
                if (din[seat] > best && Holds(f, index, crew[seat].Position) && crew[seat].Position.Distance(f.At) < din[seat] * 1.6f)
                {
                    best = din[seat];
                    if (f.State != FoeState.Swoop && (f.State != FoeState.Hover || f.Timer > 9)) mind.Aim = crew[seat].Position;
                }
            if (mind.Aim.Squared == 0) mind.Aim = prey;
            float gap = mind.Aim.Distance(f.At), floor = Floor(f.At);
            switch (f.State)
            {
                case FoeState.Hover:
                    f.Y = MathF.Min(floor + 2.9f, f.Y + 4 * Rules.Seconds);
                    if (f.Timer > 9) Face(ref f, mind.Aim, 6);
                    if (f.Timer > 0) return;
                    Enter(ref f, FoeState.Swoop, 30);
                    Tell(VoyageEventKind.Growl, f.At, f.Y, target: index, value: 105);
                    return;
                case FoeState.Swoop:
                    Point way = Point.Forward(f.Yaw), next = f.At + way * (12.5f * Rules.Seconds);
                    float low = MathF.Max(.35f, f.Y - floor - 6.5f * Rules.Seconds);
                    if (!Holds(f, index, next) || !contacts.Clear(f.At, floor + 1, next + way * card.Radius, floor + 1, .3f) || Boxed(f.At, next + way * card.Radius))
                    {
                        // Stone is quiet. He never knew that it was there.
                        bool stone = !contacts.Clear(f.At, floor + 1, next + way * (card.Radius + .6f), floor + 1, .3f) || Boxed(f.At, next + way * (card.Radius + .6f));
                        f.Y = floor;
                        mind.Step = 0;
                        Enter(ref f, stone ? FoeState.Exposed : FoeState.Recover, stone ? 66 : 34);
                        if (stone) Tell(VoyageEventKind.Impact, f.At, f.Y + 1, target: index, value: 160);
                        return;
                    }
                    f.At = next;
                    f.Y = Floor(next) + low;
                    if (low < 1.9f) Maul(ref f, card.Radius + Mechanics.SailorRadius + .35f, 4, -.3f);
                    if (f.Timer > 0) return;
                    if (++mind.Step < mind.Phase) { Enter(ref f, FoeState.Hover, 26); Tell(VoyageEventKind.Tell, f.At, f.Y + 1, target: index, value: 90); }
                    else { mind.Step = 0; Enter(ref f, FoeState.Recover, (int)(40 * haste)); }
                    return;
                case FoeState.Cast:
                    // A scream that carries no edge, only the dark.
                    if (f.Timer == 3) { Leave(PerilKind.Wave, f.Kind, f.At, f.Y); Tell(VoyageEventKind.Growl, f.At, f.Y + 1.6f, target: index, value: 120); }
                    if (f.Timer == 0) Enter(ref f, FoeState.Recover, (int)(34 * haste));
                    return;
            }
            Face(ref f, mind.Aim, 3);
            if (gap > 2.2f) { Pace(ref f, mind.Aim, card.Pace); Face(ref f, mind.Aim, 3); }
            if (gap < 3 && f.Timer < 20 && prey.Distance(f.At) < 3.4f && Before(f, prey, .5f))
            {
                Show(ref f, index, FoeState.Sweep, Foes.Blow(f.Kind, FoeState.Sweep).Windup);
                return;
            }
            if (f.Timer > 0) return;
            mind.Step = 0;
            if (mind.Phase > 1 && Whim(index) < 30) Show(ref f, index, FoeState.Cast, 34);
            else Show(ref f, index, FoeState.Hover, 40);
        }

        // ------------------------------------------------------------ what they cannot bear

        Ware BaneOf(in Foe f, int index) => index == WardenIndex ? plan.Bane : Foes.Bane(f.Kind);

        // It stops, and comes down, and takes whatever it had spread with it.
        void Quail(ref Foe f, int index)
        {
            if (!f.Alive || (index == WardenIndex ? run.Wary : run.Minds[index].Clock) > 0 || f.State == FoeState.Exposed) return;
            if (index == WardenIndex) run.Wary = RunRules.WardenWary; else run.Minds[index].Clock = RunRules.WardenWary;
            run.Minds[index].Step = 0;
            f.Y = Floor(f.At);
            Enter(ref f, FoeState.Exposed, RunRules.WardenStill);
            Tell(VoyageEventKind.Growl, f.At, f.Y + 2, target: index, value: 95);
            for (int i = 0; i < run.Perils.Length; i++) if (run.Perils[i].By == f.Kind) run.Perils[i] = default;
        }

        // Fire takes webs, and salt dries slime.
        void Cleanse(Point at, float y, Ware ware)
        {
            for (int i = 0; i < run.Perils.Length; i++)
            {
                ref Peril h = ref run.Perils[i];
                if (h.Kind == (ware == Ware.Firepot ? PerilKind.Web : PerilKind.Slime) && MathF.Abs(h.Y - y) < 2 && h.At.Distance(at) < h.Size + 2) h = default;
            }
        }
    }
}
