using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;
using static Labyrinth.Rendering.Rig;
using Bone = Labyrinth.Rendering.Flesh.Bone;

namespace Labyrinth.Rendering
{
    internal static partial class FoesMotion
    {
        static Vector3 To(Vector3 a, Vector3 b, float t) => Vector3.Lerp(a, b, t);

        // Whatever is fixed to another joint goes where that goes.
        static void Carry(Flesh f, Bone[] b, int joint, int by, Quaternion turn) => b[joint] = new Bone(b[by].Out(f.Joints[joint] - f.Joints[by]), b[by].Turn * turn);

        // A weight on a chain. The links stretch to reach it, within reason.
        static void Swing(Flesh f, Bone[] b, int chain, int weight, Vector3 from, Vector3 to)
        {
            Vector3 rest = f.Joints[weight] - f.Joints[chain], way = to - from;
            float length = rest.Length(), far = Rules.Clamp(way.Length(), length * .8f, length * 1.5f);
            way = way.LengthSquared() < 1e-6f ? -Y : Vector3.Normalize(way);
            Quaternion turn = Aim(rest, Z, way, Abs(way.Z) > .9f ? Y : Z);
            b[chain] = new Bone(from, turn) { Size = V(1, far / length, 1) };
            b[weight] = new Bone(from + way * far, turn);
        }

        // Bends a row of bones, each by its own direction, keeping their lengths.
        static void Bow(Flesh f, Bone[] b, int first, int count, Vector3 from, Func<int, Vector3> way, Vector3 side, float floor = -99)
        {
            Vector3 at = from;
            Quaternion turn = Quaternion.Identity;
            for (int i = 0; i < count; i++)
            {
                int joint = first + i;
                if (i + 1 < count || count == 1)
                {
                    Vector3 rest = f.Joints[Math.Min(first + count - 1, joint + 1)] - f.Joints[joint], d = Vector3.Normalize(way(i));
                    Vector3 next = at + d * rest.Length();
                    if (next.Y < floor) { next.Y = floor; d = Vector3.Normalize(next - at + V(0, 0, 1e-5f)); }
                    turn = Aim(rest, side, d, side);
                    b[joint] = new Bone(at, turn);
                    at += d * rest.Length();
                }
                else b[joint] = new Bone(at, turn);
            }
        }

        // It drags the ball. Before a blow the chain goes round over its head,
        // twice, and whistles.
        static void Tethered(Flesh f, in Stance s, Bone[] b)
        {
            var g = Gesture.Rest(f);
            float run = Rules.Clamp(s.Pace / 3, 0, 1), wind = s.Wind, hit = s.Hit, t = s.Seconds + s.Own * 7;
            bool lying = s.Is(FoeState.Fallen), helping = s.Is(FoeState.Raise);
            g.Hip = V(0, -.05f - .03f * wind - .1f * hit, .1f * hit - .06f * wind);
            g.Lean = .1f; g.Bend = .34f + .14f * run - .4f * wind + .55f * hit; g.Nod = .12f - .3f * run + .1f * wind - .2f * hit;
            g.Cock = .22f * Sin(t * .7f) * (1 - run); g.Side = .07f * Sin(t * .9f);
            g.HandL = V(-.06f, -.52f, .14f); g.HandR = V(.08f, -.5f, .1f - .12f * run);
            g.Walk(f, s, 1.05f, 1.6f, .16f);
            // One leg does not do as it is told.
            g.ToeR += .35f * run; g.Tilt += .06f * run;
            g.Breathe(s, 2.1f, .025f);
            g.HandL = To(To(g.HandL, V(-.2f, -.05f, .46f), wind), V(-.3f, -.35f, -.12f), hit);
            g.HandR = To(To(g.HandR, V(.16f, .42f + .03f * Sin(t * 15), -.06f), wind), V(-.05f, -.12f, .54f), hit);
            g.Turn += .4f * wind - .45f * hit;
            g.FootL.Z += .14f * wind + .26f * hit; g.FootR.Z -= .12f * wind + .16f * hit;
            if (s.Still) { g.Hip.Y -= .05f; g.Bend += .18f; g.Nod += .35f; }
            if (helping)
            {
                g.Hip.Y -= .42f; g.Lean += .25f; g.Bend += .35f; g.FootL.Z += .3f; g.FootR.Z -= .35f;
                g.HandL = V(.05f, -.42f, .36f + .03f * Sin(t * 9)); g.HandR = V(-.02f, -.42f, .36f - .03f * Sin(t * 9));
            }
            var pose = s;
            if (lying) { pose.State = FoeState.Dead; pose.Progress = Rules.Clamp(s.Progress * 1.3f, 0, .2f); }
            g.Pose(f, b, pose);
            Vector3 grip = b[Man.HandR].Out(f.Joints[16] - f.Joints[Man.HandR] + V(0, .06f, 0));
            float spin = t * 13;
            Vector3 drag = V(grip.X + .1f, .07f, grip.Z - .1f - .34f * run), whirl = grip + V(Sin(spin) * .36f, .12f, Cos(spin) * .36f), blow = grip + V(-.12f, -.1f - .3f * s.Progress, .5f);
            Swing(f, b, 16, 17, grip, To(To(drag, whirl, wind), blow, hit));
            Carry(f, b, 18, Man.Chest, Quaternion.Identity);
        }

