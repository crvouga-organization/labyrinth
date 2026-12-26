using System;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;
using static Labyrinth.Rendering.Rig;
using Bone = Labyrinth.Rendering.Flesh.Bone;

namespace Labyrinth.Rendering
{
    // How each of them moves. Before every blow the whole body goes the other
    // way, and holds there long enough to be read from across a court. After
    // it, the weight has to come back before anything else can happen.
    internal static partial class FoesMotion
    {
        public static void Pose(Flesh f, in Stance s, Bone[] b)
        {
            switch (s.Kind)
            {
                case FoeKind.Pilferer: Pilferer(f, s, b); break;
                case FoeKind.Listener: Listener(f, s, b); break;
                case FoeKind.Hound: Hound(f, s, b); break;
                case FoeKind.Tethered: Tethered(f, s, b); break;
                case FoeKind.Crier: Crier(f, s, b); break;
                case FoeKind.Doorward: Doorward(f, s, b); break;
                case FoeKind.Sentinel: Sentinel(f, s, b); break;
                case FoeKind.Briar: Briar(f, s, b); break;
                case FoeKind.Moth: Moth(f, s, b); break;
                case FoeKind.Rat: Rat(f, s, b); break;
                case FoeKind.Hunter: Hunter(f, s, b); break;
                case FoeKind.Lurker: Lurker(f, s, b); break;
                case FoeKind.Crawler: Crawler(f, s, b); break;
                case FoeKind.FeverSac: FeverSac(f, s, b); break;
                case FoeKind.FalseCoffer: FalseCoffer(f, s, b); break;
                case FoeKind.Warden: Warden(f, s, b); break;
                case FoeKind.Rootmother: Rootmother(f, s, b); break;
                case FoeKind.Weaver: Weaver(f, s, b); break;
                case FoeKind.PaleMother: PaleMother(f, s, b); break;
                case FoeKind.Carillon: Carillon(f, s, b); break;
                case FoeKind.BlindKing: BlindKing(f, s, b); break;
            }
        }

        static float Mix(float a, float b, float t) => a + (b - a) * t;

        static void Pilferer(Flesh f, in Stance s, Bone[] b)
        {
            var g = Gesture.Rest(f);
            float run = Rules.Clamp(s.Pace / 3, 0, 1), wind = s.Wind, hit = s.Hit, chatter = wind * Sin(s.Seconds * 44) * .5f;
            g.Hip = V(0, -.07f - .05f * wind, 0);
            g.Lean = .28f; g.Bend = .42f + .25f * run - .5f * wind + .5f * hit; g.Nod = -.55f - .3f * run + .35f * wind - .2f * hit;
            g.HandL = V(-.05f, -.36f, .16f); g.HandR = V(.05f, -.36f, .16f);
            g.PoleL = V(-1, 0, -.6f); g.PoleR = V(1, 0, -.6f); g.Palm = .19f;
            g.Walk(f, s, 1.3f, 1.2f, .12f);
            g.Breathe(s, 5.5f, .035f);
            // Both hands go up beside its ears, trembling, and then out.
            Vector3 up = V(-.17f, .16f + .02f * chatter, .02f), grab = V(.02f, -.1f, .47f);
            g.HandL = Vector3.Lerp(Vector3.Lerp(g.HandL, up, wind), grab, s.Throw);
            g.HandR = Vector3.Lerp(Vector3.Lerp(g.HandR, V(-up.X, up.Y - .02f * chatter, up.Z), wind), V(-grab.X, grab.Y, grab.Z), s.Throw);
            g.Jaw = .08f + .25f * wind + .18f * wind * Abs(chatter) * 2 + .5f * hit;
            if (s.Is(FoeState.Flee)) { g.Look = .5f * Sin(s.Seconds * 4); g.HandL = V(.1f, .02f, -.12f); }
            if (s.Still) { g.Hip.Y -= .13f; g.Bend += .25f; g.Nod -= .1f; g.Look = .4f * Sin(s.Seconds * .9f); }
            g.Pose(f, b, s);
            b[16] = new Bone(b[Man.Chest].Out(f.Joints[16] - f.Joints[Man.Chest]), b[Man.Chest].Turn * Q(-.12f * g.Bend, 0, .1f * run * Sin(s.Walked * 9)));
            float ear = .15f * Sin(s.Seconds * 3.1f + s.Own) - .5f * run + .5f * wind;
            for (int side = 0; side < 2; side++)
                b[17 + side] = new Bone(b[Man.Head].Out(f.Joints[17 + side] - f.Joints[Man.Head]), b[Man.Head].Turn * Q(.4f * ear - .3f * run, (side == 0 ? -1 : 1) * .5f * run, (side == 0 ? 1 : -1) * ear));
        }

