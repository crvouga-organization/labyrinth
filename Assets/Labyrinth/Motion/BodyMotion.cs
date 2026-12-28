using System;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;

namespace Labyrinth.Motion
{
    // Per-actor, cosmetic state only. Keep a copy of this solver for an exact
    // presentation replay. No controller displacement is fed back to the room.
    public sealed partial class BodyMotion
    {
        internal static readonly Vector3 HeadRest = new Vector3(0, 0.069f, 0.019f);
        readonly BodyShape shape;
        readonly float breathRate, stance, swingRange, inclination, glanceRate, blinkPeriod;
        readonly int leadingHand, habit;
        bool ready, favorRight;
        float? cycle;
        Stepper left, right;
        Point lastPosition, railForward, reachLean;
        float reachDrop, railTime, railTurn, guardTime, greeting;
        Vector3 railChest, railSpine;
        Vector3 leftReach, rightReach;
        Vector3 leftWork, rightWork;
        float workTime, work, stoop;
        bool drawing;
        float hipYaw, shoulderYaw, headYaw, eyeYaw, headPitch, eyePitch, exertion, grip, basket, balance;
        float walking, speaking, listening, ease, restShift, breathing;
        double elapsed;

        public float Height => shape.Height;

        public BodyMotion(BodyShape shape)
        {
            if (!(shape.Height > 0)) throw new ArgumentException("Missing proportions");
            this.shape = shape;
            lips = new Vector3(0, -.029f, .062f) * shape.Height;
            girth = .1f * shape.Height;
            breathRate = 1.22f + 0.51f * Unit(shape.Identity, 0x45);
            leadingHand = HandWork.LeadingSide(shape.Identity);
            habit = (int)(Stream(shape.Identity, 0x82) % 4);
            stance = 2 * Unit(shape.Identity, 0x83) - 1;
            swingRange = 0.49f + 0.22f * Unit(shape.Identity, 0x84);
            inclination = 0.044f * (Unit(shape.Identity, 0x85) - 0.34f);
            glanceRate = 0.79f + 0.52f * Unit(shape.Identity, 0x86);
            blinkPeriod = 3.1f + 2.5f * Unit(shape.Identity, 0x48);
            Reset();
        }

        public void Reset()
        {
            ready = false;
            cycle = null;
            favorRight = Unit(shape.Identity, 0x46) < 0.5f;
            elapsed = Unit(shape.Identity, 0x47) * 17;
            compression = balance = walking = speaking = listening = 0;
            leftReach = rightReach = default;
            railForward = reachLean = default;
            reachDrop = railTime = 0;
            workTime = work = stoop = 0;
            serving = answering = asking = wipe = press = 0;
            settling = 0;
            spearLift = elbowTurn = 0;
            down = 0;
            lantern = 0;
            hung = false;
            stood = false;
            seated = busy = 0;
            setBack = default;
        }

        public BodyMotion Copy() => (BodyMotion)MemberwiseClone();
        internal static Vector3 XYZ(Point p, float y = 0) => new Vector3(p.X, y, p.Z);
        // Most joints turn by less than half a turn. Keep that displacement
        // exactly, including tiny corrections as the gaze comes to rest.
        // At either rounded value of pi keep the original choice of side.
        internal static float Delta(float angle) =>
            MathF.Abs(angle) < MathF.PI ? angle : MathF.Atan2(MathF.Sin(angle), MathF.Cos(angle));
        static float Follow(float rate, float dt) => 1 - MathF.Exp(-rate * dt);
        static float Turn(float current, float target, float rate, float dt) =>
            Delta(current + Delta(target - current) * Follow(rate, dt));

        bool Attend(in BodyInput input, float dt, bool cut)
        {
            var task = input.Work;
            bool active = task.Active && !task.AtBar && shape.Crew.Height == 0 && input.Life == Condition.Awake &&
                          input.LoadKg == 0 && input.Velocity.Squared == 0 && !input.Handles.Active;
            if (!active && workTime == 0) return false;
            // A glance from spoor up to a ridge can change the desired
            // gesture in one tick. The wrist still has to travel there.
            if (active)
            {
                Vector3 FollowHand(Vector3 previous, bool leading)
                {
                    Vector3 target = task.Palm(leading, shape.Height);
                    if (cut || workTime == 0) return target;
                    float step = MathF.Min(1, 1.75f * dt / MathF.Max(0.0001f, Vector3.Distance(previous, target)));
                    return Vector3.Lerp(previous, target, step);
                }
                drawing = task.Drawing;
                leftWork = FollowHand(leftWork, leadingHand < 0);
                rightWork = FollowHand(rightWork, leadingHand > 0);
                stoop = cut ? task.Bend : stoop + (task.Bend - stoop) * Follow(10, dt);
            }
            workTime = cut ? (active ? 1 : 0) : Clamp(workTime + dt * (active ? 2.5f : -3.0f), 0, 1);
            work = Ease(workTime);
            if (workTime == 0) stoop = 0;
            return active;
        }

        struct Stepper
        {
            Point anchor;
            float heading, duration, clock;
            ulong id;
            public Point At;
            public float Yaw, Floor, Rise, Roll;
            public bool Swing, Landed;

            public void Set(Point at, float yaw, in FootSupport support)
            {
                At = at; Yaw = yaw; id = support.Id;
                anchor = support.Local(at); heading = yaw - support.Yaw;
                Swing = false; Rise = Roll = 0;
            }

            public void Lift(float time)
            {
                Swing = true; clock = 0; duration = time;
            }

            public void FollowSupport(in FootSupport support)
            {
                Landed = false;
                if (id != support.Id)
                {
                    // A different platform must never transform the old platform's anchor.
                    id = support.Id; anchor = support.Local(At); heading = Yaw - support.Yaw;
                }
                At = support.World(anchor);
                Yaw = Delta(heading + support.Yaw);
            }

            public void SwingTo(Point goal, float yaw, float lift, float t)
            {
                At += (goal - At) * Ease(t);
                Yaw += Delta(yaw - Yaw) * Ease(t);
                Rise = lift * MathF.Sin(t * MathF.PI);
            }

            public void Advance(in FootSupport support, Point goal, Point velocity, float yaw, float lift,
                                float dt, float reachTime)
            {
                FollowSupport(support);
                if (!Swing) return;
                // Accelerating during a pivot can use up the other leg's reach
                // long before the planned turn has finished. Bring the landing
                // forward while that leg can still carry the pelvis.
                if (dt > 0) duration = MathF.Min(duration, clock + MathF.Max(dt, reachTime));
                clock += dt;
                float t = Clamp(clock / duration, 0, 1);
                goal += velocity * MathF.Max(0, duration - clock);
                SwingTo(goal, yaw, lift, t);
                if (t >= 1)
                {
                    Set(At, Yaw, support);
                    Landed = true;
                }
            }
        }