        // It walks as if it were being drawn along by the throat. The breath
        // takes nearly two seconds, and all of it can be seen going in.
        static void Crier(Flesh f, in Stance s, Bone[] b)
        {
            var g = Gesture.Rest(f);
            float run = Rules.Clamp(s.Pace / 3, 0, 1), t = s.Seconds + s.Own * 7, draw = s.Is(FoeState.Windup) ? Rules.Ease(Rules.Clamp(s.Progress, 0, 1)) : 0;
            float cry = s.State is FoeState.Summon or FoeState.Strike ? Rules.Clamp(s.Progress * 6, 0, 1) * (1 - Rules.Ease(Rules.Clamp(s.Progress * 4 - 3, 0, 1))) : 0, shake = cry * Sin(s.Seconds * 60);
            g.Hip = V(0, -.02f + .03f * draw - .04f * cry, -.05f * draw + .06f * cry);
            g.Lean = -.03f; g.Bend = .3f + .12f * run - .55f * draw + .3f * cry; g.Nod = -.12f - .5f * draw - .35f * cry; g.Look = .25f * Sin(t * .5f) * (1 - draw) * (1 - cry);
            g.Cock = .3f * Sin(t * .37f) * (1 - draw) * (1 - cry) + .02f * shake;
            g.HandL = V(-.03f, -.52f, .16f); g.HandR = V(.03f, -.52f, .16f);
            g.Walk(f, s, 1f, .5f, .04f);
            g.Breathe(s, 1.1f, .02f);
            // The fingers open as the breath comes in.
            g.HandL = To(To(g.HandL, V(-.42f, -.2f, .06f), draw), V(-.36f, -.38f, -.3f), cry);
            g.HandR = To(To(g.HandR, V(.42f, -.2f, .06f), draw), V(.36f, -.38f, -.3f), cry);
            g.GripL = Q(-.4f * draw, 0, .5f * draw); g.GripR = Q(-.4f * draw, 0, -.5f * draw);
            g.Jaw = .1f + .45f * draw + .95f * cry + .04f * shake;
            g.Swell += .16f * draw - .06f * cry;
            if (s.Is(FoeState.Flee)) { g.Look = 0; g.Bend += .3f; g.HandL = V(.12f, .22f, .1f); g.HandR = V(-.12f, .22f, .1f); }
            if (s.Still) { g.Nod += .5f; g.Bend += .2f; g.HandL = V(.13f, -.28f, .22f); g.HandR = V(-.13f, -.28f, .22f); }
            g.Pose(f, b, s);
            Carry(f, b, 16, Man.Pelvis, Q(.2f * run + .03f * Sin(t * 1.3f)));
        }