        static void Listener(Flesh f, in Stance s, Bone[] b)
        {
            var g = Gesture.Rest(f);
            float run = Rules.Clamp(s.Pace / 4, 0, 1), wind = s.Wind, hit = s.Hit, heed = s.Is(FoeState.Notice) ? s.Ease : 0;
            g.Hip = V(0, -.1f - .2f * wind - .1f * hit, -.1f * wind + .16f * hit);
            g.Lean = .06f + .1f * hit; g.Bend = .26f + .25f * run - .42f * wind + .62f * hit; g.Nod = -.22f - .2f * run + .3f * wind - .3f * hit;
            g.HandL = V(-.12f, -.84f, .24f); g.HandR = V(.12f, -.84f, .24f);
            g.PoleL = V(-.5f, .1f, -1); g.PoleR = V(.5f, .1f, -1);
            g.Walk(f, s, 1.15f, .8f, .22f);
            g.Breathe(s, 1.3f, .03f);
            // It feels the air in front of it as it goes.
            g.HandL.Z += .12f * Sin(s.Seconds * 1.1f); g.HandR.Z += .12f * Sin(s.Seconds * 1.1f + 2);
            // Listening, it goes quite still, with its head on one side.
            float sway = Sin(s.Seconds * .55f + s.Own * 6);
            g.Cock = (.34f * sway) * (1 - run) + .5f * heed; g.Look += .35f * Sin(s.Seconds * .4f + s.Own) * (1 - run);
            Vector3 rear = V(-.36f, .2f, -.24f), rake = V(.12f, -.32f, .86f);
            g.HandL = Vector3.Lerp(Vector3.Lerp(g.HandL, rear, wind), rake, s.Throw);
            g.HandR = Vector3.Lerp(Vector3.Lerp(g.HandR, V(.4f, .46f, -.16f), wind), V(-.14f, -.24f, .92f), s.Throw);
            g.Turn += .22f * wind - .12f * hit;
            g.GripL = Q(-.7f * wind + .2f * hit); g.GripR = Q(-.9f * wind + .2f * hit);
            g.FootL.Z += .1f * wind + .3f * s.Fore; g.FootR.Z -= .16f * wind + .1f * s.Aft;
            g.Jaw = .06f + .75f * hit + .2f * wind;
            g.Pose(f, b, s);
            float open = .1f * sway + .55f * heed + .35f * wind - .9f * hit - .15f * run;
            for (int side = 0; side < 2; side++)
            {
                float k = side == 0 ? -1 : 1;
                b[16 + side] = new Bone(b[Man.Head].Out(f.Joints[16 + side] - f.Joints[Man.Head]), b[Man.Head].Turn * Q(.12f * Sin(s.Seconds * 1.7f + side * 2), k * (-.4f * open + .1f * Sin(s.Seconds * .9f + side)), k * .3f * open));
            }
        }

        // ------------------------------------------------------------ four legs

        internal struct Gait
        {
            public float Drop, Dive, Arch, Roll; // of the hips' height, the shoulders' height, the back, and both
            public Vector3 Shift;
            public float Neck, NeckTurn, Nod, Look, Cock, Jaw, Tail, TailTurn;
            public Vector3 FrontL, FrontR, HindL, HindR;
            public float Stride, Bound;             // metres to a full cycle, and how much both pairs go together
        }

        // For a step around a bend, the four feet follow four different
        // arcs about the turn. Aim each for the midpoint of its stance.
        static Vector3 Arc(Vector3 step, in Stance s, Vector3 foot)
        {
            if (Abs(s.Curve) < .005f) return Along(step, s.Drift);
            float t = s.Curve * step.Z;
            float reach = s.Travel * 2 * Sin(.5f * t) / s.Curve;
            float c = Cos(t) - 1, a = Sin(t);
            Vector3 r = foot + FoesForms.PadSole;
            r.Z -= FoeActor.Behind(s.Kind);
            return new Vector3(Sin(s.Drift + .5f * t) * reach + c * r.X + a * r.Z,
                step.Y, Cos(s.Drift + .5f * t) * reach + c * r.Z - a * r.X);
        }

