using System;
using System.Linq;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The lamp hangs from the hand that carries it, whatever the body does.
        static void CheckLantern()
        {
            const float dt = 1f / 60;
            var made = Fittings.HandLamp().Vertices;
            Require(MathF.Abs(made.Min(v => v.Position.Y) + LanternPose.Foot) < .002f && made.Max(v => v.Position.Y) < .012f &&
                    MathF.Abs(made.Max(v => v.Position.X) - .082f) < .003f, "the hand lamp is not the size the hand thinks it is");
            float tilt = 0, strain = 0, close = 9, front = 1;
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                var outfit = Outfit.Crew(People, seat);
                var rig = new FigureRig(outfit.Figure, outfit.Body);
                float h = outfit.Shape.Height;
                (BodyMotion Body, BodyPose Pose) Live(float pace, float seconds, Func<float, BodyInput, BodyInput> change, Action<float, BodyPose> see)
                {
                    var body = new BodyMotion(outfit);
                    var at = new Point(3, 7);
                    float cycle = .25f;
                    BodyPose pose = default;
                    for (int i = 0; i < seconds / dt; i++)
                    {
                        var ahead = Point.Forward(.6f);
                        at += ahead * (pace * dt);
                        var floor = new FootSupport(at, 2);
                        var input = new BodyInput(at, 2, .6f, ahead * pace, floor, floor) { Lantern = true };
                        if (pace > 0)
                        {
                            cycle = (cycle + pace * dt / (2 * Walking.StepLength(h, pace, 0, 0, 0))) % 1;
                            input.WalkCycle = Walking.Unpack(Walking.Pack(cycle));
                        }
                        if (change != null) input = change(i * dt, input);
                        pose = body.Step(input, dt);
                        see?.Invoke(i * dt, pose);
                    }
                    return (body, pose);
                }
                void Held(string what, in BodyPose pose, float lean)
                {
                    var lamp = pose.Lantern;
                    var arm = pose.LeftArm;
                    Require(lamp.Carried && Vector3.Distance(lamp.Ring, arm.Hand) < .001f, $"{what}: the ring is {Vector3.Distance(lamp.Ring, arm.Hand):F3} m from the hand");
                    Require(MathF.Abs(lamp.Down.Length() - 1) < .001f && MathF.Abs(Vector3.Distance(Vector3.Transform(-Vector3.UnitY, lamp.Place), lamp.Ring + lamp.Down)) < .001f, $"{what}: the lamp is not where its pose says");
                    float leans = MathF.Acos(Math.Min(1, -lamp.Down.Y)) * 180 / MathF.PI;
                    tilt = MathF.Max(tilt, leans);
                    Require(leans < lean, $"{what}: the lamp leans {leans:F0} degrees");
                    rig.Solve(pose);
                    // The hand as it is drawn, against the ring it closes on.
                    var fingers = Vector3.Zero;
                    for (int f = 1; f < 5; f++) fingers += rig.Carry((int)Joint.FingersL + 3 * f + 2, rig.Resting((int)Joint.FingersL + 3 * f + 2)) * .25f;
                    Require(Vector3.Distance(fingers, lamp.Ring) < .035f, $"{what}: fingers {Vector3.Distance(fingers, lamp.Ring):F3} m from the ring");
                    strain = MathF.Max(strain, Vector3.Distance(arm.Shoulder, arm.Hand) / (outfit.Shape.Arm + outfit.Shape.Forearm));
                    foreach (float down in new[] { .06f, .2f, .33f })
                    {
                        var p = lamp.Ring + lamp.Down * down;
                        foreach (var leg in new[] { pose.LeftFoot, pose.RightFoot })
                            close = MathF.Min(close, MathF.Min(Off(p, leg.Hip, leg.Knee), Off(p, leg.Knee, leg.Ankle)));
                    }
                }
                static float Off(Vector3 p, Vector3 a, Vector3 b) =>
                    Vector3.Distance(p, Vector3.Lerp(a, b, Math.Clamp(Vector3.Dot(p - a, b - a) / (b - a).LengthSquared(), 0, 1)));

                // Its light falls on the front of the bearer and not only along it.
                void Lights(string what, in BodyPose pose, Point at)
                {
                    var ahead = Point.Forward(.6f);
                    var light = Fittings.Flames(pose.Lantern.Place, at, 2);
                    var chest = new Vector3(at.X, 2 + .72f * h, at.Z) + new Vector3(ahead.X, 0, ahead.Z) * .15f;
                    float falls = Vector3.Dot(Vector3.Normalize(light - chest), new Vector3(ahead.X, 0, ahead.Z)), far = (new Point(light.X, light.Z) - at).Length;
                    Require(falls > .2f && far < .62f && light.Y > 2.6f, $"{what}: the lamp's light falls on the chest with {falls:F2} from {far:F2} m, {light.Y - 2:F2} m up");
                    front = MathF.Min(front, falls);
                }
                Live(0, 2, null, (t, pose) => { Held("standing", pose, 3); if (t > 1.5f) Lights("standing", pose, new Point(3, 7)); });
                Live(1.4f, 4, null, (t, pose) => { if (t > .5f) { Held("walking", pose, 16); Lights("walking", pose, new Point(3, 7) + Point.Forward(.6f) * (1.4f * ((int)MathF.Round(t / dt) + 1) * dt)); } });
                Live(4, 4, null, (t, pose) => { if (t > .5f) Held("running", pose, 30); });
                Live(2, 1.5f, (t, x) => { x.Hurt = .9f; x.Speaking = .6f; return x; }, (t, pose) => { if (t > .5f) Held("hurt and calling", pose, 20); });

                // The arm goes down again with nothing in it.
                var after = Live(0, 2, (t, x) => { x.Lantern = t < 1; return x; }, null).Pose;
                var never = Live(0, 2, (t, x) => { x.Lantern = false; return x; }, null).Pose;
                Require(!after.Lantern.Carried && Vector3.Distance(after.LeftArm.Hand, never.LeftArm.Hand) < .01f, "an arm stays up without its lamp");

                // Both hands on the Tideglass, and the lamp at the belt.
                var both = Live(1.4f, 3, (t, x) =>
                {
                    var ahead = Point.Forward(x.Yaw);
                    x.LoadKg = Harbor.CargoKg;
                    x.Handles = Handholds.Tideglass(x.Position + ahead * .52f, 2.6f, x.Yaw);
                    return x;
                }, null).Pose;
                var hip = both.Lantern.Ring - both.Pelvis;
                float side = new Vector2(hip.X, hip.Z).Length() - outfit.Body.Girth;
                Require(both.LeftArm.GripError < .03f && both.Lantern.Hold == 0 && MathF.Abs(hip.Y - .045f * h) < .01f && outfit.Body.Girth is > .1f and < .3f && side is > .02f and < .05f && both.Lantern.Down.Y < -.9f,
                        $"with the treasure the lamp is at {hip} on hips {outfit.Body.Girth:F3} m to the side, hanging {both.Lantern.Down}");

                // On the ground beside a knee.
                var knelt = Live(0, 2, (t, x) => { x.Kneel = .22f; return x; }, null).Pose;
                float foot = (knelt.Lantern.Ring + knelt.Lantern.Down * LanternPose.Foot).Y - 2;
                Require(foot > -.005f && foot < .06f && Vector3.Distance(knelt.Lantern.Ring, knelt.LeftArm.Hand) < .001f, $"beside a knee the lamp's foot is {foot:F3} m up");

                // It falls with the hand and lies there. Then it is picked up.
                float under = 0;
                void Above(BodyPose pose)
                {
                    var low = pose.Lantern;
                    float sin = MathF.Sqrt(MathF.Max(0, 1 - low.Down.Y * low.Down.Y));
                    under = MathF.Max(under, 2 - (low.Ring.Y + low.Down.Y * LanternPose.Foot - sin * LanternPose.Wide));
                }
                var fell = Live(0, 6.5f, (t, x) => { if (t is > 1 and < 4) x.Life = Condition.Down; return x; }, (t, pose) =>
                {
                    Above(pose);
                    if (t is < 3 or > 3.9f) return;
                    var low = pose.Lantern;
                    Require(low.Carried && low.Down.Y > -.6f && (low.Ring + low.Down * LanternPose.Flame).Y < 2.25f && Vector3.Distance(low.Ring, pose.LeftArm.Hand) < .001f,
                            $"beside the fallen the lamp hangs {low.Down} from {low.Ring}");
                }).Pose;
                Held("up again", fell, 8);
                Require(under < .045f, $"a falling lamp goes {under:F3} m into the ground");

                // Over in a dodge, and never far from the hand.
                Live(0, 1.5f, (t, x) => { if (t is > .5f and < 1) { x.Dodge = (t - .5f) * 2; x.Dash = Point.Forward(x.Yaw); } return x; },
                     (t, pose) => Require(pose.Lantern.Carried && pose.Lantern.Ring.Y > 1.98f && Vector3.Distance(pose.Lantern.Ring, pose.Pelvis) < 1.3f, "a dodge leaves the lamp behind"));
            }
            Require(strain < 1, $"the lamp is {strain:F2} of an arm away");
            Require(close > .1f, $"the lamp comes within {close:F3} m of the middle of a leg");
            Console.WriteLine($"A lamp hangs from the fist of all four, leans {tilt:F0} degrees at most and stays {close:F2} m from the bones of the legs. Its light falls on the chest with {front:F2}");
        }
    }
}
