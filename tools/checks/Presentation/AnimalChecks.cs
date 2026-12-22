using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The small animals: their bodies, where they live, and what they mind.
        static void AnimalChecks(string[] args)
        {
            ulong first = 7;
            int count = 1, minutes = 6;
            string charts = null;
            bool bodies = true, places = true;
            for (int i = 1; i < args.Length; i++)
                switch (args[i])
                {
                    case "--seed": first = Rules.ParseSeed(args[++i]); break;
                    case "--count": count = int.Parse(args[++i]); break;
                    case "--minutes": minutes = int.Parse(args[++i]); break;
                    case "--charts": charts = args[++i]; break;
                    case "--bodies": places = false; break;
                    case "--places": bodies = false; break;
                    default: throw new ArgumentException("Use animals [--seed ID] [--count N] [--minutes N] [--charts DIRECTORY] [--bodies] [--places]");
                }
            if (bodies) CheckAnimalBodies();
            if (!places) return;
            for (int n = 0; n < count; n++)
            {
                ulong seed = unchecked(first + (ulong)n);
                string saved = charts == null ? null : Path.Combine(charts, seed + ".chart");
                Chart Load() => saved != null && File.Exists(saved) ? Surveyor.Read(File.ReadAllBytes(saved), seed) : Surveyor.Create(seed, null, CancellationToken.None);
                Chart one = Load(), two = Load();
                CheckAnimalLives(one.First, two.First, minutes);
                if (count == 1) CheckAnimalLives(one.Second, two.Second, minutes);
            }
        }

        static Vector3 Placed(AnimalCorner c, float[] sheet, int row)
        {
            Vector3 By(int joint)
            {
                int k = row * AnimalSheet.Wide * 4 + joint * 12;
                float At(int r) => sheet[k + r] * c.At.X + sheet[k + r + 1] * c.At.Y + sheet[k + r + 2] * c.At.Z + sheet[k + r + 3];
                return new Vector3(At(0), At(4), At(8));
            }
            float share = (sbyte)(c.Normal >> 24) / 127f;
            return Vector3.Lerp(By((int)(c.Joints & 255)), By((int)(c.Joints >> 8 & 255)), share);
        }

        static void CheckAnimalBodies()
        {
            Require(Marshal.SizeOf<AnimalCorner>() == AnimalCorner.Size && Marshal.OffsetOf<AnimalCorner>("Normal").ToInt32() == 12 && Marshal.OffsetOf<AnimalCorner>("Dye").ToInt32() == 16 &&
                    Marshal.OffsetOf<AnimalCorner>("Joints").ToInt32() == 20 && Marshal.OffsetOf<AnimalCorner>("Cloth").ToInt32() == 24, "the corner of an animal disagrees with its mesh");
            var sheet = new float[AnimalSheet.Rows * AnimalSheet.Wide * 4];
            var bones = new Flesh.Bone[AnimalBody.MostJoints];
            int bytes = 0;
            float slip = 0;
            string slides = "";
            float deep = 0;
            for (var kind = AnimalKind.Sheep; kind < AnimalKind.Count; kind++)
            {
                var body = AnimalBody.For(kind);
                int[] triangles = body.Cuts.Select(c => c.Triangles).ToArray();
                Require(body.Joints.Length <= AnimalBody.MostJoints && triangles[0] <= 2600 && triangles[1] <= 1000 && triangles[2] <= 420 && triangles[0] > triangles[1] && triangles[1] > triangles[2], $"{kind} has {string.Join(", ", triangles)} triangles");
                foreach (var cut in body.Cuts)
                {
                    bytes += cut.Corners.Length * AnimalCorner.Size + cut.Faces.Length * 2;
                    foreach (int f in cut.Faces) Require(f < cut.Corners.Length, kind + " has a face without a corner");
                    foreach (var c in cut.Corners)
                    {
                        var n = new Vector3((sbyte)c.Normal, (sbyte)(c.Normal >> 8), (sbyte)(c.Normal >> 16)) / 127;
                        Require((c.Joints & 255) < body.Joints.Length && (c.Joints >> 8 & 255) < body.Joints.Length && MathF.Abs(n.Length() - 1) < .02f && c.At.Length() < 3, kind + " has a damaged corner");
                    }
                }
                // Whatever it is told to do, it stays in one piece and out of the ground.
                for (int k = 0; k < 160; k++)
                {
                    float Any(int tag) => Rules.Unit((ulong)k, (ulong)tag);
                    bool Some(int tag) => Any(tag) > .7f;
                    var mood = new Mood
                    {
                        Seconds = Any(1) * 3600, Own = Any(2), Stride = Any(3) * 900, Go = Some(4) ? 1 : 0, Haste = Some(5) ? Any(6) : 0, Slope = Any(7) - .5f, Feed = Some(8) ? 1 : 0,
                        Rest = Some(9) ? 1 : 0, Sit = Some(10) ? 1 : 0, Heed = Any(11), Call = Any(12), Look = 2 * Any(13) - 1, Fly = Some(14) ? 1 : 0, Beat = Any(15) * 99, Power = Any(16), Bank = Any(17) - .5f, Climb = Any(18) - .5f
                    };
                    AnimalMotion.Pose(kind, body.Joints, mood, bones);
                    body.Write(bones, new Vector3(40, 3, -20), Quaternion.CreateFromAxisAngle(Vector3.UnitY, Any(19) * 6), 1, sheet, 0);
                    foreach (var c in body.Cuts[2].Corners)
                    {
                        var p = Placed(c, sheet, 0) - new Vector3(40, 3, -20);
                        Require(p.Length() < body.Reach * 1.75f + .05f, $"{kind} came apart: {p} of {body.Reach} in pose {k}");
                    }
                }
                // A foot that bears weight stays where it was put.
                if (kind is AnimalKind.Fish or AnimalKind.Butterfly or AnimalKind.Moth or AnimalKind.Bat or AnimalKind.Crab or AnimalKind.Frog) continue;
                foreach (float haste in kind is AnimalKind.Dog or AnimalKind.Goat or AnimalKind.Hen ? new[] { 0f, 1f } : new[] { 0f })
                {
                    float step = AnimalMotion.Stride(kind, haste);
                    var last = new Vector3[body.Cuts[1].Corners.Length];
                    int planted = 0;
                    float near = MathF.Min(.004f, .012f * body.Reach);  // of the ground, to pass for touching it
                    var worst = (Slid: 0f, Phase: 0f, Now: 0f, Before: 0f);
                    var sunk = (Deep: 0f, Phase: 0f, Joint: 0u);
                    for (int k = 0; k <= 120; k++)
                    {
                        float way = k * step / 60;
                        AnimalMotion.Pose(kind, body.Joints, new Mood { Seconds = 5, Own = .3f, Go = 1, Haste = haste, Stride = way / step }, bones);
                        body.Write(bones, new Vector3(0, 0, way), Quaternion.Identity, 1, sheet, 0);
                        for (int i = 0; i < last.Length; i++)
                        {
                            var p = Placed(body.Cuts[1].Corners[i], sheet, 0);
                            if (-p.Y > sunk.Deep) sunk = (-p.Y, k % 60 / 60f, body.Cuts[1].Corners[i].Joints & 255);
                            // The soles: whatever is within a hair of the ground now and was a moment ago.
                            deep = MathF.Max(deep, -p.Y / body.Reach);
                            if (k > 0 && p.Y < near && last[i].Y < near) { planted++; float slid = MathF.Abs(p.Z - last[i].Z) / step; if (slid > worst.Slid) worst = (slid, k % 60 / 60f, p.Y, last[i].Y); }
                            last[i] = p;
                        }
                    }
                    Require(planted > 100, kind + " never sets a foot down");
                    if (worst.Slid >= .012f) slides += $"\n  {kind} at haste {haste}: {worst.Slid:P1} of a step at {worst.Phase:F2} of it, {worst.Before * 1000:F1} and {worst.Now * 1000:F1} mm up";
                    if (sunk.Deep >= .012f * body.Reach + .002f) slides += $"\n  {kind} at haste {haste}: joint {sunk.Joint} is {sunk.Deep * 1000:F1} mm under the ground at {sunk.Phase:F2} of a step";
                    slip = MathF.Max(slip, worst.Slid);
                }
            }
            Require(slides == "", "feet slide or sink:" + slides);
            // Large animals close by never cost a small one its toes.
            var crowd = new AnimalSheet();
            crowd.Open(default, Matrix4x4.CreateLookAtLeftHanded(default, new Vector3(0, 0, 1), Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfViewLeftHanded(1.05f, 1.6f, .08f, 6000));
            for (int i = 0; i < 5; i++) crowd.Put(new AnimalSight { Kind = AnimalKind.Sheep, At = new Vector3(i - 2, -1, 2.5f + .3f * i), Size = 1 });
            crowd.Put(new AnimalSight { Kind = AnimalKind.Hen, At = new Vector3(0, -1, 3.6f), Size = 1 });
            crowd.Close();
            Require(crowd.Used == 6 && crowd.Triangles <= AnimalSheet.Budget && crowd.Count[(int)AnimalKind.Sheep * AnimalSheet.Levels] > 0 && crowd.Count[(int)AnimalKind.Hen * AnimalSheet.Levels + 2] == 0,
                    $"a flock of {crowd.Triangles} triangles leaves the hen beside it with the least");
            Console.WriteLine($"{(int)AnimalKind.Count} bodies, {bytes / 1024} KB of meshes, feet hold to {slip:P2} of a step and sink {deep:P2} of a body");
        }

        // Tells the animals the hour and who is about. Nobody, unless asked.
        static void Tell(AnimalNews news, ulong tick, float clock, Vector3 eye, params (Presence Who, Point At, float Y, float Pace, bool Abroad)[] about)
        {
            news.Tick = tick; news.Seconds = tick / (double)Rules.Hz; news.Alpha = 1; news.Clock = clock; news.Eye = eye; news.Wind = new Point(5, -3); news.Rain = 0;
            news.Night = clock > .8f * Rules.Day ? 1 : 0;
            news.Clear();
            foreach (var (who, at, y, pace, abroad) in about) news.Add(who, at, y, pace, abroad);
        }

        static void CheckAnimalLives(IIsland island, IIsland again, int minutes)
        {
            var plan = RunPlan.For(island);
            var routes = WildlifeRoutes.For(island, default);
            var field = new AnimalField(island, plan, routes, null, null);
            var other = new AnimalField(again, RunPlan.For(again), WildlifeRoutes.For(again, default), null, null);
            var places = field.Places;
            var stones = Stones.For(island, plan);

            // The same island gives the same places.
            Require(places.Gulls.Select(p => p.At).SequenceEqual(other.Places.Gulls.Select(p => p.At)) && places.Crows.Select(p => p.At).SequenceEqual(other.Places.Crows.Select(p => p.At)) &&
                    places.Shore.SequenceEqual(other.Places.Shore) && places.Burrows.SequenceEqual(other.Places.Burrows) && places.Beat.SequenceEqual(other.Places.Beat) &&
                    places.Shoals.SequenceEqual(other.Places.Shoals) && places.Yards.SelectMany(y => y).SequenceEqual(other.Places.Yards.SelectMany(y => y)), "the same island settles its animals in two ways");
            Require(places.Gulls.Count >= 8 && field.Gulls.Count >= 2, $"seed {island.Seed} has no room for gulls");

            // Each has its living where such an animal has it.
            bool Walled(Point p, float pad) => island.Plots.Any(b => b.Walls.Contains(p, pad)) || island.FittedWalls().Any(b => b.Contains(p, pad));
            bool Dry(Point p) { var s = island.Sample(p); return s.Water <= s.Y + .001f && s.Y >= Harbor.Sea; }
            foreach (var p in places.Gulls)
            {
                Require(p.At.Y > Harbor.Sea + .1f, $"a gull sits under water at {p.At}");
                if (p.Ground) Require(Dry(p.Level) && !Walled(p.Level, .1f) && island.Sample(p.Level).Y < Harbor.Sea + 1.4f, $"a gull stands off the beach at {p.At}");
            }
            foreach (var p in places.Crows)
                Require(island.FittedWalls().Any(b => MathF.Abs(b.Top - p.At.Y) < .001f && b.Contains(p.Level)) && !island.FittedWalls().Any(b => b.Top > p.At.Y + .05f && b.Contains(p.Level, .2f)), $"a crow sits on nothing or in a wall at {p.At}");
            foreach (var p in places.Yards.SelectMany(y => y).Concat(places.Beat)) Require(Dry(p) && !Walled(p, .1f), $"a hen or the dog stands in a wall or in water at {p}");
            foreach (var (sand, water) in places.Burrows)
                Require(Dry(sand) && !Walled(sand, .1f) && island.Sample(water).Y < Harbor.Sea - .3f && sand.Distance(water) < 12, $"a crab lives at {sand} with no way down to the sea");
            foreach (var (at, radius) in places.Shoals)
                for (int k = 0; k < 24; k++) Require(island.Sample(at + Point.Forward(k * MathF.PI / 12) * radius).Y < Harbor.Sea - .38f, $"a shoal at {at} runs aground");
            foreach (var range in routes.Ranges)
                if (range.HomeStatus == TrailEnd.Resource && AnimalWild.Knows(range.Species, out var kind) && kind == AnimalKind.Goat)
                    Require(range.Food[0].Support == WildSupport.Ground, "a goat grazes on something other than the ground");

            // Wherever flowers can stand there is a butterfly or two along the road.
            if (places.Fate.Snow < .5f)
            {
                int butterflies = 0;
                for (int k = 1; k < 10; k++)
                {
                    var on = island.Road[island.Road.Count * k / 10];
                    field.News.Eye = new Vector3(on.X, island.Sample(on).Y + 1.6f, on.Z); field.Settle();
                    int here = field.Swarms.Butterflies;
                    Require(here <= 40, $"{here} butterflies at {on}");
                    butterflies += here;
                }
                Require(butterflies >= 9 * places.Plenty, $"{butterflies} butterflies along the whole road");
            }

            // Undisturbed. A late guest finds them where the first one left them.
            var news = field.News;
            var eye = new Vector3(island.Port.Center.X, island.Sample(island.Port.Center).Y + 1.6f, island.Port.Center.Z);
            var sheet = new AnimalSheet();
            var view = Matrix4x4.CreateLookAtLeftHanded(eye, eye + new Vector3(0, 0, 1), Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfViewLeftHanded(1.05f, 1.6f, .08f, 6000);
            ulong from = 40 * Rules.Hz, until = from + (ulong)(minutes * 60 * Rules.Hz);
            int raised = 0, barks = 0, flying = 0, most = 0, looks = 0;
            foreach (var f in new[] { field, other })
                for (ulong tick = f == field ? from : until - 60 * Rules.Hz; tick < until; tick++)
                {
                    float clock = .3f * Rules.Day + tick;
                    Tell(f.News, tick, clock, eye);
                    f.Step();
                    raised += f.Gulls.Raised + f.Crows.Raised;
                    if (f.Yard.Barks) barks++;
                    if (tick % 15 != 0) continue;
                    looks++;
                    for (int i = 0; i < f.Yard.Hens; i++) Require(Dry(f.Yard.HenAt(i)) && !Walled(f.Yard.HenAt(i), .05f), $"a hen walked into a wall or a puddle at {f.Yard.HenAt(i)}");
                    for (int i = 0; i < f.Yard.Crabs; i++) { var (at, _) = f.Yard.CrabAt(i); Require(!Walled(at, .02f) && island.Sample(at).Y < Harbor.Sea + 1.4f, $"a crab strayed to {at}"); }
                    if (f.Yard.Dog) Require(!Walled(f.Yard.DogAt, .1f) && Dry(f.Yard.DogAt), $"the dog walked into a wall or water at {f.Yard.DogAt}");
                    foreach (var flock in new[] { f.Gulls, f.Crows })
                        for (int i = 0; i < flock.Count; i++)
                        {
                            var at = flock.At(i, f.News, out float air);
                            var p = new Point(at.X, at.Z);
                            if (air > .5f) flying++;
                            Require(at.Y > MathF.Max(Harbor.Sea, island.Sample(p).Y) - .06f, $"{flock.Kind} flew into the ground at {at}");
                        }
                    sheet.Open(eye, view); f.Show(null, null, default, sheet); sheet.Close();
                    most = Math.Max(most, sheet.Triangles);
                    Require(sheet.Triangles <= AnimalSheet.Budget && sheet.Used <= AnimalSheet.Rows, "over the budget for a view");
                }
            Require(raised == 0 && barks == 0, "somebody took fright at nobody");
            Require(flying > 0, "no bird flew");
            for (int i = 0; i < field.Gulls.Count; i++) Require(field.Gulls.At(i, news, out _) == other.Gulls.At(i, other.News, out _), "a late guest sees another flock");
            for (int i = 0; i < field.Crows.Count; i++) Require(field.Crows.At(i, news, out _) == other.Crows.At(i, other.News, out _), "a late guest sees other crows");

            CheckAnimalAlarm(field, island, until, eye);

            // Nothing is set aside while the game runs.
            for (int k = 0; k < 400; k++) Watch(k);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 400; k < 1000; k++) Watch(k);
            long spent = GC.GetAllocatedBytesForCurrentThread() - before;
            void Watch(int k)
            {
                news.Tick = until + 9000 + (ulong)k; news.Seconds = news.Tick / (double)Rules.Hz; news.Clear(); news.Add(Presence.Crew, new Point(eye.X, eye.Z), eye.Y - 1.6f, 1);
                field.Step(); sheet.Open(eye, view); field.Show(null, null, default, sheet); sheet.Close();
            }
            Require(spent == 0, $"{spent / 600f:F0} bytes a frame go to waste");
            Console.WriteLine($"seed {island.Seed} {plan.Theme}: {field.Gulls.Count} gulls, {field.Crows.Count} crows, {field.Yard.Hens} hens, {(field.Yard.Dog ? "a dog" : "no dog")}, {field.Yard.Crabs} crabs, {places.Shoals.Count} shoals, {field.Wild} ranges; {CheckAnimalFlood(island, eye)}; " +
                              $"{minutes} minutes in peace over {looks} looks, at most {most} triangles from the town, nothing allocated");
        }

        // A flood on the road draws herons and frogs, on whichever run has one.
        static string CheckAnimalFlood(IIsland island, Vector3 eye)
        {
            for (uint run = 0; run < 40; run++)
            {
                var plan = RunPlan.For(island, run);
                if (plan.Pools.Count == 0 || plan.Card.Cold) continue;
                var field = new AnimalField(island, plan, null, null, null);
                // A pool ends at its radius, however low the ground beside it lies.
                float Deep(Point p) => plan.Pools.Max(pool => pool.At.Distance(p) <= pool.Radius ? pool.Y - island.Sample(p).Y : -1);
                Require(field.Places.Waders.Count > 0 && field.Places.Banks.Count > 0, $"run {run} is flooded in {plan.Pools.Count} places, with {field.Places.Waders.Count} for herons and {field.Places.Banks.Count} for frogs");
                foreach (var p in field.Places.Waders) Require(Deep(p.Level) is > .035f and < .41f, $"a heron stands {Deep(p.Level):F2} m deep at {p.At}");
                foreach (var (bank, water) in field.Places.Banks) Require(Deep(bank) < 0 && Deep(water) > .07f, $"a frog at {bank} has no water to jump into");
                ulong now = 40 * Rules.Hz;
                for (int i = 0; i < field.Yard.Frogs; i++)
                {
                    var at = field.Places.Banks[i].Bank;
                    for (int k = 0; k < 6 * Rules.Hz; k++) { Tell(field.News, now++, .3f * Rules.Day, eye, (Presence.Crew, at, island.Sample(at).Y, 1, false)); field.Step(); }
                    Require(field.Yard.FrogAt(i).Down, "a frog stayed to be stepped on");
                }
                return $"{plan.Pools.Count} pools on run {run} with {field.Herons.Count} herons and {field.Yard.Frogs} frogs";
            }
            return "no flood in forty runs";
        }

        // They mind what is there, and only that.
        static void CheckAnimalAlarm(AnimalField field, IIsland island, ulong tick, Vector3 eye)
        {
            var news = field.News;
            ulong now = tick;
            int Raised(Flock flock, int seconds, params (Presence, Point, float, float, bool)[] about)
            {
                int most = 0;
                for (int k = 0; k < seconds * Rules.Hz; k++) { Tell(news, now++, .3f * Rules.Day, eye, about); field.Step(); most = Math.Max(most, flock.Raised); }
                return most;
            }
            if (field.Crows.Count > 0)
            {
                // Where one of them is sitting for a while yet.
                Vector3 seat = default;
                for (int tries = 0; tries < 200 && seat == default; tries++)
                {
                    Raised(field.Crows, 1);
                    for (int i = 0; i < field.Crows.Count && seat == default; i++)
                    {
                        var at = field.Crows.At(i, news, out float air);
                        if (air == 0 && field.Crows.Sits(i, news, 8)) seat = at;
                    }
                }
                Require(seat != default, "no crow ever sits");
                var under = new Point(seat.X, seat.Z);
                float foot = seat.Y - 4;
                Require(Raised(field.Crows, 2, (Presence.Foe, under + new Point(60, 0), foot, 1, false)) == 0, "crows rose for a foe sixty metres off");
                Require(Raised(field.Crows, 2, (Presence.Crew, under + new Point(4, 0), foot, 1.2f, false)) == 0, "crows rose for somebody walking quietly by");
                Require(Raised(field.Crows, 2, (Presence.Foe, under + new Point(1.5f, 0), foot, 1, false)) > 0, "a foe walked beneath a crow and it sat still");
                Require(field.Crows.Called >= 0 && news.Hush(seat) == 1, "it was not quiet beside a foe");
                Raised(field.Crows, 90);
                Require(field.Crows.Raised == 0, "the crows never came down again");
            }
            Require(news.Hush(eye) == 0, "quiet with no foe about");
            // A foe that is dead, sunk or stone is not there.
            var run = new RunState(field.Places.Plan) { FoeCount = 3 };
            run.Foes[0] = new Foe { Kind = FoeKind.Hound, State = FoeState.Dead, At = new Point(eye.X, eye.Z), Y = eye.Y };
            run.Foes[1] = new Foe { Kind = FoeKind.Hound, State = FoeState.Sunk, At = new Point(eye.X, eye.Z), Y = eye.Y };
            run.Foes[2] = new Foe { Kind = FoeKind.Hound, State = FoeState.Rest, At = new Point(eye.X + 3, eye.Z), Y = eye.Y };
            news.Clear(); news.Add(run, field.Places.Maze);
            Require(news.Count == 1 && news.Abroad[0] && news.Hush(eye) == 1, "the animals heed the dead or miss the living");
            if (field.Yard.Dog)
            {
                int Barks(Presence who, Point at, bool abroad)
                {
                    int heard = 0;
                    for (int k = 0; k < 10 * Rules.Hz; k++) { Tell(news, now++, .9f * Rules.Day, eye, (who, at, 2, 1, abroad)); field.Step(); if (field.Yard.Barks) heard++; }
                    return heard;
                }
                var dog = field.Yard.DogAt;
                int near = Barks(Presence.Foe, dog + new Point(20, 0), true), within = Barks(Presence.Foe, dog + new Point(20, 0), false), far = Barks(Presence.Foe, dog + new Point(Yard.Watch + 40, 0), true), crew = Barks(Presence.Crew, dog + new Point(6, 0), false);
                Require(near >= 6 && within == 0 && far == 0 && crew == 0, $"the dog barked {near} times at a foe in the open, {within} at one in the maze, {far} at one far away and {crew} at the crew");
            }
            if (field.Yard.Crabs > 0)
            {
                var (at, _) = field.Yard.CrabAt(0);
                for (int k = 0; k < 9 * Rules.Hz; k++) { Tell(news, now++, .3f * Rules.Day, eye, (Presence.Crew, at + new Point(.5f, .5f), Harbor.Sea, 1, false)); field.Step(); }
                Require(field.Yard.CrabAt(0).Down, "a crab stayed to be stepped on");
            }
        }
    }
}