        // Choose the transfer from foot lag, remaining stance reach and the
        // measured direction. A stationary turn and a stop also take real steps.
        // Returns how far ahead of the hips a foot lands.
        float Transfer(in BodyInput input, float dt, float load, Point across, float speed, float slope)
        {
            float scale = shape.Height / 1.72f;
            float width = shape.Hips * (0.5f + 0.095f * load);
            Point stagger = Point.Forward(hipYaw) * (0.043f * shape.Height * stance * (1 - walking));
            Point l = input.Position - across * width - stagger, r = input.Position + across * width + stagger;
            if (kneeling > 0)
            {
                // One foot forward, one knee down.
                Point ahead = Point.Forward(hipYaw) * (shape.Height * Ease(kneeling));
                l += ahead * .17f; r -= ahead * .20f;
            }
            if (seated > 0)
            {
                Point ahead = Point.Forward(hipYaw) * (shape.Height * Ease(seated));
                Point shift = benchShift * Ease(seated);
                l += shift;
                r += shift;
                l += ahead * (stance > 0 ? .17f : .22f) - ahead.Right * .03f; r += ahead * (stance > 0 ? .23f : .16f) + ahead.Right * .03f;
            }
            if (!ready)
            {
                left.Set(l, hipYaw, input.Left);
                right.Set(r, hipYaw, input.Right);
            }
            Point travel = speed > 0.055f ? input.Velocity.Unit : default;
            float length = Walking.StepLength(shape.Height, speed, load, input.Rain, slope, input.Fatigue);
            float stride = speed > 0.055f ? length * 0.51f : 0;
            float height = scale * (0.046f + 0.034f * MathF.Min(2, speed)) +
                           MathF.Min(0.11f, MathF.Abs(slope) * stride * 0.6f);
            float reach = shape.Height * (0.255f - 0.11f * MathF.Max(0, slope));
            float lead = MathF.Min(length * 0.5f, reach);
            if (input.WalkCycle is float phase)
            {
                // A repeated snapshot has no velocity estimate. Keep the
                // displayed swing until the next sample. A real stop clears
                // WalkCycle and takes the normal settling path below.
                if (cycle == phase && speed == 0)
                {
                    left.Landed = right.Landed = false;
                    return lead;
                }
                // Land the left boot at zero and the right at half a cycle.
                // Support space holds one boot while the other reaches for a
                // point half a step beyond the hips at the next contact.
                bool moveRight = phase < 0.5f;
                float t = phase * 2 - (moveRight ? 0 : 1);
                ref Stepper planted = ref (moveRight ? ref left : ref right);
                ref Stepper moving = ref (moveRight ? ref right : ref left);
                var support = moveRight ? input.Left : input.Right;
                planted.FollowSupport(support);
                moving.FollowSupport(moveRight ? input.Right : input.Left);
                bool change = cycle is float last && (last < 0.5f) != moveRight;
                if (change || (!cycle.HasValue && planted.Swing))
                {
                    Point home = moveRight ? l : r;
                    planted.Set(home + travel * (lead - length * t), hipYaw, support);
                    planted.Landed = change;
                }
                if (!moving.Swing) moving.Lift(0.18f);
                moving.SwingTo((moveRight ? r : l) + travel * (lead + length * (1 - t)),
                               hipYaw, height, t);
                cycle = phase;
                balance += ((moveRight ? -1 : 1) - balance) * Follow(14, dt);
                return lead;
            }
            if (cycle.HasValue)
            {
                // A stop interrupts the current swing. Start the settling
                // step from the displayed boot, without replaying a strike.
                if (left.Swing) { left.Set(left.At, left.Yaw, input.Left); left.Lift(0.16f); }
                if (right.Swing) { right.Set(right.At, right.Yaw, input.Right); right.Lift(0.16f); }
                cycle = null;
            }
            float leftTime = (reach - (l - left.At).Dot(travel)) / MathF.Max(0.05f, speed);
            float rightTime = (reach - (r - right.At).Dot(travel)) / MathF.Max(0.05f, speed);
            left.Advance(input.Left, l + travel * stride, input.Velocity, hipYaw, height, dt, rightTime);
            right.Advance(input.Right, r + travel * stride, input.Velocity, hipYaw, height, dt, leftTime);

            if (!left.Swing && !right.Swing && ready && dt > 0)
            {
                float Need(Stepper foot, Point home)
                {
                    Point error = home - foot.At;
                    float turn = MathF.Abs(Delta(hipYaw - foot.Yaw)) / 0.56f;
                    float lag = stride > 0 ? error.Dot(travel) / stride : error.Length / (0.095f * scale);
                    float lateral = MathF.Abs(error.Dot(travel.Right)) / (0.17f * scale);
                    return MathF.Max(turn, MathF.Max(lag, lateral));
                }
                float a = Need(left, l), b = Need(right, r);
                // Both feet under the hips at launch. Start the first transfer
                // before the supporting leg reaches its trailing limit.
                bool launching = stride > 0 && MathF.Abs((right.At - left.At).Dot(travel) -
                                                        (r - l).Dot(travel)) < 0.05f * scale;
                if (MathF.Max(a, b) >= 1 || launching)
                {
                    bool moveRight = MathF.Abs(a - b) < 0.03f ? favorRight : b > a;
                    float time = stride == 0 ? 0.22f :
                        Clamp((launching ? 0.47f : 0.82f) * length / speed, 0.077f, 0.39f);
                    if (moveRight && !right.Landed) right.Lift(time);
                    else if (!moveRight && !left.Landed) left.Lift(time);
                    favorRight = !moveRight;
                }
            }
            float target = left.Swing ? 1 : right.Swing ? -1 : 0;
            balance += (target - balance) * Follow(14, dt);
            return lead;
        }

