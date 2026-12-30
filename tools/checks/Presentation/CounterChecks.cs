using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Motion;
using Labyrinth.Player;
using Labyrinth.Rendering;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckShopSurfaces(RunPlan plan)
        {
            var room = Fittings.Prop(SpotKind.Hut, 0, plan);
            var shop = Whole(room);
            Span<int> counts = stackalloc int[(int)Coating.Count];
            var order = shop.GroupFaces(counts);
            // The lantern needs the general pass. Even at arm's length
            // from the window it must not put the entire room on it.
            Require(counts[0] > 0 && counts[(int)Coating.Planks] > 0 && counts[(int)Coating.Plaster] > 0 &&
                    counts[(int)Coating.Iron] > 0 && counts[(int)Coating.Paint] > 0,
                    "the shop walls and shutters did not separate from the lamp");
            var faces = new Dictionary<(int, int, int), int>();
            for (int i = 0; i < room.Indices.Count; i += 3)
            {
                var key = (room.Indices[i], room.Indices[i + 1], room.Indices[i + 2]);
                faces.TryGetValue(key, out int times);
                faces[key] = times + 1;
            }
            int start = 0, lights = 0;
            for (int pass = 0; pass < counts.Length; ++pass)
            {
                for (int i = start; i < start + counts[pass]; ++i)
                {
                    if (i % 3 == 0)
                    {
                        var key = (order[i], order[i + 1], order[i + 2]);
                        Require(faces.TryGetValue(key, out int left) && left > 0, "a shop face changed winding or doubled");
                        faces[key] = left - 1;
                    }
                    var p = shop.Corners[order[i]];
                    if (p.Material == 5) ++lights;
                    Require(pass == 0 || (int)p.Coat == pass, "a fitting reached a different surface pass");
                }
                start += counts[pass];
            }
            Require(lights > 0 && start == room.Indices.Count && shop.CornerCount == room.Vertices.Count,
                    "the fitted shop lost the lamp, a corner or a face");
        }

        static void CheckCounter()
        {
            var w = Surveyor.Survey(7, 1, null, default);
            var plan = RunPlan.For(w);
            var cast = new HuntCast(plan, People);
            while (cast.Step()) { }
            CheckHumanVoice(w, cast);
            if (plan.Hut != null)
            {
                CheckUnshoulder(cast.People[(int)Person.Sedge], BedSupport.AtHut(plan.Hut));
                CheckShopSurfaces(plan);
            }
            for (int i = 0; i < cast.People.Length; i++)
                Require(MathF.Abs(HuntCast.Height(plan, (Person)i) - cast.People[i].Shape.Height) < .0001f,
                        $"Visitor clearance disagrees with the outfit of {(Person)i}");
            var walls = new SpearSpace(w);
            CheckHutGuard(w, plan, walls);
            var crew = new Sailor[Rules.Crew];
            var state = new RunState(plan);
            var view = new PlaySnapshot { Island = w, Crew = crew, Hunt = state };
            var faces = new HashSet<ulong>();
            var tools = new HashSet<Chattel>();
            var held = new DayLife.Held[DayLife.Most];
            int blind = 0;
            for (int i = 0; i < plan.Spots.Count; ++i)
            {
                var spot = plan.Spots[i];
                if (!spot.InShop) continue;
                var seller = (Person)spot.Arg;
                Require(ServiceBay.TryGet(w, spot.Link, out var bay), $"{seller} has no trade");
                Require(plan.AtCounter(seller, out var id), $"{seller} has no identity");
                var owner = new Identity(w.Seed, spot.Link);
                var shape = cast.People[spot.Arg].Shape;
                Require(id.People == owner.People && id.Face != owner.Face && faces.Add(id.Face) &&
                    id.Occupation == bay.Work && shape.Identity == id.Face && shape.Height == id.Height,
                    $"{seller} lost the address, outfit or family");

                var support = new FootSupport(bay.Host, bay.Floor);
                var motion = new BodyMotion(shape);
                int looking = 0, busy = 0;
                float handTravel = 0, reach = float.MaxValue;
                Vector3 last = default;
                for (int tick = 0; tick < 30 * 60; ++tick)
                {
                    var input = CounterWork.Observe(spot, id.Face, tick / 60.0, support, support);
                    var pose = motion.Step(input, 1 / 60f);
                    Require(input.Position.Equals(bay.Host) && input.Bottom == bay.Floor && input.Work.Seller == seller &&
                        MathF.Abs(pose.LeftFoot.Sole.Y - bay.Floor) < .025f && MathF.Abs(pose.RightFoot.Sole.Y - bay.Floor) < .025f,
                        $"{seller} lost footing at {tick}");
                    Require(DayLife.Have(pose, input, id.Height, held) == 1 &&
                        (tick != 0 || tools.Add(held[0].What)), $"{seller} lost or duplicated work");
                    bool left = input.Work.Leading < 0;
                    var hand = left ? pose.LeftArm.Hand : pose.RightArm.Hand;
                    var offhand = left ? pose.RightArm.Hand : pose.LeftArm.Hand;
                    Require(held[0].At.Translation == offhand, $"{seller} dropped {held[0].What}");
                    if (input.Work.Phase > 0)
                    {
                        busy++;
                        if (tick > 0) handTravel += Vector3.Distance(hand, last);
                        reach = MathF.Min(reach, Vector3.Distance(hand, offhand));
                    }
                    else looking++;
                    last = hand;
                }
                Require(busy > 360 && looking > 60 && handTravel > .75f && reach < .205f,
                    $"{seller} spent {busy} ticks at work, {looking} looking up, moved {handTravel} m, hands {reach} m apart");
                int Seen() => CounterWork.Customer(spot, i, id.Height, view, walls);
                Sailor Visit(Point at) => new Sailor { Online = true, Life = Condition.Awake, Position = at, Y = bay.Floor };
                crew[0] = Visit(bay.Caller);
                Require(Seen() == 0, $"{seller} cannot see the paying customer");
                crew[1] = Visit(bay.Caller + bay.Facing * .34f);
                Require(Seen() == 0, $"{seller} ignored the nearer customer");
                state.Crew[1].Speaker = (short)i;
                Require(Seen() == 1, $"{seller} ignored conversation");
                view.Tick = Rules.Hz * 3;
                var hit = new PlayContact(view.Tick, 703, ContactKind.Voice, RunStory.VoiceSource(seller), bay.Host,
                    bay.Floor + 1.5f, .45f);
                var jaw = new VoiceObservation();
                var contacts = new[] { hit };
                float voice = jaw.Observe(view, seller, 3.14, contacts);
                Require(VoiceObservation.Sound(view, hit, cast).Tone == CallShape.Tone(ResidentAppearance.VoiceOf(id.Face, id.Age)) &&
                        voice > 0 && jaw.Observe(view, Person.Sedge, 3.14, contacts) == 0 &&
                        jaw.Observe(view, seller, 4, contacts) == 0, $"{seller} lost their own voice");
                var talk = CounterWork.Observe(spot, id.Face, 3.14, support, support, crew[1].Position - bay.Host, true, voice);
                var pause = CounterWork.Observe(spot, id.Face, 4, support, support, crew[1].Position - bay.Host, true);
                Require(pause.Speaking == 0, $"{seller} kept talking after the sound stopped");
                Require(talk.Speaking > 0 && talk.Work.Phase == 0 && talk.Work.Seller == seller &&
                    talk.Gaze.Equals(crew[1].Position - bay.Host), $"{seller} failed to pause");
                state.Crew[1].Speaker = -1;
                crew[1] = default;
                crew[0].Life = Condition.Down;
                Require(Seen() == -1, $"{seller} converses with an unconscious customer");
                var wall = w.Plots[spot.Link].Walls;
                for (int side = -1; side <= 1; side += 2)
                {
                    var step = bay.Facing.Right * side;
                    Point across = bay.Host + bay.Facing * .45f;
                    while (wall.Contains(across)) across += step * .25f;
                    if (across.Distance(bay.Host) > 4.8f) continue;
                    crew[0] = Visit(across);
                    Require(Seen() == -1, $"{seller} sees through a wall");
                    blind++;
                }
                crew[0] = default;
                Console.WriteLine($"{seller} {held[0].What}, {busy / 60f:F1} s of work, hand travel {handTravel:F2} m, closest {reach:F3} m");
            }
            Require(faces.Count == 4 && tools.Count == 4 && blind >= 4 && state.Coins == RunRules.StartCoins,
                $"saw {faces.Count} faces, {tools.Count} tools, {blind} walls or changed the purse");
        }
    }
}
