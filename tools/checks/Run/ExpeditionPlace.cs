using System;
using System.Collections.Generic;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // Only the checks are built with this. It stands somebody in a far court
    // so that one thing can be tried without a quarter of an hour's walk.
    public sealed partial class Expedition
    {
        internal void Place(int seat, Point at, float y)
        {
            StandAt(seat, at, y);
            Mend(seat);
        }

        // Move a test sailor without clearing the witnesses being tested.
        internal void StandAt(int seat, Point at, float y, Point? facing = null)
        {
            float yaw = facing?.Yaw ?? bodies[seat].Yaw;
            bodies[seat] = new Body(at, y + .02f, yaw, support: Support.Ground);
            ref Sailor p = ref crew.Mutable(seat);
            p.Position = at;
            p.Y = y + .02f;
            if (facing.HasValue) p.Yaw = yaw;
        }

        // A trial is about one thing, and days of play go by in it. Whatever
        // is not that thing keeps out: foes, harm, or both of them.
        internal void Calm() { for (int i = 0; i < run.FoeCount; i++) run.Foes[i].State = FoeState.Dead; }

        // Change the location of the local suppressor while holding the
        // voyage, clock, merchant and supply fixed.
        internal void DrownAt(Point at, float y) => ShadeFires(at, y);
        internal void Nurse(int seat) { run.Crew[seat].Health = run.Crew[seat].Most; run.Crew[seat].Fever = 0; }
        internal void Mend(int seat) { Calm(); Nurse(seat); }

        // The same day at another hour, with every animal on its lane.
        internal void Hour(int clock) { crew.Restore(Tick, clock, Phase); changed = 0; }
        internal int VillageHour => ((IVoyageCalendar)life).Clock;
        internal void EarlierEvening() => earlyEvening = true;

        // Whether an animal is what somebody walks into that way.
        internal bool Penned(int seat, Point way)
        {
            var id = (BodyId)seat;
            var b = this[id];
            for (int j = 0; j < visits.Count; j++) if (visits[j].Outside && Against(visits[j].Space, id, b, way)) return true;
            return false;
        }

        internal void Disturbances(int range, int[] ticks, int now)
        {
            foreach (int j in nudged)
            {
                var visit = visits[j];
                if (visit.Route.Index == range) ticks[visit.Old.Slot] = now;
            }
        }

        // Inspect the survey and actual bodies. Looking only at visits
        // would miss a sleeper that was never considered for a nudge.
        internal float GrazingRoom(WildRange herd)
        {
            float gap = 4;
            if (!Skittish(herd) || life is not IVoyagePedestrians town) return gap;
            foreach (ref readonly var person in town.Residents)
            {
                var at = person.Position;
                if (person.InBed || at.X < herd.Minimum.X - 8 || at.X > herd.Maximum.X + 8 ||
                    at.Z < herd.Minimum.Z - 8 || at.Z > herd.Maximum.Z + 8) continue;
                int k = 0;
                while (k < changed && changes[k].Range < herd.Index) k++;
                for (int i = 0; i < herd.Slots; ++i)
                {
                    var state = k < changed && changes[k].Range == herd.Index && changes[k].Slot == i
                        ? changes[k++] : new WildEncounter(herd.Index, i);
                    if (!herd.ObserveSlot(WildEncounter.Clock(Clock, state.Delay), i, out _, out var lane) ||
                        lane.Action != WildAction.Rest) continue;
                    var pose = state.Place(lane);
                    if ((pose.At - at).Squared > 16) continue;
                    var body = new WildSpace(herd.Species, pose);
                    if (!body.Overlaps(person.Y, Mechanics.SailorHeight)) continue;
                    float room = body.Offset(at).Length - body.Radius - Labyrinth.Life.StreetPassage.Radius(person);
                    if (room < gap && contacts.Clear(pose.At, pose.Y + .15f, at, person.Y + .88f)) gap = room;
                }
            }
            return gap;
        }

        // Each animal near somebody: where it is, how far it is out of patience,
        // and what keeps it from each step it could take out of their way.
        internal string Herded(int seat, Point way)
        {
            Point here = this[(BodyId)seat].Position;
            string line = "";
            for (int j = 0; j < visits.Count; j++)
            {
                var v = visits[j];
                if (!v.Outside || v.Pose.At.Distance(here) > 3) continue;
                Point d = v.Pose.At - here;
                line += $"\n      {v.Route.Species.Form} {v.Route.Index}/{v.Old.Slot} {v.Pose.Action} {d.Dot(way):F2} ahead {d.Dot(way.Right):F2} right, faces {v.Pose.Forward.Dot(way):F2} {v.Pose.Forward.Dot(way.Right):F2}, " +
                        $"gap {v.Space.Offset(here).Length - v.Space.Radius - Mechanics.SailorRadius:F2}, push {v.Old.Push}, aside {v.Old.Shift} rise {v.Old.Rise / (float)WildEncounter.Metre:F2}:";
                if (!v.Route.ObserveSlot(WildEncounter.Clock(Clock, v.Old.Delay), v.Old.Slot, out _, out var lane)) continue;
                float side = d.Dot(way.Right) < 0 ? -1 : 1;
                foreach (float turn in Sidesteps)
                {
                    Stands(v, lane, v.Old.Shift + Point.Forward(way.Yaw + side * turn) * (AsidePace * Rules.Seconds), 0, true, out int by);
                    line += $" {turn}:{(by >= 0 ? $"{visits[by].Route.Index}/{visits[by].Old.Slot}" : by switch { Nothing => "free", TooFar => "far", Steep => "steep", Solid => "solid", _ => "somebody" })}";
                }
            }
            return line;
        }

        // Whether a straight walk that way is over open, level and dry ground.
        internal bool Free(Point at, Point way, float far)
        {
            const float step = .25f;
            float y = Island.Sample(at).Y;
            for (float d = step; d <= far; d += step)
            {
                Point a = at + way * (d - step), b = at + way * d;
                var bed = Island.Sample(b);
                if (bed.Depth > .3f || MathF.Abs(bed.Y - y) > .4f * step || Stones.For(Island, plan).Blocked(b, bed.Y, Mechanics.SailorRadius)) return false;
                foreach (float up in new[] { .4f, 1.2f })
                    if (!contacts.Clear(a, y + up, b, bed.Y + up, Mechanics.SailorRadius)) return false;
                y = bed.Y;
            }
            return true;
        }

        // What becomes of a wish to walk, rule by rule. Says who holds somebody.
        internal string Trace(int seat, Point v)
        {
            var id = (BodyId)seat;
            Body b = this[id];
            string line = $"wants {v}";
            void After(string rule, Point now) { if (now.Distance(v) > .001f) line += $", {rule} leaves {now}"; v = now; }
            After("a stride", Stride(seat, v * .25f, v));
            After("animals", AroundWalkers(id, b, v));
            After("guardians", AroundGuardians(id, b, v));
            After("boxes", AroundBuilt(id, b, v));
            After("the rest", AroundRun(id, b, v));
            var drive = new BodyDrive(b, Mass(id), Mechanics.SailorRadius, Mechanics.SailorHeight, v, 0);
            Point to = b.Position + v * Rules.Seconds;
            foreach (float fall in new[] { 0, .05f, .12f })
            {
                Body end = CheckBuilt(id, drive, new Body(to, b.Y - fall, b.Yaw, v, 0, Support.None));
                line += $"; fallen {fall:F2} it ends {end.Position.Distance(b.Position):F2} m on at y {end.Y:F2}";
            }
            BodyDrive last = frame[id];
            Body raw;
            // The bots load their own save now and then, and nothing has moved since.
            try { raw = report.Read(id, last); } catch (InvalidOperationException) { return line + "; only just loaded"; }
            Body guarded = CheckGuardians(id, last, raw), walked = CheckWalkers(id, last, guarded), built = CheckBuilt(id, last, walked);
            line += $"; the last tick asked for {last.Velocity} and {last.Vertical:F2} up from {last.Start.Position} y {last.Start.Y:F3}, the solver gave {raw.Position} y {raw.Y:F3} on {raw.Support}, " +
                    $"guardians {guarded.Position}, animals {walked.Position}, boxes {built.Position} y {built.Y:F3}";
            return line + $"; it was {b.Support}, vertical {b.Vertical:F2}";
        }

        // How far the treasure is from the hands that had it.
        internal string Slip(int seat)
        {
            Body who = bodies[seat], item = this[BodyId.Tideglass];
            return $"facing {who.Yaw:F2}, the treasure at {item.Position} y {item.Y:F2} on {item.Support}, {item.Position.Distance(who.Position):F2} m off, clear {contacts.Clear(who.Position, who.Y + .8f, item.Position, item.Y + Harbor.CargoHalfHeight)}, " +
                   $"in reach {Reach(who, item, Harbor.Reach + .16f)}, to grip {CanGrip(seat, who, item)}, {Grip} by {Carrier}, health {run.Crew[seat].Health}";
        }

        internal bool Within(int seat) => Reach(bodies[seat], this[BodyId.Tideglass], 1.5f) && bodies[seat].Position.Distance(this[BodyId.Tideglass].Position) < Grasp;

        // Whether a body as narrow as a leap has room there.
        internal bool Room(Point at)
        {
            float y = Floor(at);
            var bed = Island.Sample(at);
            if (bed.Depth > .7f && y < bed.Y + .4f || plan.Built.Inside(at, y, y + 1, .28f, run, run.Ticks)) return false;
            foreach (Point way in Maze.Ways) if (!contacts.Clear(at, y + .8f, at + way * .1f, y + .8f, .3f)) return false;
            return true;
        }

        // No foe walks into the light of a fire, so a court that has any is
        // not one to send them through.
        internal bool Lit(int bay)
        {
            for (int x = -5; x <= 5; x += 5) for (int z = -5; z <= 5; z += 5) if (Sheltered(plan.Maze.Bays[bay].At + new Point(x, z))) return true;
            return false;
        }

        // Where in a court somebody can get to on foot from its middle, on
        // quarter metres. A corner shut off by two hedges is nobody's place.
        internal HashSet<(int X, int Z)> Walk(int bay)
        {
            Point c = plan.Maze.Bays[bay].At;
            bool Free((int X, int Z) k)
            {
                Point p = c + new Point(k.X, k.Z) * .25f;
                float y = Floor(p);
                return !plan.Built.Inside(p, y, y + 1, Mechanics.SailorRadius, run, run.Ticks) && !Stones.For(Island, plan).Blocked(p, y, Mechanics.SailorRadius) && contacts.Clear(p, y + .8f, p + new Point(.01f, 0), y + .8f, .3f);
            }
            var seen = new HashSet<(int X, int Z)>();
            var line = new Queue<(int X, int Z)>();
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
                if (Free((x * 4, z * 4)) && seen.Add((x * 4, z * 4))) line.Enqueue((x * 4, z * 4));
            while (line.Count > 0)
            {
                var k = line.Dequeue();
                foreach (var n in new[] { (k.X + 1, k.Z), (k.X - 1, k.Z), (k.X, k.Z + 1), (k.X, k.Z - 1) })
                    if (Math.Abs(n.Item1) <= 24 && Math.Abs(n.Item2) <= 24 && !seen.Contains(n) && Free(n)) { seen.Add(n); line.Enqueue(n); }
            }
            return seen;
        }

        // The Hunter itself, set down somewhere with an errand in another court.
        internal void Loose(Point at, int errand)
        {
            float y = Floor(at);
            bodies[(int)BodyId.Hunter] = new Body(at, y + .02f, (plan.Maze.Bays[errand].At - at).Yaw, support: Support.Ground);
            run.Foes[HunterIndex] = new Foe { Kind = FoeKind.Hunter, At = at, Anchor = at, Y = y, Home = (short)errand, Target = -1, Health = (byte)Foes.Card(FoeKind.Hunter).Health, State = FoeState.Prowl };
            run.Minds[HunterIndex] = default;
        }
        // Keeps the Hunter out of a trial that it would come to, and it would:
        // a lid can be heard all over the ring.
        internal void Hush() => run.Foes[HunterIndex].State = FoeState.Dead;
        internal int PatrolFrom(Point at) => Errand(at);
        internal bool Glimpse(Point a, Point b) => contacts.Clear(a, Floor(a) + 1.5f, b, Floor(b) + 1.35f);
        internal Point Prowler => bodies[(int)BodyId.Hunter].Position;
        internal float Din(int seat) => din[seat];
        internal bool Dazed => run.Foes[HunterIndex].State == FoeState.Stunned;
        internal string Mood => $"{run.Foes[HunterIndex].State} {run.Minds[HunterIndex].Step} after {run.Minds[HunterIndex].Aim}, {bodies[(int)BodyId.Hunter].Support}, for court {run.Foes[HunterIndex].Home}, led to {Lead(Prowler, Waypoint(Prowler, plan.Maze.Bays[Math.Max((short)0, run.Foes[HunterIndex].Home)].At))}";
        // It is stouter than a person. Set down inside a wall it proves nothing.
        internal bool Fits(Point at)
        {
            float y = Floor(at);
            if (plan.Built.Inside(at, y, y + 1.3f, .4f, run, run.Ticks) || Stones.For(Island, plan).Blocked(at, y, .4f)) return false;
            foreach (Point way in Maze.Ways) if (!contacts.Clear(at, y + .7f, at + way * .1f, y + .7f, .38f)) return false;
            return true;
        }
        // Whether something stands between here and there.
        internal bool Behind(Point at, Point goal) => plan.Built.Crosses(at, Floor(at) + .5f, goal, Floor(goal) + .5f, run, run.Ticks, .28f);

        // Whether anything can leave a court this way. Not through a gate that
        // is still shut, or bars that nobody has lifted.
        internal bool Lets(int bay, int way)
        {
            if (!plan.Maze.Open(bay, way) || Shut(bay, way)) return false;
            Point d = Maze.Ways[way], edge = plan.Maze.Bays[bay].At + d * 6, a = edge - d * 1.2f, b = edge + d * 1.2f;
            return !Walled(a, b) && !Barring(a, b) && contacts.Clear(a, Floor(a) + .7f, b, Floor(b) + .7f, .3f);
        }

        // A stationary leg must fit anywhere the same step admitted a
        // fallen body. Test this before the creature attempts an escape.
        internal bool Pinned(Point at) => plan.Edition >= 3 && Boxed(at, at);

        // Something set down there that wants to be elsewhere. Where it gets to.
        internal Point Prowl(FoeKind kind, Point at, Point goal, int ticks)
        {
            var f = new Foe { Kind = kind, At = at, Anchor = at, Y = Floor(at), Home = (short)plan.Maze.Find(at), Target = -1, Health = 1 };
            for (int t = 0; t < ticks && f.At.Distance(goal) > 1.5f; t++) Pace(ref f, Waypoint(f.At, goal), Foes.Card(kind).Pace);
            return f.At;
        }

        // What holds a foe at this place, for each of eight ways it could go.
        internal string Held(FoeKind kind, Point at, Point goal)
        {
            var card = Foes.Card(kind);
            float y = Floor(at), knee = y + MathF.Min(.7f, card.Height * .6f), girth = MathF.Min(card.Radius * .6f, .3f);
            string line = $"radius {card.Radius:F2} height {card.Height:F2}{(contacts.Clear(at, knee, at + new Point(.01f, 0), knee, girth) ? "" : ", overlapping")}";
            for (int k = 0; k < 8; k++)
            {
                Point way = Point.Forward(k * MathF.PI / 4);
                foreach (float shoulders in new[] { card.Radius + .15f, .35f })
                {
                    Point to = at + way * .05f, probe = at + way * (.05f + shoulders);
                    string why = MathF.Abs(Floor(to) - y) > .45f ? "ground" : Walled(at, probe) ? "fall" : Barring(at, probe) ? "bars" : Boxed(at, probe) ? "box" : Boulder(at, to, y, card.Radius) ? "boulder" :
                        !contacts.Clear(at, knee, probe, Floor(probe) + knee - y, girth) ? "contact" : "free";
                    line += (shoulders == .35f ? "/" : $" {k * 45}:") + why;
                }
            }
            return line + $", led to {Lead(at, goal)}";
        }

        // Puts the treasure into somebody's hands, or back into its chest.
        // Somebody set down on both feet, looking that way, if there is room.
        internal bool Stands(int seat, Point at, float y, Point look)
        {
            if (plan.Built.Inside(at, y, y + 1.6f, Mechanics.SailorRadius, run, run.Ticks) || Stones.For(Island, plan).Blocked(at, y, Mechanics.SailorRadius)) return false;
            bodies[seat] = new Body(at, y, (look - at).Yaw, support: Support.Ground);
            ref var p = ref crew.Mutable(seat);
            p.Position = at; p.Y = y; p.Yaw = (look - at).Yaw;
            return true;
        }
        // Whether the next steps that way are over ice. A wolf stays off it.
        internal bool Thin(Point at, Point goal)
        {
            Point way = (goal - at).Unit;
            for (float far = .05f; far < .6f; far += .05f) if (Freezing && Floor(at) != Ice(at) && Floor(at + way * far) == Ice(at + way * far)) return true;
            return false;
        }

        internal void Give(int seat)
        {
            bool held = seat >= 0;
            Lid = held ? Harbor.Open : 0;
            Found = held;
            Grip = held ? Grip.Player : Grip.Free;
            Carrier = seat;
            Body by = held ? bodies[seat] : default;
            bodies[(int)BodyId.Tideglass] = held
                ? new Body(by.Position + CarryOffset(Point.Forward(by.Yaw)),
                    by.Y + (CloseCarry ? Harbor.CarryBottom : Harbor.GripHeight), by.Yaw)
                : new Body(Island.Works.Chest, Floor(Island.Works.Chest) + Chest.Rest + .015f);
        }
    }
}
