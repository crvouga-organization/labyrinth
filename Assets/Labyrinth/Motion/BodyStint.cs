using System;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;

namespace Labyrinth.Motion
{
    // How somebody passes the time at a place. Follows from the pose of the authority.
    public enum Stint : byte { None, Mend, Sweep, Sit, Drink, Angle }

    public struct BodyTool
    {
        public Vector3 At, Axis; // where it is held or stands, and which way is up along it
        public int Hand;        // one-sided grip, or zero for a shared tool
        public Vector3 Handle;
        internal float Lift, Reach;
        public float Cloth;
        internal float Brace, Press;
        public float Hold;       // 0 not there, 1 firmly in hand
    }

    internal readonly struct BenchReach
    {
        public readonly Vector3 Contact, Rest;
        public readonly int Side;
        public readonly bool Working;
        public readonly float Amount, Lift;

        public BenchReach(Vector3 contact, int side, float amount, Vector3 rest, bool working, float lift)
        {
            Contact = contact; Side = side; Amount = amount; Rest = rest; Working = working; Lift = lift;
        }

        public Vector3 Palm(float stature) => Contact + Vector3.UnitY * (Lift * stature);
    }

    // Sitting, and the tools of an ordinary day. Lengths are shares of height,
    // so a child gets a lower stool and a shorter broom.
    public sealed partial class BodyMotion
    {
        // A fish basket comes to rest on the plank. While it has a
        // bearing independent of the fingers one hand can sort the catch.
        Point board;
        float setDown, sorting;
        bool catchSeen;

        void SetBasket(in BodyInput input, bool laden, float dt, bool cut)
        {
            bool active = laden && input.FishBoard.HasValue;
            if (active) board = input.FishBoard.Value;
            // A visitor can also see a fisher carrying flour. Require a
            // confirmed load after the haul, or an opened basket at the
            // slab. Two sparse samples can straddle the pickup itself.
            bool landed = input.FromNet || !cut && line > 0 && overboard.Hauling == 1 &&
                          input.Position.Distance(overboard.Near) < 1.4f;
            catchSeen = active || laden && (landed || catchSeen && !cut);
            if (laden && landed) basket = 1;
            float amount = active ? WickerBasket.SetDown(input.Sorting) : 0;
            // Reload directly onto the bearing. During an interruption the
            // arms have to travel back, including a return to the same job.
            float FollowContact(float before, float after, float rate) => !laden || cut
                ? after : before + Clamp(after - before, -rate * dt, rate * dt);
            setDown = FollowContact(setDown, amount, 3.5f);
            float sort = active && setDown >= .999f ? Ease((input.Sorting - .44f) / .105f) *
                         Ease((.72f - input.Sorting) / .105f) : 0;
            sorting = FollowContact(sorting, sort, 7.5f);
        }

        void LeanToBoard(Point at, ref Point center, ref float yaw)
        {
            var face = (board - at).Unit;
            float lead = Clamp(board.Distance(at) - .446f * shape.Height, .09f, .167f);
            center += (at + face * lead - center) * setDown;
            yaw += Delta(face.Yaw - yaw) * setDown;
        }

        void BearOnBoard(Point at, ref Point bend, ref float extension, ref float yaw)
        {
            var face = (board - at).Unit;
            float reach = Clamp(board.Distance(at) / shape.Height - .400f, .157f, .218f);
            bend += (face * reach - bend) * setDown;
            extension += (.278f - MathF.Sqrt(.278f * .278f - reach * reach) - extension) * setDown;
            yaw += Delta(face.Yaw - yaw) * setDown;
        }

        Vector3 RestBasket(in BodyPose pose)
        {
            var hand = pose.Chest + (XYZ(Point.Forward(pose.ChestYaw)) * .211f - Vector3.UnitY * .169f) * shape.Height;
            var rim = XYZ(board, WickerBasket.RimY(shape.Height));
            return Vector3.Lerp(hand, rim, setDown) + Vector3.UnitY * WickerBasket.Lift(setDown);
        }

        internal const float Stool = .245f; // from the ground to the top of a seat
        const float Perched = .300f;        // hips of somebody on one
        float seated, busy;
        Stint doing;
        Point setBack, benchShift;
        float benchHeight;
        Boatman.Hold? leftOar, rightOar;
        BenchReach touch;

