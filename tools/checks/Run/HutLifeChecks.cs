using System;
using System.Linq;
using System.Numerics;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Player;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckHutAisle(IIsland site, RunPlan plan)
        {
            var hut = plan.Hut;
            var host = plan.Spots[hut.Index + 1];
            Require(host.Kind == SpotKind.Person && host.Arg == (byte)Person.Sedge && host.Link == hut.Index,
                "The household has no owner");
            var run = new RunState(plan);
            Require(run.Host.At(hut).Equals(host.At), "An existing occupied hut did not restore to the counter");
            for (int i = 0; i <= HutLife.Asleep; ++i)
            {
                var outwards = new HutLife(HutLife.Encode(i, false));
                var back = new HutLife(HutLife.Encode(i, true));
                Point at = outwards.Feet(hut);
                Require(outwards.At(hut).Equals(back.At(hut)) && at.Equals(back.Feet(hut)) &&
                    !plan.Built.Inside(at, hut.Deck, hut.Deck + 1.68f, host.Solid, run, 0) &&
                    plan.Built.Footing(at, hut.Deck, run, 0, out _) == hut.Deck,
                    $"seed {site.Seed} obstructed the hut aisle at {hut.Local(at)}");
            }

            int clock = 0, stock = 0, resting = 0, steps = 0;
            HutLife life = default;
            for (ulong t = 1; t <= 2 * Rules.Day; t++)
            {
                clock = Crew.NextClock(clock, t, site.Climate.DaylightHours);
                var next = new HutLife(life.Next(plan, clock, false));
                Require(next.Feet(hut).Distance(life.Feet(hut)) < 1.25f / Rules.Hz, "The hut owner jumped a stride");
                if (next.Step == HutLife.Shelf && clock < Rules.Dusk) stock++;
                if (next.Step == HutLife.Asleep) resting++;
                if (life.Plants(next)) steps++;
                life = next;
                if (clock == 0 && resting > 0) break;
            }
            for (int t = 1; t <= HutLife.Asleep; ++t) life = new HutLife(life.Next(plan, t, false));
            Require(stock > 3 * Rules.Hz && resting > Rules.Hz && steps >= 14 && life.Step == 0,
                $"seed {site.Seed} saw stock {stock}, rest {resting}, steps {steps}, morning {life.Step}");
        }

        static void CheckHutPose(RunPlan plan)
        {
            var hut = plan.Hut;
            var cast = new HuntCast(plan, People);
            while (cast.Step()) { }
            var cut = cast.People[(int)Person.Sedge];
            var motion = new BodyMotion(cut);
            float bowl = 0, rack = 0, walk = 0, roll = 0, wake = 0;
            int grips = 0, sound = 0;
            var last = default(BodyPose);
            var before = default(HutLife);
            double time = 0;
            void Sample(HutLife now)
            {
                if (before.Plants(now)) sound++;
                for (int half = 1; half <= 2; ++half)
                {
                    time += 1.0 / 60;
                    var input = CounterWork.AtHome(hut, before, now, 1, half * .5f, time);
                    var pose = motion.Step(input, 1f / 60);
                    if (input.Handles.Active && pose.Grip > .995f)
                    {
                        float gap = MathF.Max(pose.LeftArm.GripError, pose.RightArm.GripError);
                        if (now.Step == 0) bowl = MathF.Max(bowl, gap);
                        else rack = MathF.Max(rack, gap);
                        grips++;
                    }
                    if (time > .02)
                    {
                        float delta = Vector3.Distance(pose.Pelvis, last.Pelvis);
                        if (now.Rest > 0 && now.Returning) wake = MathF.Max(wake, delta);
                        else if (now.Rest > 0) roll = MathF.Max(roll, delta);
                        else walk = MathF.Max(walk, delta);
                    }
                    last = pose;
                }
                before = now;
            }
            for (int i = 0; i < 87; ++i) Sample(default);
            for (int i = 1; i <= HutLife.Shelf; ++i) Sample(new HutLife((byte)i));
            for (int i = 0; i < 118; ++i) Sample(new HutLife(HutLife.Shelf));
            for (int i = HutLife.Shelf + 1; i <= HutLife.Asleep; ++i) Sample(new HutLife((byte)i));
            for (int i = 0; i < 30; ++i) Sample(new HutLife(HutLife.Asleep));
            var at = new Point(last.Head.X, last.Head.Z);
            Require(last.Life == Condition.Asleep && last.Recline == 1 && at.Distance(hut.Roll) < .092f &&
                    last.Pelvis.Y > hut.Deck + WoodlandHut.Quilt && last.Head.Y > hut.Deck + WoodlandHut.HeadY,
                $"Sedge missed the pillow by {at.Distance(hut.Roll):F3} m, pelvis {last.Pelvis.Y - hut.Deck} m, head {last.Head.Y - hut.Deck} m");
            for (int i = HutLife.Asleep - 1; i >= 0; --i) Sample(new HutLife(HutLife.Encode(i, true)));
            for (int i = 0; i < 30; ++i) Sample(default);
            Console.WriteLine($"Sedge {grips} held contacts, mortar {bowl:F4}, rack {rack:F4} m; {sound} plants, " +
                $"pelvis at 60 Hz: walk {walk:F4}, lie {roll:F4}, rise {wake:F4} m");
            Require(sound == 12 && grips > 300 && bowl < .025f && rack < .025f && walk < .045f &&
                roll < .06f && wake < .06f && last.Recline == 0, "An errand lost its contact or its support");
        }

        static void CheckHutLife(Chart chart)
        {
            Expedition Restored(byte[] bytes) => Expedition.Restore(bytes, chart.First, chart.Second,
                new SurveyContacts(), new VillageLife());
            using var game = new Expedition(chart.First, chart.Second, new SurveyContacts(), new VillageLife(), hunt: true);
            game.Join(0); game.Join(1);
            var plan = game.HuntPlan;
            var hut = plan.Hut;
            CheckHutPose(plan);
            var input = new Command[2];
            void Tick(Expedition g, Verb use = Verb.None, Point walk = default)
            {
                for (int i = 0; i < 2; ++i)
                {
                    var sailor = g[i];
                    input[i] = new Command(sailor.Ack + 1, i == 0 ? default : walk, sailor.Yaw, -.2f,
                        i == 0 ? use : Verb.None, sailor.Selected);
                }
                g.Step(input);
            }
            int Events(Expedition g, VoyageEventKind what, Point at)
            {
                int n = 0;
                foreach (ref readonly var e in g.Events)
                    if (e.Kind == what && e.At.Distance(at) < .04f) n++;
                return n;
            }
            game.Hour(Rules.Night - 1);
            int planted = 0;
            for (int i = 0; i < 6 * Rules.Hz; ++i)
            {
                Tick(game);
                foreach (ref readonly var e in game.Events)
                    if (e.Kind == VoyageEventKind.Foot && hut.Inside(e.At) && e.Y == hut.Deck) planted++;
            }
            Require(game.Hunt.Host.Step == HutLife.Asleep && planted >= 6, $"Sedge did not turn in ({planted} steps)");
            Require(game.Stands(0, hut.Caller, hut.Deck, hut.Bell), "No standing room for a quiet arrival");
            for (int i = 0; i < 9; ++i) Tick(game);
            var saved = game.Checkpoint();
            var buyer = game.Hunt.Crew[0];
            Require(game.Hunt.Host.Step == HutLife.Asleep && buyer.Hint == RunHint.Ring && buyer.HintArg == hut.Index,
                $"Quiet caller at {hut.Local(game[0].Position)} got {buyer.Hint} while owner at {game.Hunt.Host.Step}");
            using (var loud = Restored(saved))
            {
                Tick(loud, Verb.Call);
                Tick(game);
                Require(loud.Hunt.Host.Returning && game.Hunt.Host.Step == HutLife.Asleep &&
                    loud.Hunt.Coins == game.Hunt.Coins && loud.Hunt.ChimeStep == game.Hunt.ChimeStep,
                    "Calling at night did not wake the owner independently of stock");
            }
            using (var beyond = Restored(saved))
            {
                Require(beyond.Stands(0, hut.At(-1.75f, -3.1f), hut.Deck, hut.Host), "Obstructed control has no ground");
                Tick(beyond, Verb.Call);
                Require(!beyond.Hunt.Host.Returning && beyond.Hunt.Crew[0].Hint != RunHint.Talk,
                    "The sleeper answered through the back wall");
            }
            Require(game.Stands(1, hut.At(-.35f, -1.43f), hut.Deck, hut.Caller), "No room in the aisle");
            Tick(game, Verb.Use);
            Require(Events(game, VoyageEventKind.Chimed, hut.Bell) == 1 && game.Hunt.Host.Returning &&
                game.Hunt.ChimeStep == 0, "The handbell rang twice, changed the puzzle or went unheard");
            for (int i = 0; i < 25; ++i) Tick(game);
            using var rising = Restored(game.Checkpoint());
            int replies = 0;
            for (int i = 0; i < 136; ++i)
            {
                Tick(game); Tick(rising);
                replies += Events(game, VoyageEventKind.Voice, new HutLife(HutLife.Bedside).At(hut));
            }
            Require(replies == 1, "No single reply to a caller from the bedside");
            Require(game.Checkpoint().SequenceEqual(rising.Checkpoint()), "Reload turned a waking visitor into a different encounter");
            var held = game.Hunt.Host;
            float gap = held.At(hut).Distance(game[1].Position);
            Require(held.Step > 0 && held.Step < HutLife.Asleep && gap > .70f && gap < .76f, $"Walked through caller, {held.Step}, {gap:F4} m");
            for (int i = 0; i < Rules.Hz; ++i) Tick(game, Verb.Use);
            Require(game.Hunt.Host.Step == held.Step && buyer.Speaker < 0, "Traded through an obstructed aisle");
            Point clear = hut.At(-.47f, 1.2f);
            for (int i = 0; i < 150 && game.Hunt.Host.Step != 0; ++i)
            {
                var d = clear - game[1].Position;
                Tick(game, walk: d.Length > .14f ? d.Unit * .7f : default);
            }
            Require(game.Hunt.Host.Step == 0 && buyer.Hint == RunHint.Talk, $"Owner stranded at {game.Hunt.Host.Step}, {buyer.Hint}");
            Tick(game, Verb.Use);
            Require(buyer.Page == Talk.Sedge && Events(game, VoyageEventKind.Voice, hut.Host) == 1, "Lost late-night service");
            Console.WriteLine($"seed {chart.First.Seed} night visitor, quiet / call / wall / handbell, {planted} plants, " +
                $"interrupted at {held.Step} with {gap:F4} m room, answered from {hut.Host} after reload");
        }
    }
}