        // Nothing it does is quick. Behind the door there is a way round.
        static void Doorward(Flesh f, in Stance s, Bone[] b)
        {
            var g = Gesture.Rest(f);
            float wind = s.Wind, hit = s.Hit, go = Rules.Clamp(s.Pace / 1.5f, 0, 1), t = s.Seconds + s.Own * 7, reel = s.Dizzy, stand = s.Still ? 1 : 0;
            g.Hip = V(0, -.07f - .05f * wind - .2f * hit + .05f * stand, -.08f * wind + .16f * hit);
            g.Lean = .05f; g.Bend = .16f - .34f * wind + .75f * hit - .1f * stand; g.Nod = -.08f + .12f * wind - .35f * hit; g.Turn = .28f - .1f * stand + .5f * wind - .7f * hit;
            g.HandL = V(.14f, -.3f, .42f); g.HandR = V(.16f, -.48f, .12f);
            g.PoleR = V(1, -.1f, -.8f);
            g.Walk(f, s, .82f, 2.1f, .05f);
            g.Breathe(s, 1.2f, .012f);
            g.HandR = To(To(g.HandR, V(.2f, .5f, -.16f), wind), V(-.1f, -.3f, .56f), hit);
            // He has to swing the door out of his own way.
            g.HandL = To(To(g.HandL, V(-.36f, -.3f, .42f), wind), V(-.42f, -.36f, .08f), hit);
            if (reel > 0) { g.HandL = V(-.34f, -.42f, .1f); g.HandR = V(.3f, -.5f, .05f); }
            // The elbow stays on his side of it, whichever way it faces.
            float yaw = Mix(Mix(.06f, -.55f, wind), -1.1f, hit), across = yaw - g.Turn;
            g.PoleL = V(-Sin(across) - .25f, -.45f, -Cos(across));
            g.FootL.Z += .12f + .1f * hit; g.FootR.Z -= .1f + .12f * wind + .1f * hit;
            g.Pose(f, b, s);
            // His fist lies along the bar at the back.
            Vector3 hold = b[Man.HandL].At, face = V(Sin(yaw), 0, Cos(yaw)) * .115f;
            b[Man.HandL].Turn = Q(0, yaw) * Q(0, 0, PI / 2);
            float low = Mix(.8f, .76f, wind);
            b[16] = new Bone(V(hold.X + face.X, s.Dead > 0 ? Mix(low, .08f, s.Dead) - s.Sink * .3f : Max(low, hold.Y - .16f), hold.Z + face.Z), Q(-.05f + .1f * go * Sin(s.Walked * 5) * .3f - 1.5f * s.Dead + .2f * reel * Sin(t * 5), yaw, .03f * Sin(t * 1.2f)));
            float key = Mix(Mix(-.35f, -4.05f, wind), -1.25f, hit);
            if (s.Is(FoeState.Strike)) key = Mix(-4.05f, -1.2f, Rules.Ease(Rules.Clamp(s.Progress * 3, 0, 1)));
            if (s.Is(FoeState.Recover)) key = Mix(-1.2f, -.35f, Rules.Ease(Rules.Clamp(s.Progress * 1.6f - .5f, 0, 1)));
            b[17] = new Bone(b[Man.HandR].Out(V(.02f, -.1f, .02f)), Q(key * (1 - s.Dead) - 1.5f * s.Dead, 0, .1f));
        }