        static void Four(Flesh f, in Stance s, Bone[] b, Gait g)
        {
            var j = f.Joints;
            float dead = s.Dead, go = s.Set ? 0 : Rules.Clamp(s.Pace / .6f, 0, 1), run = Rules.Clamp((s.Pace - 2) / 3, 0, 1), leg = j[Cat.Chest].Y;
            float length = g.Stride * leg * Stretch(s.Pace, true), duty = .62f - .26f * run, lift = leg * (.13f + .16f * run);
            // Walks with a leg at each corner in turn, runs with the pairs together.
            float pair = Mix(.5f, .1f, run * g.Bound), lead = Mix(.25f, .45f, run * g.Bound);
            g.FrontL += Arc(Step(s.Walked, length, duty, 0, lift, out float a), s, j[Cat.FrontL + 2]) * go;
            g.FrontR += Arc(Step(s.Walked, length, duty, pair, lift, out float c), s, j[Cat.FrontR + 2]) * go;
            g.HindL += Arc(Step(s.Walked, length, duty, lead, lift, out float d), s, j[Cat.HindL + 2]) * go;
            g.HindR += Arc(Step(s.Walked, length, duty, lead + pair, lift, out float e), s, j[Cat.HindR + 2]) * go;
            // Off the floor with all four, and down on the front pair first.
            float heft = s.Heft, air = s.Air;
            g.Shift += V(0, .3f * air, .16f * heft) * leg; g.Dive += (.2f * s.Tip - .27f * heft) * leg; g.Drop -= (.14f * s.Tip + .08f * heft) * leg; g.Neck += .3f * heft; g.Nod += .12f * heft; g.Arch += .12f * heft;
            g.FrontL += V(0, .5f * air + .12f * s.Lifted(s.Fore), .4f * air) * leg; g.FrontR += V(0, .62f * air + .12f * s.Lifted(s.Aft), .3f * air) * leg;
            g.HindL += V(0, .4f * air + .12f * s.Lifted(s.Aft), -.5f * air) * leg; g.HindR += V(0, .3f * air + .12f * s.Lifted(s.Fore), -.62f * air) * leg;
            float t = s.Walked / length * 2 * PI, bound = run * g.Bound * go;
            g.Shift.Y += leg * (.045f * bound * Sin(t + 1) - .012f * go * Cos(2 * t));
            float rock = .13f * bound * Sin(t);
            g.Arch += .3f * bound * Cos(t + .4f);
            g.Roll += .05f * go * (1 - run) * Sin(t);
            g.Tail += .2f * bound * Sin(t + 1); g.TailTurn += .35f * Sin(s.Seconds * 2.3f + s.Own * 6) * (1 - bound);
            if (s.Dizzy > 0) { g.Neck += .5f; g.Cock += .4f * Sin(s.Seconds * 6); g.Roll += .14f * Sin(s.Seconds * 5); g.Dive -= .1f * leg; }
            if (dead > 0) { g.Drop -= leg * .68f * dead; g.Dive -= leg * .66f * dead; g.Roll += 1.25f * dead; g.Neck += .7f * dead; g.Shift.Y -= s.Sink * .5f; }
            Vector3 hips = j[Cat.Hips] + g.Shift + V(0, g.Drop + rock * .5f, 0), chest = j[Cat.Chest] + g.Shift + V(0, g.Dive - rock * .5f, 0);
            Vector3 back = chest - hips;
            float pitch = -Atan2(back.Y - (j[Cat.Chest].Y - j[Cat.Hips].Y), back.Z), span = (j[Cat.Chest] - j[Cat.Hips]).Length();
            chest = hips + Vector3.Normalize(back) * span * (1 - .06f * Abs(g.Arch));
            b[Cat.Hips] = new Bone(hips, Q(pitch - g.Arch * .6f, 0, g.Roll));
            b[Cat.Chest] = new Bone(chest, Q(pitch + g.Arch * .6f, 0, g.Roll));
            Bone body = b[Cat.Chest];
            b[Cat.Neck] = new Bone(body.Out(j[Cat.Neck] - j[Cat.Chest]), body.Turn * Q(g.Neck, g.NeckTurn, 0));
            b[Cat.Head] = new Bone(b[Cat.Neck].Out(j[Cat.Head] - j[Cat.Neck]), b[Cat.Neck].Turn * Q(g.Nod, g.Look, g.Cock));
            b[Cat.Jaw] = new Bone(b[Cat.Head].Out(j[Cat.Jaw] - j[Cat.Head]), b[Cat.Head].Turn * Q(g.Jaw));
            float sunk = s.Sink * .5f;
            void Paw(int leg0, in Bone from, int owner, Vector3 to, float air, bool front, Vector3? mark)
            {
                Vector3 at = from.Out(j[leg0] - j[owner]), goal = j[leg0 + 2] + to;
                goal = Vector3.Lerp(goal, V(goal.X * 2.2f, j[leg0 + 2].Y, goal.Z), dead);
                goal.Y = Max(goal.Y, j[leg0 + 2].Y) - sunk;
                Quaternion turn = Q(.9f * air);
                if (mark is Vector3 p)
                    goal = PawMarks.Fit(goal, turn, goal.Y - j[leg0 + 2].Y, p);
                Vector3 end = default;
                // Lying down, the elbows go out to the sides and not into the floor.
                for (int i = 0; i < 5; i++)
                {
                    end = Reach(b, j, leg0, leg0 + 1, leg0 + 2, at, goal, V(Sign(j[leg0].X) * .4f * i, .1f + .45f * i, front ? -1 : 1), front ? -Z : Z);
                    if (b[leg0 + 1].At.Y > j[leg0 + 2].Y - sunk) break;
                }
                b[leg0 + 2] = new Bone(end, turn);
            }
            Paw(Cat.FrontL, body, Cat.Chest, g.FrontL, a * go, true, s.Planted?.FrontL);
            Paw(Cat.FrontR, body, Cat.Chest, g.FrontR, c * go, true, s.Planted?.FrontR);
            Paw(Cat.HindL, b[Cat.Hips], Cat.Hips, g.HindL, d * go, false, s.Planted?.HindL);
            Paw(Cat.HindR, b[Cat.Hips], Cat.Hips, g.HindR, e * go, false, s.Planted?.HindR);
            b[Cat.Tail] = new Bone(b[Cat.Hips].Out(j[Cat.Tail] - j[Cat.Hips]), b[Cat.Hips].Turn * Q(g.Tail, g.TailTurn));
            b[Cat.Tip] = new Bone(b[Cat.Tail].Out(j[Cat.Tip] - j[Cat.Tail]), b[Cat.Tail].Turn * Q(g.Tail * .7f, g.TailTurn * .8f));
        }

