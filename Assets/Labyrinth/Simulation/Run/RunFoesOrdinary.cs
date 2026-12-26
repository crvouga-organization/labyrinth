using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // The habits of the second edition's foes. Each asks for something other
    // than a quicker sword, and each gives fair warning of what it is about to do.
    public sealed partial class Expedition
    {
        readonly float[] din = new float[Rules.Crew]; // how far each of the crew can be heard now, in metres

        // Walking is quiet. Running, fighting, rolling and talking are not.
        void Hear()
        {
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                Sailor p = crew[seat];
                din[seat] = 0;
                if (!Quarry(seat)) continue;
                Vital v = Of(seat);
                var will = crew.Intent(seat);
                float loud = p.Moving ? will.Walk.Length > 1.05f ? 15 : HeldBy(seat) ? 5.5f : 3.2f : 0;
                if (p.Moving && v.Armour == Ware.Mail) loud += 2.5f;
                if (v.Dodge >= RunRules.DodgeTicks - 1) loud = MathF.Max(loud, 7);
                if (v.Swing == 1) loud = MathF.Max(loud, 10);
                loud = MathF.Max(loud, Scrape(seat));
                loud = MathF.Max(loud, will.Action == Verb.Call ? 22 : will.Loud * .16f);
                if (HeldBy(seat) && plan.Curse == Curse.Singing) loud = MathF.Max(loud, 26);
                din[seat] = loud;
            }
        }

        // Something burst, broke or rang there. Whatever hunts by ear goes to look.
        void Sound(Point at, float range)
        {
            for (int i = 2; i < run.FoeCount; i++)
            {
                ref Foe f = ref run.Foes[i];
                if (f.Kind == FoeKind.Listener && f.Alive && f.At.Distance(at) < range &&
                    (plan.Edition < 3 || Carries(f.At, f.Y, at, Floor(at) + 1, range) > 0))
                    Startle(ref f, i, at);
            }
        }

        // How each of them lies when nobody has troubled it.
        static FoeState Home(FoeKind kind) => kind switch
        {
            FoeKind.Lurker => FoeState.Sunk, FoeKind.Crawler => FoeState.Cling, _ => FoeState.Rest
        };

        void Nest(int i)
        {
            ref Foe f = ref run.Foes[i];
            f.Y = Floor(f.At) + (f.Kind == FoeKind.Crawler ? FoeRules.Perch : 0);
            if (!f.Alive) { Chain(i); return; }
            Enter(ref f, Home(f.Kind), 0);
            Chain(i);
        }

        // Two of the tethered that rise together share a chain.
        void Chain(int i)
        {
            if (run.Foes[i].Kind != FoeKind.Tethered || i < 3) return;
            ref Foe a = ref run.Foes[i - 1];
            if (a.Kind != FoeKind.Tethered || a.Home != run.Foes[i].Home || run.Minds[i - 1].Mate != 0) return;
            run.Minds[i].Mate = (byte)(i - 1);
            run.Minds[i - 1].Mate = (byte)i;
        }

        // Whoever is close enough to matter, seen or not.
        int Beside(Point at, float range)
        {
            int best = -1;
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                float gap = crew[seat].Position.Distance(at);
                if (!Quarry(seat) || gap >= range) continue;
                range = gap;
                best = seat;
            }
            return best;
        }

        bool Reaches(in Foe f, int seat, float y = 1) =>
            contacts.Clear(f.At, f.Y + y, crew[seat].Position, crew[seat].Y + 1.1f);

        // The shared middle of a blow: wind up, strike along the line, recover.
        // Returns whether it was busy with that.
        // A leap spends itself on whoever it meets. It goes on past somebody
        // who rolls under it, and never through one who stands there.
        // How many metres are left ahead of it, two at the most.
        float Room(Point at, float y, Point way, float touch)
        {
            float room = 2;
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                if (!crew[seat].Active || Of(seat).Dodge > 0 || MathF.Abs(crew[seat].Y - y) > 1.8f) continue;
                Point d = crew[seat].Position - at;
                float along = d.Dot(way), aside = d.Squared - along * along;
                if (along > 0 && aside < touch * touch) room = MathF.Min(room, MathF.Max(0, along - MathF.Sqrt(touch * touch - aside)));
            }
            return room;
        }

        // From the middle of a foe to the middle of whoever it stops in front of.
        // Some have a long neck or thorns between the two.
        static float Touch(FoeKind kind) => Foes.Card(kind).Radius + Mechanics.SailorRadius + .15f +
            kind switch { FoeKind.Hunter => .25f, FoeKind.Briar => .1f, _ => 0 };

        void Lunge(ref Foe f, in FoeCard card, int mate = 0)
        {
            Point way = Point.Forward(f.Yaw);
            float room = Room(f.At, f.Y, way, Touch(f.Kind));
            if (room > .1f) Pace(ref f, f.At + way * room, card.Lunge * Rules.Hz / card.Strike, true, mate);
        }

        // Where somebody comes down who jumps at a person: in front of them.
        static Point Short(Point from, Point to, float by)
        {
            Point d = to - from;
            return from + d.Unit * MathF.Max(0, d.Length - by);
        }

        bool Blow(ref Foe f, int index, FoeState then, float follow = 4)
        {
            var card = Foes.Card(f.Kind);
            switch (f.State)
            {
                case FoeState.Windup:
                    if (f.Target >= 0 && f.Timer > card.Windup / 3) Face(ref f, crew[f.Target].Position, follow);
                    if (f.Timer == 0) Enter(ref f, FoeState.Strike, card.Strike);
                    return true;
                case FoeState.Strike:
                    if (card.Lunge > 0) Lunge(ref f, card);
                    Maul(ref f, card.Radius + Mechanics.SailorRadius + (card.Lunge > 0 ? .4f : .9f), card.Harm);
                    if (f.Timer == 0) Enter(ref f, FoeState.Recover, card.Recover);
                    return true;
                case FoeState.Recover:
                case FoeState.Stunned:
                    if (f.Timer == 0) Enter(ref f, then, 180);
                    return true;
            }
            return false;
        }

        void Wind(ref Foe f, int index, float y, float value = 55)
        {
            Enter(ref f, FoeState.Windup, Foes.Card(f.Kind).Windup);
            Tell(VoyageEventKind.Tell, f.At, f.Y + y, target: index, value: value);
        }

        // ------------------------------------------------------------ takes something and runs

        void Pilfer(ref Foe f, int index)
        {
            ref Mind mind = ref run.Minds[index];
            var card = Foes.Card(f.Kind);
            if (f.State == FoeState.Strike)
            {
                Lunge(ref f, card);
                byte before = f.Hits;
                Maul(ref f, card.Radius + Mechanics.SailorRadius + .45f, card.Harm);
                for (int seat = 0; seat < Rules.Crew; seat++)
                    if (((f.Hits ^ before) & 1 << seat) != 0 && !mind.Laden) Snatch(ref mind, seat);
                if (mind.Laden) { f.Target = -1; Enter(ref f, FoeState.Flee, 14 * Rules.Hz); Tell(VoyageEventKind.Growl, f.At, f.Y + .8f, target: index, value: 60); }
                else if (f.Timer == 0) Enter(ref f, FoeState.Recover, card.Recover);
                return;
            }
            if (f.State != FoeState.Flee) { Stalk(ref f, index); return; }
            // It knows the way home. Now and then it stops to look back and gloat.
            bool home = f.At.Distance(f.Anchor) < 1.2f;
            if (home || f.Timer == 0)
            {
                Spill(ref f, ref mind);
                Enter(ref f, FoeState.Recover, 90);
                return;
            }
            int beat = f.Timer % 96, near = Beside(f.At, 5);
            if (beat < 26 && near < 0)
            {
                int after = Closest(f.At);
                if (after >= 0 && (plan.Edition < 3 || Sees(f, after, card.Sight)))
                    Face(ref f, crew[after].Position, 9);
                if (beat == 25) Tell(VoyageEventKind.Growl, f.At, f.Y + .8f, target: index, value: 45);
                return;
            }
            Pace(ref f, Waypoint(f.At, f.Anchor), card.Pace);
        }

        void Snatch(ref Mind mind, int seat)
        {
            Vital v = Of(seat);
            int slot = crew[seat].Selected;
            if (v.Count[slot] == 0 || v.Pocket[slot] == Ware.Key)
            {
                slot = -1;
                for (int i = 0; i < v.Count.Length; i++) if (v.Count[i] > 0 && v.Pocket[i] != Ware.Key) slot = i;
            }
            if (slot >= 0) { mind.Loot = v.Pocket[slot]; mind.Count = 1; v.Spend(slot); }
            else if (run.Coins > 0) { mind.Coins = (byte)Math.Min(6, (int)run.Coins); run.Coins -= mind.Coins; }
            if (mind.Laden) Tell(VoyageEventKind.Dropped, crew[seat].Position, crew[seat].Y + 1, seat);
        }

        // Whatever it held falls where it stands. Coins go back in the purse.
        void Spill(ref Foe f, ref Mind mind)
        {
            if (mind.Coins > 0) Earn(mind.Coins);
            if (mind.Count > 0)
            {
                if (run.Piles.Count == RunState.MostPiles) run.Piles.RemoveAt(0);
                run.Piles.Add(new Pile { Ware = mind.Loot, Count = mind.Count, At = f.At, Y = f.Y });
            }
            mind.Loot = Ware.None;
            mind.Count = mind.Coins = 0;
        }

        // ------------------------------------------------------------ two on one chain

        // Sweep the moving body against its living partner, including
        // during a lunge. A pair already too close on restore can separate.
        bool AcrossMate(in Foe f, Point to, int mate, float radius)
        {
            ref var other = ref run.Foes[mate];
            Point offset = other.At - f.At, move = to - f.At;
            var body = Foes.Card(other.Kind);
            float along = offset.Dot(move);
            if (along <= 0 || MathF.Abs(other.Y - f.Y) > body.Height) return false;
            float gap = radius + body.Radius;
            return (offset - move * MathF.Min(1, along / move.Squared)).Squared < gap * gap;
        }

        void Haul(ref Foe f, int index)
        {
            int mate = run.Minds[index].Mate;
            if (f.State == FoeState.Fallen)
            {
                if (mate > 0 && run.Foes[mate].State == FoeState.Raise && run.Foes[mate].Timer == 0)
                {
                    f.Health = (short)Math.Max(1, Foes.Card(f.Kind).Health / 2);
                    Enter(ref f, FoeState.Stunned, 24);
                    Enter(ref run.Foes[mate], FoeState.Chase, 180);
                    Tell(VoyageEventKind.Growl, f.At, f.Y + .8f, target: index, value: 70);
                }
                else if (f.Timer == 0 || mate == 0 || !run.Foes[mate].Alive) Enter(ref f, FoeState.Dead, 0);
                return;
            }
            if (mate == 0 || !run.Foes[mate].Alive) { Stalk(ref f, index); return; }
            ref Foe other = ref run.Foes[mate];
            if (other.State == FoeState.Fallen && f.State is not (FoeState.Windup or FoeState.Strike or FoeState.Recover or FoeState.Stunned))
            {
                float gap = f.At.Distance(other.At);
                if (f.State != FoeState.Raise)
                {
                    if (gap > 1.3f) { f.State = FoeState.Chase; f.Timer = 180; Pace(ref f, other.At, Foes.Card(f.Kind).Pace * 1.1f, mate: mate); return; }
                    Enter(ref f, FoeState.Raise, FoeRules.Raising);
                    other.Timer = Math.Max(other.Timer, (short)(FoeRules.Raising + 5));
                    Tell(VoyageEventKind.Tell, f.At, f.Y + .5f, target: index, value: 70);
                }
                Face(ref f, other.At, 6);
                if (f.Timer > 0 && f.Timer % 24 == 0) Tell(VoyageEventKind.Clicked, f.At, f.Y + .5f, value: 45);
                return;
            }
            if (f.State == FoeState.Raise) Enter(ref f, FoeState.Chase, 180);
            // What one has seen, both know.
            if (other.Target >= 0 && f.Target < 0 && f.State is FoeState.Rest or FoeState.Prowl)
            {
                f.Target = other.Target;
                if (plan.Edition >= 3) run.Minds[index].Aim = run.Minds[mate].Aim;
                Enter(ref f, FoeState.Notice, 12);
            }
            // The chain is only so long.
            if (f.State == FoeState.Chase && f.At.Distance(other.At) > FoeRules.Chain)
            {
                if (other.State == FoeState.Chase || index < mate) Pace(ref f, other.At, Foes.Card(f.Kind).Pace, mate: mate);
                return;
            }
            Stalk(ref f, index, mate);
        }

        // ------------------------------------------------------------ blind, and all ears

        void Startle(ref Foe f, int index, Point at)
        {
            ref Mind mind = ref run.Minds[index];
            mind.Aim = at;
            if (f.State is FoeState.Rest or FoeState.Prowl || f.State == FoeState.Notice && f.Timer > 24)
            {
                Enter(ref f, FoeState.Notice, 24);
                Tell(VoyageEventKind.Growl, f.At, f.Y + 1.8f, target: index, value: 70);
            }
        }

        void Listen(ref Foe f, int index)
        {
            var card = Foes.Card(f.Kind);
            ref Mind mind = ref run.Minds[index];
            int heard = -1;
            float best = float.MaxValue;
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                if (din[seat] <= 0) continue;
                float gap = crew[seat].Position.Distance(f.At);
                if (gap > din[seat] || gap >= best || MathF.Abs(crew[seat].Y - f.Y) > 5) continue;
                // Stone swallows half of it.
                if (plan.Edition >= 3 ? Carries(f.At, f.Y, seat, 1) <= 0 :
                    gap > din[seat] * .5f && !Reaches(f, seat, 1.6f)) continue;
                best = gap;
                heard = seat;
            }
            if (heard >= 0) mind.Aim = crew[heard].Position;
            float pace = card.Pace * RunRules.FoePace(run.Threat);
            switch (f.State)
            {
                case FoeState.Windup:
                    if (f.Timer > card.Windup / 3) Face(ref f, mind.Aim, 5);
                    if (f.Timer == 0) Enter(ref f, FoeState.Strike, card.Strike);
                    return;
                case FoeState.Strike:
                case FoeState.Recover:
                case FoeState.Stunned:
                    f.Target = -1;
                    Blow(ref f, index, FoeState.Chase);
                    if (f.State == FoeState.Chase) Enter(ref f, FoeState.Notice, 50);
                    return;
                case FoeState.Notice:
                    if (mind.Aim.Squared > 0) Face(ref f, mind.Aim, 6);
                    if (heard >= 0 && f.Timer < 30)
                    {
                        if (best < card.Reach && Reaches(f, heard, 1.4f)) { Wind(ref f, index, 1.8f, 70); return; }
                        f.Timer = Math.Min(f.Timer, (short)8);
                    }
                    if (f.Timer > 0) return;
                    if (heard < 0 && f.At.Distance(mind.Aim) < 1.6f) { mind.Aim = default; Enter(ref f, FoeState.Prowl, 0); }
                    else Enter(ref f, FoeState.Chase, 210);
                    return;
                case FoeState.Chase:
                    // It goes to the sound. Whoever made it may have moved on.
                    float left = f.At.Distance(mind.Aim);
                    if (left < card.Reach && (heard >= 0 || Beside(f.At, 1.5f) >= 0) && contacts.Clear(f.At, f.Y + 1, mind.Aim, f.Y + 1))
                    {
                        Face(ref f, mind.Aim, 8);
                        if (left < .6f || (mind.Aim - f.At).Unit.Dot(Point.Forward(f.Yaw)) > .8f) Wind(ref f, index, 1.8f, 70);
                        return;
                    }
                    if (left < 1 || f.Timer == 0) { Enter(ref f, FoeState.Notice, 60); return; }
                    if (heard >= 0) f.Timer = 210;
                    Pace(ref f, left < 9 && contacts.Clear(f.At, f.Y + .7f, mind.Aim, Floor(mind.Aim) + .7f) ? mind.Aim : Waypoint(f.At, mind.Aim), pace);
                    return;
            }
            if (heard >= 0) { Startle(ref f, index, mind.Aim); return; }
            // On its rounds, slowly, tapping as it goes.
            if (mind.Clock > 0) mind.Clock--;
            else { mind.Clock = 78; Tell(VoyageEventKind.Clicked, f.At, f.Y + 1.6f, value: 40); }
            Point post = Circuit(f, index, 11);
            f.State = f.At.Distance(post) > .8f ? FoeState.Prowl : FoeState.Rest;
            if (f.State == FoeState.Prowl) Pace(ref f, Waypoint(f.At, post), pace * .3f);
        }

        // Home, then a neighbouring court, then home again.
        Point Circuit(in Foe f, int index, int seconds)
        {
            int beat = run.Ticks / (seconds * Rules.Hz) + index;
            if (f.Home < 0 || beat % 2 == 0) return f.Anchor;
            for (int k = 0; k < 4; k++)
            {
                int way = (k + beat / 2) % 4;
                if (!plan.Maze.Open(f.Home, way) || Shut(f.Home, way)) continue;
                int next = plan.Maze.Beside(f.Home, way);
                if (!Sheltered(plan.Maze.Bays[next].At, 4)) return plan.Maze.Bays[next].At;
            }
            return f.Anchor;
        }

        // ------------------------------------------------------------ in the water

        void Lurk(ref Foe f, int index)
        {
            var card = Foes.Card(f.Kind);
            int seat = Beside(f.Anchor, FoeRules.Sump + 3);
            switch (f.State)
            {
                case FoeState.Windup:
                    if (f.Target >= 0 && f.Timer > card.Windup / 3) Face(ref f, crew[f.Target].Position, 4);
                    if (f.Timer == 0)
                    {
                        Enter(ref f, FoeState.Strike, card.Strike);
                        Tell(VoyageEventKind.Thrust, f.At, f.Y + .6f, target: index, value: 80);
                    }
                    return;
                case FoeState.Strike:
                    Lunge(ref f, card);
                    Maul(ref f, card.Radius + Mechanics.SailorRadius + .45f, card.Harm);
                    if (f.Timer == 0) Enter(ref f, FoeState.Recover, card.Recover);
                    return;
                case FoeState.Recover:
                case FoeState.Stunned:
                    // Out of the water it can only gape, until it has slid back.
                    if (f.Timer == 0) Enter(ref f, FoeState.Flee, 60);
                    return;
                case FoeState.Flee:
                    if (f.At.Distance(f.Anchor) > .6f && f.Timer > 0) { Pace(ref f, f.Anchor, 3.2f, true); return; }
                    Enter(ref f, FoeState.Sunk, 45);
                    return;
            }
            f.Target = (sbyte)seat;
            if (seat < 0)
            {
                if (f.At.Distance(f.Anchor) > .3f) Pace(ref f, f.Anchor, 1);
                f.State = FoeState.Sunk;
                return;
            }
            // It keeps under whoever walks the edge. The ripple gives it away.
            Point d = crew[seat].Position - f.Anchor;
            Point under = f.Anchor + d.Unit * MathF.Min(FoeRules.Sump - .7f, d.Length);
            Face(ref f, crew[seat].Position, 5);
            if (f.At.Distance(under) > .15f) { float yaw = f.Yaw; Pace(ref f, under, card.Pace); f.Yaw = yaw; }
            f.State = FoeState.Sunk;
            float gap = crew[seat].Position.Distance(f.At);
            if (f.Timer > 0 || gap > card.Reach || MathF.Abs(crew[seat].Y - f.Y) > 1.6f || !Reaches(f, seat, .8f)) return;
            Wind(ref f, index, .4f, 65);
        }

        // ------------------------------------------------------------ on the wall

        void Crawl(ref Foe f, int index)
        {
            var card = Foes.Card(f.Kind);
            ref Mind mind = ref run.Minds[index];
            switch (f.State)
            {
                case FoeState.Rest when !f.Woken:
                case FoeState.Prowl when !f.Woken:
                    Enter(ref f, FoeState.Flee, 200);
                    return;
                case FoeState.Cling:
                    f.Y = Floor(plan.Edition >= 3 ? f.At : f.Anchor) + FoeRules.Perch;
                    int seat = Beside(f.At, card.Reach + .6f);
                    if (seat < 0 || !Reaches(f, seat, -.3f) || f.Timer > 0) return;
                    f.Target = (sbyte)seat;
                    Wind(ref f, index, 0, 60);
                    return;
                case FoeState.Windup when f.Y > Floor(f.At) + 1:
                    if (f.Timer > 0) return;
                    mind.Aim = f.Target >= 0 ? Short(f.At, crew[f.Target].Position, Touch(f.Kind)) : f.At + Point.Forward(f.Yaw) * 2;
                    Point d = mind.Aim - f.At;
                    if (d.Length > card.Reach + 1) mind.Aim = f.At + d.Unit * (card.Reach + 1);
                    Enter(ref f, FoeState.Leap, 11);
                    return;
                case FoeState.Leap:
                    // Down in an arc onto the place it chose.
                    Point step = (mind.Aim - f.At) * (1f / (f.Timer + 1));
                    if (contacts.Clear(f.At, f.Y + .3f, f.At + step, f.Y + .3f, .2f) && !Boxed(f.At, f.At + step)) { f.At += step; if (step.Squared > .0001f) f.Yaw = step.Yaw; }
                    float floor = Floor(f.At);
                    f.Y = floor + (f.Y - floor) * f.Timer / (f.Timer + 1f);
                    if (f.Timer > 2) return;
                    Maul(ref f, card.Radius + Mechanics.SailorRadius + .45f, card.Harm, -2);
                    if (f.Timer > 0) return;
                    f.Y = floor;
                    Enter(ref f, FoeState.Recover, card.Recover);
                    mind.Clock = 9 * Rules.Hz;
                    Tell(VoyageEventKind.Impact, f.At, f.Y, target: index, value: 45);
                    return;
                case FoeState.Flee:
                    // Back to its own piece of wall, and up it.
                    if (f.Target >= 0) f.Target = -1;
                    if (plan.Edition >= 3)
                    {
                        // Expiring a retreat timer cannot clear a wall or a
                        // closed grille. Wait on this side until it is passable.
                        if (f.At.Distance(f.Anchor) > .12f)
                        {
                            Pace(ref f, Waypoint(f.At, f.Anchor), card.Pace);
                            return;
                        }
                    }
                    else
                    {
                        if (f.At.Distance(f.Anchor) > .35f && f.Timer > 0 && Pace(ref f, Waypoint(f.At, f.Anchor), card.Pace)) return;
                        if (f.At.Distance(f.Anchor) < .6f || f.Timer == 0) f.At = f.Anchor;
                    }
                    f.Y = MathF.Min(f.Y + 2.6f * Rules.Seconds, Floor(f.At) + FoeRules.Perch);
                    if (f.Y >= Floor(f.At) + FoeRules.Perch - .01f) Enter(ref f, FoeState.Cling, 40);
                    return;
            }
            if (mind.Clock > 0) mind.Clock--;
            if (!f.Woken && mind.Clock == 0 && f.State == FoeState.Chase && f.At.Distance(f.Anchor) < 14) { Enter(ref f, FoeState.Flee, 200); return; }
            Stalk(ref f, index);
        }

        // ------------------------------------------------------------ calls the others

        void Wail(ref Foe f, int index)
        {
            var card = Foes.Card(f.Kind);
            switch (f.State)
            {
                case FoeState.Windup:
                    if (f.Target >= 0) Face(ref f, LastKnown(f, index), 3);
                    if (f.Timer == card.Windup / 2) Tell(VoyageEventKind.Tell, f.At, f.Y + 1.5f, target: index, value: 75);
                    if (f.Timer > 0) return;
                    Tell(VoyageEventKind.Growl, f.At, f.Y + 1.5f, target: index, value: 110);
                    if (f.Target >= 0) Draw(f.At, 32, f.Target);
                    Enter(ref f, FoeState.Summon, 22);
                    return;
                case FoeState.Summon:
                case FoeState.Recover:
                case FoeState.Stunned:
                    if (f.Timer == 0) Enter(ref f, FoeState.Flee, 6 * Rules.Hz);
                    return;
                case FoeState.Flee:
                    int near = plan.Edition < 3 ? Closest(f.At) : Notice(f, card.Sight);
                    if (f.Timer == 0 || near < 0) { Enter(ref f, FoeState.Prowl, 0); return; }
                    Point away = Retreat(f, crew[near].Position);
                    if (f.At.Distance(crew[near].Position) < 13) Pace(ref f, away, card.Pace);
                    else Face(ref f, crew[near].Position, 5);
                    return;
                case FoeState.Notice:
                    if (f.Target >= 0) Face(ref f, LastKnown(f, index), 7);
                    if (f.Timer == 0) Wind(ref f, index, 1.5f, 45);
                    return;
                case FoeState.Chase:
                    Enter(ref f, FoeState.Notice, 10);
                    return;
            }
            Stalk(ref f, index);
        }

        // The neighbouring court that is furthest from somebody.
        Point Retreat(in Foe f, Point from)
        {
            int bay = plan.Maze.Find(f.At);
            if (bay < 0) return f.At + (f.At - from).Unit * 4;
            Point best = plan.Maze.Bays[bay].At + (plan.Maze.Bays[bay].At - from).Unit * 3.5f;
            float most = best.Distance(from) - 1;
            for (int way = 0; way < 4; way++)
            {
                if (!plan.Maze.Open(bay, way) || Shut(bay, way)) continue;
                Point there = plan.Maze.Bays[plan.Maze.Beside(bay, way)].At;
                if (there.Distance(from) <= most) continue;
                most = there.Distance(from);
                best = there;
            }
            return best;
        }

        // ------------------------------------------------------------ keeps one door

        // The shield is up until it commits to a blow, and only ever in front.
        bool Shielded(in Foe f, Point from) =>
            f.State is not (FoeState.Strike or FoeState.Recover or FoeState.Stunned) &&
            (from - f.At).Dot(Point.Forward(f.Yaw)) > FoeRules.Shield * from.Distance(f.At);

        void Ward(ref Foe f, int index)
        {
            var card = Foes.Card(f.Kind);
            if (Blow(ref f, index, FoeState.Chase, 2.4f))
            {
                if (f.State == FoeState.Chase) f.Timer = 16;
                if (f.State == FoeState.Strike && f.Timer == card.Strike - 1) Tell(VoyageEventKind.Thrust, f.At, f.Y + 1.2f, target: index, value: 90);
                return;
            }
            int seat = -1;
            float best = f.State == FoeState.Chase ? 9 : 6.5f;
            for (int i = 0; i < Rules.Crew; i++)
            {
                float gap = crew[i].Position.Distance(f.Anchor);
                if (Quarry(i) && gap < best && MathF.Abs(crew[i].Y - f.Y) < 3 && Reaches(f, i, 1.5f)) { best = gap; seat = i; }
            }
            f.Target = (sbyte)seat;
            if (seat < 0)
            {
                // Back to the door. It never goes looking.
                if (f.At.Distance(f.Anchor) > .4f) { f.State = FoeState.Prowl; Pace(ref f, f.Anchor, card.Pace * .7f); }
                else { f.State = FoeState.Rest; if (Lookout(index, out float yaw)) Face(ref f, f.At + Point.Forward(yaw), 2); }
                return;
            }
            Point prey = crew[seat].Position;
            if (f.State is FoeState.Rest or FoeState.Prowl)
            {
                Enter(ref f, FoeState.Notice, 24);
                Tell(VoyageEventKind.Growl, f.At, f.Y + 1.6f, target: index, value: 60);
            }
            Face(ref f, prey, 2.2f);
            if (f.State == FoeState.Notice) { if (f.Timer == 0) Enter(ref f, FoeState.Chase, 10); return; }
            f.State = FoeState.Chase;
            float reach = prey.Distance(f.At);
            if (reach < card.Reach && f.Timer == 0 && (prey - f.At).Unit.Dot(Point.Forward(f.Yaw)) > .8f) { Wind(ref f, index, 1.6f, 70); return; }
            Point goal = f.Anchor + (prey - f.Anchor).Unit * MathF.Min(FoeRules.Leash, prey.Distance(f.Anchor));
            if (reach < 1.5f || goal.Distance(f.At) < .2f) return;
            float facing = f.Yaw;
            Pace(ref f, goal, card.Pace);
            f.Yaw = facing; // it sidles, and turns no faster for walking
        }

        bool Lookout(int index, out float yaw)
        {
            int n = 2;
            yaw = float.NaN;
            foreach (var lair in plan.Lairs)
            {
                if (lair.Woken) continue;
                if (n++ == index) { yaw = lair.Yaw; break; }
            }
            return !float.IsNaN(yaw);
        }

        // ------------------------------------------------------------ bursts

        void Swell(ref Foe f, int index)
        {
            var card = Foes.Card(f.Kind);
            switch (f.State)
            {
                case FoeState.Windup:
                    if (f.Target >= 0) Pace(ref f, LastKnown(f, index), card.Pace * .4f);
                    if (f.Timer == 0) Burst(ref f, index);
                    return;
                case FoeState.Chase:
                    if (f.Target >= 0 && crew[f.Target].Position.Distance(f.At) < card.Reach && Reaches(f, f.Target, .6f))
                    {
                        Wind(ref f, index, .8f, 60);
                        return;
                    }
                    break;
            }
            Stalk(ref f, index);
        }

        void Burst(ref Foe f, int index)
        {
            Tell(VoyageEventKind.Burst, f.At, f.Y + .6f, target: 4, value: 80);
            Sound(f.At, 16);
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                float gap = crew[seat].Position.Distance(f.At);
                if (gap > 2.5f || MathF.Abs(crew[seat].Y - f.Y) > 2 || !Reaches(f, seat, .6f)) continue;
                if (Hurt(seat, Foes.Card(f.Kind).Harm, (byte)f.Kind, f.At)) Of(seat).Fever = (byte)Math.Max(1, (int)Of(seat).Fever);
            }
            Leave(PerilKind.Cloud, f.Kind, f.At, f.Y);
            Enter(ref f, FoeState.Dead, 0);
        }

        // ------------------------------------------------------------ waits to be opened

        void Gape(ref Foe f, int index)
        {
            var card = Foes.Card(f.Kind);
            if (f.State is FoeState.Rest or FoeState.Prowl)
            {
                if (f.At.Distance(f.Anchor) > .4f) { f.State = FoeState.Prowl; Pace(ref f, f.Anchor, card.Pace); return; }
                f.State = FoeState.Rest;
                if (Lookout(index, out float yaw)) Face(ref f, f.At + Point.Forward(yaw), 4);
                int seat = Beside(f.At, 2.1f);
                if (seat < 0 || !Reaches(f, seat, .6f)) return;
                f.Target = (sbyte)seat;
                Enter(ref f, FoeState.Notice, 14);
                Tell(VoyageEventKind.Growl, f.At, f.Y + .6f, target: index, value: 55);
                return;
            }
            // It does not go far from where it was left.
            if (f.State == FoeState.Chase && (f.Target < 0 || crew[f.Target].Position.Distance(f.Anchor) > 7)) { f.Target = -1; Enter(ref f, FoeState.Prowl, 0); return; }
            Stalk(ref f, index);
        }

        // ------------------------------------------------------------ being hit

        // What a wound does besides hurting. Returns whether that settles what it does next.
        bool Flinch(ref Foe f, int index, int harm)
        {
            switch (f.Kind)
            {
                case FoeKind.Pilferer:
                    if (run.Minds[index].Laden) Spill(ref f, ref run.Minds[index]);
                    Enter(ref f, FoeState.Stunned, 16);
                    return true;
                case FoeKind.Crier when f.State == FoeState.Windup:
                    Enter(ref f, FoeState.Stunned, 30);
                    return true;
                case FoeKind.Tethered when f.State == FoeState.Raise:
                    Enter(ref f, FoeState.Stunned, 14);
                    return true;
                case FoeKind.Crawler when f.Y > Floor(f.At) + .5f:
                    // Anything thrown at it brings it down on its back.
                    f.Y = Floor(f.At);
                    run.Minds[index].Clock = 9 * Rules.Hz;
                    Enter(ref f, FoeState.Stunned, 45);
                    Tell(VoyageEventKind.Impact, f.At, f.Y, target: index, value: 50);
                    return true;
                case FoeKind.Lurker when f.State is FoeState.Recover or FoeState.Stunned or FoeState.Flee:
                case FoeKind.Doorward:
                    return true;
                case FoeKind.Listener:
                    if (f.State is FoeState.Rest or FoeState.Prowl) Startle(ref f, index, f.At + Point.Forward(f.Yaw));
                    return true;
                default: return false;
            }
        }

        // Returns whether what looked like the end was not.
        bool Unfinished(ref Foe f, int index)
        {
            ref Mind mind = ref run.Minds[index];
            switch (f.Kind)
            {
                case FoeKind.Pilferer:
                    if (mind.Laden) Spill(ref f, ref mind);
                    return false;
                case FoeKind.FeverSac:
                    if (f.State != FoeState.Dead) Leave(PerilKind.Cloud, f.Kind, f.At, f.Y);
                    return false;
                case FoeKind.Tethered:
                    if (mind.Mate == 0) return false;
                    ref Foe other = ref run.Foes[mind.Mate];
                    if (!other.Alive) return false;
                    if (other.State == FoeState.Fallen) { Enter(ref other, FoeState.Dead, 0); return false; }
                    f.Health = 1;
                    Enter(ref f, FoeState.Fallen, FoeRules.Lying);
                    Tell(VoyageEventKind.Felled, f.At, f.Y + .6f, target: index, value: 50);
                    return true;
                default: return false;
            }
        }
    }
}
