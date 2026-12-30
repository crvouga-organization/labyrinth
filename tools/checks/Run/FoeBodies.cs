using System;
using System.Linq;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Bone = Labyrinth.Rendering.Flesh.Bone;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // A known grade rather than a particular shore. The same body can
        // stand on that soil or on a level surface two metres above it.
        static void CheckHoundBearing()
        {
            var hill = new TrailIsland(GuideForm(Creature.Hare), crossSlope: .42f);
            var here = new Point(5, 2);
            float rise = hill.Sample(here).Y;
            var dog = new Foe { Kind = FoeKind.Hound, State = FoeState.Prowl, Health = 9, Target = -1, At = here };
            int[] legs = { Cat.FrontL, Cat.FrontR, Cat.HindL, Cat.HindR };
            float flat = 0, worst = 0;
            for (int i = 0; i < 16; ++i)
            {
                dog.Yaw = i * MathF.PI / 8;
                dog.Y = rise;
                flat = MathF.Max(flat, Gap(Pose(null)));
                worst = MathF.Max(worst, Gap(Pose(hill)));
                dog.Y += 2;
                var raised = Pose(hill);
                var free = Pose(null);
                Require(raised.At == free.At && raised.Turn == free.Turn, "A hillside tilted the deck above it");
            }
            Console.WriteLine($"Hound on a cross slope, worst error {flat:F3} m flat and {worst:F3} m fitted");
            Require(flat > .22f && worst < .012f, "A hound's paws missed the surveyed bank");

            FoeActor Pose(IIsland island)
            {
                var actor = new FoeActor();
                Require(actor.Show(2, dog, dog, default, dog.Y, 1, 3, Rules.Seconds, null, land: island),
                    "No hound on the bank");
                return actor;
            }
            float Gap(FoeActor actor)
            {
                float error = 0;
                foreach (int leg in legs)
                {
                    // Bottom of the pad in FoesForms.Hound.
                    var sole = actor.Bones[leg + 2].Out(new Vector3(0, -.046f, .03f));
                    var p = actor.At + Vector3.Transform(sole, actor.Turn);
                    error = MathF.Max(error, MathF.Abs(p.Y - hill.Sample(new Point(p.X, p.Z)).Y));
                }
                return error;
            }
        }

        static void CheckHoundSteps()
        {
            var hill = new TrailIsland(GuideForm(Creature.Hare));
            int Count(float pace, int rate, out float highest)
            {
                var dog = new Foe { Kind = FoeKind.Hound, State = FoeState.Prowl, Health = 9, Target = -1 };
                var actor = new FoeActor();
                var contacts = new System.Collections.Generic.List<HoundStep>();
                int whole = 0, paws = 0;
                highest = 0;
                dog.At = new Point(3, -18); dog.Y = hill.Sample(dog.At).Y;
                for (int i = 0; i <= 5 * rate; i++)
                {
                    var prior = dog;
                    if (i > 0 && i <= 3 * rate) dog.At += new Point(0, pace / rate);
                    if (i == 4 * rate) dog.State = FoeState.Rest;
                    dog.Y = hill.Sample(dog.At).Y;
                    contacts.Clear();
                    actor.Show(3, prior, dog, default, dog.Y, 1, (float)i / rate, 1f / rate, null, true, hill, contacts);
                    Require(i <= 4 * rate || contacts.Count == 0, "A resting dog sounded a step");
                    foreach (var h in contacts)
                    {
                        int which = h.Paw - 3 * 4;
                        int leg = new[] { Cat.FrontL, Cat.FrontR, Cat.HindL, Cat.HindR }[which];
                        var p = actor.At + Vector3.Transform(actor.Bones[leg + 2].Out(new Vector3(0, -.046f, .03f)), actor.Turn);
                        Require(h.At.Equals(new Point(p.X, p.Z)) && h.Y == hill.Sample(h.At).Y &&
                            MathF.Abs(h.Y - p.Y) < .056f && h.Pressure > 0, "A pad sounded clear of the bank");
                        paws |= 1 << which;
                        highest = MathF.Max(highest, h.Pressure);
                        whole++;
                    }
                }
                Require(pace == 0 ? whole == 0 : paws == 15, $"Paw mask {paws} after {whole} strikes");
                return whole;
            }
            Count(0, 60, out _);
            int walk = Count(1.1f, 60, out float light), run = Count(4.2f, 60, out float heavy);
            int slower = Count(4.2f, 30, out _);
            Console.WriteLine($"Paw contacts for three seconds at 1.1 and 4.2 m/s, {walk} and {run}, " +
                $"peaks {light:F3} and {heavy:F3}, {slower} running at 30 Hz");
            Require(run > walk && light < heavy * .5f && Math.Abs(run - slower) <= 3,
                "Bounding and walking did not have distinct, repeatable landings");
        }

        // Measure only the same pad down on both sides of a step.
        // Keep the fraction of time on the ground as an independent check.
        static void CheckHoundStride()
        {
            int[] legs = { Cat.FrontL, Cat.FrontR, Cat.HindL, Cat.HindR };
            float most = 0, fewest = 1, longest = 0;
            foreach (float slope in new[] { -.42f, 0, .42f })
            foreach (float speed in new[] { 1.1f, 2.8f, 4.2f, 5 })
            foreach (float bend in new[] { -3.1f, 0, 1.2f, 3.1f })
            {
                var hill = new TrailIsland(GuideForm(Creature.Hare), crossSlope: slope);
                var dog = new Foe { Kind = FoeKind.Hound, Health = 9, Target = -1, State = FoeState.Prowl, At = new Point(14, -25) };
                dog.Y = hill.Sample(dog.At).Y;
                var actor = new FoeActor();
                var last = new Point?[4];
                int touched = 0, pairs = 0;
                float drag = 0, track = 0, spike = 0;
                const int rate = 2 * Rules.Hz, poses = 3 * rate;
                // Also observe an approach with two updates missing.
                int ticks = bend < 0 ? 3 : 1;
                float interval = ticks * Rules.Seconds;
                for (int t = 0; t < poses; t += 2 * ticks)
                {
                    var before = dog;
                    dog.At += Point.Forward(dog.Yaw + .5f * bend * interval) * (speed * interval);
                    dog.Yaw += bend * interval;
                    dog.Y = hill.Sample(dog.At).Y;
                    for (int k = 1; k <= 2 * ticks; k++)
                    {
                        actor.Show(3, before, dog, default, dog.Y, k / (2f * ticks), (t + k) / (float)rate,
                            1f / rate, null, true, hill, ticksBetween: ticks);
                        bool down = false;
                        for (int i = 0; i < 4; ++i)
                        {
                            int end = legs[i] + 2;
                            var foot = actor.Bones[end];
                            var sole = actor.At + Vector3.Transform(foot.Out(FoesForms.PadSole), actor.Turn);
                            var at = new Point(sole.X, sole.Z);
                            if (foot.At.Y > actor.Flesh.Joints[end].Y + .014f || MathF.Abs(sole.Y - hill.Sample(at).Y) > .025f)
                            {
                                last[i] = null;
                                continue;
                            }
                            down = true;
                            if (last[i] is Point old)
                            {
                                float drift = at.Distance(old);
                                drag += drift;
                                track += speed / rate;
                                spike = MathF.Max(spike, drift);
                                ++pairs;
                            }
                            last[i] = at;
                        }
                        if (down) ++touched;
                    }
                }
                string facts = $"Hound {speed:F1} m/s, {bend:F1} rad/s, grade {slope:F2}, " +
                    $"{touched}/{poses} on ground, {pairs} holds, {drag / track:F3} m/m, worst {spike:F3} m";
                Require(touched >= poses / 2 && pairs >= poses / 3 && drag < .1f * track && spike < FoesForms.PadRadii.X, facts);
                most = MathF.Max(most, drag / track);
                fewest = MathF.Min(fewest, touched / (float)poses);
                longest = MathF.Max(longest, spike);
            }
            Console.WriteLine($"Hound stride, at least {fewest:P0} grounded, up to {most:F3} m/m, peak slip {longest:F3} m");
        }

        static void CheckSumpFit()
        {
            const ulong seed = 17;
            float Low(float x, float z) => .05f + .01f * z;
            int samples = 0, pauses = 0;
            Flesh fitted = null;
            foreach (var pool in FoesForms.SumpSteps((x, z) => { samples++; return Low(x, z); }, seed))
            {
                Require(fitted == null, "An unfinished pool went to the renderer");
                if (pool == null) pauses++;
                else fitted = pool;
            }
            var whole = FoesForms.Sump(Low, seed);
            Require(samples == 38 && pauses > 3 && fitted != null &&
                    fitted.Corners.SequenceEqual(whole.Corners) && fitted.Indices.SequenceEqual(whole.Indices),
                "Pausing the bank fit changed the water or its stones");
            var high = FoesForms.Sump((x, z) => Low(x, z) + .3f, seed);
            var water = whole.Corners.Where(p => p.Hide == Hide.Wet).ToArray();
            float Rim(Flesh pool) => pool.Corners.Where(p => p.Hide == Hide.Rock).Average(p => p.At.Y);
            Require(water.Length > 0 && water.SequenceEqual(high.Corners.Where(p => p.Hide == Hide.Wet)) &&
                    MathF.Abs(Rim(high) - Rim(whole) - .3f) < .01f,
                "Raising the bank must lift the fitted stones and leave the water alone");
        }

        // Every body: that it grows the same twice, keeps to its budget and
        // stays whole in every pose; that its feet hold the ground; that a
        // wind-up can be told from a walk; and that nothing jumps between the two.
        static void CheckBodies()
        {
            CheckHoundBearing();
            CheckHoundSteps();
            CheckHoundStride();
            CheckSumpFit();
            int whole = 0;
            double labour = 0;
            var faults = new System.Collections.Generic.List<string>();
            void Expect(bool good, string fault) { if (!good) faults.Add(fault); }
            for (var kind = (FoeKind)0; kind < FoeKind.Count; kind++) Require(FoesForms.Has(kind) == (FoesForms.Make(kind, .1f) != null), $"{kind} is said to have a body, or to have none");
            foreach (var kind in Enum.GetValues<FoeKind>().Where(k => k < FoeKind.Count && FoesForms.Has(k)))
            {
                var f = FoesForms.Make(kind);
                var before = System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime;
                var twin = FoesForms.Make(kind);
                Sculptor.Far(twin, .34f);
                double effort = (System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime - before).TotalMilliseconds;
                labour += effort;
                Require(f.Corners.Length == twin.Corners.Length && f.Indices.SequenceEqual(twin.Indices) &&
                    Enumerable.Range(0, f.Corners.Length).All(i => f.Corners[i].At == twin.Corners[i].At && f.Corners[i].Dye == twin.Corners[i].Dye), $"{kind} did not grow the same way twice");
                bool boss = Foes.Boss(kind);
                int triangles = f.Indices.Length / 3, most = boss || kind == FoeKind.Hunter ? 12000 : 4000;
                whole += triangles;
                Expect(triangles <= most && f.Corners.Length < 65536 && f.Joints.Length < 64, $"{kind} has {triangles} triangles and {f.Joints.Length} joints");
                Require(f.Corners.All(c => c.One < f.Joints.Length && c.Two < f.Joints.Length && c.Share >= 0 && c.Share <= .5f && MathF.Abs(c.Normal.Length() - 1) < .01f), $"{kind} has a corner nobody holds");

                var far = FoesForms.Off(f);
                CheckPacking(kind, f, far);
                Expect(far.Indices.Length / 3 < triangles * .45f && far.Corners.Length > 60, $"{kind} keeps {far.Indices.Length / 3} of {triangles} triangles in the distance");

                var card = Foes.Card(kind);
                Bone[] Pose(FoeState state, float progress, float walked = 0, float pace = 0, float seconds = 2, int phase = 1, float lift = 0)
                {
                    var b = new Bone[f.Joints.Length];
                    for (int i = 0; i < b.Length; i++) b[i] = new Bone(new Vector3(float.NaN), default);
                    FoesMotion.Pose(f, new Stance { Kind = kind, State = state, Progress = progress, Ticks = (1 - progress) * 30, Walked = walked, Pace = pace, Seconds = seconds, Phase = phase, Lift = lift, Own = .3f }, b);
                    return b;
                }
                foreach (var state in Enum.GetValues<FoeState>())
                    for (int step = 0; step <= 6; step++)
                        foreach (int phase in new[] { 0, 1, 3 })
                        {
                            float lift = state is FoeState.Cling or FoeState.Hover ? 2.6f : 0;
                            var b = Pose(state, step / 6f, step * .37f, step % 2 * card.Pace, 1.3f * step, phase, lift);
                            for (int i = 0; i < b.Length; i++)
                                Require(float.IsFinite(b[i].At.LengthSquared() + b[i].Size.LengthSquared()) && MathF.Abs(b[i].Turn.Length() - 1) < .02f && b[i].At.Length() < f.Reach * 3 + 2,
                                    $"{kind} comes apart at joint {i} in {state} at {step}/6 of phase {phase}: {b[i].At} {b[i].Turn}");
                        }

                // Walk two metres in two centimetre steps. What bears the weight must not slide.
                int[] feet = kind switch
                {
                    FoeKind.Pilferer or FoeKind.Listener or FoeKind.Tethered or FoeKind.Doorward or FoeKind.Sentinel or FoeKind.Warden => new[] { Man.FootL, Man.FootR },
                    FoeKind.Hound or FoeKind.Hunter => new[] { Cat.FrontL + 2, Cat.FrontR + 2, Cat.HindL + 2, Cat.HindR + 2 },
                    _ => null
                };
                float slide = 0;
                if (feet != null)
                {
                    int slid = 0, steps = 0, flown = 0;
                    var last = Pose(FoeState.Chase, 0, 0, card.Pace);
                    for (float at = .02f; at < 2; at += .02f, steps++)
                    {
                        var now = Pose(FoeState.Chase, 0, at, card.Pace);
                        // At a run there are moments when none of them is down.
                        var down = feet.Where(k => now[k].At.Y < f.Joints[k].Y + .025f && last[k].At.Y < f.Joints[k].Y + .025f).ToArray();
                        if (down.Length == 0) flown++;
                        else if (down.Min(k => { Vector3 d = now[k].At - last[k].At + new Vector3(0, 0, .02f); d.Y = 0; return d.Length(); }) > .007f) slid++;
                        last = now;
                    }
                    slide = slid / (float)steps;
                    Expect(flown < steps * .5f, $"{kind} floats for {flown} of {steps} steps");
                }

                // Nothing that walks about sinks into a level floor while it lives.
                float sunk = 0;
                int part = 0;
                var where = FoeState.Rest;
                if (!(kind is FoeKind.Rootmother or FoeKind.Lurker or FoeKind.PaleMother or FoeKind.Briar))
                    foreach (var state in Enum.GetValues<FoeState>().Where(x => !(x is FoeState.Dead or FoeState.Cling or FoeState.Leap)))
                        for (int step = 0; step <= 8; step++)
                        {
                            var b = Pose(state, step / 8f, step * .29f, state is FoeState.Chase or FoeState.Prowl or FoeState.Flee ? card.Pace : 0, 1.1f * step);
                            foreach (var c in f.Corners)
                            {
                                if (b[c.One].Size.Length() < .05f) continue; // folded away
                                if (state is FoeState.Fallen && c.Hide == Hide.Cloth) continue; // it lies on its own rags
                                float low = Flesh.Place(c, f.Joints, b).Y;
                                if (-low > sunk) (sunk, where, part) = (-low, state, c.One);
                            }
                        }
                Expect(sunk < .1f * MathF.Max(1, card.Height * .5f), $"{kind} goes {sunk:F2} m into the floor in {where} by joint {part}");

                // Somebody has to see it coming.
                float tell = 0;
                foreach (var state in boss ? new[] { FoeState.Sweep, FoeState.Slam, FoeState.Cast, FoeState.Hover } : new[] { FoeState.Windup })
                {
                    if (boss && Foes.Blow(kind, state).Windup == 0) continue;
                    var calm = Pose(FoeState.Chase, 0, .4f, 0);
                    var wound = Pose(state, boss ? .7f : .92f, .4f, 0);
                    tell = MathF.Max(tell, Enumerable.Range(0, calm.Length).Max(i => (calm[i].Out(new Vector3(0, .15f, 0)) - wound[i].Out(new Vector3(0, .15f, 0))).Length()));
                }

                // And the way from pose to pose, as it is drawn at sixty frames a second.
                float jump = 0;
                var leap = FoeState.Rest;
                if (!boss)
                {
                    var actor = new FoeActor();
                    var foe = new Foe { Kind = kind, Health = 9, Target = -1, State = FoeState.Chase };
                    var was = foe;
                    Vector3[] held = null;
                    void Tick(FoeState state, int timer)
                    {
                        was = foe; foe.State = state; foe.Timer = (short)timer;
                        for (int half = 1; half <= 2; half++)
                        {
                            Require(actor.Show(2, was, foe, default, 0, half * .5f, 3 + half * .016f, 1 / 60f, null), $"{kind} was not there");
                            var now = actor.Bones.Select(b => b.At).ToArray();
                            if (held != null) { float far = Enumerable.Range(0, now.Length).Max(i => (now[i] - held[i]).Length()); if (far > jump) (jump, leap) = (far, state); }
                            held = now;
                        }
                    }
                    for (int t = 20; t > 0; t--) Tick(FoeState.Chase, t);
                    for (int t = card.Windup; t > 0; t--) Tick(FoeState.Windup, t);
                    for (int t = card.Strike; t > 0; t--) Tick(FoeState.Strike, t);
                    for (int t = card.Recover; t > 0; t--) Tick(FoeState.Recover, t);
                    for (int t = 20; t > 0; t--) Tick(FoeState.Stunned, t);
                    if (kind == FoeKind.Tethered)
                    {
                        // Nobody can spring away from the blow before it lands.
                        was = foe;
                        foe.Health--;
                        for (int n = 0; n <= 12; n++)
                        {
                            actor.Show(2, was, foe, default, 0, 1, 4 + n / 60f, 1 / 60f, null);
                            float movement = n == 3 ? .07f : 0;
                            if (n == 0 || n == 3 || n == 12)
                                Expect(MathF.Abs(actor.At.Z + movement) < .0001f, $"recoil {actor.At.Z:F4} m at {n}/60 s");
                            Vector3 middle = (actor.Joint(Man.ArmL) + actor.Joint(Man.ArmR)) * .5f;
                            Expect(actor.Torso is Vector3 hit && Vector3.Distance(hit, (actor.Joint(Man.Chest) + middle) * .5f) < .001f,
                                "torso left the shoulders during recoil");
                        }
                        actor.Forget();
                        Expect(!actor.Torso.HasValue, "target retained after disappearance");
                    }
                }
                Console.WriteLine($"{card.Name,-22} {triangles,6} triangles, {far.Indices.Length / 3,5} far off, {effort,4:F0} ms, {f.Joints.Length,2} joints, a tell of {tell:F2} m, {sunk:F2} m into the floor at {where} by joint {part}, {(boss ? "" : $"{jump:F2} m a frame at most, into {leap}")}{(feet == null ? "" : $", feet slide in {slide * 100:F0} of 100 steps")}");
                Expect(slide <= .12f, $"{kind} skates");
                Expect(tell >= .12f * MathF.Min(1, card.Height), $"{kind} gives nothing away");
                Expect(jump < .56f * MathF.Max(.9f, f.Reach), $"{kind} jumps {jump:F2} m in one frame");
            }
            Console.WriteLine($"{whole} triangles in all of them, {labour:F0} ms of one processor to grow them");
            Require(faults.Count == 0, string.Join("; ", faults));
        }
    }
}