        static void Hound(Flesh f, in Stance s, Bone[] b)
        {
            float wind = s.Wind, hit = s.Hit, alert = s.Is(FoeState.Notice) ? 1 : 0;
            var g = new Gait { Stride = 1, Bound = 1, Neck = .12f, Nod = .1f, Jaw = .12f, Tail = -.2f };
            // It drops its head and gathers its haunches. Then all of it goes at once.
            g.Dive = -.2f * wind + .06f * hit; g.Drop = -.09f * wind + .12f * hit; g.Shift = V(0, 0, -.13f * wind + .12f * hit);
            g.Arch = -.1f + .25f * wind - .3f * hit;
            g.Neck += .5f * wind - .35f * hit + .1f * Sin(s.Seconds * 2); g.Nod += -.45f * wind - .1f * hit - .15f * alert;
            g.Jaw += .25f * wind + .75f * hit + .06f * Sin(s.Seconds * 7);
            g.Tail += .5f * wind - .3f * alert; g.Look = .15f * Sin(s.Seconds * 23) * wind;
            g.FrontL = V(0, 0, .1f * wind + .36f * s.Fore); g.FrontR = V(0, 0, .16f * wind + .3f * s.Aft);
            g.HindL = V(0, 0, -.04f * wind - .26f * s.Aft); g.HindR = V(0, 0, .02f * wind - .2f * s.Fore);
            if (s.Is(FoeState.Prowl))
            {
                // Close to the source a hound can lower its head.
                // It still needs its neck for balance while bounding.
                float listen = Rules.Ease(1 - s.Pace / Foes.Card(s.Kind).Pace);
                g.Neck -= .6f * s.Rise * listen;
                g.Nod -= .35f * s.Rise * listen;
                g.Look += .7f * s.Look * listen;
            }
            if (s.Still)
            {
                // Curled up, with one ear for the passage.
                g.Dive = -.36f; g.Drop = -.4f; g.Neck = .75f; g.NeckTurn = .5f; g.Look = .5f; g.Nod = 0; g.Tail = .3f; g.TailTurn = 1; g.Jaw = 0;
                g.FrontL.Z += .2f; g.FrontR.Z += .16f; g.HindL.Z += .22f; g.HindR.Z += .2f; g.Shift.Y += .012f * Sin(s.Seconds * 1.6f);
            }
            Four(f, s, b, g);
        }
    }
}
