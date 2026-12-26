using System;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;
using Labyrinth.Motion;
using Labyrinth.Player;
using System.Numerics;
using static Labyrinth.World.Geometry;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Observe real work in the ordinary day. A checkpoint only forks a
        // second observation. It never steers the original worker or walk.
        sealed class WellWatch
        {
            readonly IIsland map;
            readonly Ground ground;
            readonly Wellhead well;
            readonly int[] work, waiting, unloading;
            readonly float[] carried;
            readonly byte[] strokes;
            readonly Sheep[] sheep;
            readonly int minimum;
            readonly float turns;
            int visits, draws, loads, delivered, kilograms, delays, longest, misses;
            int drawer = -1, picked, longestUnload;
            float nearest = float.PositiveInfinity, shortestHaul = float.PositiveInfinity, longestHaul, distanceHauled;
            byte[] winding, loaded, approach;
            int actor = -1;
            BodyShape build;
            BodyMotion body;
            BodyPose pose;
            float left, right, travel;

            internal WellWatch(IIsland map, Ground ground, Village village)
            {
                this.map = map;
                this.ground = ground;
                well = ground.Well;
                WorldSuite.CheckWellContacts(map);
                work = new int[village.Residents.Length];
                strokes = new byte[work.Length];
                waiting = new int[work.Length];
                unloading = new int[work.Length];
                carried = new float[work.Length];
                sheep = village.Sheep.ToArray();
                // Empty descent at two turns/s and the fastest unladen
                // ascent give a lower bound independent of worker choice.
                turns = Wellhead.Lift(map) / (2 * MathF.PI * .109f);
                minimum = (int)((.75f + turns * (.5f + 1 / (1.24f * 1.10f))) * Rules.Hz);
            }

            static ActorPose Pose(in Resident r) => new ActorPose(r.Id, ActorKind.Resident,
                new PropPose(r.Position, r.Y, r.Yaw), r.Velocity, r.Gaze, r.LoadKg, r.Phase, pose: (byte)r.Job);

            // Drive the unmodified body solver at two frames per actual
            // simulation step, using the first uninterrupted visit. Keep
            // the entrant's proportions, orientation and sloping supports.
            void Hands(in Resident before, in Resident r)
            {
                var now = Pose(r);
                var old = Pose(before);
                var action = WorkObservation.Observe(map, now, old, 1);
                if (r.LoadKg > 0)
                {
                    Require(!action.Drawing, "A loaded worker kept turning the well");
                    return;
                }
                Require(action.Drawing && action.Active && MathF.Abs(action.Phase - r.Phase) < .0001f,
                        "Lost the working hands at the well");
                if (draws > 0) return;
                Point foot = Point.Forward(r.Yaw).Right * .105f;
                var input = new BodyInput(r.Position, r.Y, r.Yaw, default,
                    FootSupport.Ground(map, r.Position - foot), FootSupport.Ground(map, r.Position + foot))
                    { Gaze = r.Gaze - r.Position };
                if (actor != r.Id || before.Job != Job.Tend)
                {
                    actor = r.Id;
                    build = BodyShape.Resident(r.Identity.Face, r.Identity.Height);
                    body = new BodyMotion(build);
                    pose = body.Step(input, 1f / 60);
                    left = right = float.PositiveInfinity;
                    travel = 0;
                }
                float turn = MathF.IEEERemainder(r.Phase - before.Phase, 1);
                for (int half = 1; half <= 2; ++half)
                {
                    input.Work = half == 2 ? action : WorkObservation.Observe(map, now, old, .5f);
                    if (before.Job == Job.Tend && before.Gaze.Equals(well.Grip))
                        Require(MathF.Abs(MathF.IEEERemainder(input.Work.Phase - before.Phase - turn * half / 2, 1)) < .0001f,
                                "The windlass changed direction between actor samples");
                    var next = body.Step(input, 1f / 60);
                    left = MathF.Min(left, Touch(next.LeftArm));
                    right = MathF.Min(right, Touch(next.RightArm));
                    if (work[r.Id] > Rules.Hz / 2)
                    {
                        Require(next.LeftFoot.Planted && next.RightFoot.Planted, "Sliding foot during a draw");
                        travel += Vector3.Distance(pose.LeftArm.Hand, next.LeftArm.Hand) +
                                  Vector3.Distance(pose.RightArm.Hand, next.RightArm.Hand);
                    }
                    pose = next;
                }
            }

            float Touch(ArmPose arm)
            {
                Point at = new Point(arm.Hand.X, arm.Hand.Z);
                Require((arm.Hand.Y > well.Base + .972f || at.Distance(well.Center) > .974f) &&
                        MathF.Abs(Vector3.Distance(arm.Shoulder, arm.Elbow) - build.Arm) < .001f &&
                        MathF.Abs(Vector3.Distance(arm.Elbow, arm.Hand) - build.Forearm) < .001f,
                        "Stretched arm or palm through the well curb");
                Point d = at - well.Grip;
                float offset = Rules.Clamp(d.Dot(well.Outward.Right), -.15f, .15f);
                float y = arm.Hand.Y - well.Base - 1.18f;
                return MathF.Sqrt((d - well.Outward.Right * offset).Squared + y * y);
            }

            internal void Sample(Village village, Resident[] previous)
            {
                int hands = 0;
                bool near = false, occupied = false;
                foreach (ref readonly Resident r in village.Residents)
                {
                    ref readonly Resident old = ref previous[r.Id];
                    float pad = old.LoadKg == 0 ? .265f : .315f;
                    float distance = Segment(well.Center, old.Position, r.Position);
                    nearest = MathF.Min(nearest, distance - pad);
                    if (distance < .944f + pad - .0001f || well.Crosses(old.Position, r.Position, pad))
                        throw new System.IO.InvalidDataException($"Well penetration {map.Seed}/{r.Id} at {village.Tick}");
                    float gap = r.Position.Distance(well.Stance);
                    occupied |= gap < .76f;
                    if (old.Load == Goods.Water) carried[r.Id] += old.Position.Distance(r.Position);
                    // Watch only hands at work. A crossing guest can make
                    // someone wait at the rail without extending the pour.
                    if (r.Load == Goods.Water && r.LoadKg > 0 && r.Errand == Errand.Inn && r.Job == Job.Tend)
                    {
                        int ticks = ++unloading[r.Id];
                        longestUnload = Math.Max(longestUnload, ticks);
                        Require(ticks <= 2 * Rules.Hz + 100 + r.LoadKg * 5,
                            $"Serving the inn with a full bucket on {map.Seed}/{r.Id} after {ticks} ticks");
                    }
                    else if (r.Load != Goods.Water || r.LoadKg == 0) unloading[r.Id] = 0;
                    if (r.Errand == Errand.Well && r.Job == Job.Rest && r.Gaze.Equals(well.Grip) &&
                        r.DelayedTicks > old.DelayedTicks)
                    {
                        if (waiting[r.Id]++ == 0) delays++;
                        longest = Math.Max(longest, waiting[r.Id]);
                    }
                    else waiting[r.Id] = 0;
                    if (old.Errand == Errand.Well && r.Misses > old.Misses) misses++;
                    if (r.Errand != Errand.Well || r.CapacityKg <= 0) continue;
                    near |= gap < 1.25f;
                }
                if (near && !occupied && approach == null) approach = village.Save();
                foreach (ref readonly Sheep ewe in village.Sheep)
                {
                    ref Sheep last = ref sheep[ewe.Id];
                    Require(!well.Crosses(last.Position, ewe.Position, .33f), "Ewe crossed the shaft");
                    last = ewe;
                }

                foreach (var e in village.Events)
                {
                    if (e.Source != Source.Resident) continue;
                    var r = village.Residents[e.Id];
                    if (e.Cue == LifeCue.Work && r.Errand == Errand.Well)
                    {
                        Require(e.Position.Equals(well.Grip) && e.Y == well.Base + Wellhead.GripHeight,
                                "Well work did not sound at the grip");
                        visits++;
                        work[r.Id] = 0;
                        strokes[r.Id] = 0;
                    }
                    if (e.Goods != Goods.Water) continue;
                    if (e.Cue == LifeCue.Collect)
                    {
                        float elapsed = (work[e.Id] + 1) * Rules.Seconds;
                        float speed = 1.24f / (1 + .045f * e.Amount);
                        float ascent = elapsed - .75f - turns / 2;
                        Require(strokes[e.Id] == 7 && ascent >= turns / (1.10f * speed) &&
                                ascent <= turns / (.90f * speed) + Rules.Seconds &&
                                previous[e.Id].LoadKg == 0 &&
                                r.Load == Goods.Water && r.LoadKg == e.Amount && e.Amount == r.CapacityKg,
                                "Bucket appeared before contact or exceeded capacity");
                        carried[e.Id] = 0;
                        if (draws == 0)
                            Require(actor == e.Id && MathF.Max(left, right) < .09f && travel > .3f,
                                    $"No grip on well {map.Seed}/{e.Id}, hands {left:F3}/{right:F3}, travel {travel:F3}");
                        draws++;
                        loads += e.Amount;
                        if (e.Id == drawer && loaded == null)
                        {
                            picked = (int)village.Tick;
                            loaded = village.Save();
                        }
                    }
                    if (e.Cue == LifeCue.Deliver)
                    {
                        Require(carried[e.Id] > 0 && previous[e.Id].LoadKg == e.Amount &&
                                previous[e.Id].Errand is Errand.Garden or Errand.Inn &&
                                r.Position.Distance(previous[e.Id].Destination) <= .82f,
                                "Water delivered without carrying it to the recipient");
                        shortestHaul = MathF.Min(shortestHaul, carried[e.Id]);
                        longestHaul = MathF.Max(longestHaul, carried[e.Id]);
                        distanceHauled += carried[e.Id];
                        delivered++;
                        kilograms += e.Amount;
                    }
                }
                foreach (ref readonly var r in village.Residents)
                {
                    // Service can assign the next errand on the same tick.
                    if (r.Job != Job.Tend || previous[r.Id].Errand != Errand.Well) continue;
                    hands++;
                    Require(hands == 1 && !r.Moving && r.Gaze.Equals(well.Grip) &&
                            Point.Forward(r.Yaw).Dot((well.Grip - r.Position).Unit) > .97f &&
                            ground.Dry(r.Position, .315f) && well.InReach(r.Position, r.Y) &&
                            ground.Visible(r.Position, r.Y + 1.2f, well.Grip, well.Base + 1.18f),
                            "More than one worker, blind draw or missing footing at the well");
                    Hands(previous[r.Id], r);
                    work[r.Id]++;
                    ref readonly var prior = ref previous[r.Id];
                    if (prior.Job != Job.Tend || !prior.Gaze.Equals(well.Grip)) continue;
                    float angle = r.Phase - prior.Phase;
                    angle -= MathF.Round(angle);
                    Require(MathF.Abs(angle) <= 2 * Rules.Seconds + .0001f, "Unbounded windlass turn");
                    strokes[r.Id] |= (byte)(angle < -.0001f ? 1 : angle > .0001f ? 4 : 2);
                    if (drawer == -1 && r.CapacityKg > 0 && strokes[r.Id] == 3)
                    {
                        drawer = r.Id;
                        winding = village.Save();
                    }
                }
            }

            internal void Finish(Sailor[] deck)
            {
                if (map.Port.Abandoned)
                {
                    Require(draws == 0 && visits == 0, "Unattended bucket at an abandoned well");
                    return;
                }
                Require(draws > 0 && delivered == draws && loads == kilograms && loaded != null && approach != null,
                        $"Well supply {map.Seed} draws={draws} delivered={delivered} {kilograms}/{loads} kg");
                var witness = Village.Restore(map, winding);
                var changed = Reload(map, witness);
                Point at = well.Stance + well.Outward;
                // A lane, fence or pier can occupy one side of the apron.
                // Use a dry stance from which the visitor can see the worker.
                bool CanCall(Point point) => ground.Dry(point, .335f) &&
                    ground.Visible(point, ground.Height(point) + 1.5f, well.Stance, well.Base + 1.2f);
                for (int i = 1; !CanCall(at) && i <= 12; i++)
                    at = well.Stance + Point.Forward(well.Outward.Yaw + (i % 2 == 0 ? i : -i - 1) * MathF.PI / 18);
                Require(CanCall(at), $"No dry footing for the witness on {map.Seed}");
                var caller = new[] { LifeWitness(map, at, (well.Stance - at).Yaw) };
                LifeTick(map, changed, caller, new[] { new Command(1, default, caller[0].Yaw, action: Verb.Call) });
                Require(changed.Residents[drawer].Job == Job.Startled && changed.Residents[drawer].LoadKg == 0,
                        "Uninterrupted work after a nearby call");
                Require(!WorkObservation.Observe(map, Pose(changed.Residents[drawer]), Pose(witness.Residents[drawer]), 1)
                            .Drawing, "A startled worker kept turning the well");
                changed = Reload(map, changed);
                while ((int)witness.Tick < picked) LifeTick(map, witness, deck);
                Require(witness.Save().AsSpan().SequenceEqual(loaded), "Well draw changed on replay");
                int resumed = 0, delayed = 0;
                while (changed.Tick < (ulong)(picked + 20 * Rules.Hz) && delayed == 0)
                {
                    LifeTick(map, changed, deck);
                    foreach (var e in changed.Events)
                    {
                        if (e.Source != Source.Resident || e.Id != drawer) continue;
                        if (e.Cue == LifeCue.Resume) resumed++;
                        Require(e.Cue != LifeCue.Work || !e.Position.Equals(well.Grip),
                                "A paused draw restarted from an empty bucket");
                        if (e.Cue == LifeCue.Collect && e.Goods == Goods.Water) delayed = (int)e.Tick - picked;
                    }
                }
                Require(resumed > 0 && delayed > 0, $"Interrupted draw did not resume later on {map.Seed}");

                var blocked = Village.Restore(map, approach);
                var visitor = new[] { LifeWitness(map, well.Stance) };
                int waits = 0;
                // Hold the grip for three seconds, and on until a worker
                // has had to wait there. One may stop on the way to greet
                // a neighbour. Nobody may draw at any point meanwhile.
                for (int i = 0; i < 3 * Rules.Hz || waits == 0 && i < 10 * Rules.Hz; i++)
                {
                    LifeTick(map, blocked, visitor);
                    foreach (ref readonly var r in blocked.Residents)
                    {
                        if (r.Errand != Errand.Well) continue;
                        Require(r.Job != Job.Tend || !r.Gaze.Equals(well.Grip), "Reached the occupied grip");
                        if (r.Job == Job.Rest && r.Gaze.Equals(well.Grip)) waits++;
                    }
                    foreach (var e in blocked.Events)
                        Require(e.Cue != LifeCue.Collect || e.Goods != Goods.Water, "Water collected through a visitor");
                }
                blocked = Reload(map, blocked);
                int recovery = 0;
                for (int i = 1; i <= 30 * Rules.Hz && recovery == 0; i++)
                {
                    LifeTick(map, blocked, deck);
                    foreach (var e in blocked.Events)
                        if (e.Cue == LifeCue.Collect && e.Goods == Goods.Water) recovery = i;
                }
                Require(waits > 0 && recovery >= minimum, $"No wait or physical recovery at well {map.Seed}");
                Console.WriteLine($"  well {map.Seed} stand={well.Stance} lift={Wellhead.Lift(map):F2} " +
                    $"nearest={nearest:F4} visits={visits} draws={draws} delivered={delivered} kg={kilograms} " +
                    $"unload={longestUnload} waits={delays} longest={longest} misses={misses} call={delayed} cleared={recovery} " +
                    $"grip={MathF.Max(left, right):F4} path={travel:F3} " +
                    $"short={shortestHaul:F3} long={longestHaul:F3} carried={distanceHauled:F3}m");
            }
        }
    }
}