        public BodyPose Step(in BodyInput input, float dt)
        {
            if (!Finite(dt) || dt < 0 || !input.Position.Finite || !input.Velocity.Finite ||
                !input.Gaze.Finite || !input.Wind.Finite || !Finite(input.Bottom) || !Finite(input.Yaw) ||
                !Finite(input.Pitch) || !Finite(input.LoadKg) || !Finite(input.Rain) ||
                !Finite(input.Fatigue) || !Finite(input.Speaking) || !Finite(input.Acknowledging) || !Finite(input.Cheer) || !Finite(input.Alarm) ||
                input.WalkCycle is float phase && !(phase >= 0 && phase < 1))
                throw new ArgumentException("Invalid body observation");
            if (dt > 0.25f || (ready && lastPosition.Distance(input.Position) > shape.Height))
                Reset(); // Do not replay steps across a cut or a restored checkpoint.
            dt = MathF.Min(dt, 0.25f);
            elapsed += dt;
            lastPosition = input.Position;
            float targetYaw = input.Gaze.Squared > 0.0001f ? input.Gaze.Yaw : input.Yaw;
            float sweep = input.Dining.Height > 0 ? 1.57f : 1.25f;
            float attention = Clamp(Delta(targetYaw - input.Yaw), -sweep, sweep);
            float load = Clamp(input.LoadKg / Harbor.CargoKg, 0, 1.3f);
            float holding = input.Handles.Active ? 1 : 0;
            bool laden = shape.Crew.Height == 0 && !input.Handles.Active && !input.Handles.OnRail && input.LoadKg > 0;
            bool cut = !ready;
            SetBasket(input, laden, dt, cut);
            Fishing(input, dt, cut);
            bool attending = Attend(input, dt, cut);
            Bar(input, dt, cut);
            float h = shape.Height, speed = input.Velocity.Length;
            float moving = Ease(speed / 0.93f);
            if (!ready)
            {
                hipYaw = shoulderYaw = headYaw = eyeYaw = Delta(input.Yaw);
                exertion = load; grip = holding; basket = laden ? 1 : 0;
                walking = moving;
                headPitch = eyePitch = 0;
                Settled(input);
            }
            walking += (moving - walking) * Follow(moving > walking ? 14 : 6, dt);
            speaking += (Clamp(input.Speaking, 0, 1) - speaking) * Follow(11, dt);
            listening += (Clamp(input.Acknowledging, 0, 1) - listening) * Follow(19, dt);
            breathing = MathF.Sin((float)(elapsed * breathRate));
            hurt += (Clamp(input.Hurt, 0, 1) - hurt) * Follow(3, dt);
            if (input.Kneel > 0) kneelAt = input.Kneel;
            kneeling = Clamp(kneeling + dt * (input.Kneel > 0 && speed < .05f ? 2.4f : -3), 0, 1);
            float knelt = Ease(kneeling);
            Engage(input, speed, dt, cut);
            var feeling = Feel(input, speed, dt, cut);
            float sat = Ease(seated), swept = doing == Stint.Sweep ? Ease(busy) : 0;
            ease = (1 - walking) * (1 - grip) * (1 - Clamp(exertion, 0, 1)) * (1 - sat);
            // Slow lateral weight transfer around a preferred foot. The feet
            // stay put. Knees soften and shoulders counterbalance the pelvis.
            float shift = MathF.Sin((float)(elapsed * (0.46f + 0.17f * stance)));
            restShift = ease * (0.44f * stance + 0.54f * shift);
            var glance = Fixation(input.Gaze.Squared > 0.0001f, out var correction);
            eyeYaw = Turn(eyeYaw, input.Yaw + attention + glance.X + correction.X, 34, dt);
            headYaw = Turn(headYaw, input.Yaw + 0.83f * attention + glance.X * 0.36f, 10, dt);
            shoulderYaw = Turn(shoulderYaw, input.Yaw + 0.28f * attention * (1 - grip), 6, dt);
            hipYaw = Turn(hipYaw, serving > 0 ? FeetAtBoard(input.Yaw) : input.Yaw, 12, dt);
            float pitch = attending ? input.Work.Pitch : Clamp(input.Pitch, -0.94f, 0.94f);
            if (serving > 0)
            {
                float counterAngle = MathF.Atan2(counter.Surface - input.Bottom + ClothGrip - h * .87f, .58f);
                pitch += (counterAngle + (input.Pitch - counterAngle) * Ease(answering) - pitch) * AtBoard;
            }
            if (touch.Side != 0 && input.Thwart is Point workSeat)
            {
                float eyes = HouseBench.Eyes(benchHeight, h, touch.Amount);
                if (touch.Working)
                {
                    var aim = new Point(touch.Contact.X, touch.Contact.Z) - workSeat;
                    pitch = MathF.Atan2(touch.Contact.Y - input.Bottom - eyes, aim.Length);
                }
                else if (input.Cheer > 0) pitch = MathF.Atan2(1.4f - eyes, input.Gaze.Length);
            }
            headPitch += (pitch * 0.72f + glance.Y * 0.32f - 0.039f * speaking - .086f * listening - headPitch) * Follow(9, dt);
            eyePitch += (pitch + glance.Y + correction.Y - eyePitch) * Follow(34, dt);
            exertion += (load - exertion) * Follow(7, dt);
            basket = Clamp(basket + (laden ? 4 : -3) * dt, 0, 1);
            // The room supplies the clock up to contact. On cancellation or
            // release unwind from that position without following the object.
            if (shape.Crew.Height > 0 && (input.Handles.OnRail || railTime > 0 && !input.Handles.Active))
            {
                railTime = input.Handles.OnRail ? input.Handles.Progress :
                    MathF.Max(0, railTime - dt * Hz / Harbor.ReachDuration);
                grip = Ease(railTime);
            }
            else
            {
                railTime = 0;
                grip += (holding - grip) * Follow(18, dt);
            }
            if (input.Handles.Active || input.Handles.OnRail) railForward = input.Handles.RailForward;
            lantern = cut ? input.Lantern ? 1 : 0 : Clamp(lantern + (input.Lantern ? 4 : -4) * dt, 0, 1);

            if (input.Life != Condition.Awake && !(input.Life == Condition.Asleep && input.Bed.Active))
            {
                ready = false;
                cycle = null;
                reachLean = railForward = default;
                reachDrop = railTime = 0;
                down = stood ? MathF.Min(1, down + dt / .85f) : 1;
                var fallen = down < 1 ? Fold(standing, Rest(input), down) : Rest(input);
                Hang(ref fallen, input, dt);
                return fallen;
            }
            Point ahead = Point.Forward(hipYaw), side = ahead.Right;
            float slope = (input.Left.Gradient + input.Right.Gradient).Dot(input.Velocity.Unit) * 0.5f;
            float lead = Transfer(input, dt, exertion, side, speed, slope);
            // After choosing both steps, measure each support once.
            // The pelvis and knee solvers share the same two heights.
            left.Floor = input.Left.SoleHeight(left.At);
            right.Floor = input.Right.SoleHeight(right.At);
            Tread(input.Position, lead, speed);
            ready = true;
            // Weight on the bad leg is quick and heavy.
            float lame = hurt * MathF.Max(0, balance * Bad) * walking;
            Point offset = side * (h * (0.018f * balance + 0.031f * restShift))
                         - ahead * (h * (0.027f * exertion + .035f * knelt + .085f * sat)) + input.Blow * (.03f * h);
            // Sit back on the heels as the knees bend to gather, keeping
            // the working shoulders over the support between the feet.
            if (work > 0) offset -= ahead * (h * stoop * work);
            if (serving > 0)
                offset += (counter.Face.Right * (.02f * wipe * counter.Leading) - offset * .65f) * AtBoard;
            Point center = input.Position + offset + benchShift * sat;
            float rise = (left.Rise + right.Rise) / h;
            // Straighten the supporting knee at rest. Let the waist take up
            // the difference so that the eye and grip heights stay stable.
            float extension = 0.020f * ease;
            float hips = input.Bottom + h * (0.514f + extension + rise * 0.105f - 0.024f * exertion -
                                               0.004f * MathF.Abs(restShift) -
                                               0.018f * Clamp(input.Fatigue, 0, 1) - stoop * work +
                                               0.013f * walking * over * (1 - grip) - 0.018f * lame - 0.03f * input.Blow.Length);
            if (serving > 0) hips -= h * (.032f + .007f * press - .01f * Ease(answering)) * AtBoard;
            hips += (input.Bottom + Knelt * h - hips) * knelt;
            float seat = benchHeight > 0 ? benchHeight : shape.Crew.Height > 0 ? LaunchLayout.SeatHeight : Stool * h;
            float perch = seat + (Perched - Stool) * h;
            hips += (input.Bottom + perch - hips) * sat;
            // The hip goes forward with its leg, and the ribs against it.
            float legSwing = Clamp((right.At - left.At).Dot(ahead) / h, -0.48f, 0.48f);
            float basin = hipYaw - .30f * legSwing * walking * (1 - .6f * grip);
            if (setDown > 0) LeanToBoard(input.Position, ref center, ref basin);
            Point split = Point.Forward(basin).Right * (shape.Hips * 0.5f);
            hips = Bearing(input, center, split, hips, lead, slope, MathF.Max(knelt, sat), dt);
            var pelvis = XYZ(center, hips);
            float torsoYaw = shoulderYaw + legSwing * 0.57f * walking * (1 - 0.72f * grip)
                           - 0.13f * restShift + 0.05f * ease * leadingHand + .16f * swept * Swept;
            float breath = breathing * (0.0025f + .003f * hurt);
            Point bend = ahead * (0.054f * exertion + 0.013f * Clamp(input.Rain, 0, 1))
                       - input.Wind.Unit * (0.021f * Clamp(input.Wind.Length / 12, 0, 1))
                       - side * (0.024f * restShift + 0.006f * balance)
                       + ahead * (inclination * (1 - grip) + 0.017f * speaking +
                                  0.024f * Clamp(input.Fatigue, 0, 1) + stoop * work + .042f * hurt + .10f * knelt +
                                  sat * (doing == Stint.Mend ? .105f : habit is 0 or 3 ? .125f : .035f) + .055f * swept)
                       + side * (.045f * Bad * lame) + input.Blow * .15f;
            float spine = .278f + breath - .017f * exertion;
            Balance(input.Velocity, ahead, slope, dt, cut, ref bend, ref extension, spine - extension);
            if (touch.Amount > 0) ReachBoard(ref bend, ref extension, center, torsoYaw);
            if (line > 0)
            {
                float reach = Ease(line) * overboard.Extended;
                float lean = (.054f + .043f * overboard.Lowered) * reach;
                bend += ahead * lean;
                extension += spine - MathF.Sqrt(spine * spine - lean * lean);
            }
            if (setDown > 0) BearOnBoard(input.Position, ref bend, ref extension, ref torsoYaw);
            if (input.PullLeft.HasValue)
            {
                // Hinge from the hips. Shorten the vertical projection as
                // the boat keeper reaches for the catch or lays back.
                bend = ahead*input.Lean;
                extension += .278f-MathF.Sqrt(.278f*.278f-bend.Squared);
            }
            if (serving > 0) LeanOnBar(ref torsoYaw, ref bend, ref extension);
            if (work > 0) bend -= (bend + offset * (1 / h)) * (0.82f * work);
            var chest = pelvis + XYZ(bend, spine - extension) * h;
            if (railTime > 0) RailPosture(input, dt, ref torsoYaw, ref pelvis, ref chest, ref bend);
            else SupportReach(input.Handles, torsoYaw, dt, ref pelvis, ref chest, ref bend);
            bool armed = input.Spear.Drawn && shape.Crew.Height > 0 && grip == 0 &&
                         !input.Handles.OnRail && !input.Handles.Active && input.LoadKg == 0;
            // Give the wrist a quarter second to raise or lower the guard.
            // A restored pose and a confirmed impact use the observed phase.
            bool draw = armed && guardTime == 0;
            if (cut || armed && input.Spear.Drive > 0) guardTime = armed ? 1 : 0;
            else guardTime = Clamp(guardTime + (armed ? 4 : -4) * dt, 0, 1);
            bool lower = armed && input.Spear.AtSide;
            if (cut || draw || !armed || input.Spear.Drive > 0) greeting = lower ? 1 : 0;
            else greeting = Clamp(greeting + (lower ? 3.5f : -6) * dt, 0, 1);
            if (armed && input.Spear.Swinging)
                torsoYaw += .5f * input.Spear.Wound * (1 - input.Spear.Drive) - .42f * Bell(input.Spear.Drive);
            else if (armed && input.Spear.Drive > 0)
            {
                // At impact the shoulder reaches the same support-relative
                // position used for the room's arm and shaft clearance test.
                Point face = Point.Forward(input.Yaw);
                var at = shape.Crew.StandingShoulder(input.Position, input.Bottom, face, 1, out float y);
                chest = Vector3.Lerp(chest, XYZ(at - face.Right * shape.Crew.HalfShoulders, y), input.Spear.Drive);
                torsoYaw += Delta(input.Yaw - torsoYaw) * input.Spear.Drive;
            }
            var neck = chest + XYZ(bend * 0.19f, 0.065f) * h;
            var head = neck + XYZ(Point.Forward(headYaw) * (HeadRest.Z - headPitch * 0.04f), HeadRest.Y) * h;
            var pose = new BodyPose
            {
                Pelvis = pelvis, HipYaw = basin, List = .045f * balance * walking, Trail = Billow(input, legSwing, dt), Chest = chest, ChestYaw = torsoYaw,
                Neck = neck, Head = head, HeadYaw = headYaw,
                HeadPitch = headPitch - .33f * setDown - ease * (inclination * 2 - 0.012f * breathing) - Ease(busy) * (doing == Stint.Mend ? .42f : doing == Stint.Sweep ? .30f : doing == Stint.Drink ? -.20f * Sip : 0)
                          - 0.078f * exertion - 0.065f * Clamp(input.Fatigue, 0, 1) - .09f * hurt - .30f * knelt
                          + .05f * Beat(0).Y - .5f * input.Blow.Dot(ahead),
                EyeYaw = eyeYaw, EyePitch = eyePitch, Effort = exertion, Grip = grip, RailForward = railForward,
                Blink = Blink(input.Rain), Mouth = Clamp(input.Speaking, 0, 1), Face = feeling, Doing = busy > 0 ? doing : Stint.None, Seated = seated, OnBench = benchHeight > 0
            };
            float support = left.Swing && right.Swing ? 0 : 1 + exertion * 0.25f;
            float rightShare = left.Swing ? 1 : right.Swing ? 0 :
                Clamp(0.5f + balance * 0.48f + restShift * 0.26f, 0.02f, 0.98f);
            pose.LeftFoot = Leg(left, input.Left, pelvis - XYZ(split), ahead, support * (1 - rightShare));
            pose.RightFoot = Leg(right, input.Right, pelvis + XYZ(split), ahead, support * rightShare);
            if (line > 0) pose.Line = new Handline(overboard, Ease(line), h);
            pose.Catch = catchSeen;
            if (setDown > 0) pose.BasketRim = RestBasket(pose);
            pose.Tool = input.Dining.Height > 0 ? Beaker(input, pose) : Tool(input, chest);
            if (lantern > 0) steady += (chest - XYZ(input.Position) - steady) * (cut || !hung ? 1 : Follow(3, dt));
            pose.LeftArm = Arm(-1, pose, input.Handles, legSwing, ref leftReach);
            pose.RightArm = Arm(1, pose, input.Handles, legSwing, ref rightReach);
            if (serving > 0) BarCloth(ref pose);
            Mug(ref pose, XYZ(ahead));
            if (guardTime > 0 && grip < 1) SpearArm(ref pose, input, legSwing, armed, cut || draw, dt);
            else spearLift = elbowTurn = 0;
            if (input.Bed.Active || settling > 0) Settle(ref pose, input, dt, cut);
            if (input.Dodge > 0) Tumble(ref pose, input);
            standing = pose;
            stood = true;
            if (down > 0)
            {
                down = MathF.Max(0, down - dt / .85f);
                pose = Fold(pose, Rest(input), down);
                pose.Life = Condition.Awake;
            }
            Hang(ref pose, input, dt);
            if (input.Ladder.Count > 0) Climb(ref pose, input);
            return pose;
        }

