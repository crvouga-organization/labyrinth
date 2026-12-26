using System;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Motion;
using Labyrinth.Player;
using Labyrinth.Rendering;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Check a whole stroke on both kinds of actual fishing ground.
        // The independent reference for depth is the surveyed bed and
        // passing wave, not the prop's reported height.
        static void WorkingLine(IIsland town, Point stand, int id, float height, ref float worst)
        {
            var h = town.Port.Harbor;
            int side = Math.Sign(stand.X - h.Landing.X);
            var support = new FootSupport(stand, Harbor.Deck);
            var face = new Point(side, 0);
            var motion = new BodyMotion(BodyShape.Resident((ulong)id, height));
            var held = new DayLife.Held[DayLife.Most];
            float margin = 1;
            const int ticks = Rules.Hz * 10;
            bool line = false;
            for (int i = 0; i <= ticks; i++)
            {
                float time = i * Rules.Seconds, phase = i / (float)ticks;
                var job = new ActorPose(id, ActorKind.Resident, new PropPose(stand, Harbor.Deck, face.Yaw),
                    default, stand + face * 2, phase: phase, pose: (byte)Job.Tend);
                var input = new BodyInput(stand, Harbor.Deck, face.Yaw, default, support, support);
                DayLife.Observe(town, job, ref input, seconds: time, rain: 1);
                var pose = motion.Step(input, Rules.Seconds);
                int count = DayLife.Have(pose, input, height, held);
                Require(pose.Line.Active && count > 0 && !pose.Catch,
                    $"{town.Seed} fisher {id} absent or claimed the catch early at {stand} t{i}");
                line = input.Net.Angling;
                Require(held[0].What == Chattel.Hoop && held[1].What == Chattel.Staff, "changed the hoop");
                Vector3 At(int j, float y = 0) => Vector3.Transform(new Vector3(0, y, 0), held[j].At);
                void Joined(Vector3 a, Vector3 b) => Require(Vector3.Distance(a, b) < .0004f, "detached line");
                Joined(At(1), pose.RightArm.Hand);
                float width = WickerBasket.Palm * 2 * height / WickerBasket.Bearer;
                Require(MathF.Abs(Vector3.Distance(At(1), At(1, 1)) - width) < .0004f,
                    "staff changed length as it crossed the rim");
                if (count == 2)
                {
                    Require(Vector3.Distance(At(1, 1), pose.LeftArm.Hand) < .015f,
                        $"missed the closed left hand by {Vector3.Distance(At(1, 1), pose.LeftArm.Hand):F4} m");
                    Require(Vector3.Distance(At(1), Vector3.Transform(Vector3.UnitX * WickerBasket.Palm, held[0].At)) < .015f &&
                            Vector3.Distance(At(1, 1), Vector3.Transform(-Vector3.UnitX * WickerBasket.Palm, held[0].At)) < .015f,
                            "shipped the staff across the wrong grips");
                    Require(input.Net.Extended == 0, "line vanished before the hands closed");
                    continue;
                }
                Require(count == (line ? 7 : 5) && held[2].What == Chattel.Bridle &&
                        held[count - 1].What == Chattel.Twine, "lost a fitting");
                Joined(At(1, 1), At(count - 1, 1));
                Joined(At(1, 1), At(count - 2));
                Joined(At(count - 1), pose.LeftArm.Hand);
                Joined(At(2), At(0));
                Joined(At(3, 1), At(2, LiftNet.Branch));
                if (line) { Joined(At(3), pose.LeftArm.Hand); Joined(At(5, 1), At(4)); }
                for (int j = 0; j < count; j++)
                    Require(held[j].At.GetDeterminant() > 0, "folded a cord through zero length");
                worst = MathF.Max(worst, MathF.Max(pose.LeftArm.GripError, pose.RightArm.GripError));
                if (phase < .33f || phase > .53f) continue;
                var foot = line ? At(4, -LiftNet.Hook) : At(0, -WickerBasket.Depth);
                var position = new Point(foot.X, foot.Z);
                var water = Waters.For(town).At(position, time, 1, true);
                margin = MathF.Min(margin, MathF.Min(foot.Y - water.Bed, water.Level - foot.Y));
                Require(!h.OnPier(position, .06f) && margin > .015f && !water.Frozen,
                    $"{town.Seed} {id} in the way of work at {position}, {margin:F3} m clearance");
            }
            // A 10 Hz visitor can miss the collection pose between two
            // snapshots. Preserve a witnessed haul across that step.
            // The same load, first seen on the road, must stay covered.
            var walk = new BodyInput(stand - face * .08f, Harbor.Deck, face.Yaw, face * -1, support, support)
                { LoadKg = 3 };
            var opened = motion.Step(walk, .1f);
            var stranger = new BodyMotion(BodyShape.Resident((ulong)id, height));
            var unknown = stranger.Step(walk, .1f);
            Require(!opened.Line.Active && !unknown.Line.Active &&
                    DayLife.Have(opened, walk, height, held) == 1 && held[0].What == Chattel.Catch &&
                    DayLife.Have(unknown, walk, height, held) == 1 && held[0].What == Chattel.Basket,
                    "basket contents failed to follow witnessed work");
            Require(margin < 1 && worst < .035f, $"failed to soak or overreached {worst:F3} m");
            Console.WriteLine($"  {id} {(line ? "cork" : "hoop")} {stand} {height:F2} m, immersion/bed margin {margin:F3} m, lost grip {worst:F4} m");
        }

        static void QuaySplash(IIsland town, LifeEvent e, Point stand)
        {
            var struck = new OutdoorSteps(town, null).Strike(e.Position, e.Y, 0, e.Strength, e.Tick,
                                                          true, -1, 0, default);
            Require(struck.Surface == Labyrinth.Audio.Footing.Water, "fishing line sounded like timber");
            double Heard(Point at, float y, bool screen, out float blocked)
            {
                var scene = new AcousticScene(at, y, (e.Position - at).Yaw);
                var hit = screen ? struck.Screened(town, scene) : struck;
                blocked = hit.Obstruction;
                var mix = new SoundMix(MixRate, town.Seed);
                mix.SetScene(scene);
                var audio = new float[MixRate];
                Require(mix.Schedule(hit, 0), "splash lost from room mix");
                mix.InsertContacts(audio, 0, new int[1]);
                double power = 0;
                foreach (var sample in audio) power += sample * sample;
                return power;
            }
            double near = Heard(stand, Harbor.Deck + 1.60f, true, out _);
            double far = Heard(stand + new Point(0, -38), Harbor.Deck + 1.60f, true, out _);
            var tower = QuayFitting.Light(town);
            var wall = tower.Center + (tower.Center - e.Position).Unit * 2.8f;
            double direct = Heard(wall, tower.Datum + 1.6f, false, out _);
            double screened = Heard(wall, tower.Datum + 1.6f, true, out float muffled);
            Console.WriteLine($"  dip energy {near:G3}, 38 m {far:G3}, tower {screened:G3}/{direct:G3}, screened {muffled:P1}");
            Require(near > 0 && far < near * .12 && muffled > .6f && screened < direct * .7,
                "harbor masonry or distance had no effect on the splash");
        }

        // The two observers stand still on the same boards. Only one calls.
        static void HoldTheLine(ISettlement town, Village start, int id)
        {
            // The unloaded geometry must survive the pickup intact. Only
            // the shipped bar and confirmed catch may appear on top.
            var empty = Fittings.Daily(Chattel.Hoop).Vertices;
            var loaded = Fittings.Daily(Chattel.Catch).Vertices;
            Require(empty.Count < loaded.Count, "nothing in the creel after pickup");
            for (int i = 0; i < empty.Count; i++)
                Require(empty[i].Position == loaded[i].Position && empty[i].Normal == loaded[i].Normal,
                    "changed the basket as it entered the carrier's hands");
            var quiet = Reload(town, start);
            var called = Reload(town, start);
            var fisher = start.Residents[id];
            Point stand = fisher.Position;
            var crew = new[] { LifeWitness(town, stand - new Point(0, 1.3f)) };
            crew[0].Y = Harbor.Deck;
            LifeTick(town, quiet, crew);
            LifeTick(town, called, crew, new[] { new Command(1, default, 0, action: Verb.Call) });
            Require(quiet.Residents[id].Job == Job.Tend && called.Residents[id].Job == Job.Startled,
                    $"fisher {id} at {stand} did not hear a call");
            var replay = Reload(town, called);
            int untouched = 0, delayed = 0, a = 0, b = 0, quietKg = 0, calledKg = 0;
            float retreat = 0;
            for (int n = 1; n <= Rules.Hz * 25; n++)
            {
                LifeTick(town, quiet, crew);
                LifeTick(town, called, crew);
                LifeTick(town, replay, crew);
                SameLifeEvents(called, replay);
                if (delayed == 0) retreat = MathF.Max(retreat, called.Residents[id].Position.Distance(stand));
                void Watch(Village v, ref int clear, ref int contacts, ref int kg)
                {
                    foreach (var e in v.Events)
                    {
                        if (e.Source != Source.Resident || e.Id != id) continue;
                        if (e.Cue == LifeCue.NetWater) { clear = n; contacts++; }
                        if (e.Cue == LifeCue.Collect && e.Goods == Goods.Fish) kg += e.Amount;
                    }
                }
                Watch(quiet, ref untouched, ref a, ref quietKg);
                Watch(called, ref delayed, ref b, ref calledKg);
                if (delayed > 0 && n > delayed + Rules.Hz * 7) break;
            }
            Console.WriteLine($"  call {id} after t{start.Tick}, backed {retreat:F2} m, out at +{untouched}/{delayed}, {quietKg}/{calledKg} kg");
            Require(a == 1 && b == 1 && retreat > .15f && delayed > untouched && quietKg == calledKg &&
                    replay.Save().AsSpan().SequenceEqual(called.Save()), "resumed fishing lost a line, duplicated a haul or diverged on restore");
        }
    }
}
