using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        // Saved phase uses metres of a reference stride. Each half-cycle
        // is a footfall. Only resolved displacement relative to the support
        // advances it, never raw input, boat travel or rendering time.
        const float Cycle = 1.35f;

        void Prepare(int phase, int lid, Body grazer, Body hunter, bool advance)
        {
            frame.Launch = Harbor.Passage(phase);
            frame.LaunchTo = Harbor.Passage(Phase);
            frame.Lid = Chest.LidAngle(lid);
            frame.LidTo = Chest.LidAngle(Lid);
            for (int i = 0; i < doors.Length; i++)
                frame.Guides[i] = Mechanics.Drive((DoorId)i, Island.Works, doors[i],
                                                   GateOpen, Caught, pump);
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                var id = (BodyId)seat;
                Body b = this[id];
                Sailor me = crew[seat];
                Point walk = me.Active && advance ? crew.Intent(seat).Walk : default;
                float effort = walk.Length;
                if (effort > 1f) walk = walk * (1f / effort);
                else if (walk.Squared > 1f) walk = walk.Unit;
                // A load shortens the run. Free hands take the full pace.
                float burden = Holder == seat ? 0.28f : HeldBy(seat) ? 0.42f : 1f;
                float pace = effort <= 1f ? 1f : 1f + (MathF.Min(effort, Walking.Sprint) - 1f) * burden;
                float speed = (Holder == seat ? 2.35f : HeldBy(seat) ? me.Provisions > 0 ? 3.88f : 3.45f : 4f) * pace;
                Point v = walk * speed;
                if (run != null && me.Active && advance) v = Stride(seat, walk, v);
                float rise = b.Vertical;
                if (b.Active && advance)
                {
                    if (b.On(Support.Ship) && ShipLayout.InHatch(b.Position - Harbor.Ship) && v.Squared > 9)
                        v = v.Unit * 3;
                    Point turn = b.Position - Island.Port.Beacon;
                    if (turn.Squared <= LightStation.Rim * LightStation.Rim && QuayFitting.Light(Island).Winding)
                        v = StairVelocity(turn, v);
                    var watch = IslandRelief.For(Island).Watch;
                    if (watch != null && watch.Inside(b.Position)) v = StairVelocity(b.Position - watch.Center, v);
                    v = TenderStep.Walk(frame.Launch, b, v);
                    v += Drift(b) * Rules.Hz;
                    bool swimming = Float(b, ref v, ref rise, false);
                    v = AroundWalkers(id, b, v);
                    v = AroundGuardians(id, b, v);
                    v = AroundRun(id, b, v);
                    if (b.On(Support.Boat) && frame.Launch.Davits) v = AtBrow(b.Position,v);
                    if (!swimming) rise = WalkingRise(b, v, true);
                }
                frame.Bodies[seat] = new BodyDrive(b, Mass(id), Mechanics.SailorRadius, Mechanics.SailorHeight, v, rise);
            }
            Body weight = this[BodyId.Barrel];
            Point pull = weight.Velocity;
            if (Holder >= 0 && advance)
            {
                Sailor me = crew[Holder];
                Point goal = me.Position + Point.Forward(me.Yaw) * 1.25f;
                if (!me.Active || me.Position.Distance(weight.Position) > 2.6f ||
                    !contacts.Clear(me.Position, me.Y + 0.65f, weight.Position, weight.Y + 0.65f))
                    ReleaseBarrel();
                else pull = Towards(goal - weight.Position, 9, 5);
            }
            float lift = weight.Vertical;
            bool adrift = advance && Tidal && Float(weight, ref pull, ref lift, true);
            frame.Bodies[(int)BodyId.Barrel] = new BodyDrive(weight, tuning.BarrelKg,
                Foundations.CaskRadius, Foundations.CaskHeight,
                pull, adrift ? lift : advance ? WalkingRise(weight, pull) : weight.Vertical);

            Body sled = this[BodyId.Ballast];
            frame.Bodies[(int)BodyId.Ballast] = new BodyDrive(sled, Mechanics.BallastKg,
                Mechanics.BallastHalf, Mechanics.BallastHalf * 2, sled.Velocity, sled.Vertical);
            if (!advance) grazer = this[BodyId.Grazer];
            frame.Bodies[(int)BodyId.Grazer] = new BodyDrive(grazer, tuning.GrazerKg, 0.31f, 0.9f,
                grazer.Velocity, advance && grazer.Active ? WalkingRise(grazer, grazer.Velocity) : grazer.Vertical);
            // A strike can invalidate pursuit after the animal made its decision.
            if (!advance || HunterStun > 0 || HunterHealth == 0) hunter = this[BodyId.Hunter];
            Point chase = HunterStun > 0 ? default : hunter.Velocity;
            frame.Bodies[(int)BodyId.Hunter] = new BodyDrive(hunter, Mass(BodyId.Hunter), 0.38f, 1.36f,
                chase, advance && hunter.Active ? WalkingRise(hunter, chase) : hunter.Vertical);
            frame.Bodies[(int)BodyId.Tideglass] = CargoDrive(advance);
        }

        Point Drift(Body b) => b.On(Support.Boat) ? frame.Launch.DriftTo(frame.LaunchTo, b.Position) : Ride(b);

        // Where the descending plank meets the fixed breast hook the
        // round toe loses clearance progressively. Project only the
        // forward component, in the moving hull's own frame. A heel on
        // the upper ledge can still step down or leave at the pier.
        Point AtBrow(Point feet, Point velocity)
        {
            var next = frame.LaunchTo;
            if (next.HeadY >= Tender.Drop && next.Tick <= Tender.Passage) return velocity;
            float here = frame.Launch.Local(feet).Z;
            if (here < Tender.Toe || here >= Tender.Head) return velocity;
            float edge = TenderStep.Limit(next);
            float wish = next.Local(feet+velocity*Rules.Seconds).Z;
            float correction = wish-MathF.Max(edge,here-.04f);
            return correction > 0 ? velocity-next.Forward*(correction*Rules.Hz) : velocity;
        }

        // At a run across the landing, the slope would send a capsule
        // upwards at over 2 m/s. Follow at most four nosings per second
        // around the spindle. A radial step in the store stays unrestricted.
        internal static Point StairVelocity(Point offset, Point velocity)
        {
            float radius2 = offset.Squared;
            if (radius2 <= WindingStair.Core * WindingStair.Core || radius2 > WindingStair.Rim * WindingStair.Rim) return velocity;
            float sweep = MathF.Abs(velocity.Dot(offset.Right));
            float limit = 4 * WindingStair.StepArc * radius2;
            return sweep > limit ? velocity * (limit / sweep) : velocity;
        }

        static Point Towards(Point d, float response, float max) =>
            d.Unit * MathF.Min(d.Length * response, max);

        // Match measured rising ground while planted. Unloading a foot at a ledge
        // does not project the body onto a lower surface or through an obstruction.
        float WalkingRise(Body b, Point v, bool walking = false)
        {
            if (b.On(Support.Boat) && frame.Launch.Davits)
            {
                Point target = b.Position + v * Rules.Seconds;
                float rise = walking
                    ? TenderStep.Bearing(frame.LaunchTo, target) - TenderStep.Bearing(frame.Launch, b.Position)
                    : frame.LaunchTo.Floor(target) - frame.Launch.Floor(b.Position);
                return MathF.Abs(rise) <= .22f ? rise*Rules.Hz : b.Vertical;
            }
            return WalkingRise(Island, b, v);
        }

        internal static float WalkingRise(IIsland island, Body b, Point v)
        {
            if (b.On(Support.Ship))
            {
                Point local = b.Position - island.Port.Harbor.Ship;
                Point target = local + v * Rules.Seconds;
                if (!ShipLayout.InHatch(local) && !ShipLayout.InHatch(target)) return b.Vertical;
                float rise = ShipLayout.Bearing(target, b.Y) - ShipLayout.Bearing(local, b.Y);
                // A step along the stair can project up or down the pitch.
                // A sideways drive into a coaming cannot project to another deck.
                return MathF.Abs(rise) <= ShipLayout.Grade * v.Length * Rules.Seconds + .001f
                    ? rise * Rules.Hz : b.Vertical;
            }
            if (!b.On(Support.Ground | Support.Bridge) || v.Squared < 0.0001f) return b.Vertical;
            Point turn = b.Position - island.Port.Beacon;
            if (turn.Squared <= LightStation.Rim * LightStation.Rim)
            {
                var light = QuayFitting.Light(island);
                if (light.Winding)
                {
                    float feet = b.Y - light.Datum;
                    float tread = LightStation.Bearing(turn, feet);
                    float rise = LightStation.Bearing(turn + v * Rules.Seconds, feet) - tread;
                    // Follow the pitch both ways. Crossing a vertical
                    // edge cannot carry a boot onto a different turn.
                    return MathF.Abs(feet - tread) <= .14f && MathF.Abs(rise) <= .16f
                        ? rise * Rules.Hz : b.Vertical;
                }
            }
            var relief = IslandRelief.For(island);
            var watch = relief.Watch;
            if (watch != null && watch.Inside(b.Position))
            {
                float tread = watch.Bearing(b.Position, b.Y);
                float rise = watch.Bearing(b.Position + v * Rules.Seconds, b.Y) - tread;
                return MathF.Abs(b.Y - tread) <= .14f && MathF.Abs(rise) <= .16f ? rise * Rules.Hz : b.Vertical;
            }
            bool timber = relief.OnTimber(b.Position, out float top) && b.Y >= top - .22f;
            if (!b.On(Support.Ground) && !timber) return b.Vertical;
            Point q = b.Position + v * Rules.Seconds;
            float h = relief.Bed(b.Position, b.Y, island.Sample(b.Position).Y);
            if (timber) h = MathF.Max(h, top);
            float next = relief.Bed(q, b.Y, island.Sample(q).Y);
            if (relief.OnTimber(q, out top) && b.Y >= top - .22f) next = MathF.Max(next, top);
            float dh = next - h;
            if (MathF.Abs(h - b.Y) > 0.22f || MathF.Abs(dh) > 0.65f * v.Length * Rules.Seconds)
                return b.Vertical;
            return dh * Rules.Hz;
        }

        bool Float(Body body, ref Point velocity, ref float vertical, bool cargo)
        {
            // At the stair break the boots can leave contact for a tick.
            // The ship displaces the sea even when nobody is touching it.
            if (ShipLayout.Inside(body.Position - Harbor.Ship, body.Y) || frame.Launch.Dry(body.Position, body.Y)) return false;
            if (Tidal) return Wade(body, ref velocity, ref vertical, cargo);
            if (body.On(Support.Boat | Support.Ship | Support.Pier | Support.Bridge)) return false;
            Surface here = Island.Sample(body.Position);
            float draft = cargo ? Mechanics.CargoDraft : Mechanics.SwimDraft;
            if (here.Depth <= draft || here.Water - body.Y <= (cargo ? 0.14f : 0.55f)) return false;
            vertical = Rules.Clamp((here.Water - draft - body.Y) * 5, cargo ? -1 : -1.7f, 3) + 0.2f;
            velocity = here.Flow + (velocity - here.Flow) * (cargo ? 0.92f : 0.56f);
            return true;
        }

        void CommitMotion()
        {
            for (int i = 0; i < bodies.Length; i++)
            {
                var id = (BodyId)i;
                BodyDrive drive = frame[id];
                Body result = CheckGuardians(id, drive, report.Read(id, drive));
                result = CheckBuilt(id, drive, CheckWalkers(id, drive, result));
                if (result.Active && !drive.Fixed)
                {
                    if (drive.Start.Vertical < -1.2f && report.Impact(id) > 0)
                        Notify(VoyageEventKind.Impact, result.Position, i < Rules.Crew ? i : -1, i,
                               report.Impact(id), result.Y);
                    Surface water = Island.Sample(result.Position);
                    if (water.Depth > 0 && result.Y < water.Water - 0.1f &&
                        !ShipLayout.Inside(result.Position - Harbor.Ship, result.Y) && !frame.LaunchTo.Dry(result.Position, result.Y) &&
                        drive.Start.Y >= Island.Sample(drive.Start.Position).Water - 0.1f)
                        Notify(VoyageEventKind.Splash, result.Position, i < Rules.Crew ? i : -1, i,
                               drive.Start.Velocity.Length, water.Water);
                }
                if (i < Rules.Crew)
                {
                    if (!result.Active) continue;
                    bool starting = !crew[i].Moving || drive.Start.Support == Support.None;
                    crew.Contact(i, result.Position, result.Y, Drift(drive.Start));
                    ref Sailor p = ref crew.Mutable(i);
                    float distance = result.Position.Distance(drive.Start.Position + Drift(drive.Start));
                    // A change in the lean of the ladder is not a walking
                    // stride. Its rungs already sound at the weight transfers.
                    if (!p.Active || !p.Moving || distance > 1.4f ||
                        plan?.Lookout?.OccupiedBy(Of(i)) == true) stride[i] = 0;
                    else if (result.Support != Support.None)
                    {
                        float speed = distance * Rules.Hz;
                        float grade = (result.Y - drive.Start.Y) / distance;
                        float length = Walking.StepLength(new CrewReach((ulong)i).Height, speed,
                            HeldBy(i) ? 1 : 0, Weather.Rain, grade);
                        // Both boots start below the hips. The first transfer
                        // needs only half the travel between successive plants.
                        float start = starting ? Cycle * 0.25f : stride[i];
                        float next = start + Cycle * MathF.Min(0.25f, distance / (2 * length));
                        stride[i] = next >= Cycle ? next - Cycle : next;
                        if (next >= Cycle || (start < Cycle * 0.5f && next >= Cycle * 0.5f))
                        {
                            Notify(VoyageEventKind.Foot, result.Position, i, (int)result.Support,
                                   speed * FootfallGain(p), result.Y);
                        }
                    }
                    if (p.Moving && HeldBy(i) && p.Provisions > 0 && ++p.WorkTicks == Rules.Hz)
                    {
                        p.Provisions--;
                        p.WorkTicks = 0;
                    }
                }
                bodies[i] = result;
            }
            Body barrel = this[BodyId.Barrel];
            if (barrel.Y < IslandRelief.For(Island).Bed(barrel.Position, barrel.Y, Island.Sample(barrel.Position).Y) - 3)
            {
                ReleaseBarrel();
                ResetWeight(-1);
            }
            CommitGuides();
        }
    }
}