        void SpearArm(ref BodyPose pose, in BodyInput input, float swing, bool armed, bool cut, float dt)
        {
            var up = Vector3.UnitY;
            var across = XYZ(Point.Forward(pose.ChestYaw).Right);
            var free = pose.RightArm;
            float blend = Ease(guardTime) * (1 - grip);
            var shoulder = Vector3.Lerp(free.Shoulder, pose.Chest + across * shape.Crew.HalfShoulders, blend);
            var forward = XYZ(Point.Forward(input.Yaw));
            float pitch = Clamp(input.Pitch, -0.48f, 0.95f);
            float bob = walking * swing;
            float angle = pitch + 0.085f + 0.061f * bob;
            var guard = Vector3.Normalize(forward * MathF.Cos(angle) + up * MathF.Sin(angle) + across * 0.14f);
            float reach = shape.Crew.ArmReach;
            var loose = across * 0.10f + forward * (0.57f - 0.07f * bob)
                        + up * (-0.28f + 0.29f * pitch + 0.045f * bob);
            if (armed && input.Spear.Swinging)
            {
                SwingArm(ref pose, input, shoulder, forward, across, pitch, bob, blend, free, dt, cut);
                return;
            }
            var aim = input.Spear.Aim(shoulder, forward, reach, out float distance);
            float drive = armed ? input.Spear.Drive : 0;
            if (greeting > 0)
            {
                float rest = Ease(greeting);
                loose = Vector3.Lerp(loose, across * .21f - up * .68f + forward * .24f, rest);
                guard = Vector3.Normalize(Vector3.Lerp(guard, up + across * .12f, rest));
            }
            // Chamber a thrust beside the ribs. Withdraw the hand before
            // extending the elbow, keeping the guard's shaft clearance.
            if (armed && input.Spear.Wound > 0)
            {
                loose += input.Spear.Wound * (across * .15f - forward * .34f + up * .08f);
                guard = Vector3.Normalize(Vector3.Lerp(guard, aim, input.Spear.Wound * .56f));
            }
            var hand = Vector3.Lerp(free.Hand, shoulder + loose * reach, blend);
            var pole = Vector3.Lerp(free.Elbow - free.Shoulder, across * 0.47f - up - forward * 0.48f, blend);
            Guard(input, shoulder, forward, armed, cut, dt, blend, drive, ref hand, ref guard);
            if (drive > 0)
                hand = Vector3.Lerp(hand, Vector3.Lerp(free.Hand, shoulder + aim * distance, blend), drive);
            pole -= across * (.39f * spearLift * blend * (1 - drive));
            var elbow = Solve(shoulder, ref hand, pole, shape.Arm, shape.Forearm);
            elbow = Bend(input.Spear.Space, shoulder, elbow, hand, across, blend, drive, cut, dt);
            pose.RightArm = new ArmPose(shoulder, elbow, hand, 0);
            if (armed) pose.SpearAxis = Vector3.Normalize(Vector3.Lerp(guard, aim, drive));
        }

