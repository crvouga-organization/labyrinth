using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // Only the checks are built with this. It stands somebody in a far court
    // so that one thing can be tried without a quarter of an hour's walk.
    public sealed partial class Expedition
    {
        internal void Place(int seat, Point at, float y)
        {
            bodies[seat] = new Body(at, y + .02f, bodies[seat].Yaw, support: Support.Ground);
            ref Sailor p = ref crew.Mutable(seat);
            p.Position = at;
            p.Y = y + .02f;
            for (int i = 0; i < run.FoeCount; i++) run.Foes[i].State = FoeState.Dead;
            run.Crew[seat].Health = run.Crew[seat].Most;
            run.Crew[seat].Fever = 0;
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
            Body raw = report.Read(id, last), guarded = CheckGuardians(id, last, raw), walked = CheckWalkers(id, last, guarded), built = CheckBuilt(id, last, walked);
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

        // Whether a body as narrow as a leap has room there.
        internal bool Room(Point at)
        {
            float y = Floor(at);
            var bed = Island.Sample(at);
            if (bed.Depth > .7f && y < bed.Y + .4f || plan.Built.Inside(at, y, y + 1, .28f, run, run.Ticks)) return false;
            foreach (Point way in Maze.Ways) if (!contacts.Clear(at, y + .8f, at + way * .1f, y + .8f, .3f)) return false;
            return true;
        }

        // Something set down there that wants to be elsewhere. Where it gets to.
        internal Point Prowl(FoeKind kind, Point at, Point goal, int ticks)
        {
            var f = new Foe { Kind = kind, At = at, Anchor = at, Y = Floor(at), Home = (short)plan.Maze.Find(at), Target = -1, Health = 1 };
            for (int t = 0; t < ticks && f.At.Distance(goal) > 1.5f; t++) Pace(ref f, Waypoint(f.At, goal), Foes.Card(kind).Pace);
            return f.At;
        }

        // Puts the treasure into somebody's hands, or back into its chest.
        internal void Give(int seat)
        {
            bool held = seat >= 0;
            Lid = held ? Harbor.Open : 0;
            Found = held;
            Grip = held ? Grip.Player : Grip.Free;
            Carrier = seat;
            Body by = held ? bodies[seat] : default;
            bodies[(int)BodyId.Tideglass] = held
                ? new Body(by.Position + CarryOffset(Point.Forward(by.Yaw)), by.Y + Harbor.GripHeight, by.Yaw)
                : new Body(Island.Works.Chest, Floor(Island.Works.Chest) + Chest.Rest + .015f);
        }
    }
}
