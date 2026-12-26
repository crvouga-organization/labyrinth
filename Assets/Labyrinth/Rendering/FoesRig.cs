using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;
using Bone = Labyrinth.Rendering.Flesh.Bone;

namespace Labyrinth.Rendering
{
    // What a body is doing, from the authority's own state. Nothing here is
    // remembered between frames, so every guest sees the same pose.
    public struct Stance
    {
        public FoeKind Kind;
        public FoeState State;
        public float Progress;  // 0 to 1 through the state
        public float Ticks;     // left in the state
        public float Walked;    // metres so far, so that a planted foot stays where it is
        public float Pace;      // metres a second
        public float Seconds;   // of the island's clock, for breath and wind
        public float Lift;      // metres above the floor
        public float Travel;    // path length at the attack centre per metre of stride
        public float Curve;     // radians of turn per metre
        public float Drift;     // which way it goes, radians from its nose
        public float Look;      // where whoever it has chosen is, radians from its nose
        public float Rise;      // and how far above its own eyes, radians
        public int Phase;       // of a boss, or scars on the Hunter
        internal PawMarks Planted;
        public float Own;       // a number of its own, so that no two breathe together

        public float Ease => Rules.Ease(Rules.Clamp(Progress, 0, 1));
        public bool Is(FoeState state) => State == state;
        // How far a wind-up has come, how fresh a blow is, and what is left of it.
        public float Wind => State == FoeState.Windup ? Rules.Ease(Rules.Clamp(Progress * 1.35f, 0, 1)) : 0;
        public float Hit => State == FoeState.Strike ? Rules.Ease(Rules.Clamp(Progress * 3, 0, 1)) : State == FoeState.Recover ? 1 - Rules.Ease(Rules.Clamp(Progress * 1.5f, 0, 1)) : 0;
        // A blow is led from the hips, and the hand comes last.
        public float Throw => State == FoeState.Strike ? Rules.Ease(Rules.Clamp(Progress * 2.2f - .25f, 0, 1)) : Hit;
        // Whoever leaps at you leaves the floor for it. Then all of the weight
        // arrives, goes on past the feet and has to be lifted again.
        public bool Leaps => State == FoeState.Strike && Foes.Card(Kind).Lunge >= 1;
        // Drawing back, in the air or getting its weight back, it takes no steps.
        public bool Set => Leaps || State is FoeState.Windup or FoeState.Recover;
        public float Air => Leaps ? Sin(PI * Rules.Clamp(Progress, 0, 1)) : 0;
        // Nose up as it goes, nose down as it comes.
        public float Tip => Leaps ? Cos(PI * Rules.Clamp(Progress, 0, 1)) * Rules.Ease(Rules.Clamp(Progress * 5, 0, 1)) : 0;
        public float Heft => State != FoeState.Recover ? 0 : Progress < .14f ? Rules.Ease(Rules.Clamp(Progress / .14f, 0, 1)) : 1 - Rules.Ease(Rules.Clamp((Progress - .14f) / .5f, 0, 1));
        // The feet come back under it one after the other, and not along the floor.
        public float Fore => State == FoeState.Recover ? Rules.Ease(Rules.Clamp(2 * Hit - 1, 0, 1)) : Hit;
        public float Aft => State == FoeState.Recover ? Rules.Ease(Rules.Clamp(2 * Hit, 0, 1)) : Hit;
        public float Lifted(float share) => State is FoeState.Recover or FoeState.Windup ? 4 * share * (1 - share) : 0;
        public float Dizzy => State is FoeState.Stunned or FoeState.Exposed ? 1 : 0;
        public float Dead => State == FoeState.Dead ? Rules.Ease(Rules.Clamp(Progress * 5, 0, 1)) : 0;
        public float Sink => State == FoeState.Dead ? Rules.Ease(Rules.Clamp(Progress * 2.2f - 1.2f, 0, 1)) : 0;
        public bool Still => State is FoeState.Rest;
    }