        static float Bell(float t) => MathF.Sin(MathF.PI * Clamp(t, 0, 1));

        // Three stations for a one-handed cut: held ready by the hip, drawn
        // back over the shoulder, and through past the opposite knee. The fist
        // and the head of the weapon travel on arcs between them.
        void SwingArm(ref BodyPose pose, in BodyInput input, Vector3 shoulder, Vector3 forward, Vector3 across, float pitch,
                      float bob, float blend, in ArmPose free, float dt, bool cut)
        {
            var up = Vector3.UnitY;
            var swing = input.Spear;
            float reach = shape.Crew.ArmReach, back = swing.Wound, through = swing.Drive;
            Vector3 Hand(float side, float high, float ahead) => (across * side + up * (high + .3f * pitch) + forward * ahead) * reach;
            Vector3 Curve(Vector3 a, Vector3 b, Vector3 c, float t) => a * ((1 - t) * (1 - t)) + b * (2 * t * (1 - t)) + c * (t * t);
            // Keep a relaxed bend in the elbow. A taller sailor can carry
            // the tool lower against the ribs. Raise the fist with the line
            // of sight, turning the wrist with it rather than hiding the face.
            float level = (1.313f - .77f * shape.Height) / reach;
            float lift = MathF.Sin(pitch), advance = MathF.Cos(pitch);
            var ready = (across * .18f + up * (level + lift * .83f + .032f * bob)
                + forward * (.835f * advance - .034f * bob)) * reach;
            var wound = Hand(.24f, .34f, .1f);
            var past = Hand(-.42f, -.5f, .62f);
            float edge = .575f + pitch * .82f + .021f * bob;
            var pointed = up * MathF.Sin(edge) + forward * MathF.Cos(edge) + across * .26f;
            var cocked = up * .7f - forward * .62f + across * .3f;
            var followed = forward * .62f - up * .52f - across * .6f;
            // Rest to wound to through, and back to rest while it recovers.
            Vector3 hand, axis;
            if (through <= 0)
            {
                hand = Vector3.Lerp(ready, wound, back);
                axis = Curve(pointed, up, cocked, back);
            }
            else if (back > 0)
            {
                hand = Curve(wound, Hand(.1f, .42f, 1.0f), past, through);
                axis = Curve(cocked, up * 1.5f + forward * 1.1f, followed, through);
            }
            else
            {
                hand = Vector3.Lerp(ready, past, through);
                axis = Curve(pointed, forward * 1.2f, followed, through);
            }
            if (greeting > 0)
            {
                float rest = Ease(greeting);
                hand = Vector3.Lerp(hand, (across * .20f - up * .84f + forward * .20f) * reach, rest);
                axis = Vector3.Lerp(axis, across * .55f - up * .65f + forward * .46f, rest);
            }
            hand = Vector3.Lerp(free.Hand, shoulder + hand, blend);
            axis = Vector3.Normalize(axis);
            Guard(input, shoulder, forward, true, cut, dt, blend, through, ref hand, ref axis);
            var pole = Vector3.Lerp(free.Elbow - free.Shoulder, across * (.62f + .4f * back) - up * (1 - .7f * back) - forward * .4f, blend);
            pole -= across * (.39f * spearLift * blend * (1 - through));
            var elbow = Solve(shoulder, ref hand, pole, shape.Arm, shape.Forearm);
            elbow = Bend(swing.Space, shoulder, elbow, hand, across, blend, through, cut, dt);
            pose.RightArm = new ArmPose(shoulder, elbow, hand, 0);
            pose.SpearAxis = axis;
        }