        // Stone while it is watched: nothing in here moves by the clock.
        static void Sentinel(Flesh f, in Stance s, Bone[] b)
        {
            var g = Gesture.Rest(f);
            float wind = s.Wind, hit = s.Hit, reach = s.State is FoeState.Chase or FoeState.Recover ? 1 : s.Is(FoeState.Prowl) ? .4f : 0;
            var pose = s;
            pose.Pace = reach > 0 ? Max(s.Pace, .8f) : 0; // caught in the middle of a step
            g.Hip = V(0, -.02f * reach - .03f * wind - .06f * hit, .12f * hit - .08f * wind);
            g.Lean = .05f * reach; g.Bend = .12f * reach - .3f * wind + .55f * hit; g.Nod = (1 - reach) * .22f - .15f * reach - .2f * hit; g.Cock = .16f * reach;
            // Arms folded over its breast, until it wants something.
            Vector3 foldL = V(.3f, -.2f, .22f), foldR = V(-.3f, -.27f, .27f);
            float arm = Max(reach, Max(wind, hit));
            g.HandL = To(foldL, V(.02f, -.16f, .56f), arm); g.HandR = To(foldR, V(.06f, -.3f, .5f), arm);
            g.PoleL = To(V(-1, -.6f, 0), V(-.6f, -.4f, -1), arm); g.PoleR = To(V(1, -.6f, 0), V(.6f, -.4f, -1), arm);
            g.Walk(f, pose, .5f, .5f, .08f);
            g.HandL = To(To(g.HandL, V(-.12f, .5f, .02f), wind), V(.1f, -.3f, .55f), hit);
            g.HandR = To(To(g.HandR, V(.12f, .56f, -.04f), wind), V(-.1f, -.36f, .52f), hit);
            g.GripL = Q(-.9f * arm); g.GripR = Q(-.8f * arm);
            g.Pose(f, b, s);
        }

        static void Briar(Flesh f, in Stance s, Bone[] b)
        {
            float wind = s.Wind, hit = s.Is(FoeState.Strike) ? Rules.Ease(Rules.Clamp(s.Progress * 1.6f, 0, 1)) : s.Hit, dead = s.Dead, t = s.Seconds + s.Own * 9, go = Rules.Clamp(s.Pace / 1, 0, 1), stir = s.Still ? .25f : 1;
            float shiver = (s.Is(FoeState.Notice) || wind > 0 ? 1 : 0) * Sin(s.Seconds * 51), limp = Max(dead, s.Is(FoeState.Recover) ? .8f * Sin(PI * Min(1, s.Progress * 1.1f)) : s.Dizzy * .8f);
            Vector3 at = f.Joints[0] + V(.012f * shiver, -.05f * wind + .1f * hit - .3f * dead - s.Sink * .4f + .02f * Sin(t * 1.4f) * stir, -.12f * wind + .3f * hit);
            b[0] = new Bone(at, Q(-.25f * wind + .45f * hit, .1f * Sin(t * .7f) * stir, .06f * Sin(t * .9f) * stir + .03f * shiver));
            Carry(f, b, 1, 0, Q(-.1f * wind + .3f * hit, 0, .1f * Sin(t * 1.1f)));
            b[1].Size = Vector3.One * (Mix(.82f, 1.25f, Max(wind, s.Is(FoeState.Notice) ? .6f : 0)) * (1 - .5f * dead) + .03f * Sin(t * 2));
            for (int i = 0; i < FoesForms.BriarArms; i++)
            {
                float a = i * 2 * PI / FoesForms.BriarArms + .3f, step = Sin(s.Walked * 5 + i * 2.5f), sway = Sin(t * 1.1f + i * 1.9f) * .14f * stir;
                float heading = Atan2(Sin(a), Cos(a)), front = heading * Mix(1, .12f, Max(hit, .1f * wind)) + sway * .5f;
                int me = i;
                int first = 2 + i * FoesForms.BriarBones;
                Vector3 flat(float h) => V(Sin(h), 0, Cos(h));
                Bow(f, b, first, FoesForms.BriarBones, b[0].Out(f.Joints[first] - f.Joints[0]), k =>
                {
                    // How high each part points: over in an arch, reared up, or flung out.
                    float idle = .95f - .8f * k + sway + go * .5f * step * (k == 0 ? 1 : -.4f);
                    float rear = 1.35f + .45f * k + .06f * shiver * k + .2f * Sin(me * 2.1f), fling = .55f - .42f * k + .1f * Sin(me * 3f);
                    float e = Mix(Mix(idle, rear, wind), fling, hit);
                    e = Mix(e, .2f - .5f * k, limp);
                    return flat(front) * Cos(e) + Y * Sin(e);
                }, Vector3.Normalize(V(Cos(front), 0, -Sin(front))), .035f);
            }
            if (dead > 0) for (int i = 0; i < b.Length; i++) b[i].At.Y -= s.Sink * .25f;
        }

