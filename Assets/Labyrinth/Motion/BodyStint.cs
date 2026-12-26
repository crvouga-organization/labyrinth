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
        Point setBack, benchShift;
        float benchHeight;
        Vector3? leftOar, rightOar;

        // Sit facing the other thwart, boots still on the sole. The
        // middle of the after thwart belongs to the boat keeper. The
        // middle of the fore one is open for the landing plank.
        public void Bench(ref BodyInput input, in BoatPose boat, in Ride ride, bool available)
        {
            if (!boat.Davits) { Bench(ref input,boat.Center,available); return; }
            if (!available || !FreeToSit(input)) return;
            Point q = boat.Local(input.Position), facing = Point.Forward(input.Yaw);
            if (MathF.Abs(input.Bottom-boat.Sole-ride.Lift(q)) > .22f) return;
            int side = q.X < 0 ? -1 : 1;
            bool aft = q.Z < 0;
            float gap = aft ? q.Z-Tender.Stern : Tender.Toe-q.Z;
            if (gap < .26f || gap > .48f || MathF.Abs(q.X) < .327f || MathF.Abs(q.X) > .635f ||
                facing.Dot(boat.Forward)*(aft ? 1 : -1) < .91f) return;
            input.Thwart = boat.World(aft ? new Point(side*.596f,Tender.Stern-.163f) :
                new Point(side*.703f,Tender.Toe+.161f));
            input.Stint = Stint.Sit;
        }

        // Step between the seat and the short end of the mess table,
        // turn inwards and stop. The next step or occupied hand frees it.
        public static void AtMess(ref BodyInput input, Harbor harbor, bool available)
        {
            if (!available || !FreeToSit(input) || MathF.Abs(input.Bottom-ShipLayout.Floor) > .12f) return;
            Point p = input.Position-harbor.Ship;
            int side = p.X < 0 ? -1 : 1;
            Point place = ShipLayout.MessPlace(side);
            if (MathF.Abs(p.X-place.X) > .116f || MathF.Abs(p.Z-place.Z) > .211f ||
                Point.Forward(input.Yaw).X*side > -.927f) return;
            var bench = ShipLayout.SeaChest(side);
            input.Thwart = harbor.Ship+new Point(bench.Center.X-side*.067f,p.Z);
            input.BenchHeight = bench.Top-bench.Bottom;
            input.Stint = Stint.Sit;
        }

        static bool FreeToSit(in BodyInput input) =>
            input.Life == Condition.Awake && input.Velocity.Squared < .0025f &&
            input.Spear.Drive == 0 && input.Spear.Wound == 0 && !input.Lantern && !input.Handles.Active &&
            input.Blow.Squared == 0 && input.LoadKg == 0 && input.Dodge == 0 && input.Kneel == 0;

        // Rest on a side bench by backing right up to it and turning
        // inward. The next step or use of the hands ends this balance
        // response. The launch still owns the moving support.
        public void Bench(ref BodyInput input, Point boat, bool available)
        {
            Point q = input.Position - boat;
            int side = q.X < 0 ? -1 : 1;
            Point near = LaunchLayout.Bench(side);
            float gap = LaunchLayout.BenchX - LaunchLayout.BenchHalf.X - MathF.Abs(q.X);
            bool sits = available && FreeToSit(input) &&
                MathF.Abs(input.Bottom - Harbor.Deck) < .24f && gap >= .265f && gap <= .465f &&
                MathF.Abs(q.Z - near.Z) < LaunchLayout.BenchHalf.Z - .33f &&
                (side > 0 || MathF.Abs(q.Z - LaunchLayout.Wheel.Z) > .75f) &&
                Point.Forward(input.Yaw).X * side < -.92f;
            if (sits)
            {
                input.Stint = Stint.Sit;
                float hips = near.X - side * .102f;
                setBack = new Point(hips - q.X, 0) + Point.Forward(input.Yaw) * (.085f * shape.Height);
            }
            if (!sits && (!ready || seated == 0)) return;
            input.Position += setBack * (ready ? Ease(seated) : 1);
        }

        static bool Sits(Stint s) => s is Stint.Mend or Stint.Sit or Stint.Drink;

        void Engage(in BodyInput input, float speed, float dt, bool cut)
        {
            bool free = input.Life == Condition.Awake && speed < .05f && input.LoadKg == 0 && !input.Handles.Active;
            bool sits = free && Sits(input.Stint), acts = free && input.Stint != Stint.None;
            // Keep the timber under the hips through the entire rise.
            leftOar = input.PullLeft; rightOar = input.PullRight;
            if (sits && input.Thwart.HasValue)
            {
                benchShift = input.Thwart.Value-input.Position+Point.Forward(input.Yaw)*(.085f*shape.Height);
                benchHeight = input.BenchHeight > 0 ? input.BenchHeight : Tender.Seat;
            }
            else if (sits && input.Dining.Height > 0)
            {
                benchShift = input.Dining.Seat - input.Position + input.Dining.Facing * (.085f * shape.Height);
                benchHeight = input.Dining.Height;
            }
            else if (cut || seated == 0)
            {
                benchShift = default;
                benchHeight = 0;
            }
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
            lap = (side < 0 ? leftOar : rightOar) ?? lap;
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
                    break;
                }
                case Stint.Sweep:
                {
                    var tool = pose.Tool;
                    to = tool.At + tool.Axis * ((side < 0 ? .70f : .46f) * h);
                    break;
                }
                case Stint.Drink when side > 0:
                    float lift = Sip;
                    var lap = Vector3.Lerp(pose.RightFoot.Hip, pose.RightFoot.Knee, .64f) + up * (.078f * h);
                    var lips = pose.Head + (forward * .088f - up * .012f + right * .022f) * h;
                    to = Vector3.Lerp(lap, lips, lift) + (forward * .108f + right * .039f) * (4 * lift * (1 - lift) * h);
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