        // Solve the complete contact before blending it. Leaving the last
        // shoulder correction until the grip changes would snap a low lift.
        // Retain only the local offsets for relaxing an interrupted reach.
        void RailPosture(in BodyInput input, float dt, ref float yaw, ref Vector3 pelvis,
                         ref Vector3 chest, ref Point bend)
        {
            var upright = chest;
            var spine = chest - pelvis;
            float facing = yaw;
            if (input.Handles.OnRail)
            {
                SupportReach(input.Handles, yaw, dt, ref pelvis, ref chest, ref bend);
                SeatGrip(input, ref yaw, ref pelvis, ref chest, ref bend);
                railTurn = Delta(yaw - facing);
                railChest = chest - upright;
                railSpine = chest - pelvis - spine;
                if (input.Handles.Active) return;
            }
            else
            {
                reachLean = default;
                reachDrop = 0;
            }
            yaw = facing + railTurn * grip;
            chest = upright + railChest * grip;
            var axis = Vector3.Normalize(spine + railSpine * grip) * spine.Length();
            pelvis = chest - axis;
            bend = new Point(axis.X, axis.Z) * (1 / shape.Height);
        }

        // A low lift or a load lagging a retreating carrier can be beyond an
        // upright reach. Hinge at the hips and soften the knees toward the
        // confirmed handles. Preserve the spine length and foot anchors.
        void SupportReach(in Handholds handles, float yaw, float dt, ref Vector3 pelvis,
                          ref Vector3 chest, ref Point bend)
        {
            if (!handles.Active && !handles.OnRail && reachLean.Squared == 0 && reachDrop == 0) return;
            var spine = chest - pelvis;
            float h = shape.Height;
            Point shift = default;
            float drop = 0;
            if (handles.Active || handles.OnRail)
            {
                Point forward = Point.Forward(yaw);
                var center = chest + XYZ(forward) * (0.047f * h * grip);
                var half = XYZ(forward.Right) * (shape.Shoulders * 0.5f);
                var a = handles.Left - (center - half);
                var b = handles.Right - (center + half);
                float excess = MathF.Max(a.Length(), b.Length()) - (shape.Arm + shape.Forearm - 0.003f);
                if (excess > 0)
                {
                    var mean = (a + b) * 0.5f;
                    var toward = new Point(mean.X, mean.Z).Unit;
                    float limit = h * (0.055f + 0.15f * MathF.Max(0, toward.Dot(forward)));
                    // The hands lead a new lift. Transfer the load gradually
                    // rather than pitching the shoulders at its initial site.
                    shift = toward * (MathF.Min(limit, excess * 1.08f) * grip * grip);
                    drop = Clamp(-mean.Y - h * 0.20f, 0, MathF.Min(excess, h * 0.105f)) * grip;
                }
            }
            // Once the grip is seated the load can pull the shoulders ahead
            // of retreating feet. Ease the recovery so a slackening load
            // does not snap the carrier upright.
            float t = Follow(18, dt);
            if (dt > 0 && shift.Squared > reachLean.Squared) t = MathF.Max(t, grip);
            reachLean += (shift - reachLean) * t;
            reachDrop += (drop - reachDrop) * t;
            if (reachLean.Squared < 1e-10f && reachDrop < 0.00001f)
            {
                reachLean = default; reachDrop = 0;
                return;
            }
            var plane = new Point(spine.X, spine.Z) + reachLean;
            float max = spine.Length() * 0.77f;
            if (plane.Squared > max * max) plane = plane.Unit * max;
            pelvis.Y -= reachDrop;
            chest = pelvis + XYZ(plane, MathF.Sqrt(spine.LengthSquared() - plane.Squared));
            bend = plane * (1 / h);
        }

        // If breathing, wind or the initial weight transfer left one hand
        // short, move both shoulders towards one admitted posture. Intersect
        // the two reach spheres along that motion, keeping the spine length.
        void SeatGrip(in BodyInput input, ref float yaw, ref Vector3 pelvis, ref Vector3 chest, ref Point bend)
        {
            var crew = shape.Crew;
            var hands = input.Handles;
            var forward = Point.Forward(yaw);
            float advance = 0.047f * shape.Height;
            var center = chest + XYZ(forward) * advance;
            var half = XYZ(forward.Right) * crew.HalfShoulders;
            float reach2 = crew.ArmReach * crew.ArmReach;
            bool Fits(Vector3 leftShoulder, Vector3 rightShoulder) =>
                Vector3.DistanceSquared(leftShoulder, hands.Left) <= reach2 &&
                Vector3.DistanceSquared(rightShoulder, hands.Right) <= reach2;
            if (Fits(center - half, center + half)) return;

            forward = hands.RailForward;
            var a = crew.StandingShoulder(input.Position, input.Bottom, forward, -1, out float y);
            var b = crew.StandingShoulder(input.Position, input.Bottom, forward, 1, out _);
            if (!Fits(XYZ(a, y), XYZ(b, y)))
            {
                a = crew.LowShoulder(input.Position, input.Bottom, forward, -1, out y);
                b = crew.LowShoulder(input.Position, input.Bottom, forward, 1, out _);
                if (!Fits(XYZ(a, y), XYZ(b, y)))
                {
                    a = crew.FoldedShoulder(input.Position, input.Bottom, forward, -1, out y);
                    b = crew.FoldedShoulder(input.Position, input.Bottom, forward, 1, out _);
                    if (!Fits(XYZ(a, y), XYZ(b, y))) return;
                }
            }

            yaw = forward.Yaw;
            center = chest + XYZ(forward) * advance;
            half = XYZ(forward.Right) * crew.HalfShoulders;
            var shift = XYZ((a + b) * 0.5f, y) - center;
            float length2 = shift.LengthSquared();
            float Needed(Vector3 arm)
            {
                float extra = arm.LengthSquared() - reach2;
                if (extra <= 0) return 0;
                if (length2 < 1e-10f) return 1;
                float dot = Vector3.Dot(arm, shift);
                return Clamp((dot - MathF.Sqrt(MathF.Max(0, dot * dot - length2 * extra))) / length2, 0, 1);
            }
            float amount = MathF.Max(Needed(hands.Left - (center - half)), Needed(hands.Right - (center + half)));
            float spine2 = (chest - pelvis).LengthSquared();
            chest += shift * amount;
            var plane = new Point(chest.X - pelvis.X, chest.Z - pelvis.Z);
            float rise = MathF.Sqrt(MathF.Max(0, spine2 - plane.Squared));
            float minHip = input.Bottom + 0.32f * shape.Height;
            rise = MathF.Min(chest.Y - minHip, MathF.Max(rise, MathF.Sqrt(spine2) * 0.62f));
            plane = plane.Unit * MathF.Sqrt(MathF.Max(0, spine2 - rise * rise));
            pelvis = chest - XYZ(plane, rise);
            bend = plane * (1 / shape.Height);
        }