    // The joints of anything on two legs, in this order. Extras come after.
    internal static class Man
    {
        public const int Pelvis = 0, Chest = 1, Head = 2, Jaw = 3, ArmL = 4, ForeL = 5, HandL = 6, ArmR = 7, ForeR = 8, HandR = 9,
                         ThighL = 10, ShinL = 11, FootL = 12, ThighR = 13, ShinR = 14, FootR = 15, Extra = 16;
    }

    internal static class Cat
    {
        public const int Hips = 0, Chest = 1, Neck = 2, Head = 3, Jaw = 4, FrontL = 5, FrontR = 8, HindL = 11, HindR = 14, Tail = 17, Tip = 18, Extra = 19;
    }

    internal static class Rig
    {
        public static readonly Vector3 X = Vector3.UnitX, Y = Vector3.UnitY, Z = Vector3.UnitZ;
        public static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        // Pitch nods forward, yaw turns to the right, roll leans to the left.
        public static Quaternion Q(float pitch, float yaw = 0, float roll = 0) => Quaternion.CreateFromYawPitchRoll(yaw, pitch, roll);

        static Quaternion Basis(Vector3 along, Vector3 side)
        {
            Vector3 y = Vector3.Normalize(along), z = side - y * Vector3.Dot(side, y);
            z = z.LengthSquared() < 1e-8f ? Vector3.Normalize(Vector3.Cross(y, Abs(y.X) < .9f ? X : Z)) : Vector3.Normalize(z);
            Vector3 x = Vector3.Cross(y, z);
            return Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1));
        }

        // Turns what rested along one way, with its bend to one side, into another.
        public static Quaternion Aim(Vector3 rest, Vector3 bend, Vector3 to, Vector3 side) =>
            Quaternion.Normalize(Basis(to, side) * Quaternion.Conjugate(Basis(rest, bend)));

        // Two bones that end where they are told, as far as they reach. Returns the end.
        public static Vector3 Reach(Bone[] b, Vector3[] j, int upper, int lower, int end, Vector3 from, Vector3 to, Vector3 pole, Vector3 bend)
        {
            float u = (j[lower] - j[upper]).Length(), l = (j[end] - j[lower]).Length();
            Vector3 d = to - from;
            float gap = Rules.Clamp(d.Length(), Abs(u - l) + .01f, (u + l) * .995f);
            Vector3 way = d.LengthSquared() < 1e-8f ? -Y : Vector3.Normalize(d);
            Vector3 side = pole - way * Vector3.Dot(pole, way);
            side = side.LengthSquared() < 1e-6f ? Vector3.Normalize(Vector3.Cross(way, X)) : Vector3.Normalize(side);
            float a = (u * u + gap * gap - l * l) / (2 * gap), h = Sqrt(Max(0, u * u - a * a));
            Vector3 knee = from + way * a + side * h, tip = from + way * gap;
            b[upper] = new Bone(from, Aim(j[lower] - j[upper], bend, knee - from, side));
            b[lower] = new Bone(knee, Aim(j[end] - j[lower], bend, tip - knee, side));
            return tip;
        }

        // Where a foot is in its cycle. While it is down it goes back exactly as
        // fast as the body goes on, so it stays where it was put.
        public static Vector3 Step(float walked, float length, float duty, float share, float lift, out float air)
        {
            float t = walked / length + share;
            t -= Floor(t);
            float half = length * duty * .5f;
            if (t < duty) { air = 0; return new Vector3(0, 0, half - t / duty * 2 * half); }
            float u = (t - duty) / (1 - duty), e = u * u * (3 - 2 * u);
            air = Sin(PI * u);
            return new Vector3(0, lift * air, -half + 2 * half * e);
        }

        // Feet go where the body goes, which is not always where it looks.
        public static Vector3 Along(Vector3 step, float drift) => new Vector3(step.Z * Sin(drift), step.Y, step.Z * Cos(drift));

        // How far a stride opens at this pace, for its size. Two legs, or four.
        public static float Stretch(float pace, bool four) => four ? 1.6f + 1.5f * Rules.Clamp((pace - 2) / 3, 0, 1) : 1.5f + 1.1f * Rules.Clamp((pace - 1.2f) / 3.5f, 0, 1);
    }

    // Everything somebody on two legs can do with them. Hands are given from
    // their own shoulders, in the frame of the chest.
    internal struct Gesture
    {
        public Vector3 Hip;                 // from where it rests
        public float Lean, Twist, Tilt;     // of the hips
        public float Bend, Turn, Side;      // of the chest over them
        public float Nod, Look, Cock, Jaw;  // of the head over the chest
        public Vector3 HandL, HandR, PoleL, PoleR;
        public Quaternion GripL, GripR;     // against the forearm
        public Vector3 FootL, FootR;        // from where they rest
        public float ToeL, ToeR;
        public float Swell;                 // of the chest, a share
        public float Palm;                  // what hangs below a wrist, and stays off the floor
        public bool Gown;                   // down to the floor, so its weight goes into its back and not its knees

        public static Gesture Rest(Flesh f)
        {
            var g = new Gesture { GripL = Quaternion.Identity, GripR = Quaternion.Identity, PoleL = Rig.V(-.5f, -.1f, -1), PoleR = Rig.V(.5f, -.1f, -1) };
            g.Palm = .11f * f.Joints[Man.Pelvis].Y + .03f;
            g.HandL = f.Joints[Man.HandL] - f.Joints[Man.ArmL];
            g.HandR = f.Joints[Man.HandR] - f.Joints[Man.ArmR];
            return g;
        }

        // Walks. Weight goes from foot to foot, and the shoulders answer the hips.
        public void Walk(Flesh f, in Stance s, float stride, float heavy, float swing)
        {
            float leg = f.Joints[Man.ThighL].Y, run = Rules.Clamp((s.Pace - 1.2f) / 3.5f, 0, 1), go = s.Set ? 0 : Rules.Clamp(s.Pace / .7f, 0, 1);
            float length = stride * leg * Rig.Stretch(s.Pace, false), duty = .62f - .2f * run, lift = leg * (.1f + .13f * run);
            FootL += Rig.Along(Rig.Step(s.Walked, length, duty, 0, lift, out float up), s.Drift) * go;
            FootR += Rig.Along(Rig.Step(s.Walked, length, duty, .5f, lift, out float down), s.Drift) * go;
            ToeL += .5f * up * go;
            ToeR += .5f * down * go;
            float t = (s.Walked / length + duty * .5f) * 2 * PI;
            float beat = Sin(t);
            Hip += new Vector3(-.045f * heavy * beat, -.025f * heavy * (1 + Cos(2 * t)) * (1 + run) - .06f * run * leg, 0) * go * leg;
            Tilt += -.05f * heavy * beat * go;
            Twist += .12f * Cos(t) * go;
            Turn += -.24f * Cos(t) * go;
            Lean += .1f * run;
            Bend += .14f * run + .03f * heavy * Cos(2 * t) * go;
            HandL += new Vector3(0, .12f * run, swing * Cos(t)) * go;
            HandR += new Vector3(0, .12f * run, -swing * Cos(t)) * go;
        }

        public void Breathe(in Stance s, float rate, float deep)
        {
            float b = Sin(s.Seconds * rate + s.Own * 6.3f);
            Swell += deep * b;
            Bend -= deep * .5f * b;
            HandL.Y += deep * .1f * b;
            HandR.Y += deep * .1f * b;
        }

        public void Pose(Flesh f, Bone[] b, in Stance s)
        {
            var j = f.Joints;
            // The fallen go down on their knees and then onto their faces.
            float dead = s.Dead, slack = s.Dizzy;
            if (slack > 0)
            {
                float reel = Sin(s.Seconds * 5 + s.Own * 9);
                Bend += .32f; Side += .12f * reel; Nod += .4f; Hip.Y -= .06f * j[Man.Pelvis].Y; HandL.Y -= .05f; HandR.Y -= .05f; Look += .3f * reel;
            }
            if (dead > 0)
            {
                Hip = Vector3.Lerp(Hip, new Vector3(0, -j[Man.Pelvis].Y * .8f, -.12f), dead);
                Lean += 1.15f * dead; Bend += .25f * dead; Nod += .4f * dead; Side += .2f * dead;
                HandL = Vector3.Lerp(HandL, new Vector3(-.2f, -.3f, .35f), dead);
                HandR = Vector3.Lerp(HandR, new Vector3(.25f, -.35f, .15f), dead);
                FootL.Z -= .3f * j[Man.Pelvis].Y * dead; FootR.Z -= .42f * j[Man.Pelvis].Y * dead;
                Hip.Y -= s.Sink * .5f;
            }
            float high = j[Man.Pelvis].Y, heft = s.Heft, air = s.Air;
            Hip += new Vector3(0, .12f * air - (Gown ? 0 : .13f * heft), .07f * heft) * high;
            Bend += .2f * heft; Nod += .22f * heft; HandL.Y -= .08f * high * heft; HandR.Y -= .1f * high * heft;
            FootL.Y += high * (.16f * air + .07f * s.Lifted(s.Is(FoeState.Windup) ? s.Wind : s.Fore));
            FootR.Y += high * (.13f * air + .07f * s.Lifted(s.Is(FoeState.Windup) ? 0 : s.Aft));
            ToeL -= .3f * air; ToeR += .5f * air;
            Vector3 hip = j[Man.Pelvis] + Hip;
            b[Man.Pelvis] = new Bone(hip, Rig.Q(Lean, Twist, Tilt));
            b[Man.Chest] = new Bone(b[Man.Pelvis].Out(j[Man.Chest] - j[Man.Pelvis]), b[Man.Pelvis].Turn * Rig.Q(Bend, Turn, Side)) { Size = new Vector3(1 + Swell, 1 + Swell * .3f, 1 + Swell * 1.4f) };
            Bone chest = b[Man.Chest];
            b[Man.Head] = new Bone(chest.Out(j[Man.Head] - j[Man.Chest]), chest.Turn * Rig.Q(Nod, Look, Cock));
            b[Man.Jaw] = new Bone(b[Man.Head].Out(j[Man.Jaw] - j[Man.Head]), b[Man.Head].Turn * Rig.Q(Jaw));
            Arm(b, j, chest, Man.ArmL, HandL, PoleL, GripL, Palm - s.Sink);
            Arm(b, j, chest, Man.ArmR, HandR, PoleR, GripR, Palm - s.Sink);
            Leg(b, j, Man.ThighL, FootL, ToeL, s.Sink);
            Leg(b, j, Man.ThighR, FootR, ToeR, s.Sink);
        }

        static void Arm(Bone[] b, Vector3[] j, in Bone chest, int arm, Vector3 hand, Vector3 pole, Quaternion grip, float floor)
        {
            Vector3 from = chest.Out(j[arm] - j[Man.Chest]), to = from + Vector3.Transform(hand, chest.Turn);
            to.Y = Max(to.Y, floor);
            Vector3 end = Rig.Reach(b, j, arm, arm + 1, arm + 2, from, to, Vector3.Transform(pole, chest.Turn), -Rig.Z);
            b[arm + 2] = new Bone(end, b[arm + 1].Turn * grip);
        }

        static void Leg(Bone[] b, Vector3[] j, int thigh, Vector3 foot, float toe, float sink)
        {
            Vector3 from = b[Man.Pelvis].Out(j[thigh] - j[Man.Pelvis]), to = j[thigh + 2] + foot;
            to.Y = Max(to.Y, j[thigh + 2].Y) - sink * .5f;
            Vector3 way = Vector3.Transform(Rig.Z, b[Man.Pelvis].Turn);
            Vector3 end = Rig.Reach(b, j, thigh, thigh + 1, thigh + 2, from, to, new Vector3(way.X + Sign(j[thigh].X) * .16f, .1f, Max(.4f, way.Z)), Rig.Z);
            b[thigh + 2] = new Bone(end, Rig.Q(toe, Sign(j[thigh].X) * .12f));
        }
    }
}
