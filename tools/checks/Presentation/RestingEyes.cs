using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Player;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // A standing camera follows the feet. Once on a thwart, chest
        // or mattress, compare it to both independently skinned eyes.
        static void RestingEyes()
        {
            var site = new Roadstead();
            var harbor = site.Port.Harbor;
            var look = new Controls();
            var settings = new Preferences { DeckMotion = 0 };
            float miss = 0, gap = float.MaxValue, step = 0, largest = 0;
            int confirmed = 0;
            float frame = float.MaxValue, knees = float.MaxValue, heel = float.MaxValue, departing = 0;
            for (int id = 0; id < Rules.Crew; id++)
            {
                var outfit = Outfit.Crew(People, id);
                var face = new FigureRig(People, outfit.Body);
                var view = OnDeck(site, 0);
                view.Seat = id;
                var motion = new BodyMotion(outfit);
                var sailor = new Sailor { Online = true, Occupied = true, Pitch = -.26f };
                BodyPose pose = default;
                Vector3 Observe(BodyInput input, bool settled = false)
                {
                    view.Tick++;
                    ((Sailor[])view.Crew)[id] = sailor;
                    look.Orient(sailor);
                    var standing = new ViewFrame(view, view, 1, look, settings);
                    pose = motion.Step(input, Rules.Seconds);
                    var lens = new ViewFrame(standing, motion.Resting, face.Eyes(pose));
                    var eye = new Vector3(lens.Eye.X, lens.Height, lens.Eye.Z);
                    Require(lens.Yaw == standing.Yaw && lens.Pitch == standing.Pitch && lens.Roll == standing.Roll &&
                        lens.EyeSeat == id && lens.Launch.Center.Equals(standing.Launch.Center) &&
                        lens.Current == view, "rest took control of aim or moved the boat");
                    if (motion.Resting == 0)
                        Require(lens.Eye.Equals(standing.Eye) && lens.Height == standing.Height, "standing eye changed");
                    if (!settled) return eye;
                    Require(motion.Resting == 1, "did not reach a resting eye");
                    face.Solve(pose);
                    Vector3 JointAt(Joint bone) => face.Carry((int)bone, outfit.Body.Marks[(int)bone]);
                    var centre = (JointAt(Joint.EyeL) + JointAt(Joint.EyeR)) * .5f;
                    miss = MathF.Max(miss, Vector3.Distance(centre, eye));
                    largest = MathF.Max(largest, MathF.Abs(standing.Height - lens.Height));
                    ++confirmed;
                    return eye;
                }

                bool aft = id >= 2;
                var local = new Point(id%2 == 0 ? -.42f : .42f, aft ? -.81f : .74f);
                for (int tick = 0; tick < 2*harbor.Crossing; tick++)
                {
                    view.Phase = tick;
                    var boat = harbor.Passage(tick);
                    sailor.Position = boat.World(local);
                    sailor.Y = boat.Sole;
                    sailor.Yaw = boat.Yaw + (aft ? 0 : MathF.PI);
                    var feet = FootSupport.Boat(boat, default, sailor.Position);
                    var input = BodyInput.Crew(sailor, default, feet, feet);
                    bool loaded = id == 0 && tick >= harbor.Crossing;
                    if (loaded) input.LoadKg = Harbor.CargoKg;
                    motion.Bench(ref input, boat, default, !loaded);
                    Observe(input, !loaded && tick%37 == 0);
                    if (loaded && tick > harbor.Crossing + Rules.Hz)
                        Require(motion.Resting == 0, "laden carrier stayed on the thwart");
                }
                view.Phase = 0;
                int side = id%2 == 0 ? -1 : 1;
                sailor.Position = harbor.Ship + ShipLayout.MessPlace(side);
                sailor.Y = ShipLayout.Floor;
                sailor.Yaw = -side * MathF.PI / 2;
                var floor = FootSupport.Ship(harbor, sailor.Position, sailor.Y);
                var mess = BodyInput.Crew(sailor, default, floor, floor);
                BodyMotion.AtMess(ref mess, harbor, true);
                motion = new BodyMotion(outfit);
                var across = Observe(mess, true);
                Require(across.Y > ShipLayout.Floor + .95f && across.Y < ShipLayout.Floor + 1.4f,
                    "looked over the mess from the aisle");

                foreach (var at in new[] { new Point(.34f,-7.62f), new Point(-.75f,2.86f), new Point(-.75f,3.76f),
                                            new Point(.75f,2.86f), new Point(.75f,3.76f),
                                            new Point(-.75f,2.285f), new Point(.405f,3.369f),
                                            new Point(-.918f,3.98f), new Point(.405f,3.324f) })
                {
                    sailor.Position = harbor.Ship + at;
                    sailor.Y = at.Z < 0 ? Harbor.Deck : ShipLayout.Floor;
                    floor = FootSupport.Ship(harbor, sailor.Position, sailor.Y);
                    motion = new BodyMotion(outfit);
                    var prior = Observe(BodyInput.Crew(sailor, default, floor, floor));
                    Require(ShipBerth.Beside(harbor, sailor, out var berth), "missing berth");
                    for (int t = 0; t <= Rules.Hz*5; ++t)
                    {
                        sailor.Life = t < Rules.Hz*3 ? Condition.Asleep : Condition.Awake;
                        var input = BodyInput.Crew(sailor, default, floor, floor);
                        input.RestAboard(harbor, sailor);
                        var eye = Observe(input, t == 3*Rules.Hz-1);
                        step = MathF.Max(step, Vector3.Distance(prior,eye));
                        bool lower = (berth.Number == 1 || berth.Number == 3) &&
                            MathF.Abs(eye.X-berth.Center.X) < berth.Half.X+.15f;
                        float top = lower ? ShipLayout.Floor + ShipBerth.Frame + ShipBerth.Tier - .071f :
                            at.Z < 0 ? Harbor.Deck + ShipLayout.Ceiling : Harbor.Deck - ShipLayout.DeckThickness;
                        gap = MathF.Min(gap, top - eye.Y);
                        if (berth.Number != 0)
                        {
                            // Independently measure the sides and end boards of
                            // ShipJoinery.Berths, including entry and release.
                            // The rod is 38 mm across, 1.863 m above the sole.
                            float edge = MathF.Abs(eye.X - berth.Center.X);
                            float end = MathF.Abs(eye.Z - berth.Center.Z);
                            float over = MathF.Max(0, edge - .448f);
                            float past = MathF.Max(0, 1.039f - end);
                            float rod = new Point(edge - .413f, eye.Y - ShipLayout.Floor - 1.863f).Length;
                            frame = MathF.Min(frame, MathF.Min(new Point(over, past).Length, rod - .019f));
                            void Through(FootPose leg)
                            {
                                bool below = (berth.Number == 1 || berth.Number == 3) &&
                                    MathF.Abs(leg.Knee.X - berth.Center.X) < .515f;
                                float roof = below ? ShipLayout.Floor + ShipBerth.Frame + ShipBerth.Tier - .071f :
                                    Harbor.Deck - ShipLayout.DeckThickness;
                                knees = MathF.Min(knees, roof - leg.Knee.Y - .075f);
                                if (MathF.Abs(MathF.Abs(leg.Ankle.X - berth.Center.X) - .405f) < .085f &&
                                    leg.Ankle.Z > berth.Center.Z + .33f)
                                    heel = MathF.Min(heel, leg.Ankle.Y - .063f - berth.MatY - .118f);
                            }
                            Through(pose.LeftFoot);
                            Through(pose.RightFoot);
                        }
                        if (t == 3*Rules.Hz-1)
                        {
                            motion = new BodyMotion(outfit);
                            Require(Vector3.Distance(eye, Observe(input, true)) < .001f,
                                "rejoining a bunk changed the eye");
                        }
                        prior = eye;
                    }
                    Require(motion.Resting == 0, "eyes stayed on the pillow after waking");
                    sailor.Life = Condition.Down;
                    Observe(BodyInput.Crew(sailor, default, floor, floor));
                    Require(motion.Resting == 0, "a fall became a sleep");
                    sailor.Life = Condition.Awake;
                }

                // Run aft immediately on waking. The old pose lingered
                // in the opening while the player moved three metres.
                foreach (float z in new[] { 2.86f, 3.76f })
                {
                    motion = new BodyMotion(outfit);
                    sailor.Life = Condition.Asleep;
                    sailor.Moving = false;
                    sailor.Position = harbor.Ship + new Point(side * .75f, z);
                    sailor.Yaw = MathF.PI;
                    floor = FootSupport.Ship(harbor, sailor.Position, sailor.Y);
                    var input = BodyInput.Crew(sailor, default, floor, floor);
                    input.RestAboard(harbor, sailor);
                    var prior = Observe(input, true);
                    sailor.Life = Condition.Awake;
                    sailor.Moving = true;
                    var walk = new Point(0, -4);
                    for (int n = 0; n < 2 * Rules.Hz; ++n)
                    {
                        sailor.Position += walk * Rules.Seconds;
                        floor = FootSupport.Ship(harbor, sailor.Position, sailor.Y);
                        var eye = Observe(BodyInput.Crew(sailor, walk, floor, floor));
                        departing = MathF.Max(departing, Vector3.Distance(prior, eye) * Rules.Hz);
                        prior = eye;
                    }
                    Require(motion.Resting == 0, "walked down the aisle in bed");
                }
            }
            Console.WriteLine($"Resting eyes {confirmed}, joint error {1000*miss:F3} mm, overhead {gap:F3} m, " +
                $"largest step {step:F3} m, standing error {largest:F3} m");
            Console.WriteLine($"Aisle to pillow, headboard or rod {frame:F3} m, knees {knees:F3} m, guard {heel:F3} m");
            Console.WriteLine($"Waking into a 4 m/s walk, peak eye speed {departing:F2} m/s");
            Require(departing >= 3.99f && departing < 7.5f, "camera lurched leaving the berth");
            Require(frame > .065f && knees > 0 && heel > 0 && heel < .1f, "clipped a box berth");
            Require(miss < .0002f && largest > .54f && gap > .08f && step < .17f, "unsafe resting eye");
        }
    }
}
