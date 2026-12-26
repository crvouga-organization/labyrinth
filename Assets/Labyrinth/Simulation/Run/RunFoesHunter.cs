using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // The Hunter of the second edition. It follows what it hears, what it sees
    // and any lit lantern, keeps out of sight until somebody turns their back,
    // and remembers the courts where people hid from it. Fire and wounds drive
    // it off, and it comes back stronger. It walks every metre of the way, and
    // it can be heard while it does.
    public sealed partial class Expedition
    {
        // Mind.Step, while it prowls.
        const byte Roaming = 0, Searching = 1, Stalking = 2, Waiting = 3;

        // Each time it has been driven off, up to three.
        int Scars => run.Minds[HunterIndex].Phase;

        // Only earlier editions used a global alarm. Scars already
        // determine how quickly the Hunter walks and how much it can bear.
        bool LegacyAlarm => plan.Edition < 3 && run.Awake;

        Body Track(Body cat)
        {
            Hear(); // It listens before it decides. What was heard a tick ago is not in a save.
            ref Foe f = ref run.Foes[HunterIndex];
            ref Mind mind = ref run.Minds[HunterIndex];
            f.At = cat.Position;
            f.Y = cat.Y;
            f.Yaw = cat.Yaw;
            if (f.Timer > 0) f.Timer--;
            if (mind.Clock > 0) mind.Clock--;
            var card = Foes.Card(FoeKind.Hunter);
            float chase = (LegacyAlarm ? RunRules.HunterAwake : RunRules.HunterChase) * RunRules.FoePace(run.Threat) * (1 + .03f * Scars);
            if (f.Target >= 0 && !Quarry(f.Target)) f.Target = -1;
            Point Ahead(Point goal) => Skirt(cat, Lead(cat.Position, Waypoint(cat.Position, goal)));
            Breathe(f, mind);
            switch (f.State)
            {
                case FoeState.Flee:
                    f.Target = -1;
                    mind.Step = Roaming;
                    if (f.Timer == 0) Enter(ref f, FoeState.Prowl, 0);
                    Point den = Island.Works.Den;
                    return cat.Position.Distance(den) < 2 ? Seek(cat, den, 0) : Seek(cat, Ahead(den), 5.4f, true);
                case FoeState.Notice:
                    if (f.Timer == 0) Enter(ref f, FoeState.Chase, FoeRules.Lost);
                    if (f.Target >= 0 && Sees(f, f.Target, 70)) mind.Aim = crew[f.Target].Position;
                    return Seek(cat, mind.Aim, 0);
                case FoeState.Windup:
                    if (f.Timer == 0)
                    {
                        Enter(ref f, FoeState.Strike, card.Strike);
                        Tell(VoyageEventKind.Growl, f.At, f.Y + 1, target: HunterIndex, value: 80);
                    }
                    if (f.Target >= 0 && f.Timer > 6 && Sees(f, f.Target, 70)) mind.Aim = crew[f.Target].Position;
                    return Seek(cat, f.Timer > 6 ? mind.Aim : cat.Position + Point.Forward(cat.Yaw), 0);
                case FoeState.Strike:
                    Maul(ref f, card.Radius + Mechanics.SailorRadius + .58f, card.Harm);
                    if (f.Timer == 0) Enter(ref f, FoeState.Recover, card.Recover);
                    Point leap = Point.Forward(cat.Yaw);
                    leap *= MathF.Min(card.Lunge / card.Strike, Room(cat.Position, cat.Y, leap, Touch(f.Kind))) * Rules.Hz;
                    return new Body(cat.Position, cat.Y, cat.Yaw, leap, cat.Vertical, cat.Support);
                case FoeState.Recover:
                case FoeState.Stunned:
                    if (f.Timer == 0) Enter(ref f, FoeState.Chase, FoeRules.Lost);
                    return Seek(cat, cat.Position + Point.Forward(cat.Yaw), 0);
                case FoeState.Chase:
                    if (f.Target < 0) { Look(ref f, ref mind, mind.Aim.Squared > 0 ? mind.Aim : cat.Position); break; }
                    Sailor prey = crew[f.Target];
                    bool clear = Sees(f, f.Target, 70);
                    bool heard = !clear && Carries(cat.Position, cat.Y, f.Target, 1.4f) > 0;
                    if ((clear || heard) && (Harbor.OnBoat(prey.Position, Phase) || Harbor.OnShip(prey.Position) || Harbor.OnPier(prey.Position)))
                    {
                        f.Target = -1;
                        return Seek(cat, prey.Position, 0);
                    }
                    if ((clear || heard) && !LegacyAlarm && Sheltered(prey.Position))
                    {
                        // It will not go to a fire. It lies down where it can watch one.
                        Remember(prey.Position);
                        mind.Step = Waiting;
                        mind.Clock = 11 * Rules.Hz;
                        mind.Aim = prey.Position;
                        Enter(ref f, FoeState.Prowl, 0);
                        break;
                    }
                    if (clear || heard) { f.Timer = FoeRules.Lost; mind.Aim = prey.Position; }
                    if (f.Timer == 0)
                    {
                        // Lost them, and it knows about where.
                        Remember(mind.Aim);
                        Look(ref f, ref mind, mind.Aim);
                        break;
                    }
                    float gap = mind.Aim.Distance(cat.Position);
                    if (clear && gap < card.Reach && MathF.Abs(prey.Y - cat.Y) < 1.6f &&
                        (prey.Position - cat.Position).Unit.Dot(Point.Forward(cat.Yaw)) > .8f)
                    {
                        Enter(ref f, FoeState.Windup, card.Windup);
                        Tell(VoyageEventKind.Tell, f.At, f.Y + 1, target: HunterIndex, value: 75);
                        return Seek(cat, prey.Position, 0);
                    }
                    // Out of sight it goes to where it last knew them to be.
                    Point goal = mind.Aim;
                    if (!clear && !heard && gap < 1.5f) f.Timer = (short)Math.Min((int)f.Timer, 24);
                    return Seek(cat, clear && gap < 11 ? Skirt(cat, Lead(cat.Position, goal)) : Ahead(goal), chase, gap < 5);
            }
            return Haunt(cat, ref f, ref mind, Ahead);
        }

        // Before it has made up its mind to run at anybody.
        Body Haunt(Body cat, ref Foe f, ref Mind mind, Func<Point, Point> ahead)
        {
            Point here = cat.Position;
            if (run.Ticks % 6 == 0)
            {
                int seen = Notice(f, Foes.Card(FoeKind.Hunter).Sight * (Clock >= Rules.Dusk ? 1 : .7f));
                if (seen >= 0 && (Harbor.OnPier(crew[seen].Position) || !LegacyAlarm && Sheltered(crew[seen].Position))) seen = -1;
                if (seen >= 0 && mind.Step != Stalking)
                {
                    f.Target = (sbyte)seen;
                    if (LegacyAlarm || crew[seen].Position.Distance(here) < 7) return Rush(cat, ref f, 34);
                    mind.Step = Stalking;
                    mind.Aim = crew[seen].Position;
                    mind.Clock = FoeRules.Patience;
                    Tell(VoyageEventKind.Growl, f.At, f.Y + 1, target: HunterIndex, value: 50);
                }
                else if (seen < 0 && mind.Step != Stalking)
                {
                    int loud = Loudest(here, cat.Y);
                    if (loud >= 0)
                    {
                        // It turns its head first, and then it comes to see.
                        if (mind.Step != Searching) Tell(VoyageEventKind.Growl, f.At, f.Y + 1, target: HunterIndex, value: 42);
                        mind.Step = Searching;
                        mind.Clock = 16 * Rules.Hz;
                        mind.Aim = crew[loud].Position;
                    }
                }
            }
            switch (mind.Step)
            {
                case Stalking:
                {
                    if (f.Target < 0 || !Sees(f, f.Target, 40) || Sheltered(crew[f.Target].Position))
                    {
                        // Once the last glimpse is gone, it can only head to
                        // that corner or follow a sound through an opening.
                        Look(ref f, ref mind, mind.Aim);
                        break;
                    }
                    Sailor p = crew[f.Target];
                    Vital v = Of(f.Target);
                    Point d = p.Position - here;
                    float gap = d.Length;
                    mind.Aim = p.Position;
                    // Being looked at is what it minds. A turned back, full
                    // hands, a fight or a wound is what it has been waiting for.
                    float facing = (d * -1f).Unit.Dot(Point.Forward(p.Yaw));
                    bool watched = facing > .72f;
                    bool chance = gap < 12 && (facing < -.1f || v.Swing > 0 || v.Climb > 0 || v.Health <= 4 || HeldBy(f.Target) || v.Page != Talk.None);
                    if (gap < 5 || chance && mind.Clock < FoeRules.Patience - 50 || mind.Clock == 0) return Rush(cat, ref f, chance ? 30 : 36);
                    if (watched && gap < 15)
                    {
                        // Back round the last corner, still facing them.
                        Body back = Seek(cat, p.Position, 0);
                        Point away = Skirt(cat, here - d.Unit * 2.4f) - here;
                        return new Body(back.Position, back.Y, back.Yaw, away.Unit * 1.9f, back.Vertical, back.Support);
                    }
                    if (gap < 8.5f) return Seek(cat, p.Position, 0);
                    return Seek(cat, gap < 11 ? Skirt(cat, Lead(here, p.Position)) : ahead(mind.Aim), 2.7f);
                }
                case Searching:
                    if (mind.Clock == 0) { mind.Step = Roaming; f.Home = -1; break; }
                    if (here.Distance(mind.Aim) > 1.8f) return Seek(cat, ahead(mind.Aim), 3.3f);
                    // Nobody. It looks into the courts beside this one, the ones it
                    // has learned about first.
                    mind.Aim = Corner(here);
                    return Seek(cat, mind.Aim, 0);
                case Waiting:
                    if (mind.Clock == 0) { mind.Step = Roaming; f.Home = -1; break; }
                    if (Sheltered(here, 4)) return Seek(cat, Skirt(cat, here + (here - mind.Aim).Unit * 3), 2.4f);
                    return Seek(cat, mind.Aim, 0);
            }
            var bays = plan.Maze.Bays;
            if (f.Home < 0 || f.Home >= bays.Count || here.Distance(bays[f.Home].At) < 2.2f || run.Ticks % (50 * Rules.Hz) == 0) f.Home = (short)Errand(here);
            // Nowhere to go means home, and that is no straight line either.
            if (f.Home < 0 && here.Distance(Island.Works.Den) < 2) return Seek(cat, Island.Works.Den, 0);
            return Seek(cat, ahead(f.Home < 0 ? Island.Works.Den : bays[f.Home].At), RunRules.HunterProwl * (1 + .06f * Scars));
        }

        Body Rush(Body cat, ref Foe f, int ticks)
        {
            run.Minds[HunterIndex].Step = Roaming;
            run.Minds[HunterIndex].Aim = crew[f.Target].Position;
            Enter(ref f, FoeState.Notice, ticks);
            Tell(VoyageEventKind.Growl, f.At, f.Y + 1, target: HunterIndex, value: 95);
            return Seek(cat, crew[f.Target].Position, 0);
        }

        void Look(ref Foe f, ref Mind mind, Point at)
        {
            f.Target = -1;
            mind.Step = Searching;
            mind.Clock = 13 * Rules.Hz;
            mind.Aim = at;
            Enter(ref f, FoeState.Prowl, 0);
        }

        // Its breath, for anybody near enough to hear it.
        void Breathe(in Foe f, in Mind mind)
        {
            if (f.State is not (FoeState.Prowl or FoeState.Chase)) return;
            // Breath reflects exertion. The listener's distance only
            // changes transmission in the sound mix.
            int beat = f.State == FoeState.Chase ? 48 : mind.Step == Stalking ? 66 :
                mind.Step == Searching ? 84 : 130;
            if (run.Ticks % beat == 0 && Watched(f.At, 34)) Tell(VoyageEventKind.Growl, f.At, f.Y + 1, target: HunterIndex, value: f.State == FoeState.Chase ? 58 : 34);
        }

        // Hearing range left after travelling through the connecting
        // openings. A call can round a corner. No route through solid
        // stone means no bearing. NextBay leaves the return path in
        // trailBack, so following it needs no per-tick working storage.
        float Carries(Point here, float y, int seat, float sensitivity)
        {
            float reach = din[seat] * sensitivity;
            if (reach <= 0) return 0;
            Sailor p = crew[seat];
            if (Harbor.OnPier(p.Position) || Harbor.OnShip(p.Position) || Harbor.OnBoat(p.Position, Phase)) return 0;
            return Carries(here, y, p.Position, p.Y + 1.35f, reach);
        }

        float Carries(Point here, float y, Point source, float height, float reach)
        {
            float gap = source.Distance(here);
            if (gap >= reach) return 0;
            if (contacts.Clear(here, y + 1.05f, source, height) &&
                (plan.Edition < 3 || !Walled(here, source))) return reach - gap;
            var maze = plan.Maze;
            int from = maze.Find(here), to = maze.Find(source);
            if (from < 0 || to < 0 || from == to) return MathF.Max(0, reach * .45f - gap);
            int next = NextBay(from, to);
            if (next < 0) return 0;
            Point last = here;
            while (reach > 0 && from != to)
            {
                Point edge = (maze.Bays[from].At + maze.Bays[next].At) * .5f;
                reach -= last.Distance(edge) + 1;
                last = edge;
                from = next;
                next = trailBack[from];
            }
            return MathF.Max(0, reach - last.Distance(source));
        }

        int Loudest(Point here, float y)
        {
            int best = -1;
            float most = 0;
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                if (din[seat] <= 0 || !Quarry(seat) || !LegacyAlarm && Sheltered(crew[seat].Position)) continue;
                float over = Carries(here, y, seat, 1.9f);
                if (over > most) { most = over; best = seat; }
            }
            return best;
        }

        // A court that somebody hid in, or was lost in. It keeps the last six,
        // and the newest first.
        void Remember(Point at)
        {
            int bay = plan.Maze.Find(at);
            if (bay < 0 || plan.Maze.Bays[bay].Ring == Ring.Heart) return;
            int from = Array.IndexOf(run.Haunts, (short)(bay + 1));
            if (from < 0) from = run.Haunts.Length - 1;
            for (int i = from; i > 0; i--) run.Haunts[i] = run.Haunts[i - 1];
            run.Haunts[0] = (short)(bay + 1);
        }

        Point Corner(Point here)
        {
            var maze = plan.Maze;
            int from = Math.Max(0, maze.Find(here));
            ulong roll = Rules.Stream(Island.Seed ^ Run, (ulong)run.Ticks);
            foreach (short mark in run.Haunts)
                if (mark > 0 && mark <= maze.Bays.Count && mark - 1 != from && maze.Bays[mark - 1].At.Distance(here) < 30 && roll % 3 != 0 && NextBay(from, mark - 1) >= 0) return maze.Bays[mark - 1].At;
            for (int i = 0; i < 4; i++)
            {
                int way = (int)((roll + (ulong)i) % 4);
                if (maze.Open(from, way) && maze.Find(maze.Bays[from].At + Maze.Ways[way] * Maze.Pitch) is int next && next >= 0 && maze.Bays[next].Ring != Ring.Heart)
                    return maze.Bays[next].At;
            }
            return maze.Bays[from].At;
        }

        // Unalerted patrols revisit remembered hiding places or inspect a
        // junction. Short approaches and exits through dry stone are valuable.
        // An unseen crew cannot bias which side of the wall it patrols.
        int Errand(Point here)
        {
            var bays = plan.Maze.Bays;
            bool roam = Clock >= Rules.Dusk || LegacyAlarm;
            int from = Math.Max(0, plan.Maze.Find(here)), best = -1;
            ulong whim = Rules.Stream(Island.Seed ^ Run, (ulong)run.Ticks + 77) % 100;
            bool Allowed(int bay) => bay >= 0 && bay < bays.Count && bay != from && bays[bay].Depth >= 0 && bays[bay].Ring != Ring.Heart &&
                (roam || bays[bay].Ring == Ring.Stone) && NextBay(from, bay) >= 0;
            if (whim < 45)
            {
                int first = (int)(whim % 6);
                for (int i = 0; i < run.Haunts.Length; i++)
                {
                    int bay = run.Haunts[(first + i) % run.Haunts.Length] - 1;
                    if (Allowed(bay) && bays[bay].At.Distance(here) > 4) return bay;
                }
            }
            float most = float.NegativeInfinity;
            for (int i = 0; i < 24; i++)
            {
                int bay = (int)(Rules.Stream(Island.Seed ^ Run, (ulong)(run.Ticks + i)) % (ulong)bays.Count);
                if (!Allowed(bay)) continue;
                if (whim >= 80) return bay;
                var court = bays[bay];
                float approach = court.At.Distance(here) / Maze.Pitch;
                float climb = MathF.Abs(court.Y - bays[from].Y);
                float score = court.Exits - approach * .32f - climb * .21f;
                if (score > most) { most = score; best = bay; }
            }
            // Shut out of the ring it keeps to, it goes about where it is.
            int den = plan.Maze.Find(Island.Works.Den);
            if (best >= 0 || roam || den < 0 || den == from || NextBay(from, den) >= 0) return best;
            for (int i = 0; i < 24; i++)
            {
                int bay = (int)(Rules.Stream(Island.Seed ^ Run, (ulong)(run.Ticks + i)) % (ulong)bays.Count);
                if (bay != from && bays[bay].Depth >= 0 && bays[bay].Ring != Ring.Heart && NextBay(from, bay) >= 0) return bay;
            }
            return best;
        }

        // Nobody has ever killed it. It can be made to go away and think.
        void Rebuff(ref Foe f)
        {
            ref Mind mind = ref run.Minds[HunterIndex];
            mind.Phase = (byte)Math.Min(3, mind.Phase + 1);
            mind.Step = Roaming;
            mind.Clock = 0;
            f.Health = (short)(Foes.Card(FoeKind.Hunter).Health + 3 * mind.Phase);
            Withdraw(ref f);
            Enter(ref f, FoeState.Flee, LegacyAlarm ? RunRules.HunterAwayLate : RunRules.HunterAway);
            Tell(VoyageEventKind.Growl, f.At, f.Y + 1, target: HunterIndex, value: 100);
        }
    }
}
