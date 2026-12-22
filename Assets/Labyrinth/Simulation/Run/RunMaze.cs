using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // What the maze itself does to whoever walks it.
    public sealed partial class Expedition
    {
        // The engine knows the land and its walls. This adds what the run has
        // built between them to every line of sight and every short step.
        sealed class MazeContacts : IVoyageContacts, IVoyageWorldLifetime
        {
            readonly IVoyageContacts inner;
            readonly Expedition game;
            internal MazeContacts(IVoyageContacts inner, Expedition game) { this.inner = inner; this.game = game; }
            public void Bind(IIsland island, MotionFrame start) => inner.Bind(island, start);
            public void Solve(MotionFrame motion, ContactReport report) => inner.Solve(motion, report);
            public void Dispose() => inner.Dispose();
            public void Unbind() => (inner as IVoyageWorldLifetime)?.Unbind();
            public bool Clear(Point a, float yA, Point b, float yB, float radius = 0) => inner.Clear(a, yA, b, yB, radius) &&
                (game.run == null || !game.plan.Built.Crosses(a, yA, b, yB, game.run, game.run.Ticks, radius));
        }

        bool Snared(int seat) => plan.Edition > 1 && run.Snared(seat);

        bool InMaze(int seat, out int bay)
        {
            bay = crew[seat].Active ? plan.Maze.Find(crew[seat].Position) : -1;
            return bay >= 0;
        }

        partial void StepMaze()
        {
            StepBoards();
            StepRisers();
            StepTurning();
            StepLibrary();
            StepFlood();
            StepFolk();
            StepWaves();
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                if (run.Snare[seat] > 0) run.Snare[seat]--;
                if ((run.Ticks + seat) % RunRules.FireBeat == 0 && crew[seat].Active && run.Mending(seat, crew[seat].Position, crew[seat].Moving)) Mend(seat, 1);
                if (!InMaze(seat, out int bay)) { run.Doze[seat] = 0; continue; }
                foreach (var s in plan.Stakes)
                {
                    Sailor p = crew[seat];
                    if (MathF.Abs(p.Position.X - s.At.X) > s.Half.X || MathF.Abs(p.Position.Z - s.At.Z) > s.Half.Z || p.Y > s.Y + 1.7f) continue;
                    Hurt(seat, byte.MaxValue / 2, (byte)Harm.Stakes, default, pierce: true);
                }
                if (Of(seat).Climb == 0) Brave(seat, bay);
            }
            SwingAxes();
        }

        // ------------------------------------------------------------ solids

        Point AroundBuilt(BodyId id, Body body, Point velocity)
        {
            bool cargo = id == BodyId.Tideglass;
            if (cargo && Carrier >= 0 && Of(Carrier).Climb > 0 || !cargo && Of((int)id).Climb > 0) return default;
            float girth = cargo ? Harbor.CargoRadius : Mechanics.SailorRadius;
            float high = body.Y + (cargo ? Harbor.CargoHalfHeight * 2 : Mechanics.SailorHeight);
            return plan.Built.Slide(body.Position, body.Y, high, girth, velocity, run, run.Ticks, cargo ? .1f : Buildings.Step);
        }

        // A foe looks for something lower than its knee as well. One that a
        // blow or a leap has put inside something may always walk out of it.
        bool Boxed(Point from, Point to) => plan.Edition > 1 && plan.Built.All.Count > 0 &&
            plan.Built.Crosses(from, Floor(from) + .5f, to, Floor(to) + .5f, run, run.Ticks, .28f) &&
            !plan.Built.Inside(from, Floor(from), Floor(from) + 1, .2f, run, run.Ticks);

        // How far a moving platform takes whoever stands on it this tick.
        Point Ride(in Body b)
        {
            if (run == null || plan.Edition < 2 || !b.On(Support.Other)) return default;
            plan.Built.Footing(b.Position, b.Y, run, run.Ticks - 1, out int i);
            return i < 0 || plan.Built.All[i].Period == 0 ? default : plan.Built.All[i].Shift(run.Ticks) - plan.Built.All[i].Shift(run.Ticks - 1);
        }

        // Set feet and dropped things down on what the run has built. The
        // solver only knows the ground beneath it.
        Body CheckBuilt(BodyId id, in BodyDrive drive, Body result)
        {
            if (run == null || plan.Edition < 2 || id >= BodyId.Barrel || !result.Active) return result;
            bool cargo = id == BodyId.Tideglass;
            int seat = cargo ? Carrier : (int)id;
            if (seat >= 0 && run.Haul[seat] > 0 && Of(seat).Climb > 0 && Of(seat).ClimbTo >= 0)
            {
                // On the ladder, over the wall or on the rope.
                if (cargo)
                {
                    // Slung on the back, so it hangs clear of the stone they
                    // climb whichever way they look. Held out in front it
                    // would be in the wall, and out of reach.
                    Body by = bodies[seat];
                    Spot far = plan.Spots[Of(seat).ClimbTo], near = plan.Spots[far.Link];
                    Point over = (far.At - near.At).Unit;
                    float side = Rules.Clamp((by.Position - (far.At + near.At) * .5f).Dot(over), -1, 1);
                    return new Body(by.Position + over * (side * .55f), by.Y + Harbor.GripHeight, result.Yaw);
                }
                plan.Carry(Of(seat).ClimbTo, 1 - Of(seat).Climb / (float)run.Haul[seat], out Point at, out float height);
                return new Body(at, height, result.Yaw, support: Support.Other);
            }
            Body start = drive.Start;
            if (plan.Maze.Find(result.Position) < 0) return result;
            if (cargo && Grip != Grip.Free) return result;
            // Never end a step inside something solid. Who already leaned over
            // it and only came down beside it, off a stair say, is let through:
            // the next stride leads them out. Held back, they would stand there
            // for good.
            float sunk = MathF.Min(start.Y, result.Y);
            if (plan.Built.Inside(result.Position, result.Y, result.Y + drive.Height, drive.Radius - .06f, run, run.Ticks) &&
                !plan.Built.Inside(start.Position, sunk, sunk + drive.Height, drive.Radius - .06f, run, run.Ticks))
                result = new Body(start.Position, result.Y, result.Yaw, default, result.Vertical, result.Support);
            float top = plan.Built.Footing(result.Position, start.Y, run, run.Ticks, out int i);
            bool held = start.On(Support.Other) && start.Vertical > -.6f;
            bool lands = i >= 0 && (result.Y <= top + .002f || held && drive.Vertical <= .01f && result.Y <= top + Buildings.Step);
            if (!cargo && (lands || result.Support != Support.None) && start.Vertical < -5 && result.Vertical > start.Vertical * .5f || !cargo && lands && start.Vertical < -5)
                Fell(seat, start.Vertical);
            return !lands ? result : new Body(result.Position, top, result.Yaw, cargo ? result.Velocity * .7f : result.Velocity, 0, Support.Other);
        }

        // Three metres is a jolt. Every metre after that is half a heart.
        void Fell(int seat, float speed)
        {
            float drop = speed * speed / (2 * 9.81f);
            if (drop < RunRules.SafeDrop) return;
            Hurt(seat, 1 + (int)((drop - RunRules.SafeDrop) / RunRules.HeartDrop), (byte)Harm.Fall, default, pierce: true);
        }

        // ------------------------------------------------------------ ways

        // False when the ordinary rules should answer instead.
        bool MazeHint(in Spot s, int i, bool loaded, out RunHint hint)
        {
            hint = RunHint.None;
            switch (s.Kind)
            {
                case SpotKind.Ladder:
                    bool wall = s.Arg < 2 && plan.Spots[s.Link].Arg < 2;
                    if (run.Has(i, RunState.Opened)) hint = loaded && !wall ? RunHint.None : RunHint.Climb;
                    else if (!loaded) hint = s.Arg == 1 ? RunHint.LetDown : RunHint.DrawnUp;
                    return true;
                case SpotKind.Swing:
                    hint = loaded ? RunHint.None : RunHint.SwingOver;
                    return true;
                default:
                    if (run.Turned || loaded) return false;
                    hint = RunHint.NeedTurn;
                    return true;
            }
        }

        void LetDown(in Spot s, int i, int seat)
        {
            run.Spots[i] |= RunState.Opened;
            run.Spots[s.Link] |= RunState.Opened;
            Tell(VoyageEventKind.Moving, s.At, s.Y + 1, seat);
            Tell(VoyageEventKind.Dropped, plan.Spots[s.Link].At, plan.Spots[s.Link].Y, seat);
        }

        void Mount(int seat, int to, bool ladder = false)
        {
            Vital v = Of(seat);
            int ticks = plan.Haul(to);
            if (HeldBy(seat)) ticks = Math.Min(250, ticks * 3 / 2);
            if (ladder) ticks /= 2;
            v.Climb = (byte)ticks;
            v.ClimbTo = (short)to;
            run.Haul[seat] = (short)ticks;
            Tell(VoyageEventKind.Foot, crew[seat].Position, crew[seat].Y + .5f, seat, value: 3);
        }

        // Rotten boards take one person, briefly. Somebody lays them again
        // when nobody is looking.
        void StepBoards()
        {
            for (int i = 0; i < plan.Built.All.Count; i++)
            {
                if (i == 0 && plan.Boards == 0) return;
                var b = plan.Built.All[i];
                if (b.Kind != BuiltKind.Trap) continue;
                ref byte state = ref run.Boards[b.Key];
                if (state == 0)
                {
                    for (int seat = 0; seat < Rules.Crew; seat++)
                    {
                        Sailor p = crew[seat];
                        if (!p.Active || b.Gap(p.Position) > .05f || MathF.Abs(p.Y - b.Top) > .2f) continue;
                        state = 1;
                        Tell(VoyageEventKind.Clicked, b.At, b.Top, seat, value: 55);
                        break;
                    }
                }
                else if (state < RunState.BoardGone)
                {
                    if (++state == RunState.BoardGives) Tell(VoyageEventKind.Impact, b.At, b.Top, value: 80);
                    run.BoardRest[b.Key] = 90;
                }
                else if (run.Ticks % 15 == 0)
                {
                    if (run.BoardRest[b.Key] > 0) run.BoardRest[b.Key]--;
                    else if (!Watched(b.At, 13)) state = 0;
                }
            }
        }

        void StepRisers()
        {
            if (!run.Awake) return;
            for (int i = 0; i < plan.Risers.Count; i++)
            {
                var r = plan.Risers[i];
                ref byte up = ref run.Rises[i];
                if (up == Riser.Rise || run.AwakeTicks < r.Delay * Rules.Hz) continue;
                if (up == 0)
                {
                    bool under = r.Under(this[BodyId.Tideglass].Position, 1.2f);
                    for (int seat = 0; seat < Rules.Crew; seat++) under |= crew[seat].Occupied && r.Under(crew[seat].Position, 1.2f);
                    for (int k = 0; k < run.FoeCount; k++) under |= run.Foes[k].Alive && r.Under(run.Foes[k].At, .8f);
                    if (under) continue;
                    Tell(VoyageEventKind.Moving, r.At, r.Y, value: 95);
                }
                // Nobody has time to get under it once it moves.
                up = (byte)Math.Min(Riser.Rise, up + 2);
                if (up == Riser.Rise) Tell(VoyageEventKind.Stopped, r.At, r.Y, value: 90);
            }
        }

        // Quarters are counted for whoever walks round. The way back undoes
        // them, and nobody is ever moved.
        void StepTurning()
        {
            if (plan.Turning < 0) return;
            if (run.Turned)
            {
                if (run.Door < RunState.DoorOpen) run.Door++;
                return;
            }
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                Point d = crew[seat].Position - plan.TurningAt;
                if (!crew[seat].Active || MathF.Max(MathF.Abs(d.X), MathF.Abs(d.Z)) > 6 || MathF.Abs(crew[seat].Y - plan.Spots[plan.Turning].Y) > 3) { run.Quarter[seat] = 0; continue; }
                // One to four, with the sun, which is from +Z towards +X.
                byte now = (byte)(1 + (d.X >= 0 ? d.Z >= 0 ? 0 : 1 : d.Z < 0 ? 2 : 3));
                byte was = run.Quarter[seat];
                run.Quarter[seat] = now;
                if (was == 0 || was == now) continue;
                int step = (now - was + 4) % 4;
                if (step == 2) continue;
                int turn = (step == 1 ? 1 : -1) * Math.Sign(plan.Laps);
                run.Round = (sbyte)Rules.Clamp(run.Round + turn, -2, 4 * Math.Abs(plan.Laps));
                if (run.Round > 0 && run.Round % 4 == 0 && turn > 0)
                    Tell(VoyageEventKind.Chimed, plan.TurningAt, crew[seat].Y + 2, target: Math.Min(3, run.Round / 4));
                if (run.Round < 4 * Math.Abs(plan.Laps)) continue;
                run.Turned = true;
                Tell(VoyageEventKind.Unsealed, plan.Spots[plan.Turning].At, crew[seat].Y + 1, seat);
                return;
            }
        }

        // ------------------------------------------------------------ rules

        void StepLibrary()
        {
            bool heard = false;
            int loud = 0;
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                if (!InMaze(seat, out int bay) || plan.AreaOf(bay) != AreaKind.Library) continue;
                heard = true;
                Vital v = Of(seat);
                if (crew[seat].Moving && crew.Intent(seat).Walk.Length > 1.02f) loud += RunRules.HushRun;
                if (v.Swing > 0) loud += RunRules.HushRun;
                if (v.Dodge > 0) loud += RunRules.HushRun;
            }
            if (!heard) { run.Hush = 0; run.Fly = 0; return; }
            bool was = run.Flying(out bool rustled);
            if (run.Fly > 0) run.Fly--;
            else if (!run.Awake)
            {
                run.Hush = (short)Math.Clamp(run.Hush + (loud > 0 ? loud : -RunRules.HushEase), 0, RunRules.HushMost);
                if (run.Hush == RunRules.HushMost) { run.Fly = RunRules.FlyTicks; run.Hush = 0; }
            }
            bool flying = run.Flying(out bool rustle);
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                if (!InMaze(seat, out int bay) || plan.AreaOf(bay) != AreaKind.Library) continue;
                Sailor p = crew[seat];
                if (rustle && !rustled || flying && !was && run.Awake) Tell(VoyageEventKind.Tell, p.Position, p.Y + 3, value: 70);
                // Paper finds whatever moves.
                if (flying && p.Moving && Of(seat).Climb == 0 && run.Ticks % RunRules.PageBeat == 0) Hurt(seat, 1, (byte)Harm.Pages, default);
            }
            // Whatever hunts here learned the rule before anybody else did.
            if ((flying || rustle) && run.Ticks % 10 == 0) Freeze(AreaKind.Library);
        }

        void StepFlood()
        {
            int surge = run.Surge;
            if (surge == 0) return;
            float deep = run.Flood;
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                if (!InMaze(seat, out int bay) || plan.AreaOf(bay) != AreaKind.Flood) continue;
                Sailor p = crew[seat];
                Vital v = Of(seat);
                if (surge == -RunRules.SurgeRoar || surge == 1) Tell(VoyageEventKind.Moving, p.Position, p.Y - 1, value: 90);
                float floor = Floor(p.Position);
                if (surge < 0 || deep < .4f || p.Y > floor + deep - .25f || v.Climb > 0) continue;
                // It runs downhill, takes the light and does not let go.
                float dx = Floor(p.Position + new Point(1, 0)) - Floor(p.Position - new Point(1, 0));
                float dz = Floor(p.Position + new Point(0, 1)) - Floor(p.Position - new Point(0, 1));
                Point down = new Point(-dx, -dz);
                v.Push = (down.Squared < .002f ? Maze.Ways[bay & 3] : down.Unit) * 2.4f;
                v.Lit = false;
                if (surge >= RunRules.SurgeBreath && (surge - RunRules.SurgeBreath) % RunRules.SurgeBeat == 0) Hurt(seat, 1, (byte)Harm.Flood, default, pierce: true);
            }
            if (deep < .5f || run.Ticks % 10 != 0) return;
            Freeze(AreaKind.Flood);
        }

        // What stops a person stops everything else in the same place, so
        // that nobody is asked to stand still and to run.
        void Freeze(AreaKind area)
        {
            for (int i = 0; i < run.FoeCount; i++)
            {
                ref Foe f = ref run.Foes[i];
                if (i != WardenIndex && f.Alive && f.Kind != FoeKind.Moth && f.Kind != FoeKind.Porter && f.State is not (FoeState.Rest or FoeState.Flee) && plan.AreaAt(f.At) == area) Enter(ref f, FoeState.Stunned, 20);
            }
        }

        // One person against whatever their own court keeps.
        void Brave(int seat, int bay)
        {
            Sailor p = crew[seat];
            Vital v = Of(seat);
            bool dozing = false;
            for (int i = 0; i < plan.Hazards.Count; i++)
            {
                var h = plan.Hazards[i];
                Point d = p.Position - h.At;
                if (d.Squared > 36 || MathF.Abs(p.Y - h.Y) > 3) continue;
                switch (h.Kind)
                {
                    case HazardKind.Roots:
                        bool heavy = v.Dodge > 0 || p.Moving && (run.Awake || crew.Intent(seat).Walk.Length > 1.02f);
                        if (!heavy || run.Snare[seat] > 0 || d.Length > h.Reach || p.Y > h.Y + 1) break;
                        run.Snare[seat] = (byte)(run.Loose + RunRules.SnareTicks);
                        v.Dodge = 0;
                        Tell(VoyageEventKind.Moving, h.At, h.Y, value: 55);
                        Hurt(seat, 1, (byte)Harm.Roots, default);
                        break;
                    case HazardKind.Chimney:
                    case HazardKind.Tomb:
                        if (d.Length > h.Reach || p.Moving || !Quarry(seat)) break;
                        dozing = true;
                        int most = run.Awake ? RunRules.DozeAwake : RunRules.Doze;
                        if (run.Nook[seat] != (byte)i) { run.Nook[seat] = (byte)i; run.Doze[seat] = 0; }
                        run.Doze[seat]++;
                        if (run.Doze[seat] == most * 2 / 5) Tell(VoyageEventKind.Clicked, h.At, h.Y + (h.Kind == HazardKind.Tomb ? .8f : 3), value: 70);
                        if (run.Doze[seat] < most) break;
                        run.Doze[seat] = 0;
                        Tell(h.Kind == HazardKind.Tomb ? VoyageEventKind.Growl : VoyageEventKind.Impact, h.At, h.Y + .5f, value: 85);
                        if (h.Kind == HazardKind.Tomb) run.Snare[seat] = (byte)(run.Loose + RunRules.SnareTicks);
                        Hurt(seat, 2, (byte)(h.Kind == HazardKind.Tomb ? Harm.Grave : Harm.Crash), h.At);
                        break;
                    default:
                        if (!Quarry(seat) || run.Still(h.Kind) || !h.Strikes(p.Position, p.Y, Mechanics.SailorRadius, run.Ticks, run.Awake)) break;
                        if (h.Kind == HazardKind.Bells)
                        {
                            if (Hurt(seat, 1, (byte)Harm.Fever, default)) v.Fever = (byte)Math.Max((int)v.Fever, 1);
                        }
                        else if (h.Kind == HazardKind.Window) Hurt(seat, 2, (byte)Harm.Crash, h.At);
                        else if (h.Kind == HazardKind.Axe) Hurt(seat, 3, (byte)Harm.Blade, h.At + h.Along * h.Swing(run.Ticks, run.Awake));
                        else Hurt(seat, 1, (byte)Harm.Blade, h.At);
                        break;
                }
            }
            if (!dozing && run.Doze[seat] > 0) run.Doze[seat] = (short)Math.Max(0, run.Doze[seat] - 3);
            foreach (var h in plan.Hazards)
            {
                if (h.At.Distance(p.Position) > 13 || run.Still(h.Kind) || h.Kind is not (HazardKind.Axe or HazardKind.Window or HazardKind.Bells or HazardKind.Hand)) continue;
                int beat = h.Beat(run.Ticks, run.Awake), period = Hazard.Period(h.Kind, run.Awake);
                if (First(seat, h.At) && h.Kind switch
                {
                    HazardKind.Axe => beat == period / 4 || beat == period * 3 / 4,
                    HazardKind.Window => beat == period - Hazard.Crash - Hazard.Lean || beat == period - Hazard.Crash,
                    HazardKind.Bells => beat == period - Hazard.Breath,
                    _ => beat % 30 == 0
                }) Tell(h.Kind == HazardKind.Window && beat == period - Hazard.Crash ? VoyageEventKind.Impact : h.Kind == HazardKind.Bells ? VoyageEventKind.Burst : VoyageEventKind.Clicked,
                        h.At, h.Y + (h.Kind == HazardKind.Window ? 2.5f : 1), value: 40);
            }
        }

        // Only the nearest of the crew reports a sound, so it is heard once.
        bool First(int seat, Point at)
        {
            for (int i = 0; i < seat; i++) if (crew[i].Active && crew[i].Position.Distance(at) <= 13) return false;
            return true;
        }

        // An axe does not care whom it meets.
        void SwingAxes()
        {
            for (int i = 2; i < run.FoeCount; i++)
            {
                Foe f = run.Foes[i];
                if (!f.Alive || f.State < FoeState.Chase || f.Kind == FoeKind.Porter || (run.Ticks + i) % 3 != 0) continue;
                foreach (var h in plan.Hazards)
                    if (h.Kind is HazardKind.Axe or HazardKind.Hand && !run.Still(h.Kind) && h.At.Distance(f.At) < 5 && f.State != FoeState.Stunned &&
                        h.Strikes(f.At, f.Y, Foes.Card(f.Kind).Radius, run.Ticks, run.Awake)) { Wound(i, h.Kind == HazardKind.Axe ? 4 : 2, -1); break; }
            }
        }
    }
}