        static void Moth(Flesh f, in Stance s, Bone[] b)
        {
            float wind = s.Wind, hit = s.Hit, dead = s.Dead, t = s.Seconds + s.Own * 5;
            float quick = s.Still ? 2.2f : 14.5f, beat = Sin(t * quick), y = (1.5f + .13f * Sin(t * 2.3f) - .14f * wind) * (1 - dead) + .05f - s.Sink * .2f;
            float nose = -.35f + .75f * wind - .75f * hit + 1.3f * dead;
            b[0] = new Bone(V(.1f * Sin(t * 1.7f), y + .035f * -beat, .36f * hit), Q(nose, .12f * Sin(t * .9f), .16f * Sin(t * 1.6f)));
            Carry(f, b, FoesForms.Wing.Head, 0, Q(-nose * .5f, .3f * Sin(t * 1.3f)));
            Carry(f, b, FoesForms.Wing.Tail, 0, Q(-.25f + .12f * beat + .4f * wind));
            // Wings up and shaking show both eyes at once.
            float up = dead > 0 ? .08f : wind > 0 ? 1.05f + .07f * Sin(s.Seconds * 70) : s.Still ? .9f + .2f * beat : .28f + .78f * beat, late = dead > 0 || wind > 0 ? 0 : .42f * Sin(t * quick - 1.2f);
            for (int side = -1; side < 2; side += 2)
            {
                int front = side < 0 ? FoesForms.Wing.FrontL : FoesForms.Wing.FrontR;
                Carry(f, b, front, 0, Q(0, -side * .2f * wind, side * up));
                Carry(f, b, front + 1, front, Q(0, 0, side * late));
                Carry(f, b, front + 2, 0, Q(0, 0, side * (up * .8f - .1f + .5f * late)));
            }
        }

        static void Rat(Flesh f, in Stance s, Bone[] b)
        {
            float wind = s.Wind, hit = s.Hit, t = s.Seconds + s.Own * 9, sniff = Sin(t * 19) * (s.Pace < .3f ? 1 : 0);
            var g = new Gait { Stride = 1.5f, Bound = 1, Neck = -.05f, Nod = .1f + .05f * sniff, Tail = .22f, Jaw = .05f };
            // Up on its haunches, teeth showing, then all of it lands on you.
            g.Dive = .13f * wind + .05f * hit; g.Shift = V(0, .1f * hit, -.05f * wind + .12f * hit); g.Arch = .2f * wind - .3f * hit;
            g.Neck += .5f * wind - .3f * hit; g.Nod += .1f * wind; g.Jaw += .5f * wind + .5f * hit;
            g.FrontL = V(0, .13f * wind + .09f * hit, .06f * wind + .11f * hit); g.FrontR = V(0, .11f * wind + .1f * hit, .05f * wind + .09f * hit);
            g.HindL = V(0, .05f * hit, -.07f * hit); g.HindR = V(0, .05f * hit, -.06f * hit);
            if (s.Still) { g.Dive = -.05f; g.Drop = -.05f; g.Neck = .5f; g.NeckTurn = .6f; g.TailTurn = 1.3f; g.FrontL.Z += .03f; g.HindL.Z += .06f; g.HindR.Z += .06f; g.Shift.Y += .004f * Sin(t * 3); }
            Four(f, s, b, g);
            Carry(f, b, Cat.Extra, Cat.Tip, Q(.1f * Sin(t * 3), .5f * Sin(t * 2.3f + 1)));
        }
    }
}
