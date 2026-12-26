using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        const float Turn = 4.2f * Rules.Seconds;
        readonly Queue<Point> trail = new Queue<Point>();
        Point last;
        bool following;

        static float Arc(float a) => MathF.Atan2(MathF.Sin(a), MathF.Cos(a));

        Command Approach(int seat, Point motion, Point direction, float pitch = -0.08f)
        {
            Sailor p = game[seat];
            float yaw = p.Yaw + Rules.Clamp(Arc(direction.Yaw - p.Yaw), -Turn, Turn);
            float tilt = p.Pitch + Rules.Clamp(pitch - p.Pitch, -Turn / 2, Turn / 2);
            return Input(seat, motion, Point.Forward(yaw), tilt: tilt);
        }

        void Face(Point target, float pitch = -0.08f, int seat = 0)
        {
            for (int i = 0; i < Rules.Hz; i++)
            {
                Sailor p = game[seat];
                Point look = target - p.Position;
                if (MathF.Abs(Arc(look.Yaw - p.Yaw)) < 0.002f && MathF.Abs(p.Pitch - pitch) < 0.002f) return;
                var input = Approach(seat, default, look, pitch);
                if (seat == 0) Step(input); else Step(default, input);
            }
            Check(false, $"unable to face {target}");
        }

        // The second player receives independent movement inputs, following
        // the places the first actually reached. No seat inherits a pose.
        Command Follow()
        {
            if (!following) return default;
            if (last.Distance(Here) > 0.45f) trail.Enqueue(last = Here);
            while (trail.Count > 3)
            {
                Point d = trail.Peek() - game[1].Position;
                if (d.Length > 0.17f) return Approach(1, d.Unit, d);
                trail.Dequeue();
            }
            return default;
        }

        // A person standing in the way is not a wall. Press on. When a
        // resident holds the line, stand still for two seconds as a player
        // would, then back a stride the way we came, and try again. Time
        // spent within a resident's reach does not spend the walking allowance,
        // but a minute of it is a failed approach.
        bool HeldUp(int seat)
        {
            Point at = game[seat].Position;
            float y = game[seat].Y;
            foreach (ref readonly var r in life.Village.Residents)
            {
                if (r.Job == Job.Sleep || MathF.Abs(r.Y - y) > 1.2f) continue;
                float reach = StreetPassage.Radius(r) + Mechanics.SailorRadius + .35f;
                if (r.Position.Distance(at) < reach ||
                    game.HeldBy(seat) && r.Position.Distance(Cargo.Position) < reach) return true;
            }
            return false;
        }

        // We already waited, backed up and tried the same passage
        // again. A resident at a work station can stay there for hours.
        // Walk round that person only if there is space on the far side.
        bool WorkerAhead(int seat, Point target, out List<(Point, float)> people)
        {
            people = null;
            var self = game[seat];
            foreach (ref readonly var r in life.Village.Residents)
            {
                if (r.Job == Job.Sleep || MathF.Abs(r.Y - self.Y) > 1.2f) continue;
                Point offset = r.Position - self.Position;
                float radius = StreetPassage.Radius(r), edge = radius + Mechanics.SailorRadius;
                if (offset.Length > edge + .45f || offset.Dot(target - self.Position) <= 0 ||
                    target.Distance(r.Position) < edge + .2f) continue;
                people ??= new List<(Point, float)>();
                people.Add((r.Position, radius));
            }
            return people != null;
        }

        // A bedded boar or a resting herd is as solid as a wall and may
        // not move all day. The sailor can see it. When one stands close
        // ahead, find another way on foot over the same ground. A wall
        // or a fitting with no animal by it still fails the walk.
        int detours;

        List<(Point At, float Radius)> Animals(int seat)
        {
            var seen = new List<(Point, float)>();
            float y = game[seat].Y;
            var ranges = WildlifeRoutes.For(Site).Ranges;
            for (int i = 0; i < ranges.Count; i++)
            {
                WildRange range = ranges[i];
                Point at = game[seat].Position, low = range.Minimum, high = range.Maximum;
                if (!range.Walking || at.X < low.X - 8 || at.X > high.X + 8 ||
                    at.Z < low.Z - 8 || at.Z > high.Z + 8) continue;
                for (int slot = 0; slot < range.Slots; slot++)
                {
                    var state = new WildEncounter(range.Index, slot);
                    foreach (var w in game.Encounters)
                        if (w.Key == state.Key) state = w;
                    if (range.ObserveSlot(WildEncounter.Clock(game.Clock, state.Delay), slot, out _, out var pose) &&
                        MathF.Abs((pose = state.Place(pose)).Y - y) <= 1.2f && pose.At.Distance(at) < 8)
                        seen.Add((pose.At, .65f * range.Species.Length));
                }
            }
            return seen;
        }

        bool AnimalAhead(int seat, Point direction, List<(Point At, float Radius)> seen)
        {
            Point at = game[seat].Position;
            foreach (var animal in seen)
            {
                Point to = animal.At - at;
                float reach = animal.Radius + Mechanics.SailorRadius + .5f;
                if (to.Squared < reach * reach && to.Dot(direction) > 0) return true;
            }
            return false;
        }

        void Go(Point target, int seat = 0, Point? face = null, Action witness = null, float pitch = -0.08f,
                bool surveyed = false)
        {
            const float arrival = .045f;
            Point origin = game[seat].Position;
            Point side = (target - origin).Unit.Right;
            float distance = origin.Distance(target);
            int budget = Rules.Hz * (2 + (int)MathF.Ceiling(distance));
            // Turn a load round on the spot before setting off behind.
            // Turning while walking swings it wide, into casks and posts.
            if (game.HeldBy(seat) && face == null && distance > 1 &&
                MathF.Abs(Arc((target - origin).Yaw - game[seat].Yaw)) > 2)
                Face(target, pitch, seat);
            float best = distance;
            int stalled = 0, waiting = 0, backing = 0, held = 0, pressure = -Rules.Hz - 1;
            bool yielded = false;
            for (int i = 0; i < budget; i++)
            {
                Point d = target - game[seat].Position;
                if (d.Length < arrival) return;
                bool crowded = HeldUp(seat);
                if (crowded) pressure = i;
                if (d.Length < best - .02f) { best = d.Length; stalled = 0; }
                else if (++stalled >= Rules.Hz && waiting + backing == 0)
                {
                    List<(Point, float)> seen;
                    // A crossing shoulder can push us against the jamb
                    // and be a stride away by the time we need to back up.
                    if (i - pressure <= Rules.Hz)
                    {
                        // Time beside another worker can exhaust 'held'
                        // before the first standstill. Give oncoming feet
                        // room to pass before mapping anyone as a barrier.
                        if (yielded && held >= 2 * Rules.Hz && detours < 8 && WorkerAhead(seat, target, out seen))
                        {
                            detours++;
                            foreach (var p in Passages.Detour(game, target, seat, seen))
                                Go(p, seat, face, witness, pitch);
                            detours--;
                            return;
                        }
                        waiting = 2 * Rules.Hz;
                        backing = Rules.Hz + Rules.Hz / 2;
                        stalled = 0;
                    }
                    // A second of pressure ends before a resting animal
                    // even gets up. Keep walking through its ordinary
                    // response, then look for a detour if still blocked.
                    else if (stalled >= WildEncounter.Most &&
                             detours < 8 && AnimalAhead(seat, d, seen = Animals(seat)))
                    {
                        detours++;
                        report.AnimalDetours++;
                        foreach (var p in Passages.Detour(game, target, seat, seen))
                            Go(p, seat, face, witness, pitch);
                        detours--;
                        return;
                    }
                }
                Point motion = d.Unit * MathF.Min(1, d.Length * 7.45f);
                // A shoulder or a passing animal can push us sideways
                // against a jamb. Regain the surveyed line before
                // continuing. Direct interactions keep their own aim.
                float drift = d.Dot(side);
                if ((pressure >= 0 || surveyed) && !crowded && MathF.Abs(drift) > 2 * arrival)
                    motion = side * Rules.Clamp(drift * 7.45f, -1, 1);
                else if (waiting > 0 || backing > 0)
                {
                    if (waiting > 0) { waiting--; motion = default; }
                    else
                    {
                        backing--;
                        Point behind = origin - game[seat].Position;
                        motion = behind.Length > .05f ? behind.Unit : default;
                        if (backing == 0)
                        {
                            yielded = true;
                            best = d.Length + .02f;
                        }
                    }
                    crowded = true;
                }
                if (crowded && held < 60 * Rules.Hz)
                {
                    held++;
                    budget++;
                    report.ResidentWaitTicks++;
                }
                Command c = Approach(seat, motion, face ?? d, pitch);
                if (seat == 0) Step(c, Follow()); else Step(default, c);
                witness?.Invoke();
            }
            Check(false, $"seat {seat} blocked on the way to {target}");
        }

        void Route(Point target, int seat = 0, Passages map = null)
        {
            map ??= game.HeldBy(seat) ? loaded : foot;
            foreach (var p in map.Route(game, target, seat)) Go(p, seat, surveyed: true);
        }

        // Check both complete bodies at the threshold. A route ending on
        // the opposite side alone could have gone around the opening.
        void Cross(DoorId id, Portal opening, bool inward)
        {
            float sign = inward ? 1 : -1;
            Point from = opening.Along(-3 * sign), to = opening.Along(3 * sign);
            if (Here.Distance(from) > 0.06f) Route(from);
            bool carrying = game.HeldBy(0);
            Face(to);
            float Along(Point p) => (p - opening.Center).Dot(opening.Outward) * sign;
            bool sailor = false, item = false;
            Check(Along(Here) < -2 && (!carrying || Along(Cargo.Position) < -1), $"bad approach to {id}");
            void Inspect(Body body, float radius, float height, ref bool crossed)
            {
                float station = Along(body.Position);
                if (MathF.Abs(station) > radius + Passages.HalfDepth(id)) return;
                float side = MathF.Abs((body.Position - opening.Center).Dot(opening.Outward.Right));
                Check(side + radius < opening.HalfWidth && body.Y + height < opening.Base + game[id].Lift,
                    $"insufficient clearance for {id}");
                if (MathF.Abs(station) <= radius) crossed = true;
            }
            Go(to, witness: () =>
            {
                Inspect(game.Seat(0).Body, Mechanics.SailorRadius, Mechanics.SailorHeight, ref sailor);
                if (!carrying) return;
                Check(game.HeldBy(0), $"lost grip at {id}");
                Inspect(Cargo, Harbor.CargoRadius, 2 * Harbor.CargoHalfHeight, ref item);
            });
            Check(sailor && Along(Here) > 2 && (!carrying || item && Along(Cargo.Position) > 1),
                $"unobserved crossing at {id}");
        }

        void Road(bool outward)
        {
            var road = Site.Road;
            Check(road.Count >= 3 && road[0].Equals(Harbor.Landing) &&
                road[road.Count - 1].Equals(Works.Entrance.Center), "missing road endpoints");
            // An issued road may turn through the end post. Leave the
            // original waypoints in place and find a local walk between
            // the last and next usable ones, including a full loaded turn.
            var rails = new BridgeRails(Site.Port.Bridge);
            void FollowRoad(int start, int end, int step)
            {
                float pad = outward ? Mechanics.SailorRadius + .25f : Rules.FreightRadius;
                for (int i = start; i != end; i += step)
                {
                    if (!rails.Crosses(Here, road[i], pad)) { Go(road[i]); continue; }
                    while (i + step != end && rails.Crosses(road[i], road[i], pad)) i += step;
                    Route(road[i], map: Passages.Crossing(Site, Here, road[i], !outward));
                }
            }
            if (outward)
            {
                int exit = 0;
                while (exit < road.Count && !road[exit].Equals(Site.Port.Exit)) exit++;
                Check(exit < road.Count - 1, "missing port exit");
                float before = walked;
                FollowRoad(exit + 1, road.Count - 1, 1);
                Go(Works.Entrance.Along(-3));
                report.CountryMetres = walked - before;
                Check(report.CountryMetres > 0 && !game.Caught, "lost open country");
            }
            else
            {
                FollowRoad(road.Count - 2, -1, -1);
                Check(game.HeldBy(0) && !game.Won, "failed loaded walk to landing");
            }
        }
    }
}
