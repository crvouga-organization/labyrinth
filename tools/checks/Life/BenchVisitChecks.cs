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
        static float ToolGap(MarketRole role, float x, float z, float y)
        {
            static float Outside(float p, float lo, float hi) => Max(0, Max(lo - p, p - hi));
            static float Gap(float a, float b, float c) => Sqrt(a * a + b * b + c * c);
            x += BenchPiece.Offset(role);
            switch (role)
            {
                case MarketRole.Miller:
                    // Clear the full tilted hoop including its cord and the
                    // whole bowl. Keep the space under the leaning rim solid.
                    float bowl = Gap(Max(0, new Point(x - BenchPiece.MealAt, z).Length - BenchPiece.MealRadius),
                                     Outside(y, 0, BenchPiece.MealLip), 0);
                    float lean = BenchPiece.SieveLean, scale = Sqrt(1 + lean * lean);
                    float up = y - BenchPiece.SieveHeight, outwards = z - BenchPiece.SieveZ;
                    float depth = (outwards + up * lean) / scale - BenchPiece.SieveRear;
                    float rim = new Point(x, (up - outwards * lean) / scale).Length - BenchPiece.SieveR;
                    return Min(bowl, Gap(Max(0, rim - BenchPiece.Binding),
                               Outside(depth, 0, BenchPiece.SieveDepth + BenchPiece.Binding), 0));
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

        static void ScoopSupport()
        {
            var scoop = BenchPiece.Scoop;
            var centre = new Point(BenchPiece.MealAt, 0);
            float first = scoop.A.Distance(centre), run = scoop.A.Distance(scoop.B);
            float slope = (scoop.End - scoop.Start) / run;
            float underside = scoop.Start - scoop.Radius * Sqrt(1 + slope * slope);
            float Gap(float r) => Abs(underside + (r - first) * slope - BenchPiece.MealLip);
            // Across a flat and at a vertex of the seven-sided rim.
            float corner = BenchPiece.MealRadius * .95f;
            Require(Gap(corner) < .003f && Gap(corner * Cos(PI / 7)) < .003f &&
                    first + run * scoop.Grip > BenchPiece.MealRadius && underside < BenchPiece.MealLip,
                    "the scoop must rest on the bowl rim with room for a hand");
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
                float clearance = 10, wood = 10, gap = 0, step = 0;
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
                    // At rest the wrist is outside the rail. A flared
                    // elbow here makes the arm look stuck on the tool.
                    if (k == -5)
                        Require(arm.Elbow.Y <= arm.Shoulder.Y + .02f * height,
                                $"raised resting elbow at {seed}/{who.Id}, {height:F3} m");
                    if (prior != default) step = Max(step, Vector3.Distance(prior, arm.Elbow));
                    prior = arm.Elbow;
                    if (input.Touch.Amount >= .9999f) gap = Max(gap, Vector3.Distance(input.Touch.Palm(height), arm.Hand));
                    for (int j = 0; j <= 20; j++)
                    {
                        var p = Vector3.Lerp(arm.Hand, arm.Elbow, j / 20f);
                        Point d = new Point(p.X, p.Z) - room.Bench.Center;
                        float x = d.Dot(bench.Facing), z = d.Dot(bench.Outward), y = p.Y - bench.Board;
                        clearance = Min(clearance, ToolGap(who.Role, x, z, y));
                        if (z <= room.Bench.Depth * .5f + .044f && Abs(x) <= room.Bench.Length * .5f + .04f)
                        {
                            bool block = room.Counter.Length > 0 && z < .285f && Abs(x) < .645f;
                            wood = Min(wood, y - (block ? .052f : 0));
                        }
                    }
                }
                Require(gap < .003f && step < .10f && clearance > .05f && wood > .032f,
                    $"bench {seed}/{who.Id}, {height:F3} m, gap {gap:F4}, elbow {step:F4}, clearance {clearance:F4}, wood {wood:F4}");
            }
        }

        static BodyInput BenchInput(ISettlement town, in Resident r)
        {
            var actor = new ActorPose(r.Id, ActorKind.Resident, new PropPose(r.Position, r.Y, r.Yaw),
                r.Velocity, r.Gaze, r.LoadKg, r.Phase, pose: (byte)r.Posture);
            var floor = new FootSupport(r.Position, r.Y);
            var input = new BodyInput(r.Position, r.Y, r.Yaw, r.Velocity, floor, floor) { Gaze = r.Gaze - r.Position };
            WorkObservation.Bedroom(town, actor, ref input);
            DayLife.Observe(town, actor, ref input);
            input.Work = WorkObservation.Observe(town, actor, actor, 1);
            return input;
        }

        static void BenchConversation(ISettlement town, Village source, int id, HouseBench b)
        {
            var worker = source.Residents[id];
            var ground = new Ground(town, source.Farmer >= 0);
            Sailor Looking(Point at)
            {
                var s = LifeWitness(town, at, (b.Seat - at).Yaw);
                s.Y = worker.Home.Floor;
                return s;
            }
            var caller = Looking(b.At + b.Outward * .9f);
            var back = caller;
            back.Yaw += PI;
            var outside = Looking(b.Seat - b.Outward * 1.78f - b.Facing * .54f);
            var distant = Looking(b.Seat + b.Outward * (Harbor.Reach + .08f));
            Require(ground.Clear(caller.Position, caller.Position, .325f, worker.Home.Plot, worker.Home) &&
                    source.CanAnswer(id, caller), $"no caller stance at {town.Seed}/{id}");
            Require(!source.CanAnswer(id, back) && !source.CanAnswer(id, distant) &&
                    outside.Position.Distance(b.Seat) < Harbor.Reach && !source.CanAnswer(id, outside),
                    $"visitor at {town.Seed}/{id} sight, facing or reach");
            var crew = new[] { caller };
            var call = new[] { new Command(1, default, caller.Yaw, action: Verb.Call) };
            var quiet = Planted(town, Reload(town, source));
            var heard = Planted(town, Reload(town, source));
            var body = new BodyMotion(BodyShape.Resident(worker.Identity.Face, worker.Identity.Height));
            var working = BenchInput(town, worker);
            body.Step(working, Rules.Seconds);
            LifeTick(town, quiet, crew);
            LifeTick(town, heard, crew, call);
            int Voices(Village v)
            {
                int n = 0;
                foreach (var e in v.Events)
                    if (e.Source == Source.Resident && e.Id == id && e.Cue == LifeCue.Greet)
                    {
                        Require(e.Position.Equals(b.Seat), "voice away from stool");
                        n++;
                    }
                return n;
            }
            var replay = Planted(town, Reload(town, heard));
            int greeting = 0, replies = 0, delay = 0;
            bool paused = false, returned = false;
            Require(quiet.Residents[id].Job == Job.Tend && heard.Residents[id].Job == Job.Greet &&
                    heard.Residents[id].Gaze.Equals(caller.Position) && Voices(heard) == 0, $"call at {town.Seed}/{id}");
            // The slowest hunter needs nearly two seconds for the first
            // reach alone. Hold the reply to its original deadline and
            // require both contact and recovery on the first stroke.
            bool tending = false;
            for (int t = 0; t < 5 * Rules.Hz; t++)
            {
                if (t == Rules.Hz / 2)
                {
                    replay = Planted(town, Reload(town, heard));
                    var overlap = Planted(town, Reload(town, heard));
                    for (int j = 0; j <= Rules.Hz; ++j)
                    {
                        LifeTick(town, overlap, crew, j == 0 ? call : null);
                        Require(Voices(overlap) == (j == Rules.Hz ? 1 : 0), "talked over a repeated call");
                    }
                    foreach (var leaves in new[] { outside, distant, back, default(Sailor) })
                    {
                        var gone = Planted(town, Reload(town, heard));
                        // A moment out of sight or reach ends the exchange,
                        // even if the visitor steps back before the reply.
                        for (int j = 0; j < Rules.Hz; ++j)
                        {
                            LifeTick(town, gone, j == 0 ? new[] { leaves } : crew);
                            Require(Voices(gone) == 0, $"reply after departure at {town.Seed}/{id}");
                        }
                    }
                }
                int spoken = Voices(heard);
                if (spoken != 0)
                {
                    replies += spoken;
                    delay = t;
                    replay = Planted(town, Reload(town, heard));
                }
                var r = heard.Residents[id];
                var input = BenchInput(town, r);
                var pose = body.Step(input, Rules.Seconds);
                var hand = working.Touch.Side > 0 ? pose.RightArm.Hand : pose.LeftArm.Hand;
                Require(r.Position.Equals(worker.Position) && pose.OnBench && pose.Seated > .99f &&
                        r.Load == worker.Load && r.Deliveries == worker.Deliveries &&
                        quiet.Clock == heard.Clock && quiet.WheelPhase == heard.WheelPhase, $"left seat on {town.Seed}/{id}");
                if (r.Job == Job.Greet)
                {
                    greeting++;
                    paused |= !input.Touch.Working && input.Gaze.Equals(caller.Position - b.Seat) &&
                              Vector3.Distance(hand, working.Touch.Palm(body.Height)) > .07f;
                }
                tending |= r.Job == Job.Tend;
                Require(tending ? r.Job == Job.Tend && r.Phase <= .34f : t < 3 * Rules.Hz,
                        $"missed first stroke after greeting on {town.Seed}/{id} at {t}");
                if (r.Job == Job.Tend && input.Touch.Amount > .9999f &&
                    Vector3.Distance(hand, input.Touch.Palm(body.Height)) < .003f)
                {
                    returned = true;
                    break;
                }
                LifeTick(town, quiet, crew);
                LifeTick(town, heard, crew);
                LifeTick(town, replay, crew);
                SameLifeEvents(heard, replay);
            }
            float duration = Audio.CallShape.Seconds * Rules.Hz;
            Require(replies == 1 && delay >= duration && delay <= duration + .2f * Rules.Hz &&
                    greeting - delay >= duration, $"overlap, missed or duplicated reply on {town.Seed}/{id}");
            Require(paused && returned && heard.Save().AsSpan().SequenceEqual(replay.Save()),
                    $"greeting on {town.Seed}/{id}, paused={paused}, resumed={returned}");
            // In the trading conversation the expedition already sends the voice.
            quiet.Answer(id, 0, caller.Position);
            LifeTick(town, quiet, crew);
            Require(quiet.Residents[id].Job == Job.Greet, "lost the conversation at the bench");
            Require(Voices(quiet) == 0, "duplicate trade voice");
            Console.WriteLine($"House {town.Seed}/{id} heard at {source.Tick + 1}, replied after {delay} ticks, resumed after reload");
        }

        // One real visitor beside the foot of a mat. A glance is enough.
        // No extra sleep, reach prompt or decision to move across the room.
        static bool PassingTheBed(ISettlement town, Village day, int id)
        {
            var r = day.Residents[id];
            var bed = BenchInput(town, r).Bed;
            var ground = new Ground(town, day.Farmer >= 0);
            foreach (float side in new[] { -.83f, .83f })
            {
                var foot = r.Position - bed.Headward * 1.35f + bed.Headward.Right * side;
                var home = r.Home;
                if (!home.Inside(foot) || !ground.Clear(foot, foot, .325f, home.Plot, home) ||
                    !ground.Visible(r.Position, r.Y + .46f * r.Identity.Height, foot, home.Floor + 1.4f)) continue;
                bool busy = false;
                foreach (var other in day.Residents)
                    if (other.Id != id && (other.Position.Distance(foot) < .95f ||
                        other.Position.Distance(r.Position) < r.Position.Distance(foot))) busy = true;
                if (busy) continue;
                var visitor = LifeWitness(town, foot);
                visitor.Y = home.Floor;
                var absent = Planted(town, Reload(town, day));
                var present = Planted(town, Reload(town, day));
                var crew = new[] { visitor };
                var nobody = Array.Empty<Sailor>();
                Village joined = null;
                for (int t = 1; t <= 24; ++t)
                {
                    var company = t <= 14 ? crew : nobody;
                    LifeTick(town, absent, nobody);
                    LifeTick(town, present, company);
                    if (joined != null)
                    {
                        LifeTick(town, joined, company);
                        SameLifeEvents(present, joined);
                    }
                    if (t == 10) joined = Planted(town, Reload(town, present));
                    var watched = present.Residents[id];
                    var quiet = absent.Residents[id];
                    if (quiet.Posture != Job.Sit) return false;
                    Require(watched.Posture == Job.Sit && watched.Position.Equals(quiet.Position) &&
                            !watched.InBed && watched.Hunger == quiet.Hunger, "a visitor moved a seated housemate");
                    if (t == 9)
                        Require(watched.Gaze.Equals(foot) && !quiet.Gaze.Equals(foot), "missed somebody beside the mat");
                    if (t == 24) Require(!watched.Gaze.Equals(foot), "watched a visitor who had left");
                }
                Require(joined != null && present.Save().AsSpan().SequenceEqual(joined.Save()), "lost the seated glance on reload");
                Console.WriteLine($"Mat on {town.Seed} at {day.Tick}, {id} looked up from {r.Position} at {foot}");
                return true;
            }
            return false;
        }

        static void BenchDays(string[] surveys)
        {
            ScoopSupport();
            int total = 0, checks = 0;
            foreach (string spec in surveys)
            {
                var town = (ISettlement)(File.Exists(spec) ? Surveyor.Read(File.ReadAllBytes(spec)).First :
                    Surveyor.Survey(Rules.ParseSeed(spec), 1, null, default));
                var v = Planted(town, new Village(town, families: true));
                var away = Array.Empty<Sailor>();
                int n = town.Homes.Count;
                int use = 0, touches = 0, standing = 0, seated = 0, longest = 0;
                var waiting = new int[v.Residents.Length];
                bool glance = false;
                var lastSeat = new ulong[v.Residents.Length];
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
                    foreach (var resident in v.Residents)
                    {
                        if (resident.Moving && lastSeat[resident.Id] != 0)
                        {
                            Require(v.Tick - lastSeat[resident.Id] >= Rules.Hz,
                                    $"Walked before standing on {town.Seed}/{resident.Id}, tick {v.Tick}");
                            lastSeat[resident.Id] = 0;
                        }
                        if (!resident.Home.Fitted || resident.Errand != Errand.Bed || resident.Moving ||
                            resident.Position.Distance(resident.Home.Bed) >= .072f || resident.LoadKg > 0)
                        {
                            waiting[resident.Id] = 0;
                            continue;
                        }
                        if (resident.Posture == Job.Rest)
                        {
                            standing++;
                            longest = Math.Max(longest, ++waiting[resident.Id]);
                            continue;
                        }
                        bool arrival = waiting[resident.Id] > 0;
                        waiting[resident.Id] = 0;
                        if (resident.Posture != Job.Sit) continue;
                        seated++;
                        lastSeat[resident.Id] = v.Tick;
                        if (!arrival) continue;
                        var held = BenchInput(town, resident);
                        Require(held.SittingUp && held.Bed.Active && !resident.InBed &&
                                Abs(held.Bed.MatY - resident.Home.Floor - .07f) < .002f,
                                $"Lost support for {resident.Id} at {resident.Position} on {town.Seed}");
                        if (!glance && v.Clock < Rules.Dusk - Rules.Hz)
                            glance = PassingTheBed(town, v, resident.Id);
                    }
                    for (int i = 0; i < n; i++)
                    {
                        if (motions[i] == null) continue;
                        var r = v.Residents[i];
                        if (r.Errand != Errand.Bed || r.InBed) continue;
                        var seat = benches[i];
                        if (!r.Destination.Equals(seat.At)) continue;
                        if (seat.Piece.Radius > 0 && !trial && r.Home.Inside(r.Position) && r.Position.Distance(seat.At) > 1.1f)
                        {
                            OccupiedStool(town, v, i, seat);
                            trial = true;
                            checks++;
                        }
                        var input = BenchInput(town, r);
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
                        gap = Max(gap, Vector3.Distance(hand, input.Touch.Palm(r.Identity.Height)));
                        Require(gap < .003f, $"lost the workpiece on {town.Seed}/{i} t={v.Tick}, {gap:F3} m");
                        if (!worked[i]) { use++; worked[i] = true; }
                        touches++;
                        if (!reloaded)
                        {
                            BenchConversation(town, v, i, seat);
                            v = Planted(town, Reload(town, v));
                            reloaded = true;
                        }
                    }
                } while (v.Clock != 0 && v.Tick < 3 * Rules.Day);
                int asleep = 0;
                foreach (var r in v.Residents)
                {
                    if (!r.InBed) continue;
                    asleep++;
                    Require(!v.CanAnswer(r.Id, LifeWitness(town, r.Position)), $"sleeper answered at {town.Seed}/{r.Id}");
                }
                Require(v.Clock == 0 && asleep == v.Residents.Length, $"home {town.Seed}, only {asleep}/{v.Residents.Length} asleep");
                Require(longest <= 4 * Rules.Hz, $"Left somebody standing on the mat on {town.Seed} for {longest} ticks");
                Console.WriteLine($"Rolls {town.Seed}, {seated * Rules.Seconds:F1} s seated, longest standing {longest} ticks");
                Console.WriteLine($"Homes {town.Seed}, {use} workbenches, {touches} contacts, {1000 * gap:F2} mm worst reach, " +
                                  $"{standing * Rules.Seconds:F1}s standing on mats, {asleep} asleep");
                total += use;
            }
            Require(total > 0 && checks > 0, "no usable household bench in survey");
        }
    }
}
