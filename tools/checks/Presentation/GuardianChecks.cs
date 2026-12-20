using System;
using System.Diagnostics;
using System.Threading;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.World;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static GuardianHome StudyHome(GuardianKind kind)
        {
            bool vey = kind == GuardianKind.Vey;
            return new GuardianHome(kind, 1, default, 0, new Point(0, 1), new Point(0, 1.25f),
                vey ? 1.65f : 1.90f, vey ? .52f : .64f, vey ? 123 : 106, 45);
        }

        static PlaySnapshot VisitGuardian(IIsland island, GuardianHome home, ulong tick, Point walk,
                                          PlayContact[] heard = null)
        {
            var crew = new Sailor[Rules.Crew];
            crew[0] = new Sailor
            {
                Online = true, Occupied = true, Position = walk, Y = island.Sample(walk).Y,
                Yaw = (home.At - walk).Yaw
            };
            return new PlaySnapshot
            {
                Island = island, Tick = tick, Crew = crew, Wind = new Point(3, 2),
                Contacts = heard ?? Array.Empty<PlayContact>()
            };
        }

        static ViewFrame GuardianFrame(PlaySnapshot first, PlaySnapshot last, float alpha = 1,
                                       float turn = 0, float pitch = 0)
        {
            var look = new Controls();
            var p = last.Crew[0];
            p.Yaw += turn;
            p.Pitch = pitch;
            look.Orient(p);
            return new ViewFrame(first, last, alpha, look, new Preferences { DeckMotion = 0 });
        }

        static void GuardianChecks()
        {
            var island = new AcousticRoute();
            Require(GuardianActor.Prepare(island, CancellationToken.None).Length == 0, "unlayered guardian");
            foreach (var kind in new[] { GuardianKind.Vey, GuardianKind.Orro })
            {
                GuardianHome home = StudyHome(kind);
                var actor = new GuardianActor(island, home);
                GuardianSweep(island, home, actor.Near, true);
                GuardianSweep(island, home, actor.Far, false);
                GuardianGrade(island, actor);
                GuardianClearance(home);
                GuardianReaction(island, actor);
                GuardianPhrases(island, actor);
                GuardianCost(island, actor);
            }
        }

        static void GuardianClearance(GuardianHome home)
        {
            var bed = new GuardianBed(home);
            Point side = home.Forward.Right;
            Point middle = (home.At + home.Visitor) * .5f;
            Point plant = middle + side * (home.Radius + .25f);
            Require(bed.Occupied(home.At, 0) && bed.Occupied(home.Visitor, 0) &&
                    !bed.Occupied(plant, .24f) && bed.Occupied(plant, .26f) &&
                    !bed.Occupied(home.Visitor + home.Forward * (home.Radius + .01f), 0),
                    "guardian approach lost the spread of a plant or extended past its visitor");

            // Raise one of the four corners. The NW-SE edge through the
            // centre retains its height. The two faces have different slopes.
            Vertex Ground(float x, float y, float z) => new Vertex(new V(x, y, z), V.UnitY, 0, 7);
            var points = new[] { Ground(0, 0, 0), Ground(0, 0, .5f), Ground(.5f, 0, 0), Ground(.5f, .1f, .5f) };
            var chunks = new[] { new Chunk(0, points, new[] { 0, 1, 2, 2, 1, 3 }) };
            var ground = Workshop.GuardianSupport(new AcousticRoute(), home, chunks);
            Require(ground(new Point(.25f, .25f)) == 0 &&
                    Abs(ground(new Point(.375f, .375f)) - .05f) < .0001f &&
                    Abs(ground(new Point(-.1f, .1f)) - .01f) < .0001f,
                    "guardian missed its supporting triangle or changed the surrounding grade");
        }

        // Turn the home across the same ten percent slope. Only the low
        // skirt and buttresses should have to refit their height.
        static void GuardianGrade(IIsland island, GuardianActor actor)
        {
            var h = actor.Home;
            var across = new GuardianHome(h.Kind, h.Site, h.At, h.Y, h.Forward.Right,
                h.At + h.Forward.Right * h.Visitor.Distance(h.At), h.Height, h.Radius, h.BreathTicks, h.RationSeconds);
            var before = actor.Near;
            var turned = new GuardianSkin(island, across, true);
            before.Pose(default);
            turned.Pose(default);
            float shift = 0;
            for (int i = 0; i < before.Frames.Length; ++i)
            {
                var a = before.Frames[i].At;
                var b = turned.Frames[i].At;
                if (a.Y > .51f) Require(Abs(a.Y - b.Y) < .0001f, "slope changed a high feature");
                if (Abs(a.Y - island.Sample(new Point(a.X, a.Z)).Y) >= .001f) continue;
                Require(Abs(b.Y - island.Sample(new Point(b.X, b.Z)).Y) < .0011f, "root missed the new grade");
                shift = Max(shift, Abs(a.Y - b.Y));
            }
            Require(shift > .03f && Abs(before.FootRadius - turned.FootRadius) < .0001f &&
                    before.Indices.AsSpan().SequenceEqual(turned.Indices), "lost the slope or changed the outline");
        }

        static void GuardianReaction(IIsland island, GuardianActor actor)
        {
            var none = Array.Empty<PlayContact>();
            var home = actor.Home;
            var away = VisitGuardian(island, home, 0, home.At + home.Forward * 8);
            var visit = VisitGuardian(island, home, 1, home.Visitor + home.Forward.Right * .39f);
            var first = GuardianFrame(away, visit);
            var aim = actor.React(first, none);
            Require(aim.GazeYaw > aim.HeadYaw && aim.HeadYaw > aim.BodyYaw && aim.Voice == 0 &&
                    aim.Offer == 0 && actor.React(GuardianFrame(away, visit, 1, PI), none).Equals(aim),
                    "guardian followed the lens or lost a silent visitor");
            var observed = VisitGuardian(island, home, 5, visit.Crew[0].Position);
            var frame = GuardianFrame(visit, observed);
            var silent = actor.React(frame, none);
            var voice = new PlayContact(1, 4, ContactKind.Voice, home.Source, home.At, home.Mouth, .94f);
            var heard = new[] { voice };
            var action = actor.React(frame, heard);
            var expected = new GuardianCall(home.Kind, voice.Loudness);
            Require(silent.Voice == 0 && silent.Phase == action.Phase && silent.HeadYaw == action.HeadYaw &&
                    action.Offer > 0 && action.Voice == expected.Mouth(4f / Rules.Hz) && action.Voice > 0 &&
                    actor.React(frame, heard).Equals(action) && actor.React(frame, none).Equals(action),
                    "a repeated or late voice restarted the mouth");
            var arriving = new GuardianActor(island, home);
            var late = arriving.React(GuardianFrame(observed, observed), heard);
            Require(late.Voice == action.Voice && late.Offer == action.Offer && late.Phase == action.Phase,
                    "late visitor saw a different articulation");
            var skin = actor.Near;
            skin.Pose(silent);
            var before = (AnimalSkin.Frame[])skin.Frames.Clone();
            skin.Pose(action);
            float movement = 0;
            for (int i = 0; i < before.Length; ++i)
            {
                float d = V.Distance(skin.Frames[i].At, before[i].At);
                if (before[i].At.Y < .18f) Require(d == 0, "guardian foot drift");
                if (Abs(before[i].At.Y - home.Mouth) < .086f) movement = Max(movement, d);
            }
            Require(movement > .008f, "guardian sang with a fixed jaw");
            var back = VisitGuardian(island, home, (ulong)home.BreathTicks - 1, home.Visitor);
            var front = VisitGuardian(island, home, (ulong)home.BreathTicks, home.Visitor);
            var wrap = actor.React(GuardianFrame(back, front, .5f), heard);
            Require(wrap.Phase > .99f && wrap.Offer == 0 && wrap.Voice == 0, "breath wrap or expired reply");
            Require(actor.React(first, none).Equals(aim) && actor.React(frame, none).Equals(silent) &&
                    actor.React(frame, heard).Equals(action), "guardian rewind");
            var next = VisitGuardian(island, home, observed.Tick, home.Visitor);
            next.Run++;
            frame = GuardianFrame(next, next);
            Require(actor.React(frame, none).Voice == 0, "reply retained across voyages");
            var wrong = new[] { new PlayContact(2, 5, ContactKind.Voice, home.Source, new Point(1, 2), 0, .94f) };
            Require(actor.React(frame, wrong).Voice == 0, "borrowed an unrelated voice");
            var aligned = new[] { new PlayContact(2, 5, ContactKind.Voice, home.Source,
                                                  home.At + new Point(.001f, .001f), home.Mouth, .94f) };
            Require(actor.React(frame, aligned).Voice > 0, "lost a voice to bearing roundoff");
            skin.Pose(action);
            skin.Frames.CopyTo(before, 0);
            action.Wind = -12;
            skin.Pose(action);
            int moved = 0;
            for (int i = 0; i < before.Length; ++i)
                if (!before[i].At.Equals(skin.Frames[i].At))
                {
                    ++moved;
                    Require(before[i].At.Y > .4f && before[i].At.Y < 1.46f, "wind moved the crown or support");
                }
            Require(home.Kind == GuardianKind.Vey ? moved == 0 : moved > 100, "wind lost the fronds");
            GuardianSkin At(float distance, float turn = 0)
            {
                var view = VisitGuardian(island, home, 9, home.At + home.Forward * distance);
                return actor.Show(GuardianFrame(view, view, 1, turn), none, .65f);
            }
            Require(At(9, PI) == null && At(99) == null && At(14) == actor.Near && At(16) == actor.Near &&
                    At(19) == actor.Far && At(16) == actor.Far && At(12) == actor.Near, "guardian culling");
        }

        static void GuardianPhrases(IIsland island, GuardianActor actor)
        {
            var h = actor.Home;
            PlayContact Sound(ulong tick, float pressure) =>
                new PlayContact(tick, tick << 10, ContactKind.Voice, h.Source, h.At, h.Mouth, pressure);
            var breath = Sound(4, .38f);
            var call = Sound(8, .68f);
            var talk = Sound(10, .72f);
            var offer = Sound(13, .94f);
            var behind = VisitGuardian(island, h, 10, h.At + h.Forward * 9);
            var frame = GuardianFrame(behind, behind, turn: PI);
            var start = new[] { breath, call, talk };
            Require(actor.Show(frame, start, .65f) == null && actor.Onset.Sequence == call.Sequence,
                    "a hidden reply was silenced or doubled");
            actor.React(frame, start);
            Require(actor.Onset.Kind != ContactKind.Voice, "held packet restarted a reply");
            var facing = VisitGuardian(island, h, 17, h.Visitor);
            frame = GuardianFrame(behind, facing);
            var active = actor.React(frame, new[] { talk, offer, Sound(15, .38f), Sound(17, .68f) });
            Require(actor.Onset.Sequence == offer.Sequence && active.Offer > 0 &&
                    active.Voice == new GuardianCall(h.Kind, .94f).Mouth(4f / Rules.Hz),
                    "idle breath or second caller displaced a trade");
            var end = VisitGuardian(island, h, 77, h.Visitor);
            actor.React(GuardianFrame(facing, end), new[] { Sound(77, .72f) });
            Require(actor.Onset.Tick == 77, "lost the next question after the offer");
        }

        static void GuardianCost(IIsland island, GuardianActor actor)
        {
            const int count = 240;
            var home = actor.Home;
            var contact = new[] { new PlayContact(40, 41000, ContactKind.Voice, home.Source, home.At, home.Mouth, .94f) };
            var cases = new (string Name, Point At, GuardianSkin Skin)[]
            {
                ("near", home.Visitor, actor.Near),
                ("far", home.At + home.Forward * 31, actor.Far),
                ("culled", home.At + home.Forward * 99, null)
            };
            var frames = new ViewFrame[cases.Length * count];
            var times = new long[frames.Length];
            for (int k = 0; k < cases.Length; ++k)
            {
                var at = cases[k].At;
                var previous = VisitGuardian(island, home, 0, at);
                for (int i = 0; i < count; ++i)
                {
                    var current = VisitGuardian(island, home, (ulong)i + 1, at);
                    frames[k * count + i] = GuardianFrame(previous, current);
                    previous = current;
                }
            }
            void ShowAll()
            {
                for (int i = 0; i < frames.Length; ++i)
                {
                    long then = Stopwatch.GetTimestamp();
                    var skin = actor.Show(frames[i], contact, .65f);
                    times[i] = Stopwatch.GetTimestamp() - then;
                    Require(skin == cases[i / count].Skin, "guardian timing measured the wrong skin");
                }
            }
            ShowAll();
            long cost = MeasuredBytes(ShowAll);
            Require(cost == 0, $"{home.Kind} allocated {cost} bytes on presentation frames");
            for (int k = 0; k < cases.Length; ++k)
            {
                Array.Sort(times, k * count, count);
                double Us(int percentile) => times[k * count + percentile * count / 100] * 1e6 / Stopwatch.Frequency;
                Console.WriteLine($"{home.Kind} {count} warm + {count} timed {cases[k].Name} observations, {cost} B, " +
                    $"p50/95/99 {Us(50):F1}/{Us(95):F1}/{Us(99):F1} us, portable CPU only");
            }
        }

        static void GuardianSurvey(string[] args)
        {
            Require(args.Length == 4, "Use --guardian-survey FIRST_SEED COUNT");
            ulong seed = Rules.ParseSeed(args[2]);
            int count = int.Parse(args[3]);
            Require(count > 0, "No guardians surveyed");
            int failures = 0;
            for (int i = 0; i < count; ++i, seed = Rules.Successor(seed))
            {
                try
                {
                    var island = Chronology.Survey(seed, null, CancellationToken.None);
                    using var land = new Workshop(island).Landscape().GetEnumerator();
                    Require(land.MoveNext() && land.Current.Vertices.Length > 0 &&
                            land.Current.Vertices[0].Material == 7, "missing guardian bed");
                    var district = new[] { land.Current };
                    long mark = Stopwatch.GetTimestamp();
                    var crew = GuardianActor.Prepare(island, CancellationToken.None, district);
                    var elapsed = (Stopwatch.GetTimestamp() - mark) * 1000.0 / Stopwatch.Frequency;
                    int triangles = land.Current.Indices.Length / 3;
                    Console.WriteLine($"{seed} fitted both guardians at both detail levels in {elapsed:F2} ms on {triangles} terrain triangles");
                    Require(crew.Length == 2 && crew[0].Home.Kind != crew[1].Home.Kind, $"Missing refuge on {seed}");
                    foreach (var actor in crew)
                    {
                        var view = VisitGuardian(island, actor.Home, 71, actor.Home.Visitor);
                        Require(actor.Show(GuardianFrame(view, view), view.Contacts, .65f) == actor.Near &&
                                actor.Home.Observe(view).Mood == GuardianMood.Watch, "hidden from its own visitor");
                        var h = actor.Home;
                        Console.WriteLine($"{seed} {h.Kind} site {h.Site}, XZ {h.At.X:F2}/{h.At.Z:F2} m, " +
                                          $"Y {h.Y:F3} m, {h.BreathTicks} ticks per breath");
                        var bearing = Workshop.GuardianSupport(island, h, district);
                        GuardianSweep(island, h, actor.Near, true, bearing);
                        GuardianSweep(island, h, actor.Far, false, bearing);
                    }
                }
                catch (Exception e)
                {
                    ++failures;
                    Console.Error.WriteLine($"Guardian survey failed for {seed} {e}");
                }
            }
            Require(failures == 0, $"{failures} guardian failures on {count} islands");
            Console.WriteLine($"Guardian sweep passed for {count} consecutive islands");
        }

        // Exercise limits separately from whether a particular chart has
        // occasion to combine them. Include full lid closure and both gusts.
        static void GuardianSweep(IIsland island, GuardianHome home, GuardianSkin skin, bool detailed,
                                  Func<Point, float> bearing = null)
        {
            var vertices = skin.Frames;
            int[] ix = skin.Indices;
            Require(vertices.Length == skin.Coat.Length && vertices.Length <= (detailed ? 14000 : 2400) &&
                    ix.Length % 3 == 0 && ix.Length <= (detailed ? 78000 : 12600), "guardian mesh budget");
            for (int i = 0; i < ix.Length; ++i)
                Require((uint)ix[i] < (uint)vertices.Length, "invalid guardian triangle");
            foreach (var v in skin.Coat)
                Require(v.Surface.Z is -2 or -3 or -4 && v.Family is 0 or 1 or 3,
                        "guardian material escaped the bound skin shader");
            var indices = (int[])ix.Clone();
            var colors = (AnimalSkin.Coating[])skin.Coat.Clone();
            float height = 0, radius = 0, gap = 0;
            int faces = 0, contact = 0;
            for (int i = 0; i < 64; ++i)
            {
                int side = i % 2 == 0 ? -1 : 1;
                var action = new GuardianGesture
                {
                    Phase = i % 16 == 0 ? .843f : i % 16 == 15 ? .5f : (i * 13 % 64) / 64f,
                    Open = (i & 2) == 0 ? .12f : 1,
                    Voice = (i & 4) == 0 ? 0 : 1, Offer = (i & 8) == 0 ? 0 : 1,
                    Intake = i % 5 == 4 ? 1 : 0,
                    Watch = (i & 16) == 0 ? 0 : 1, BodyYaw = side * ((i & 8) == 0 ? 1.5f : .34f),
                    HeadYaw = side * 1.99f, GazeYaw = side * 2.05f,
                    Elevation = (i & 32) == 0 ? -.24f : .30f, Wind = side * 14
                };
                skin.Pose(action);
                for (int j = 0; j < vertices.Length; ++j)
                {
                    ref readonly var v = ref vertices[j];
                    float h = v.At.Y - home.Y;
                    var p = new Point(v.At.X, v.At.Z);
                    radius = Max(radius, p.Distance(home.At));
                    height = Max(height, h);
                    Require(Abs(v.Normal.LengthSquared() - 1) < .002f && v.At.Y >= skin.Bottom - .0001f &&
                            p.Finite, "guardian normal or support");
                    if (i == 0 && h <= .34f)
                    {
                        float d = v.At.Y - (bearing == null ? island.Sample(p).Y : bearing(p));
                        gap = Min(gap, d);
                        if (Abs(d) < .001f && p.Distance(home.At) > .20f) ++contact;
                    }
                }
                for (int j = 0; j < ix.Length; j += 3)
                {
                    ref readonly var a = ref vertices[ix[j]];
                    ref readonly var b = ref vertices[ix[j + 1]];
                    ref readonly var c = ref vertices[ix[j + 2]];
                    V n = V.Cross(b.At - a.At, c.At - a.At);
                    if (V.Dot(n, a.Normal + b.Normal + c.Normal) <= 0)
                    {
                        if (faces++ == 0) Console.WriteLine($"  folded {i} {ix[j]},{ix[j+1]},{ix[j+2]} at {a.At}");
                    }
                }
            }
            Console.WriteLine($"{island.Seed} {home.Kind} {(detailed ? "near" : "far")} {vertices.Length}v {ix.Length/3}t " +
                              $"radius {radius:F4} height {height:F4} foot {skin.FootRadius:F3}m {contact} touch " +
                              $"lowest {gap:F4}m folds {faces}");
            Require(radius <= home.Radius + .0001f && height <= home.Height + .0001f &&
                    skin.FootRadius > .26f && skin.FootRadius < home.Radius && contact >= 6, "guardian envelope");
            Require(faces == 0 && gap >= -.035f, "guardian folded face or unsupported toe");
            Require(indices.AsSpan().SequenceEqual(skin.Indices) &&
                    colors.AsSpan().SequenceEqual(skin.Coat), "guardian topology or material changed");
        }
    }
}
