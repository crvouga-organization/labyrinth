using System;
using System.Collections.Generic;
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
                (game.run == null || game.plan.Lookout?.Crosses(a, yA, b, yB, radius) != true &&
                    !game.plan.Built.Crosses(a, yA, b, yB, game.run, game.run.Ticks, radius));
        }

        bool Snared(int seat) => plan.Edition > 1 && run.Snared(seat);

        bool InMaze(int seat, out int bay)
        {
            bay = crew[seat].Active ? plan.Maze.Find(crew[seat].Position) : -1;
            return bay >= 0;
        }

        partial void StepMaze()
        {
            if (plan.Edition >= 3 && run.Awake && plan.Curse == Curse.Drowning)
            {
                var glass = this[BodyId.Tideglass];
                ShadeFires(glass.Position, glass.Y + Harbor.CargoHalfHeight);
            }
            StepBoards();
            StepRisers();
            StepTurning();
            StepGraves();
            StepLibrary();
            StepFlood();
            StepFolk();
            if (plan.Edition < 3) StepWaves();
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                if (run.Snare[seat] > 0) run.Snare[seat]--;
                if ((run.Ticks + seat) % RunRules.FireBeat == 0 && crew[seat].Active &&
                    run.Mending(seat, crew[seat].Position, crew[seat].Moving, crew[seat].Y)) Mend(seat, 1);
                if (!InMaze(seat, out int bay)) { run.Doze[seat] = 0; continue; }
                if (Staked(crew[seat].Position, crew[seat].Y)) Hurt(seat, byte.MaxValue / 2, (byte)Harm.Stakes, default, pierce: true);
                if (Of(seat).Climb == 0) Brave(seat, bay);
            }
            SwingAxes();
        }

        // The Drowning glass smothers an exposed hearth while it is
        // close. Keep distant fires and earned puzzle braziers alight.
        void ShadeFires(Point at, float y)
        {
            foreach (int i in plan.Fires)
            {
                var fire = plan.Spots[i];
                if (fire.Kind != SpotKind.Hearth) continue;
                if (plan.ReachesEmbers(fire, at, y, Quench, run)) run.Spots[i] |= RunState.Doused;
                else run.Spots[i] &= unchecked((byte)~RunState.Doused);
            }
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

        // A padded line at half a metre catches everything above 22 cm,
        // including the step the feet already cleared. Place its lower
        // edge at that step, both here and in the search for a way out.
        const float Leg = .28f;
        float Shin => plan.Edition >= 3 ? Buildings.Step : .22f;
        bool Boxed(Point from, Point to)
        {
            if (plan.Edition <= 1 || plan.Built.All.Count == 0) return false;
            float height = Shin + Leg, y = Floor(from);
            // A blow or a leap can leave a body inside a solid. Let it out.
            return plan.Built.Crosses(from, y + height, to, Floor(to) + height, run, run.Ticks, Leg) &&
                !plan.Built.Inside(from, y, y + 1, .2f, run, run.Ticks);
        }

        // The way round whatever stands between a foe and where it is going,
        // as far as the opening of this court. Feeling along a wall leads out
        // of no nook that opens the other way.
        const int Paces = 49;       // quarter metres across a court
        const float Berth = .36f;   // from the middle of a body to a face
        readonly float[] ahead = new float[4];
        readonly bool[] solid = new bool[Paces * Paces];
        readonly short[] trail = new short[Paces * Paces];
        readonly int[] queue = new int[Paces * Paces];

        Point Lead(Point from, Point goal)
        {
            int bay = plan.Edition < 2 ? -1 : plan.Maze.Find(from);
            if (bay < 0) return goal;
            Point c = plan.Maze.Bays[bay].At, to = goal - c;
            if (MathF.Abs(to.X) > 6 || MathF.Abs(to.Z) > 6)
            {
                int d = MathF.Abs(to.X) > MathF.Abs(to.Z) ? to.X > 0 ? 0 : 2 : to.Z > 0 ? 1 : 3;
                if (!plan.Maze.Open(bay, d)) return goal;
                to = Maze.Ways[d] * 5.8f;
            }
            float floor = Floor(from);
            if (Plain(from, floor, c + to, bay)) return goal;
            // Up on a bank or a deck there is only the edge, and the stair.
            if (floor > Island.Sample(from).Y + .4f) return goal;
            // Half metres find nearly every way. A tight one takes a finer look.
            Point at = Lead(from, floor, to, bay, 25, .5f);
            if (at.Equals(from)) at = Lead(from, floor, to, bay, Paces, .25f);
            return at.Distance(from) < .2f ? goal : at;
        }

        Point Lead(Point from, float floor, Point to, int bay, int side, float cell)
        {
            Point c = plan.Maze.Bays[bay].At, corner = c - new Point(6, 6);
            int cells = side * side;
            Point Cell(int i) => corner + new Point(i % side, i / side) * cell;
            // How far out each side can be walked: to the surveyed wall, to
            // whatever fills the opening, or through it.
            for (int k = 0; k < 4; k++)
                ahead[k] = !plan.Maze.Open(bay, k) ? 5.35f - Berth : Closed(bay, k) ? Maze.Pitch * .5f - Fall.Thick - .3f : Maze.Pitch;
            for (int i = 0; i < cells; i++)
            {
                // The corners where the walls meet stick out.
                Point p = Cell(i) - c;
                solid[i] = MathF.Abs(p.X) > 5.35f - Berth && MathF.Abs(p.Z) > 5.35f - Berth;
                for (int k = 0; k < 4 && !solid[i]; k++) solid[i] = p.Dot(Maze.Ways[k]) > ahead[k];
                trail[i] = -1;
            }
            // Everything lower than this is stepped over, as it is by Boxed.
            float shin = floor + Shin, brow = shin + 2 * Leg, berth = cell < .5f ? .3f : Berth;
            void Fill(Point at, Point half, in Built box, bool round)
            {
                at -= corner;
                int x1 = Math.Min(side - 1, (int)MathF.Floor((at.X + half.X) / cell)), z1 = Math.Min(side - 1, (int)MathF.Floor((at.Z + half.Z) / cell));
                for (int z = Math.Max(0, (int)MathF.Ceiling((at.Z - half.Z) / cell)); z <= z1; z++)
                for (int x = Math.Max(0, (int)MathF.Ceiling((at.X - half.X) / cell)); x <= x1; x++)
                {
                    Point p = new Point(x, z) * cell - at;
                    if (round ? p.Squared < half.X * half.X : box.Top == 0 || box.TopAt(p) > shin) solid[z * side + x] = true;
                }
            }
            Point pad = new Point(berth, berth);
            var all = plan.Built.All;
            for (int n = 0; n < all.Count; n++)
                if (MathF.Abs(all[n].At.X - c.X) < 7 + all[n].Half.X && MathF.Abs(all[n].At.Z - c.Z) < 7 + all[n].Half.Z && all[n].Bottom < brow && run.Stands(all[n])) Fill(all[n].At + all[n].Shift(run.Ticks), all[n].Half + pad, all[n], false);
            foreach (var stone in Stones.For(Island, plan).Bodies)
                if (stone.At.Distance(c) < 9 + stone.Radius && stone.Top > shin) Fill(stone.At, new Point(stone.Radius + berth, stone.Radius + berth), default, true);
            foreach (var wall in Piers()) if (wall.At.Distance(c) < 6) Fill(wall.At, wall.Half + pad, default, false);
            if (AtChest(c, 9)) Fill(Island.Works.Chest, Chest.WorldHalf(Island.Works) + pad, default, false);
            // Out from where it wants to be, until every free place knows how
            // far that is.
            int head = 0, tail = 0;
            for (int i = 0; i < cells; i++)
                if (!solid[i] && (Cell(i) - c).Distance(to) < .8f) { trail[i] = 0; queue[tail++] = i; }
            while (head < tail)
            {
                int i = queue[head++], x = i % side, z = i / side;
                void Go(int n) { if (!solid[n] && trail[n] < 0) { trail[n] = (short)(trail[i] + 1); queue[tail++] = n; } }
                if (x > 0) Go(i - 1);
                if (x < side - 1) Go(i + 1);
                if (z > 0) Go(i - side);
                if (z < side - 1) Go(i + side);
            }
            int best = -1;
            for (int i = 0; i < cells; i++)
                if (trail[i] >= 0 && Cell(i).Distance(from) < 1.1f && (best < 0 || trail[i] < trail[best]) && Plain(from, floor, Cell(i), bay)) best = i;
            if (best < 0) return from;
            // As far along it as there is a straight line to.
            for (int i = best, steps = 0; steps < 10 && trail[i] > 0; steps++)
            {
                int x = i % side, z = i / side, less = trail[i] - 1;
                i = x > 0 && trail[i - 1] == less ? i - 1 : x < side - 1 && trail[i + 1] == less ? i + 1 : z > 0 && trail[i - side] == less ? i - side : i + side;
                if (Plain(from, floor, Cell(i), bay)) best = i;
            }
            return Cell(best);
        }

        // The few surveyed walls that stand in the middle of a court.
        List<(Point At, Point Half)> piers;
        RunPlan piersOf;
        List<(Point At, Point Half)> Piers()
        {
            if (piersOf == plan) return piers;
            piers = new List<(Point, Point)>();
            foreach (var wall in Island.Walls)
            {
                int bay = plan.Maze.Find(wall.Center);
                Point d = bay < 0 ? new Point(9, 9) : wall.Center - plan.Maze.Bays[bay].At;
                if (MathF.Abs(d.X) + wall.Half.X < 5.3f && MathF.Abs(d.Z) + wall.Half.Z < 5.3f) piers.Add((wall.Center, wall.Half));
            }
            piersOf = plan;
            return piers;
        }

        bool AtChest(Point p, float pad)
        {
            Point d = p - Island.Works.Chest, half = Chest.WorldHalf(Island.Works);
            return MathF.Abs(d.X) < half.X + pad && MathF.Abs(d.Z) < half.Z + pad;
        }

        // Nothing but floor between two places.
        bool Plain(Point from, float floor, Point to, int bay)
        {
            if (Boxed(from, to)) return false;
            Point d = to - from;
            foreach (var (at, half) in Piers())
            {
                // Where the line comes nearest to it is near enough for a few steps.
                if (at.Distance(from) > 9) continue;
                Point near = from + d * Rules.Clamp((at - from).Dot(d) / MathF.Max(.01f, d.Squared), 0, 1);
                int cuts = (int)MathF.Ceiling(d.Length * 4);
                for (int i = 1; i <= cuts && near.Distance(at) < half.X + half.Z + 1; i++)
                {
                    Point p = from + d * (i / (float)cuts) - at;
                    if (MathF.Abs(p.X) < half.X + .28f && MathF.Abs(p.Z) < half.Z + .28f) return false;
                }
            }
            bool heart = plan.Maze.Bays[bay].Ring == Ring.Heart;
            int steps = (int)MathF.Ceiling(d.Length * 2);
            for (int i = 1; i <= steps; i++)
            {
                Point p = from + d * (i / (float)steps);
                if (Boulder(from, p, floor, .3f) || heart && AtChest(p, .3f)) return false;
            }
            return true;
        }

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
                if (plan.Lookout is TimberLookout watch && watch.OccupiedBy(Of(seat)))
                    return cargo ? result : ClimbLookout(watch, seat, drive.Start);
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
                plan.Carry(Of(seat).ClimbTo, 1 - Of(seat).Climb / (float)run.Haul[seat], out Point at, out float height,
                           drive.Start.Position, drive.Start.Y, run.Haul[seat]);
                return new Body(at, height, result.Yaw, support: Support.Other);
            }
            Body start = drive.Start;
            if (plan.Lookout is TimberLookout tower && (tower.Center - result.Position).Squared < 25)
                return WatchFloor(tower, cargo ? -1 : seat, start, result);
            // The stone and plank treads off the road share the maze's
            // contact solver. They still need a landing outside any bay.
            if (plan.Maze.Find(result.Position) < 0 && (plan.Hut == null ||
                (plan.Hut.Center - result.Position).Squared > 36)) return result;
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
                case SpotKind.Grave:
                    if (loaded || run.Has(i, RunState.Opened)) return false;
                    hint = RunHint.Pry;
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
            int ticks = plan.Lookout?.Index == to ? plan.Lookout.Ticks : plan.Haul(to);
            if (HeldBy(seat)) ticks = Math.Min(250, ticks * 3 / 2);
            if (ladder) ticks /= 2;
            v.Climb = (byte)ticks;
            v.ClimbTo = (short)to;
            run.Haul[seat] = (short)ticks;
            if (plan.Lookout?.Index != to)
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
                int load = 0, last = -1;
                bool heavy = false;
                for (int seat = 0; seat < Rules.Crew && state < RunState.BoardGives; seat++)
                {
                    Sailor p = crew[seat];
                    if (!p.Active || b.Gap(p.Position) > .05f || MathF.Abs(p.Y - b.Top) > .2f) continue;
                    load++; last = seat;
                    heavy |= HeldBy(seat) || Of(seat).Armour == Ware.Mail;
                }
                if (state == 0)
                {
                    if (load == 0) continue;
                    state = 1;
                    Tell(VoyageEventKind.Moving, b.At, b.Top, last, value: 55); // a groan, no click
                }
                // It comes back up behind whoever was light enough.
                else if (b.Firm && state < RunState.BoardGives && load < 2 && !heavy) state = (byte)(load == 0 ? 0 : 1);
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
            else if (!run.LegacyAlarm)
            {
                run.Hush = (short)Math.Clamp(run.Hush + (loud > 0 ? loud : -RunRules.HushEase), 0, RunRules.HushMost);
                if (run.Hush == RunRules.HushMost) { run.Fly = RunRules.FlyTicks; run.Hush = 0; }
            }
            bool flying = run.Flying(out bool rustle);
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                if (!InMaze(seat, out int bay) || plan.AreaOf(bay) != AreaKind.Library) continue;
                Sailor p = crew[seat];
                if (rustle && !rustled || flying && !was && run.LegacyAlarm) Tell(VoyageEventKind.Tell, p.Position, p.Y + 3, value: 70);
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
                        bool heavy = v.Dodge > 0 || p.Moving && (run.RootsFeelSteps || crew.Intent(seat).Walk.Length > 1.02f);
                        if (!heavy || run.Snare[seat] > 0 || d.Length > h.Reach || p.Y > h.Y + 1) break;
                        run.Snare[seat] = (byte)(run.Loose + RunRules.SnareTicks);
                        v.Dodge = 0;
                        Tell(VoyageEventKind.Moving, h.At, h.Y, value: 55);
                        Hurt(seat, 1, (byte)Harm.Roots, default);
                        break;
                    case HazardKind.Chimney:
                        if (d.Length > h.Reach || p.Moving || !Quarry(seat)) break;
                        dozing = true;
                        int most = run.ChimneyDelay;
                        if (run.Nook[seat] != (byte)i) { run.Nook[seat] = (byte)i; run.Doze[seat] = 0; }
                        run.Doze[seat]++;
                        if (run.Doze[seat] == most * 2 / 5) Tell(VoyageEventKind.Clicked, h.At, h.Y + 3, value: 70);
                        if (run.Doze[seat] < most) break;
                        run.Doze[seat] = 0;
                        Tell(VoyageEventKind.Impact, h.At, h.Y + .5f, value: 85);
                        Hurt(seat, 2, (byte)Harm.Crash, h.At);
                        break;
                    default:
                        if (!Quarry(seat) || run.Still(h.Kind) || !h.Strikes(p.Position, p.Y, Mechanics.SailorRadius, run.Ticks, run.LegacyAlarm)) break;
                        if (h.Kind == HazardKind.Bells)
                        {
                            if (Hurt(seat, 1, (byte)Harm.Fever, default)) v.Fever = (byte)Math.Max((int)v.Fever, 1);
                        }
                        else if (h.Kind == HazardKind.Window) Hurt(seat, 2, (byte)Harm.Crash, h.At);
                        else if (h.Kind == HazardKind.Axe) Hurt(seat, 3, (byte)Harm.Blade, h.At + h.Along * h.Swing(run.Ticks, run.LegacyAlarm));
                        else Hurt(seat, 1, (byte)Harm.Blade, h.At);
                        break;
                }
            }
            if (!dozing && run.Doze[seat] > 0) run.Doze[seat] = (short)Math.Max(0, run.Doze[seat] - 3);
            foreach (var h in plan.Hazards)
            {
                if (h.At.Distance(p.Position) > 13 || run.Still(h.Kind) || h.Kind is not (HazardKind.Axe or HazardKind.Window or HazardKind.Bells or HazardKind.Hand)) continue;
                int beat = h.Beat(run.Ticks, run.LegacyAlarm), period = Hazard.Period(h.Kind, run.LegacyAlarm);
                if (First(seat, h.At) && h.Kind switch
                {
                    HazardKind.Axe => h.Passing(beat, period, plan.Edition >= 3),
                    HazardKind.Window => beat == period - Hazard.Crash - Hazard.Lean || beat == period - Hazard.Crash,
                    HazardKind.Bells => beat == period - Hazard.Breath,
                    _ => beat % 30 == 0
                })
                {
                    bool fall = h.Kind == HazardKind.Window && beat == period - Hazard.Crash;
                    var sound = fall ? VoyageEventKind.Impact :
                        h.Kind == HazardKind.Bells ? VoyageEventKind.Burst : VoyageEventKind.Clicked;
                    if (plan.Edition >= 3 && h.Kind == HazardKind.Axe)
                        Tell(sound, h.At, h.Y + Hazard.EdgeOver, value: 100 * h.BladeSpeed / 6);
                    else if (plan.Edition >= 3 && h.Kind == HazardKind.Window)
                        Tell(sound, fall ? h.At : h.Hinge, fall ? h.BrokenAt : h.Sill + .4f, value: 40);
                    else
                        Tell(sound, h.At, h.Y + (h.Kind == HazardKind.Window ? 2.5f : 1), value: 40);
                }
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
                        h.Strikes(f.At, f.Y, Foes.Card(f.Kind).Radius, run.Ticks, run.LegacyAlarm)) { Wound(i, h.Kind == HazardKind.Axe ? 4 : 2, -1); break; }
            }
        }
    }
}
