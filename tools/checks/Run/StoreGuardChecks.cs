using System;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Player;
using Labyrinth.Rendering;
using Labyrinth.Simulation;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        // A single stationary guard across an actual line of sight.
        internal bool FacingGuard(Point a, float ay, Point b, float by)
        {
            var seen = new Foe { At = a, Y = ay, Yaw = (b - a).Yaw, Kind = FoeKind.Rival };
            var dog = new Foe { At = b, Y = by, Kind = FoeKind.Hound, State = FoeState.Rest };
            return DogAhead(seen, b - a, dog) <= 0;
        }
    }
}

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Put one resting hound on a measured, previously clear leg.
        // A held checkpoint should remember the store while there
        // is still a chance of getting past the animal.
        static bool WaitForGuard(Expedition game, IIsland island, int index, SurveyContacts contacts,
                                 HuntCast cast, Func<byte[], Expedition> reload, Action<Expedition> step)
        {
            var plan = game.HuntPlan;
            var way = plan.Supply;
            var visitor = game.Hunt.Foes[index];
            var job = game.Hunt.Minds[index];
            if (visitor.State != FoeState.Prowl || job.Clock <= 0) return false;
            Point leg = way.Turns[job.Step].At - visitor.At;
            float stop = Scavenger.StandOff;
            if (leg.Length < stop + .7f) return false;
            Point at = visitor.At + leg.Unit * (stop + .52f);
            var dog = Foes.Card(FoeKind.Hound);
            var bed = island.Sample(at);
            if (bed.Depth > .1f || !contacts.Clear(visitor.At, visitor.Y + 1.5f, at, bed.Y + dog.AimHeight, .03f) ||
                plan.Built.Inside(at, bed.Y, bed.Y + dog.Height, dog.Radius, game.Hunt, game.Hunt.Ticks)) return false;
            using var watched = reload(game.Checkpoint());
            var r = watched.Hunt;
            if (r.FoeCount == r.Foes.Length) return false;
            for (int j = 0; j < r.FoeCount; ++j)
                if (j != index && r.Foes[j].Alive && r.Foes[j].At.Distance(at) < stop + .6f) return false;
            int guard = r.FoeCount++;
            r.Foes[guard] = new Foe { At = at, Y = bed.Y, Kind = FoeKind.Hound, Anchor = at, Health = dog.Health,
                Home = -1, Target = -1, State = FoeState.Rest };
            ref var rival = ref r.Foes[index];
            ref var duty = ref r.Minds[index];
            for (int j = 0; j < Rules.Hz; ++j)
            {
                step(watched);
                foreach (ref readonly var e in watched.Events)
                    Require(e.Kind != VoyageEventKind.Voice || e.Target != RunStory.FirstRival + index % 2,
                        "The traveller shouted at a sleeping hound");
            }
            float gap = rival.At.Distance(at);
            var pose = new BodyMotion(cast.Rivals[index % 2]);
            var stance = new BodyInput(rival.At, rival.Y, rival.Yaw, default, default, default) { Life = Condition.Awake };
            HuntScavenger.Observe(island, pose, plan, r, index, 1, ref stance);
            Require(Scavenger.OnGuard(rival, duty) && MathF.Abs(gap - stop) < .03f &&
                    stance.Gaze.Unit.Dot((at - rival.At).Unit) > .99f && stance.Pitch < -.1f &&
                    stance.Kneel > 0 && !stance.Handles.Active, $"A guard at {at} went unseen, gap {gap:F3} m");
            byte[] midway = watched.Checkpoint();
            using var held = reload(midway);
            using var gone = reload(midway);
            gone.Hunt.Foes[guard].State = FoeState.Dead;
            var wait = rival.At;
            for (int j = 0; j < Scavenger.Patience; ++j)
            {
                step(watched); step(held); step(gone);
            }
            // A half-turn at seven radians per second can finish
            // later than the two-second wait. Give the way home
            // one second to open and take the first stride.
            for (int j = 0; j < Rules.Hz; ++j)
            {
                step(watched); step(held);
            }
            Require(held.Checkpoint().AsSpan().SequenceEqual(watched.Checkpoint()) && duty.Phase == Scavenger.Home &&
                    !duty.Laden && !duty.Aim.Equals(job.Aim) && rival.At.Distance(at) > gap + .2f &&
                    gone.Hunt.Minds[index].Phase == Scavenger.Seen && gone.Hunt.Minds[index].Aim.Equals(job.Aim) &&
                    (gone.Hunt.Foes[index].At - wait).Dot(leg.Unit) > 1,
                $"Wrong retreat from {at}, held {rival.At}, clear {gone.Hunt.Foes[index].At}, wait {wait}");
            Console.WriteLine($"Stopped {gap:F3} m from a hound at {at}. Wait, release and reload agree");
            return true;
        }

        // The toy is an ordinary pocket action. A single signal may
        // draw more than one dog into a narrow gap at the same time.
        static void CheckSongbird(Expedition game, IIsland island, SurveyContacts contact,
                                  Func<byte[], Expedition> reload, Action<Expedition> step)
        {
            var road = island.Road;
            var dog = Foes.Card(FoeKind.Hound);
            float span = 2 * dog.Radius;
            for (int k = 1; k < road.Count; ++k)
            {
                Point line = road[k] - road[k - 1];
                if (line.Length < 14) continue;
                Point d = line.Unit, a = road[k - 1] + d, b = a + d * (span + .32f), ear = a + d * 12;
                var x = island.Sample(a); var y = island.Sample(b); var z = island.Sample(ear);
                if (x.Depth > 0 || y.Depth > 0 || z.Depth > 0 || MathF.Abs(x.Y - z.Y) > 2 ||
                    !contact.Clear(a, x.Y + .6f, ear, z.Y + .6f, .19f)) continue;
                using var song = reload(game.Checkpoint());
                var r = song.Hunt;
                int tail = r.FoeCount, head = tail + 1;
                if (head >= r.Foes.Length || !song.Stands(0, ear, z.Y, a)) continue;
                r.Foes[tail] = new Foe { At = a, Y = x.Y, Kind = FoeKind.Hound, Anchor = a, Health = dog.Health,
                    Home = -1, Target = -1, State = FoeState.Rest };
                r.Foes[head] = r.Foes[tail];
                r.Foes[head].Y = y.Y;
                r.Foes[head].At = r.Foes[head].Anchor = b;
                r.FoeCount += 2;
                var hunter = r.Crew[0];
                hunter.Stow(Ware.Songbird, 1);
                using var quiet = reload(song.Checkpoint());
                var p = song[0];
                song.Step(new[] { new Command(p.Ack + 1, default, p.Yaw, -.24f, Verb.Consume, (byte)hunter.Find(Ware.Songbird)) });
                step(quiet);
                Require(r.Bird > 0 && quiet.Hunt.Bird == 0 && r.BirdAt.Distance(ear) < 1, "No songbird by the caller");
                float nearest = float.MaxValue;
                Point x0 = default, y0 = default;
                for (int i = 0; i < 5 * Rules.Hz; ++i)
                {
                    step(song); step(quiet);
                    var one = r.Foes[tail];
                    var two = r.Foes[head];
                    nearest = MathF.Min(nearest, one.At.Distance(two.At));
                    if (i == 4 * Rules.Hz) { x0 = one.At; y0 = two.At; }
                }
                using var again = reload(song.Checkpoint());
                for (int i = 0; i < Rules.Hz; ++i) { step(song); step(again); step(quiet); }
                string report = $"Two hounds at {r.BirdAt}, least separation {nearest:F3}, final {r.Foes[tail].At} and {r.Foes[head].At}";
                Require(song.Checkpoint().AsSpan().SequenceEqual(again.Checkpoint()) &&
                    nearest >= span - .001f && quiet.Hunt.Foes[tail].At.Equals(a) && quiet.Hunt.Foes[head].At.Equals(b) &&
                    x0.Distance(r.BirdAt) <= 1.2f + span && y0.Distance(r.BirdAt) <= 1.2f + span &&
                    x0.Equals(r.Foes[tail].At) && y0.Equals(r.Foes[head].At), report);
                foreach (int id in new[] { tail, head })
                {
                    var earshot = FoeActor.Heard(r.Foes[id], r.Minds[id], r);
                    Require(r.Minds[id].Aim.Equals(r.BirdAt) && earshot.HasValue &&
                        earshot.Value.X == r.BirdAt.X && earshot.Value.Z == r.BirdAt.Z &&
                        FoeActor.Heard(r.Foes[id], default, r) == null &&
                        FoeActor.Heard(r.Foes[id], r.Minds[id], quiet.Hunt) == null &&
                        Point.Forward(r.Foes[id].Yaw).Dot((r.BirdAt - r.Foes[id].At).Unit) > .99f, report);
                }
                Console.WriteLine(report);
                return;
            }
            Console.WriteLine($"No clear 14 m approach to try the songbird on {island.Seed}");
        }

        static void CheckGuardSight(Expedition game, IIsland island, SurveyContacts contact)
        {
            var built = game.HuntPlan.Built;
            var run = game.Hunt;
            bool wall = false, ridge = false, open = false;
            var card = Foes.Card(FoeKind.Hound);
            void Pair(Point a, Point b, bool underWall)
            {
                var x = island.Sample(a);
                var y = island.Sample(b);
                if (x.Depth > .1f || y.Depth > .1f) return;
                float eye = x.Y + 1.5f, end = y.Y + card.AimHeight;
                bool soil = false;
                if (!underWall)
                {
                    for (int i = 1; i < 8; ++i)
                    {
                        float t = i * .125f;
                        if (island.Sample(a + (b - a) * t).Y > eye + (end - eye) * t + .03f) soil = true;
                    }
                    if (!soil && open) return;
                }
                if (built.Inside(a, x.Y, x.Y + 1.7f, Scavenger.Radius, run, run.Ticks) ||
                    built.Inside(b, y.Y, y.Y + card.Height, card.Radius, run, run.Ticks)) return;
                bool screened = built.Crosses(a, eye, b, end, run, run.Ticks, .03f);
                if (screened != underWall || contact.Clear(a, eye, b, end, .03f) == soil) return;
                bool sees = game.FacingGuard(a, x.Y, b, y.Y);
                Console.WriteLine($"Guard seen {sees}, {a} {x.Y:F3} to {b} {y.Y:F3}, masonry {underWall}, bank {soil}");
                Require(sees == (!underWall && !soil), $"Ignored the cover between {a} and {b}");
                if (underWall) wall = true;
                else if (soil) ridge = true;
                else open = true;
            }

            foreach (var stone in built.All)
            {
                if (wall) break;
                Point across = stone.Half.X < stone.Half.Z ? new Point(1.9f, 0) : new Point(0, 1.9f);
                Pair(stone.At - across, stone.At + across, true);
            }
            foreach (var knot in island.Road)
            {
                if (ridge && open) break;
                for (int i = 0; i < 12 && !(ridge && open); i++)
                {
                    var outwards = Point.Forward(i * MathF.PI / 6);
                    for (int j = 0; j <= 40 && !(ridge && open); j += 2)
                    {
                        var centre = knot + outwards * j;
                        Pair(centre - outwards * 1.9f, centre + outwards * 1.9f, false);
                    }
                }
            }
            Require(open && wall, "Missing clear and sheltered comparisons for a guard");
            Console.WriteLine($"Sight on {island.Seed}, wall {wall}, ridge {ridge}, open {open}");
        }
    }
}
