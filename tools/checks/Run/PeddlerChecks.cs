using System;
using System.Linq;
using System.Numerics;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Player;
using Labyrinth.Rendering;
using Labyrinth.Session;
using Labyrinth.Simulation;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // One clock for the working hands, the journey off the pitch,
        // the return when the coals go out and the two moving feet.
        static void CheckCartPose(IIsland island, Peddler cart, Outfit outfit)
        {
            var motion = new BodyMotion(outfit);
            int contacts = 0, plants = 0;
            float gap = 0, foot = 0, hand = 0, maximum = 0;
            var last = default(BodyPose);
            byte before = 0;
            for (int k = 0; k < 570; ++k)
            {
                int clock = k < 310 ? k : Rules.Night + k;
                byte now = cart.Next(before, clock >= Rules.Night, k >= 435);
                if (Peddler.Plants(before, now)) plants++;
                for (int half = 1; half <= 2; ++half)
                {
                    var input = CartWork.Observe(island, motion, cart, before, now, 1, half * .5f, clock, (k + half * .5) / Rules.Hz);
                    var pose = motion.Step(input, 1f / 60);
                    if (input.Handles.Active && pose.Grip > .995f)
                    {
                        gap = MathF.Max(gap, MathF.Max(pose.LeftArm.GripError, pose.RightArm.GripError));
                        contacts++;
                    }
                    if (k > 0) maximum = MathF.Max(maximum, Vector3.Distance(pose.Pelvis, last.Pelvis));
                    if (k == 420)
                    {
                        hand = pose.LeftArm.Hand.Y - input.Bottom;
                        if (cart.Fire >= 0) Require(pose.Head.Y - input.Bottom < 1.36f && hand > .5f && hand < .84f,
                            $"Keeper warming their hands above the coals has head {pose.Head.Y - input.Bottom} and palm {hand}");
                    }
                    foreach (var boot in new[] { pose.LeftFoot, pose.RightFoot })
                    {
                        if (boot.Pressure < .9f) continue;
                        var p = new Point(boot.Sole.X, boot.Sole.Z);
                        foot = MathF.Max(foot, MathF.Abs(boot.Sole.Y - island.Sample(p).Y));
                    }
                    last = pose;
                }
                before = now;
            }
            string name = $"{island.Seed} {(Person)cart.Cart.Arg}, {contacts} grips to {gap * 1000:F1} mm, " +
                $"{plants} plants to {foot * 1000:F1} mm, palm {hand:F3} m, pelvis {maximum:F3} m at 60 Hz";
            Require(contacts >= 90 && gap < .012f && foot < .02f && maximum < .08f &&
                    plants == (cart.Fire < 0 ? 0 : 8), name);
            Console.WriteLine(name);
        }

        static void CheckRefuge(IIsland island, RunPlan plan)
        {
            CheckHearths(island, plan);
            foreach (int i in plan.Fires)
            {
                var fire = plan.Spots[i];
                var bearing = plan.SupportAt(fire);
                if (fire.Kind != SpotKind.Hearth || fire.Ring == Ring.None || plan.AreaAt(fire.At) != AreaKind.Flood)
                {
                    Require(bearing.Lift == 0, $"A dry fire at {fire.At} left the ground");
                    continue;
                }
                // Sample between the contacts used by the builder and down
                // the side of the pan. Its support must reach into the bank.
                var stone = Fittings.FireStand(bearing);
                float low = fire.Y, high = low;
                for (int j = 0; j < 64; j++)
                {
                    float y = island.Sample(fire.At + Point.Forward((j + .5f) * MathF.PI / 32) * fire.Solid).Y;
                    low = MathF.Min(y, low); high = MathF.Max(y, high);
                }
                float clearance = plan.EmberY(fire) - high - RunRules.SurgeDeep;
                float toe = fire.Y + stone.Vertices.Min(v => v.Position.Y);
                float edge = MathF.Sqrt(stone.Vertices.Max(v => v.Position.X * v.Position.X + v.Position.Z * v.Position.Z));
                Require(clearance > .075f && toe < low && edge <= fire.Solid &&
                        stone.Vertices.Any(v => MathF.Abs(v.Position.Y - bearing.Lift + .005f) < .001f),
                        $"seed {island.Seed} pan at {fire.At}, clearance {clearance:F3} m, toe {toe-low:F3} m, edge {edge:F3}/{fire.Solid} m");
            }
        }

        static void CheckPeddlers(Chart chart)
        {
            using var game = new Expedition(chart.First, chart.Second, new SurveyContacts(), new VillageLife(), hunt: true);
            game.Join(0);
            var plan = game.HuntPlan;
            var old = RunPlan.For(chart.First, 0, 2);
            Require(old.Carts.Length == 0 && old.Fires.All(i => old.SupportAt(old.Spots[i]).Lift == 0),
                    "A prior edition adopted new cart movements or raised hearths");
            CheckRefuge(chart.First, plan);
            var cast = new HuntCast(plan, People);
            while (cast.Step()) { }
            foreach (var cart in plan.Carts)
            {
                Require(game.Hunt.Spots[cart.Index] == 0 && game.Hunt.Present(cart.Index), "A saved cart lost its keeper");
                var pitch = Fittings.TradeCart(cart).Footed(IslandPieces.Fall(chart.First, cart.Cart));
                var lamp = pitch.WorkLight();
                Require(lamp.Lit && lamp.Center.Y > cart.Crib + 1.65f && lamp.Center.Y < cart.Crib + 2 &&
                        pitch.Vertices.All(v => v.Position.X * v.Position.X + v.Position.Z * v.Position.Z <
                                                cart.Cart.Solid * cart.Cart.Solid), $"Poor cart fit at {cart.Cart.At}");
                CheckCartPose(chart.First, cart, cast.People[cart.Cart.Arg]);
            }
            Expedition Reload(byte[] saved) => Expedition.Restore(saved, chart.First, chart.Second, new SurveyContacts(), new VillageLife());
            var input = new Command[1];
            void Tick(Expedition g, Verb use = Verb.None, Point walk = default, Point? face = null)
            {
                var p = g[0];
                float yaw = face.HasValue ? (face.Value - p.Position).Yaw : p.Yaw;
                input[0] = new Command(p.Ack + 1, walk, yaw, -.2f, use, p.Selected);
                g.Step(input);
            }

            game.Hour(Rules.Night - 1);
            var steps = new int[plan.Carts.Length];
            bool floods = plan.Carts.Any(c => c.Flood);
            for (int t = 0; t < 96 + (floods ? RunRules.SurgeLength : 0); ++t)
            {
                Tick(game);
                if (t == 95 && floods)
                {
                    Require(game.Hunt.Flood == RunRules.SurgeDeep, "The flood control missed high water");
                    foreach (var c in plan.Carts.Where(c => c.Flood))
                    {
                        byte posted = game.Hunt.Spots[c.Index];
                        var braced = CartWork.Observe(chart.First, new BodyMotion(cast.People[c.Cart.Arg]), c, posted, posted, 1, 1, game.Clock, 3.2, game.Hunt.Surge);
                        Require(Peddler.Home(posted) && braced.Handles.Active && braced.Handles.Left.Y > c.Cart.Y + game.Hunt.Flood,
                            $"No handhold for {(Person)c.Cart.Arg} at {c.Cart.At} during the surge");
                    }
                }
                foreach (ref readonly var e in game.Events)
                {
                    if (e.Kind != VoyageEventKind.Foot) continue;
                    for (int k = 0; k < plan.Carts.Length; ++k)
                    {
                        var cart = plan.Carts[k];
                        if (e.At.Distance(cart.Cart.At) >= 3.3f) continue;
                        Require(e.At.Equals(cart.At(game.Hunt.Spots[cart.Index])) && MathF.Abs(e.Y - cart.Floor(e.At)) < .001f,
                                "A merchant footfall sounded away from the foot");
                        steps[k]++;
                    }
                }
            }
            var night = game.Checkpoint();
            for (int k = 0; k < plan.Carts.Length; ++k)
            {
                var cart = plan.Carts[k];
                int index = cart.Index;
                var who = (Person)cart.Cart.Arg;
                byte value = game.Hunt.Spots[index];
                string name = $"seed {chart.First.Seed} {who} at {cart.At(value)}";
                if (cart.Fire < 0)
                {
                    Require(value == 0 && steps[k] == 0, name + " left an isolated pitch");
                    Console.WriteLine(name + " had no clear path to a local hearth");
                    continue;
                }
                var fire = plan.Spots[cart.Fire];
                Require(Peddler.Kneeling(value) && game.Hunt.Burning(cart.Fire) && steps[k] == 4 &&
                        plan.ByHearth(fire, cart.At(value), cart.Floor(cart.At(value)), game.Hunt),
                        $"{name} stopped at {value}, {steps[k]} plants, fire at {fire.At}");

                // Carry the actual treasure up to the fire. Only the
                // Drowning curse can put it out, even late in the day.
                using var laden = Reload(night);
                var pitch = cart.At(value);
                laden.StandAt(0, pitch, cart.Floor(pitch), fire.At - pitch);
                laden.Give(0);
                Tick(laden);
                laden.Hunt.AwakeTicks = (RunRules.OuterFires + 1) * Rules.Hz;
                Tick(laden);
                Require(laden.Hunt.Awake && laden.Hunt.Burning(cart.Fire) == (plan.Curse != Curse.Drowning),
                    $"{name} lost the local effect of the {plan.Curse} glass");

                // Move just the suppression field. Directly overhead on
                // another storey must leave an otherwise identical fire lit.
                using var live = Reload(night);
                using var cold = Reload(night);
                cold.Hunt.Spots[cart.Fire] |= RunState.Warmed;
                live.Hunt.Spots[cart.Fire] |= RunState.Warmed;
                float coals = plan.EmberY(fire) + .8f;
                live.DrownAt(fire.At, coals + 10);
                cold.DrownAt(fire.At, coals);
                using var spent = Reload(cold.Checkpoint());
                for (int t = 0; t < 90; ++t) { Tick(live); Tick(cold); }
                for (int t = 0; t < 90; ++t) Tick(spent);
                Require(live.Hunt.Burning(cart.Fire) && !cold.Hunt.Burning(cart.Fire) && Peddler.Kneeling(live.Hunt.Spots[index]) &&
                        Peddler.Home(cold.Hunt.Spots[index]) && live.Hunt.Coins == cold.Hunt.Coins &&
                        cold.Checkpoint().SequenceEqual(spent.Checkpoint()),
                        $"{name} did not leave the dying fire, lit {live.Hunt.Spots[index]}, cold {cold.Hunt.Spots[index]}");
                cold.DrownAt(fire.At, coals + 10);
                for (int t = 0; t < 125; ++t) Tick(cold);
                Require(cold.Hunt.Burning(cart.Fire) && cold.Hunt.Has(cart.Fire, RunState.Warmed) &&
                        Peddler.Kneeling(cold.Hunt.Spots[index]),
                    $"{name} could not return after the glass left");

                if (cart.Cart.PersonAt.Distance(cart.Coalside) < 1.85f) continue;
                // The old address alone cannot answer while he is away.
                using var empty = Reload(night);
                Point counter = cart.Cart.At + cart.Cart.Facing * 1.8f;
                if (counter.Distance(cart.Coalside) > cart.Cart.Solid + 1.75f &&
                    empty.Stands(0, counter, cart.Floor(counter), cart.Cart.At))
                {
                    Tick(empty);
                    var buyer = empty.Hunt.Crew[0];
                    Require(buyer.Hint != RunHint.Talk || buyer.HintArg != index, name + " an empty cart offered trade");
                }

                // A quiet visitor stands behind him in the aisle. Fork a
                // single call, wait for the blocked return, then step aside.
                using var quiet = Reload(night);
                Point aisle = cart.Cart.PersonAt + cart.Front * 1.07f;
                Require(quiet.Stands(0, aisle, cart.Floor(aisle), cart.Coalside), name + " has no stance behind the keeper");
                for (int t = 0; t < 6; ++t) Tick(quiet);
                using var call = Reload(quiet.Checkpoint());
                Tick(call, Verb.Call);
                for (int t = 0; t < 75; ++t) { Tick(quiet); Tick(call); }
                byte wait = call.Hunt.Spots[index];
                float gap = cart.At(wait).Distance(call[0].Position);
                Require(Peddler.Kneeling(quiet.Hunt.Spots[index]) && Peddler.Returning(wait) &&
                    Peddler.Step(wait) < Peddler.Steps && gap >= Peddler.Radius + Mechanics.SailorRadius - .002f &&
                    gap < Peddler.Radius + Mechanics.SailorRadius + .06f,
                    $"{name} crossed a caller at {call[0].Position} or ignored them, quiet {quiet.Hunt.Spots[index]} call {wait} gap {gap}");
                using var replay = Reload(call.Checkpoint());
                for (int t = 0; t < 64; ++t)
                {
                    Point move = t < 13 ? cart.Cart.Facing * .67f : default;
                    Point? face = t < 13 ? null : cart.At(call.Hunt.Spots[index]);
                    Tick(call, walk: move, face: face); Tick(replay, walk: move, face: face);
                }
                Require(call.Checkpoint().SequenceEqual(replay.Checkpoint()), name + " lost the interrupted walk on reload");
                Require(Peddler.Home(call.Hunt.Spots[index]), $"{name} stopped at {call.Hunt.Spots[index]}, caller {call[0].Position}");
                var shopper = call.Hunt.Crew[0];
                Require(shopper.Hint == RunHint.Talk && shopper.HintArg == index,
                        $"{name} offered {shopper.Hint} at {call[0].Position} instead of answering after returning");
                Tick(call, Verb.Use);
                int answers = 0;
                foreach (ref readonly var e in call.Events)
                    if (e.Kind == VoyageEventKind.Voice && e.Target == RunStory.VoiceSource(who) &&
                        e.At.Equals(cart.Cart.PersonAt) && MathF.Abs(e.Y - cart.Floor(e.At) - 1.5f) < .001f) answers++;
                Require(answers == 1 && shopper.Speaker == index, $"{name} answered {answers} times after the reload");
                Console.WriteLine($"{name} lit / spent, quiet / call, blocked after {Peddler.Step(wait)} at {gap:F3} m, returned after reload");
            }
        }
    }
}