        // Brief saccades between fixations near the observed direction. No
        // search for a player or other unobserved target. Head motion follows
        // only a fraction of the eye displacement. Lee et al., Eyes Alive.
        // https://www.cis.upenn.edu/~badler/papers/EyesAlive.pdf
        Vector2 Fixation(bool watching, out Vector2 correction)
        {
            correction = default;
            if (ease <= 0.001f || shape.Crew.Height > 0) return default;
            double t = elapsed * glanceRate;
            ulong period = (ulong)t;
            ulong stream = Stream(shape.Identity, 0x88 + period);
            if (t - period < 0.13 + 0.57 * (stream & 255) / 255)
                stream = Stream(shape.Identity, 0x87 + period);
            float x = ((stream >> 8) & 255) / 127.5f - 1;
            float y = ((stream >> 16) & 255) / 127.5f - 1.31f;
            // During each fixation only the eyes make one or two smaller
            // corrections. Both eyes share direction and timing. The head
            // follows the broad turn towards the actual observed point.
            ulong fix = Stream(shape.Identity, 0x512 + (ulong)(t * 2.39));
            float side = (fix & 255) / 127.5f - 1;
            float high = ((fix >> 8) & 255) / 127.5f - 1;
            correction = new Vector2(side, high) * (0.021f * ease);
            float arc = (watching ? 0.092f : 0.128f) * ease * (1 - speaking * 0.45f);
            return new Vector2(x, y * 0.84f) * arc;
        }

        float Blink(float rain)
        {
            // Vary the rest, with a fast close and a slower opening. Avoid
            // blinks shorter than a whole display frame at 30 Hz.
            ulong beat = (ulong)(elapsed / blinkPeriod);
            double delay = 0.11 + 0.62 * Unit(shape.Identity, 0x300 + beat);
            float t = (float)(elapsed - (beat + delay) * blinkPeriod);
            float lid = t <= 0 || t >= 0.206f ? 0 :
                t < 0.063f ? Ease(t / 0.063f) : 1 - Ease((t - 0.094f) / 0.112f);
            return MathF.Max(0.18f * Clamp(rain, 0, 1), lid);
        }

        float ReachY(Point hip, Vector3 ankle)
        {
            float length = shape.Thigh + shape.Shin - 0.003f;
            return ankle.Y + MathF.Sqrt(MathF.Max(0, length * length -
                (hip - new Point(ankle.X, ankle.Z)).Squared));
        }

        FootPose Leg(Stepper foot, in FootSupport support, Vector3 hip, Point ahead, float pressure)
        {
            var wanted = Stance(foot, support, out var sole, out var toes, out var normal);
            var ankle = wanted;
            var knee = Solve(hip, ref ankle, XYZ(ahead), shape.Thigh, shape.Shin);
            return new FootPose(hip, knee, ankle, sole + (ankle - wanted), normal, toes, pressure, !foot.Swing, foot.Landed, foot.Roll);
        }

        ArmPose Arm(int side, in BodyPose pose, in Handholds handles, float swing, ref Vector3 reach)
        {
            float h = shape.Height;
            Point ahead = Point.Forward(pose.ChestYaw);
            var across = XYZ(ahead.Right) * side;
            var forward = XYZ(ahead);
            var up = Vector3.UnitY;
            float roll = side * (0.012f * restShift + 0.006f * balance) * (1 - grip);
            var shoulder = pose.Chest + across * (shape.Shoulders * 0.5f) +
                           forward * (0.047f * h * grip) + up * (roll * h);
            float reachSwing = -side * swing * swingRange * walking;
            if (settling > 0) reachSwing *= 1 - Ease(settling * 4);
            // Open the elbow on the backswing. A fixed lift proportional to
            // travel would fold it out to the side twice on every stride.
            float distance = 0.362f - 0.036f * Ease(reachSwing / 0.18f);
            float arc = 0.028f + reachSwing;
            float drop = MathF.Sqrt(MathF.Max(0, distance * distance - arc * arc - 0.029f * 0.029f));
            var hand = shoulder + (across * 0.029f + forward * arc - up * drop) * h;
            bool near = side == leadingHand;
            if (ease > 0)
            {
                // A loose wrist, a thumb resting at the sash or a forearm
                // across the middle. Never take a hand off a real handle.
                Vector3 rest = near ? habit switch
                {
                    0 => across * 0.114f + forward * 0.063f - up * 0.246f,
                    1 => across * 0.061f + forward * 0.097f - up * 0.198f,
                    2 => -across * 0.060f + forward * 0.122f - up * 0.126f,
                    _ => across * 0.124f + forward * 0.050f - up * 0.352f
                } : habit == 2 ? across * 0.02f + forward * 0.116f - up * 0.172f
                              : across * 0.122f + forward * 0.034f - up * 0.366f;
                rest += forward * (0.013f * restShift) + up * (0.005f * breathing);
                hand = Vector3.Lerp(hand, pose.Chest + rest * h, ease);
            }
            if (work > 0)
            {
                Vector3 palm = side < 0 ? leftWork : rightWork;
                var point = XYZ(lastPosition, pose.Chest.Y + palm.Y) + across * palm.X + forward * palm.Z;
                // Clear the coat before lifting. At the well lift first
                // to clear the stone lip and reverse that arc on release.
                float height = hand.Y + (point.Y - hand.Y) * (drawing ? Ease(workTime * 1.3f) : work);
                hand = Vector3.Lerp(hand, point, drawing ? work : Ease(workTime * 1.55f));
                hand.Y = height;
            }
            // Free the leading wrist a little before taking the floor.
            // A listener can nod without beginning a syllable.
            if (near && (speaking > 0 || listening > 0))
            {
                var beat = Beat(side);
                var gesture = pose.Chest + (across * (0.144f + .045f * beat.X) + forward * (0.205f + .022f * beat.Y) -
                              up * (0.118f + 0.026f * breathing - .05f * beat.Y)) * h;
                float emphasis = speaking;
                if (listening > 0)
                {
                    // A hanging hand starts much farther from the chest
                    // than one at the belt. Lead with at most a palm width.
                    float gap = MathF.Max(.001f, Vector3.Distance(hand, gesture));
                    emphasis = MathF.Max(speaking, listening * MathF.Min(.24f, .047f * h / gap));
                }
                hand = Vector3.Lerp(hand, gesture, emphasis * (1 - grip));
            }
            // Hold what hurts with the hand that has no weapon in it.
            if (side < 0 && hurt > .35f)
                hand = Vector3.Lerp(hand, pose.Chest + (-across * .03f + forward * .118f - up * .17f) * h, Ease((hurt - .35f) * 2.5f) * (1 - speaking));
            bool lamp = side < 0 && lantern > 0;
            if (lamp) hand = Vector3.Lerp(hand, Lifted(pose, reachSwing), Ease(lantern));
            if (kneeling > 0)
            {
                var tend = XYZ(lastPosition + ahead * (.27f * h), pose.LeftFoot.Sole.Y + kneelAt) + across * (.055f * h) +
                           up * (.018f * h * MathF.Sin((float)elapsed * 4.4f + side));
                if (lamp) tend = Vector3.Lerp(tend, Stood(pose, across, ahead), Ease(lantern));
                hand = Vector3.Lerp(hand, tend, Ease(kneeling * 1.4f - .4f) * (1 - grip));
            }
            Lounge(side < 0 ? pose.LeftFoot : pose.RightFoot, side, pose, across, forward, ref hand);
            Handle(side, pose, across, forward, ref hand);
            if (pose.Tool.Hand != 0)
            {
                // Leave the cup hand free to complete its return. The
                // other palm marks the stress of the speaker's phrase.
                if (pose.Tool.Hand == side) Grasp(pose.Tool, ref hand);
                else if (speaking > 0)
                {
                    var beat = Beat(side);
                    var open = pose.Chest + (across * (.094f + .026f * beat.X) +
                               forward * .167f - up * (.062f - .032f * beat.Y)) * h;
                    hand = Vector3.Lerp(hand, open, Ease(speaking * 1.32f) * Ease(seated));
                }
            }
            if (pose.Line.Active)
                hand = Vector3.Lerp(hand, pose.Line.Palm(side, pose, h), pose.Line.Hold);
            else if (basket > 0 && !handles.Active && !handles.OnRail)
            {
                // The wicker rim scales with the bearer. The palms close
                // just inside it, however light the contents. Effort
                // still changes the stride and the weight on the hips.
                var rim = pose.Chest + (across * (WickerBasket.Palm / WickerBasket.Bearer) + forward * .211f - up * .169f) * h;
                if (pose.BasketRim is Vector3 supported)
                {
                    rim = supported + across * (h * WickerBasket.Palm / WickerBasket.Bearer);
                    if (side == leadingHand)
                        rim += (-across * .13f + up * (.28f * (1 - sorting) + .038f) - forward * .04f) * sorting;
                }
                hand = Vector3.Lerp(hand, rim, Ease(basket));
            }
            else if (exertion > 0 && !handles.Active && shape.Crew.Height > 0)
            {
                var carried = pose.Chest + (across * 0.097f + forward * 0.202f - up * 0.169f) * h;
                hand = Vector3.Lerp(hand, carried, Ease(exertion * 2));
            }
            // Interpolate from the unladen shoulder. Counting its advance
            // again in the arm swing would rush the palm ahead of the elbow.
            var target = side < 0 ? handles.Left : handles.Right;
            var advance = railTime > 0 ? (railChest + forward * (0.047f * h)) * grip : default;
            var origin = shoulder - advance;
            if (handles.Active || handles.OnRail) reach = target - origin;
            hand = Vector3.Lerp(hand - advance, origin + reach, grip);
            var pole = -forward * 0.66f + across * (0.24f - 0.07f * ease) - up;
            pole = Vector3.Lerp(pole, -forward * 0.86f + across * 0.13f - up * 0.34f,
                                walking * (1 - grip) * (1 - speaking));
            // With the wrist at the lips the free elbow has to come
            // forward around the ribs before the forearm folds up.
            if (side > 0 && doing == Stint.Drink && busy > 0)
                pole = Vector3.Lerp(pole, forward * .64f + across * .52f - up, Ease(busy) * Ease(Sip / .63f));
            if (pose.Tool.Hand == side)
            {
                var high = forward * .92f + across * .65f - up * .57f;
                pole = Vector3.Lerp(pole, across - forward * .66f, Ease(pose.Tool.Reach));
                pole = Vector3.Lerp(pole, high, Ease((pose.Tool.Lift - .21f) * 1.39f));
            }
            if (touch.Side == side)
            {
                // Turn around the wrist as it comes across the rail.
                // A fixed pole can go parallel to the reach and flip the elbow.
                Vector3 around = Vector3.Cross(up, hand - shoulder) * side;
                Vector3 guide = around.LengthSquared() < .0001f ? -forward : Vector3.Normalize(around);
                // Let the elbow descend beside the rail as the arm
                // folds. Keep it clear until the hips reach the stool.
                float supported = Ease((seated - .8f) * 5) * (1 - touch.Amount);
                pole = Vector3.Lerp(pole, guide + up * (.315f - .44f * supported), Ease(seated));
            }
            // Draw the elbow down and back under the serving hand.
            // Tuck long forearms slightly further in at the sides.
            if (work > 0)
            {
                var under = Vector3.Cross(across, hand - shoulder) * side;
                under -= across * MathF.Max(0, shape.Forearm - 0.32f) * 0.35f;
                float weight = Ease(workTime * 1.8f) * (1 - grip) * (1 - speaking) * (1 - Ease(exertion * 2));
                pole = Vector3.Lerp(pole, under, weight);
            }
            if (serving > 0) BarHand(side, pose, ref hand, ref pole);
            var elbow = Solve(shoulder, ref hand, pole, shape.Arm, shape.Forearm);
            return new ArmPose(shoulder, elbow, hand, handles.Active ? Vector3.Distance(hand, target) : 0);
        }