        public static void AtWorkbench(ref BodyInput input, in HouseBench bench, bool working, float cycle)
        {
            if (!FreeToSit(input) || Point.Forward(input.Yaw).Dot(bench.Facing) < .995f) return;
            input.Thwart = bench.Seat;
            input.BenchHeight = bench.Height;
            input.Stint = Stint.Sit;
            if (bench.Piece.Radius <= 0) return;
            float t = cycle % 1;
            float pressure = HouseBench.Reach(t);
            Point at = bench.Surface(Ease((t - .30f) / .40f), out float y);
            int side = bench.Outward.Dot(bench.Facing.Right) < 0 ? 1 : -1;
            // The wrist rides above the curled fingertips. For a steep
            // handle the hand can rest beside it instead of over it.
            float slope = MathF.Abs(bench.Piece.Start - bench.Piece.End) / bench.Piece.A.Distance(bench.Piece.B);
            float lift = .024f - .006f * Ease(slope * 2);
            // Fingers curl over the lip. Leave the heel of the hand
            // and the hanging sleeve on the outer side of the rail.
            Point wrist = bench.Edge + bench.Outward * .042f;
            input.Touch = new BenchReach(XYZ(at, y), side, working ? pressure : 0,
                                         XYZ(wrist, bench.Board), working, lift);
        }

        // Reach from the shoulder on the table side. The seat carries the
        // hips. Bend the trunk for a shorter reach while the pelvis
        // stays over the stool.
        void ReachBoard(ref Point bend, ref float extension, Point center, float yaw)
        {
            float amount = touch.Amount * Ease((seated - .8f) * 5);
            Point near = center + Point.Forward(yaw).Right * (.5f * shape.Shoulders * touch.Side);
            Point reach = new Point(touch.Contact.X, touch.Contact.Z) - near;
            float lean = Clamp((reach.Length - shape.Arm - shape.Forearm + .12f) / shape.Height, .042f, .15f);
            bend += (reach.Unit * lean - bend) * amount;
            extension += amount * (.278f - MathF.Sqrt(.278f * .278f - lean * lean));
        }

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
            // A sailor may hold the same compass bearing through the
            // 25-degree bend. Allow a 45-degree glance either way
            // before turning far enough to stand up.
            if (gap < .26f || gap > .48f || MathF.Abs(q.X) < .327f || MathF.Abs(q.X) > .635f ||
                facing.Dot(boat.Forward)*(aft ? 1 : -1) < .7071f) return;
            // The hips stay square on the plank while the head follows
            // the sailor's gaze. Turning the whole body can foul the
            // returning oar with the waist of a coat of mail.
            if (input.Gaze.Squared < .0001f) input.Gaze = facing;
            input.Yaw = boat.Yaw + (aft ? 0 : MathF.PI);
            input.Thwart = boat.World(aft ? new Point(side*.493f,Tender.Stern-.064f) :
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
            // At the end of the visit the working hand leaves the edge
            // as the resident rises. An already loaded hand takes priority.
            bool releasing = touch.Amount > 0 && touch.Side == input.Touch.Side && !input.Touch.Working;
            bool rising = input.Touch.Side == 0 && seated > 0 && !sits && !input.Handles.Active &&
                          input.LoadKg == 0 && input.Life == Condition.Awake;
            if (!cut && touch.Side != 0 && (releasing || rising))
                touch = new BenchReach(touch.Contact, touch.Side, MathF.Max(0, touch.Amount - dt * 4),
                                       touch.Rest, false, touch.Lift);
            else touch = input.Touch;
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
            bool leant = !leftOar.HasValue && (habit is 0 or 3);
            var lap = Vector3.Lerp(foot.Hip, foot.Knee, leant ? .92f : .60f) + Vector3.UnitY * (.052f * shape.Height) +
                      forward * (leant ? .05f * shape.Height : 0) - across * (leant ? .03f * shape.Height : 0);
            if ((side < 0 ? leftOar : rightOar) is Boatman.Hold oar) lap = oar.From(lap);
            if (touch.Side == side)
            {
                // Rest at the rail opposite the safe grip. Reaching from a
                // knee instead would swing the sleeve through the tabletop.
                float u = touch.Amount * Ease((seated - .8f) * 5);
                // Raise the hand a little when turning to answer.
                float lift = .042f + .019f * MathF.Max(0, cheer);
                var rest = touch.Rest + Vector3.UnitY * (lift * shape.Height);
                lap = Vector3.Lerp(rest, touch.Palm(shape.Height), u) + Vector3.UnitY * (.34f * u * (1 - u));
            }
            else if (touch.Side != 0) lap.Y += shape.Height * .015f;
            hand = Vector3.Lerp(hand, lap, Ease(seated));
            if (touch.Side == side)
            {
                // Clear the lip as the hips move past the end of the stool.
                hand += (Vector3.UnitY * 1.15f + across * .54f + forward * .46f) * (seated * (1 - seated));
            }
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
