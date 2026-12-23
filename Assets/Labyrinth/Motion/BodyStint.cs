using System;
using System.Numerics;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;

namespace Labyrinth.Motion
{
    // How somebody passes the time at a place. Follows from the pose of the authority.
    public enum Stint : byte { None, Mend, Sweep, Sit, Drink, Angle }

    public struct BodyTool
    {
        public Vector3 At, Axis; // where it is held or stands, and which way is up along it
        public float Hold;       // 0 not there, 1 firmly in hand
    }

    // Sitting, and the tools of an ordinary day. Lengths are shares of height,
    // so a child gets a lower stool and a shorter broom.
    public sealed partial class BodyMotion
    {
        internal const float Stool = .245f; // from the ground to the top of a seat
        const float Perched = .300f;        // hips of somebody on one
        float seated, busy;
        Stint doing;
        // Of the last net and where it was, so that nothing jumps as it is put away.
        Point lie;
        Vector3 spread;

        static bool Sits(Stint s) => s is Stint.Mend or Stint.Sit or Stint.Drink;

        void Engage(in BodyInput input, float speed, float dt, bool cut)
        {
            bool free = input.Life == Condition.Awake && speed < .05f && input.LoadKg == 0 && !input.Handles.Active;
            bool sits = free && Sits(input.Stint), acts = free && input.Stint != Stint.None;
            if (input.Stint == Stint.Mend) { lie = input.Lie; spread = XYZ(input.Position, input.Bottom); }
            // Change tools only once the last one is out of the hands.
            if (cut) { seated = sits ? 1 : 0; busy = acts ? 1 : 0; doing = acts ? input.Stint : Stint.None; return; }
            if (busy == 0) doing = acts ? input.Stint : Stint.None;
            seated = Clamp(seated + dt * (sits ? 1.7f : -1.9f), 0, 1);
            busy = Clamp(busy + dt * (acts && doing == input.Stint ? 2 : -2.6f), 0, 1);
        }

        // One turn of whatever it is. Slow for a line in the water, quick for a broom.
        float Turnover(float seconds) => (float)(elapsed / (seconds * (.9f + .2f * Unit(shape.Identity, 0x8b))) + Unit(shape.Identity, 0x8c));
        float Swept => MathF.Sin(2 * MathF.PI * Turnover(1.9f));

        // The mug goes up now and then, and comes down again after a good swallow.
        float Sip
        {
            get
            {
                float t = Turnover(11) % 1;
                return Ease(t / .09f) * (1 - Ease((t - .17f) / .10f));
            }
        }

        void Lounge(in FootPose foot, int side, in BodyPose pose, Vector3 across, Vector3 forward, ref Vector3 hand)
        {
            if (seated == 0) return;
            // A palm on each thigh, or both forearms leant on them.
            bool leant = habit is 0 or 3;
            var lap = Vector3.Lerp(foot.Hip, foot.Knee, leant ? .92f : .60f) + Vector3.UnitY * (.052f * shape.Height) +
                      forward * (leant ? .05f * shape.Height : 0) - across * (leant ? .03f * shape.Height : 0);
            hand = Vector3.Lerp(hand, lap, Ease(seated));
        }

        void Handle(int side, in BodyPose pose, Vector3 across, Vector3 forward, ref Vector3 hand)
        {
            if (busy == 0) return;
            float h = shape.Height, much = Ease(busy);
            var up = Vector3.UnitY;
            var right = across * side;
            Vector3 to;
            switch (doing)
            {
                case Stint.Mend:
                {
                    // One hand holds the mesh open, the other draws the twine through and away.
                    float t = 2 * MathF.PI * Turnover(2.6f), pull = side == leadingHand ? MathF.Max(0, MathF.Sin(t)) : 0;
                    to = pose.Chest + (across * (.055f + .10f * pull) + forward * (.200f - .015f * MathF.Cos(t)) - up * (.205f - .085f * pull)) * h;
                    // Down a steep beach the net hangs lower, and the hands go with
                    // it, but not with hips that slid off the stool after the feet.
                    var reach = to - spread;
                    to += up * (lie.X * Vector3.Dot(reach, right) + lie.Z * Vector3.Dot(reach, forward) +
                                MathF.Max(0, spread.Y + Perched * h - pose.Pelvis.Y));
                    break;
                }
                case Stint.Sweep:
                {
                    var tool = pose.Tool;
                    to = tool.At + tool.Axis * ((side < 0 ? .70f : .46f) * h);
                    break;
                }
                case Stint.Drink when side > 0:
                    to = Vector3.Lerp(pose.RightFoot.Knee * .35f + pose.RightFoot.Hip * .65f + up * (.075f * h),
                                      pose.Head + forward * (.088f * h) - up * (.012f * h) + right * (.022f * h), Sip);
                    break;
                case Stint.Angle:
                    to = side > 0 ? pose.Tool.At : pose.Tool.At + pose.Tool.Axis * (.15f * h);
                    break;
                default:
                    return;
            }
            hand = Vector3.Lerp(hand, to, much);
        }

        // Set where the tool goes before the hands go to it.
        BodyTool Tool(in BodyInput input, Vector3 chest)
        {
            if (busy == 0 || doing is Stint.None or Stint.Sit or Stint.Drink or Stint.Mend) return default;
            float h = shape.Height;
            Point ahead = Point.Forward(hipYaw);
            Vector3 forward = XYZ(ahead), right = XYZ(ahead.Right), up = Vector3.UnitY;
            if (doing == Stint.Sweep)
            {
                float s = Swept, lift = MathF.Max(0, MathF.Cos(2 * MathF.PI * Turnover(1.9f)));
                var foot = XYZ(input.Position, input.Bottom + .012f * lift * h) + (forward * (.33f + .03f * lift) + right * (.05f + .15f * s)) * h;
                var top = XYZ(input.Position, input.Bottom) + (forward * .125f - right * (.02f + .03f * s) + up * .74f) * h;
                return new BodyTool { At = foot, Axis = Vector3.Normalize(top - foot), Hold = busy };
            }
            float bob = MathF.Sin(2 * MathF.PI * Turnover(6.5f)), twitch = MathF.Max(0, MathF.Sin(2 * MathF.PI * Turnover(17)) - .93f) * 3.2f;
            float rise = .46f + .025f * bob + twitch;
            return new BodyTool
            {
                At = chest + (right * .035f + forward * .165f - up * .215f) * h,
                Axis = Vector3.Normalize(forward * MathF.Cos(rise) + up * MathF.Sin(rise) - right * .05f), Hold = busy
            };
        }

        void Mug(ref BodyPose pose, Vector3 forward)
        {
            if (busy == 0 || doing != Stint.Drink) return;
            pose.Tool = new BodyTool { At = pose.RightArm.Hand, Axis = Vector3.Normalize(Vector3.UnitY - forward * (.75f * Sip * busy)), Hold = busy };
        }
    }
}