        // Analytic two-link IK. Clamp extraordinary contacts at the arm's actual
        // reach, retaining the grip discrepancy for review instead of stretching.
        static Vector3 Solve(Vector3 root, ref Vector3 end, Vector3 pole, float a, float b)
        {
            Vector3 axis = end - root;
            float d = axis.Length();
            axis = d < 0.00001f ? -Vector3.UnitY : axis / d;
            d = Clamp(d, MathF.Abs(a - b) + 0.001f, a + b - 0.001f);
            end = root + axis * d;
            float t = (a * a - b * b + d * d) / (2 * d);
            var perp = pole - axis * Vector3.Dot(pole, axis);
            if (perp.LengthSquared() < 0.00001f)
                perp = Vector3.Cross(axis, MathF.Abs(axis.X) < 0.9f ? Vector3.UnitX : Vector3.UnitZ);
            return root + axis * t + Vector3.Normalize(perp) * MathF.Sqrt(MathF.Max(0, a * a - t * t));
        }

        BodyPose Rest(in BodyInput input)
        {
            // On the back, with the head where the heels were turned from.
            Point along = Point.Forward(hipYaw);
            Vector3 axis = -XYZ(along), across = XYZ(along.Right);
            float h = shape.Height;
            Vector3 pelvis = XYZ(input.Position, input.Bottom + h * 0.09f);
            Vector3 chest = pelvis + axis * (h * 0.28f);
            ArmPose RestArm(int side)
            {
                var shoulder = chest + across * (shape.Shoulders * 0.5f * side);
                var elbow = shoulder - axis * shape.Arm + across * (h * side * 0.04f);
                return new ArmPose(shoulder, elbow, elbow - axis * shape.Forearm, 0);
            }
            FootPose RestLeg(int side)
            {
                var hip = pelvis + across * (shape.Hips * 0.5f * side);
                var knee = hip - axis * (shape.Thigh * 0.98f) + Vector3.UnitY * (0.048f * h);
                var ankle = knee - axis * (shape.Shin * 0.96f) - Vector3.UnitY * (0.066f * h);
                return new FootPose(hip, knee, ankle, ankle - axis * shape.Ankle, axis, Vector3.UnitY, 0, false, false);
            }
            return new BodyPose
            {
                Life = input.Life, Recline = 1, HipYaw = hipYaw, ChestYaw = hipYaw, HeadYaw = hipYaw,
                HeadPitch = MathF.PI * 0.5f, EyeYaw = hipYaw, EyePitch = MathF.PI * 0.5f,
                Pelvis = pelvis, Chest = chest, Neck = chest + axis * (h * 0.065f),
                Head = chest + axis * (h * 0.134f), Blink = input.Life == Condition.Down ? 0.15f : 1,
                LeftArm = RestArm(-1), RightArm = RestArm(1), LeftFoot = RestLeg(-1), RightFoot = RestLeg(1)
            };
        }
    }
}
