using System;
using System.IO;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Motion;
using Labyrinth.Player;
using Labyrinth.World;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Keep the measured approach and the time of day. Occupy only the
        // standing space beyond the stool. The resident can go back to bed
        // around the same corner before the visitor decides to move.
        static void OccupiedStool(ISettlement town, Village source, int id, in HouseBench seat)
        {
            var clear = Planted(town, Reload(town, source));
            var held = Planted(town, Reload(town, source));
            var before = source.Residents[id];
            var visitor = LifeWitness(town, seat.At);
            visitor.Y = before.Home.Floor;
            var crew = new[] { visitor };
            var away = Array.Empty<Sailor>();
            bool used = false, missed = false;
            float gap = 9;
            Village replay = null;
            for (int i = 0; i < 38 * Rules.Hz; i++)
            {
                LifeTick(town, clear, away);
                LifeTick(town, held, crew);
                if (replay != null)
                {
                    LifeTick(town, replay, crew);
                    SameLifeEvents(held, replay);
                }
                var r = held.Residents[id];
                gap = Min(gap, r.Position.Distance(visitor.Position));
                Require(r.Job != Job.Tend || !r.Destination.Equals(seat.At), $"occupied stool on {town.Seed}/{id}");
                if (replay == null && r.DelayedTicks > before.DelayedTicks)
                    replay = Planted(town, Reload(town, held));
                used |= clear.Residents[id].Job == Job.Tend && clear.Residents[id].Destination.Equals(seat.At);
                missed |= r.Destination.Equals(r.Home.Bed) && r.Position.Distance(r.Home.Bed) < .07f;
                Require(held.Clock == clear.Clock && held.WheelPhase == clear.WheelPhase && r.Load == before.Load,
                        "a blocked stool changed the clock, mill or goods in hand");
                if (used && missed) break;
            }
            Require(used && missed && gap >= .56f && replay != null && held.Save().AsSpan().SequenceEqual(replay.Save()),
                $"stool on {town.Seed}/{id}: worked={used}, home={missed}, nearest={gap:F3} m, replay={replay != null}");
            Console.WriteLine($"House {town.Seed}/{id} interrupted at {source.Tick}, {gap:F3} m clear, " +
                $"{held.Residents[id].DelayedTicks - before.DelayedTicks} delayed ticks, came home after reload");
        }

        // Check the whole sleeve on the way up, along the working length
        // and on the way down. Include the iron behind the grip. The hook
        // uses its full annulus and the flat blades their bounding rectangles.
        static float IronGap(MarketRole role, float x, float z, float y)
        {
            static float Outside(float p, float lo, float hi) => Max(0, Max(lo - p, p - hi));
            static float Gap(float a, float b, float c) => Sqrt(a * a + b * b + c * c);
            x += BenchPiece.Offset(role);
            switch (role)
            {
                case MarketRole.Farmer:
                    var hook = BenchPiece.Sickle;
                    float r = new Point(x - hook.B.X - .18f, z - hook.B.Z).Length;
                    return Gap(Outside(r, .131f, .19f), 0, y - hook.End);
                case MarketRole.Gardener:
                    var t = BenchPiece.Trowel;
                    return Gap(Outside(x - t.A.X, -.384f, -.183f), Max(0, Abs(z - t.A.Z) - .071f), y - t.Start);
                case MarketRole.Hunter:
                    var first = BenchPiece.Shaft(0);
                    return Gap(Outside(x - first.B.X, -.064f, 0),
                               Outside(z, first.B.Z - .025f, BenchPiece.Shaft(2).B.Z + .025f), y - first.End);
                case MarketRole.Forester:
                    return Gap(Outside(x + .184f, -.132f, .136f), Max(0, Abs(z) - .041f), Outside(y, .244f, .359f));
                default: return float.MaxValue;
            }
        }

        static void SweepBench(ulong seed, in Resident who, in Interior room, in HouseBench bench)
        {
            if (bench.Piece.Radius == 0) return;
            var floor = new FootSupport(bench.At, room.Floor);
            var look = bench.Surface(.5f, out _);
            int side = bench.Outward.Dot(bench.Facing.Right) < 0 ? 1 : -1;
            foreach (float height in new[] { 1.5f, who.Identity.Height, 1.96f })
            {
                var body = new BodyMotion(BodyShape.Resident(who.Identity.Face, height));
                float blade = 10, wood = 10, gap = 0, step = 0;
                Vector3 prior = default;
                for (int k = -80; k < 193; ++k)
                {
                    bool working = k >= 0 && k <= 120;
                    var input = new BodyInput(bench.At, room.Floor, bench.Facing.Yaw, default, floor, floor)
                    {
                        Gaze = (working ? look : bench.Window) - bench.At
                    };
                    if (k >= -60 && k < 145) BodyMotion.AtWorkbench(ref input, bench, working, k / 120f);
                    var pose = body.Step(input, 1 / 60f);
                    if (k < -61) continue;
                    var arm = side > 0 ? pose.RightArm : pose.LeftArm;
                    if (prior != default) step = Max(step, Vector3.Distance(prior, arm.Elbow));
                    prior = arm.Elbow;
                    if (input.Touch.Amount >= .9999f) gap = Max(gap, Vector3.Distance(input.Touch.Palm, arm.Hand));
                    for (int j = 0; j <= 20; j++)
                    {
                        var p = Vector3.Lerp(arm.Hand, arm.Elbow, j / 20f);
                        Point d = new Point(p.X, p.Z) - room.Bench.Center;
                        float x = d.Dot(bench.Facing), z = d.Dot(bench.Outward), y = p.Y - bench.Board;
                        blade = Min(blade, IronGap(who.Role, x, z, y));
                        if (z <= room.Bench.Depth * .5f + .044f && Abs(x) <= room.Bench.Length * .5f + .04f)
                        {
                            bool block = room.Counter.Length > 0 && z < .285f && Abs(x) < .645f;
                            wood = Min(wood, y - (block ? .052f : 0));
                        }
                    }
                }
                Require(gap < .003f && step < .10f && blade > .05f && wood > .032f,
                    $"bench {seed}/{who.Id}, {height:F3} m, gap {gap:F4}, elbow {step:F4}, blade {blade:F4}, wood {wood:F4}");
            }
        }

        static void BenchDays(string[] surveys)
        {
            int total = 0, checks = 0;
            foreach (string spec in surveys)
            {
                var town = (ISettlement)(File.Exists(spec) ? Surveyor.Read(File.ReadAllBytes(spec)).First :
                    Surveyor.Survey(Rules.ParseSeed(spec), 1, null, default));
                var v = Planted(town, new Village(town, families: true));
                var away = Array.Empty<Sailor>();
                int n = town.Homes.Count;
                int use = 0, touches = 0, standing = 0;
                var motions = new BodyMotion[n];
                var benches = new HouseBench[n];
                var rooms = new Interior[n];
                var worked = new bool[n];
                bool trial = false, reloaded = false;
                float gap = 0;
                for (int i = 0; i < n; i++)
                {
                    if (!Interior.TryGet(town, i, out rooms[i]) || !rooms[i].Furnished || rooms[i].Loft.Built) continue;
                    var r = v.Residents[i];
                    motions[i] = new BodyMotion(BodyShape.Resident(r.Identity.Face, r.Identity.Height));
                    benches[i] = new HouseBench(rooms[i], r.Role);
                    SweepBench(town.Seed, r, rooms[i], benches[i]);
                }
                do
                {
                    LifeTick(town, v, away);
                    for (int i = 0; i < n; i++)
                    {
                        if (motions[i] == null) continue;
                        var r = v.Residents[i];
                        if (r.Errand != Errand.Bed || r.InBed) continue;
                        if (r.Job == Job.Rest && r.Position.Distance(r.Home.Bed) < .1f) standing++;
                        var seat = benches[i];
                        if (!r.Destination.Equals(seat.At)) continue;
                        if (seat.Piece.Radius > 0 && !trial && r.Home.Inside(r.Position) && r.Position.Distance(seat.At) > 1.1f)
                        {
                            OccupiedStool(town, v, i, seat);
                            trial = true;
                            checks++;
                        }
                        var actor = new ActorPose(i, ActorKind.Resident, new PropPose(r.Position, r.Y, r.Yaw),
                            r.Velocity, r.Gaze, r.LoadKg, r.Phase, pose: (byte)r.Job);
                        var floor = new FootSupport(r.Position, r.Y);
                        var input = new BodyInput(r.Position, r.Y, r.Yaw, r.Velocity, floor, floor) { Gaze = r.Gaze - r.Position };
                        WorkObservation.Bedroom(town, actor, ref input);
                        DayLife.Observe(town, actor, ref input);
                        input.Work = WorkObservation.Observe(town, actor, actor, 1);
                        var pose = motions[i].Step(input, Rules.Seconds);
                        if (r.Job != Job.Tend || pose.Seated < .999f) continue;
                        Require(pose.OnBench && r.LoadKg == 0 && Abs(r.Y - rooms[i].Floor) < .001f &&
                            new Point(pose.Pelvis.X, pose.Pelvis.Z).Distance(seat.Seat) < .05f &&
                            // One boot may finish the turn while the other carries the weight.
                            (pose.LeftFoot.Planted || pose.RightFoot.Planted) &&
                            Abs(pose.LeftFoot.Sole.Y - r.Y) < .09f && Abs(pose.RightFoot.Sole.Y - r.Y) < .09f &&
                            (!pose.LeftFoot.Planted || Abs(pose.LeftFoot.Sole.Y - r.Y) < .007f) &&
                            (!pose.RightFoot.Planted || Abs(pose.RightFoot.Sole.Y - r.Y) < .007f),
                            $"no footing at the bench on {town.Seed}/{i} t={v.Tick} grip={pose.OnBench}, load={r.LoadKg}, " +
                            $"dy={r.Y-rooms[i].Floor:F4} hip={new Point(pose.Pelvis.X, pose.Pelvis.Z).Distance(seat.Seat):F4} " +
                            $"foot={pose.LeftFoot.Sole.Y-r.Y:F4}/{pose.RightFoot.Sole.Y-r.Y:F4} yaw={r.Yaw:F3} target={seat.Facing.Yaw:F3} phase={r.Phase:F3}");
                        if (input.Touch.Amount < .9999f) continue;
                        var hand = input.Touch.Side > 0 ? pose.RightArm.Hand : pose.LeftArm.Hand;
                        gap = Max(gap, Vector3.Distance(hand, input.Touch.Palm));
                        Require(gap < .003f, $"lost the workpiece on {town.Seed}/{i} t={v.Tick}, {gap:F3} m");
                        if (!worked[i]) { use++; worked[i] = true; }
                        touches++;
                        if (!reloaded)
                        {
                            v = Planted(town, Reload(town, v));
                            reloaded = true;
                        }
                    }
                } while (v.Clock != 0 && v.Tick < 3 * Rules.Day);
                int asleep = 0;
                foreach (var r in v.Residents) if (r.InBed) asleep++;
                Require(v.Clock == 0 && asleep == v.Residents.Length, $"home {town.Seed}, only {asleep}/{v.Residents.Length} asleep");
                Console.WriteLine($"Homes {town.Seed}, {use} workbenches, {touches} contacts, {1000 * gap:F2} mm worst reach, " +
                                  $"{standing * Rules.Seconds:F1}s standing on mats, {asleep} asleep");
                total += use;
            }
            Require(total > 0 && checks > 0, "no usable household bench in survey");
        }
    }
}
