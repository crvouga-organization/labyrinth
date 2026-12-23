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
        // A boss's blow lands a few ticks before its state ends. The body gets
        // there at the same moment, and not before.
        static void Timing(in Stance s, float lands, out float wind, out float hit)
        {
            hit = Rules.Ease(Rules.Clamp((lands + 3.5f - s.Ticks) / 4, 0, 1));
            wind = Rules.Ease(Rules.Clamp(s.Progress * 1.7f, 0, 1)) * (1 - hit);
        }

        // How long the state was when it began, in ticks.
        static float Whole(in Stance s) => s.Ticks / Max(.02f, 1 - s.Progress);

        static Quaternion Down(Vector3 way, Vector3 side) => Aim(-Y, Z, Vector3.Normalize(way), side);

        // Puts a hand on something that another hand is already holding.
        static void Hold(Flesh f, Bone[] b, int arm, Vector3 at, Vector3 pole)
        {
            Vector3 from = b[Man.Chest].Out(f.Joints[arm] - f.Joints[Man.Chest]);
            Vector3 end = Reach(b, f.Joints, arm, arm + 1, arm + 2, from, at, Vector3.Transform(pole, b[Man.Chest].Turn), -Z);
            b[arm + 2] = new Bone(end, b[arm + 1].Turn);
        }

        static void Warden(Flesh f, in Stance s, Bone[] b)
        {
            var g = Gesture.Rest(f);
            float t = s.Seconds, run = 0, sweep = 0, swept = 0, slam = 0, slammed = 0, call = 0, kneel = 0, go = Rules.Clamp(s.Pace / 1.5f, 0, 1);
            if (s.Is(FoeState.Sweep)) Timing(s, 3, out sweep, out swept);
            if (s.Is(FoeState.Slam)) Timing(s, 3, out slam, out slammed);
            if (s.Is(FoeState.Charge)) { run = s.Ticks < 0 ? 1 : 0; sweep = run > 0 ? 0 : .55f * s.Ease; }
            if (s.Is(FoeState.Summon)) call = Rules.Ease(Rules.Clamp(s.Progress * 2, 0, 1));
            if (s.State is FoeState.Rest) kneel = 1;
            if (s.Is(FoeState.Notice)) { kneel = 1 - Rules.Ease(Rules.Clamp(s.Progress * 1.8f, 0, 1)); call = .7f * Sin(PI * Rules.Clamp(s.Progress * 1.6f - .6f, 0, 1)); }
            float tired = s.Is(FoeState.Recover) ? 1 - Rules.Ease(Rules.Clamp(s.Progress * 1.4f - .4f, 0, 1)) : 0, broken = s.Is(FoeState.Exposed) ? 1 : 0, roar = call * Sin(s.Seconds * 38) * .02f;
            float down = Max(kneel, broken);
            g.Hip = V(-.06f * sweep, -.12f - .5f * down - .14f * slammed - .12f * swept + .05f * slam - .16f * tired, .24f * slammed - .16f * slam + .12f * swept);
            g.Lean = .08f + .42f * run + .1f * broken; g.Bend = .22f - .34f * slam + .75f * slammed + .18f * swept + .4f * tired * .8f + .34f * kneel + .5f * broken - .4f * call;
            g.Turn = .12f + 1.0f * sweep - 1.0f * swept; g.Twist = .25f * sweep - .3f * swept;
            g.Nod = -.18f - .3f * slammed - .25f * run + .42f * kneel + .45f * broken - .35f * call + .1f * slam; g.Look = -.7f * sweep + .5f * swept; g.Cock = .05f * Sin(t * .8f);
            g.Jaw = .05f + .5f * call + .3f * (slam + sweep) + .55f * Max(slammed, swept) + .35f * run + roar * 4;
            g.HandL = V(-.12f, -.92f, .3f); g.HandR = V(.16f, -.86f, .14f);
            g.PoleL = V(-1, -.2f, -.6f); g.PoleR = V(1, -.2f, -.6f);
            g.Walk(f, s, .82f, 1.5f, .12f);
            g.Breathe(s, .95f, .022f);
            g.HandR = To(To(g.HandR, V(.62f, -.1f, -.42f), sweep), V(-.3f, -.42f, .9f), swept);
            g.HandR = To(To(g.HandR, V(.0f, .66f, .1f), slam), V(-.28f, -.62f, .74f), slammed);
            g.HandL = To(g.HandL, V(-.7f, -.1f, .5f), Max(sweep * .8f, run * .6f)); g.HandL = To(g.HandL, V(-.75f, -.45f, -.2f), swept);
            g.HandL = To(g.HandL, V(-.72f, .52f, .16f), call); g.HandR = To(g.HandR, V(.74f, .4f, .1f), call); g.HandR = To(g.HandR, V(.5f, -.72f, -.45f), run);
            g.HandR = To(g.HandR, V(.0f, -.72f, .62f), kneel); g.HandL = To(g.HandL, V(-.2f, -1.02f, .4f), broken); g.HandR = To(g.HandR, V(.3f, -.95f, .3f), broken);
            g.FootL += V(-.04f, 0, .2f * Max(slam, sweep) + .42f * slammed + .3f * swept + .55f * down); g.FootR += V(.06f, .26f * down, -.22f * Max(slam, sweep) - .3f * slammed - .2f * swept - .5f * down);
            g.ToeR += .8f * down;
            g.Pose(f, b, s);
            // Where the anchor points, and which way its flukes stand.
            Vector3 grip = b[Man.HandR].Out(V(-.02f, -.14f, .02f)), drag = V(.34f, -.86f, -.55f - .3f * go);
            Vector3 way = To(To(drag, V(.75f, .32f, -.75f), sweep), V(-.95f, -.12f, .55f), swept);
            way = To(To(way, V(.05f, .75f, -.75f), slam), V(.08f, -.52f, .95f), slammed);
            way = To(way, V(.1f, 1, .1f), call); way = To(way, V(.5f, -.3f, -1), run); way = To(way, V(.02f, -1, .04f), kneel); way = To(way, V(.7f, -.62f, .55f), Max(broken, s.Dead));
            if (tired > 0) way = To(way, V(.15f, -.6f, .85f), tired);
            if (way.LengthSquared() < .02f) way = -Y;
            way = Vector3.Normalize(way);
            // Iron does not go through the floor. It comes to rest on it, flukes and all.
            Vector3 roll = Abs(way.Y) > .9f ? Z : Y;
            float low = grip.Y - 1.45f * Max(0, -way.Y);
            if (low < .06f && way.Y < 0) { float y = -Max(.05f, (grip.Y - .06f) / 1.45f); float flat = Sqrt(Max(.01f, 1 - y * y)); Vector3 level = V(way.X, 0, way.Z); level = level.LengthSquared() < 1e-4f ? Z : Vector3.Normalize(level); way = level * flat + Y * y; roll = Vector3.Normalize(Vector3.Cross(Y, level)); }
            b[FoesForms.Anchor] = new Bone(grip, Down(way, roll));
            float both = Max(Max(slam, slammed), Max(kneel, .9f * tired));
            if (both > .5f && s.Dead == 0) Hold(f, b, Man.ArmL, b[FoesForms.Anchor].Out(V(-.03f, kneel > .5f ? .3f : .22f, .05f)), V(-1, -.3f, -.4f));
        }

        static void Rootmother(Flesh f, in Stance s, Bone[] b)
        {
            var g = Gesture.Rest(f);
            float t = s.Seconds, raise = 0, dig = 0, sweep = 0, swept = 0, call = 0, sleep = s.Still ? 1 : 0, wild = s.Phase >= 3 ? 1 : 0;
            if (s.Is(FoeState.Cast)) Timing(s, 8, out raise, out dig);
            // Her arms stay in the ground until she has the strength to draw them out.
            if (s.Is(FoeState.Recover) && Whole(s) > 32) dig = 1 - Rules.Ease(Rules.Clamp(s.Progress * 2.6f - 1.6f, 0, 1));
            if (s.Is(FoeState.Sweep)) Timing(s, 3, out sweep, out swept);
            if (s.Is(FoeState.Summon)) call = s.Ease;
            if (s.Is(FoeState.Notice)) { sleep = 1 - Rules.Ease(Rules.Clamp(s.Progress * 2, 0, 1)); call = .6f * Sin(PI * Rules.Clamp(s.Progress * 1.5f - .5f, 0, 1)); }
            float burnt = s.Is(FoeState.Exposed) ? 1 : 0, creak = Sin(t * .7f), strain = dig * Sin(t * 19) * .012f;
            g.Hip = V(.02f * creak, -.1f * dig + .05f * raise - .08f * sleep, .1f * dig);
            g.Lean = .02f + .22f * dig - .04f * raise; g.Bend = .1f + .08f * wild + .75f * dig - .3f * raise + .28f * sleep - .3f * call + .25f * swept + .4f * burnt;
            g.Turn = .06f * creak + .85f * sweep - .9f * swept; g.Side = .05f * Sin(t * .5f) + .2f * burnt * Sin(t * 3);
            g.Nod = -.06f + .5f * sleep - .45f * dig - .1f * raise - .3f * call + .35f * burnt; g.Cock = .1f * Sin(t * .43f); g.Look = -.5f * sweep + .4f * swept;
            g.Jaw = .02f + .35f * Max(dig, Max(swept, call)) + .3f * burnt;
            g.HandL = V(-.22f, -1.15f, .55f + .06f * Sin(t * .9f)); g.HandR = V(.22f, -1.15f, .55f + .06f * Sin(t * .9f + 1.4f));
            g.PoleL = V(-1, .15f, -.5f); g.PoleR = V(1, .15f, -.5f);
            g.Breathe(s, .8f, .018f);
            g.HandL = To(To(g.HandL, V(-.35f, 1.05f, .35f), raise), V(.0f, -1.52f, .62f + strain), dig); g.HandR = To(To(g.HandR, V(.35f, 1.05f, .35f), raise), V(.0f, -1.52f, .62f - strain), dig);
            g.HandR = To(To(g.HandR, V(1.3f, -.2f, -.7f), sweep), V(-.9f, -.75f, 1.25f), swept); g.HandL = To(To(g.HandL, V(-.1f, -.5f, 1.0f), sweep), V(-1.1f, -.6f, .3f), swept);
            g.HandL = To(g.HandL, V(-1.05f, .72f, .5f), call); g.HandR = To(g.HandR, V(1.05f, .72f, .5f), call);
            g.HandL = To(g.HandL, V(.18f, -.85f, .4f), sleep); g.HandR = To(g.HandR, V(-.18f, -.85f, .4f), sleep);
            g.HandL = To(g.HandL, V(.3f, .5f, .5f), burnt); g.HandR = To(g.HandR, V(-.3f, .55f, .5f), burnt);
            g.GripL = Q(-.5f * raise - .4f * call); g.GripR = Q(-.5f * raise - .4f * call - .3f * sweep);
            var pose = s;
            pose.State = burnt > 0 ? FoeState.Chase : s.State;
            g.Pose(f, b, pose);
            float go = Rules.Clamp(s.Pace / .5f, 0, 1);
            for (int i = 0; i < FoesForms.RootCount; i++)
            {
                int first = FoesForms.Roots + i * 3;
                Vector3 from = b[Man.Pelvis].Out(f.Joints[first] - f.Joints[Man.Pelvis]), rest = f.Joints[first + 2];
                // They let go one after another and take hold further on.
                Vector3 to = rest + Step(s.Walked, .8f, .7f, i * .375f, .26f, out _) * go + V(0, .05f * Max(0, Sin(t * 1.1f + i * 2.4f)) * (1 - sleep) + (dig + swept) * .03f * Sin(t * 13 + i * 2), 0);
                to.Y -= s.Sink * .5f;
                Vector3 end = Reach(b, f.Joints, first, first + 1, first + 2, from, to, Y, Y);
                b[first + 2] = new Bone(end, b[first + 1].Turn);
            }
        }

        static void Weaver(Flesh f, in Stance s, Bone[] b)
        {
            float t = s.Seconds, wind = s.Wind, sweep = 0, swept = 0, throw1 = 0, thrown = 0, go = Rules.Clamp(s.Pace / 1.2f, 0, 1), sleep = s.Still ? 1 : 0, leap = s.Is(FoeState.Leap) ? 1 : 0;
            bool wall = s.State is FoeState.Cling || s.Lift > 1 && leap == 0;
            if (s.Is(FoeState.Sweep)) Timing(s, 3, out sweep, out swept);
            if (s.Is(FoeState.Cast)) Timing(s, 8, out throw1, out thrown);
            if (s.Is(FoeState.Notice)) sleep = 1 - Rules.Ease(Rules.Clamp(s.Progress * 2, 0, 1));
            float tired = s.State is FoeState.Recover ? 1 - s.Ease : 0, hurt = s.Is(FoeState.Exposed) ? 1 : 0, dead = s.Dead, land = tired > .6f ? (tired - .6f) * 2 : 0;
            float drop = -.42f * wind - .3f * land - .48f * sleep - .42f * hurt - .62f * dead + .12f * sweep + .03f * Sin(t * 1.7f) + .2f * leap;
            Vector3 mid = V(.03f * Sin(s.Walked * 5) * go, drop - s.Sink * .4f, -.32f * wind + .25f * swept + .2f * leap);
            const int body = FoesForms.SpiderBody, rear = FoesForms.SpiderRear;
            Quaternion lean = Q(.16f * wind - .3f * sweep + .18f * swept - .4f * leap + .12f * hurt, .05f * Sin(s.Walked * 5) * go, .1f * hurt * Sin(t * 6) + .5f * dead);
            b[body] = new Bone(f.Joints[body] + mid, lean);
            Carry(f, b, rear, body, Q(-.34f * wind + .1f * Sin(t * 1.1f) - .5f * thrown + .3f * leap, .1f * Sin(t * .8f)));
            // Her own half, set on the front of it.
            var g = Gesture.Rest(f);
            Bone seat = b[body];
            g.Hip = seat.Out(f.Joints[Man.Pelvis] - f.Joints[body]) - f.Joints[Man.Pelvis];
            g.Lean = .12f + .16f * wind - .3f * sweep; g.Bend = .16f + .4f * wind - .45f * throw1 + .5f * thrown - .3f * sweep + .5f * swept + .5f * sleep + .55f * dead + .3f * hurt + .35f * leap;
            g.Turn = .5f * sweep - .6f * swept + .08f * Sin(t * .9f); g.Nod = -.1f - .3f * wind + .5f * sleep - .2f * leap; g.Cock = .3f * Sin(t * .6f) * (1 - wind); g.Look = .3f * Sin(t * .41f) * (1 - wind);
            g.Jaw = .1f + .4f * Max(wind, Max(swept, leap));
            // Always working: one needle over the other.
            g.HandL = V(.06f + .05f * Sin(t * 5), -.4f, .42f + .05f * Cos(t * 5)); g.HandR = V(-.06f - .05f * Sin(t * 5 + 2), -.4f, .42f + .05f * Cos(t * 5 + 2));
            g.PoleL = V(-1, .1f, -.4f); g.PoleR = V(1, .1f, -.4f); g.Palm = .42f;
            g.HandL = To(g.HandL, V(-.42f, .3f, .3f), Max(wind, sweep)); g.HandR = To(g.HandR, V(.42f, .34f, .22f), Max(wind, sweep));
            g.HandL = To(To(g.HandL, V(-.3f, .5f, -.12f), throw1), V(.05f, -.05f, .82f), thrown); g.HandR = To(To(g.HandR, V(.3f, .5f, -.12f), throw1), V(-.05f, -.05f, .82f), thrown);
            g.HandL = To(g.HandL, V(.22f, -.35f, .72f), Max(swept, leap)); g.HandR = To(g.HandR, V(-.25f, -.3f, .75f), Max(swept, leap));
            g.GripL = g.GripR = Q(-.35f * (wind + sweep + throw1));
            var self = s;
            self.State = FoeState.Chase;
            g.Pose(f, b, self);
            for (int i = 0; i < 8; i++)
            {
                int a = FoesForms.SpiderLegs + i * 3, side = i % 2 == 0 ? -1 : 1, row = i / 2;
                Vector3 from = b[body].Out(f.Joints[a] - f.Joints[body]), tip = f.Joints[a + 2];
                Vector3 to = tip + Step(s.Walked, 1.05f, .56f, (row + (side > 0 ? 1 : 0)) % 2 * .5f + row * .06f, .3f, out _) * go;
                if (row == 0)
                {
                    // The first pair is not for walking. It goes up to say what comes next.
                    to = To(to, V(side * .62f, 1.75f, 1.0f), Max(wind * .9f, sweep)); to = To(to, V(-side * .1f, .5f, 1.9f), swept);
                    to = To(to, V(side * .5f, 1.35f, 1.1f), throw1 * .8f);
                }
                if (leap > 0) to = To(to, b[body].Out(V(tip.X * .9f, -.35f, tip.Z * .8f + (row < 2 ? .7f : -.3f))), .9f);
                to = To(to, V(tip.X * .72f, tip.Y, tip.Z * .8f), sleep);
                if (dead > 0) to = To(to, b[body].Out(V(side * .35f, .5f + .1f * row, .3f - .2f * row)), dead);
                if (hurt > 0) to += V(side * .2f, .05f * Max(0, Sin(t * 9 + i * 2)), 0);
                Vector3 rest = f.Joints[a + 1] - f.Joints[a], flat = Vector3.Normalize(V(rest.X, 0, rest.Z));
                Vector3 end = Reach(b, f.Joints, a, a + 1, a + 2, from, to, Y + flat * .25f, Vector3.Normalize(Y + flat * .25f));
                b[a + 2] = new Bone(end, b[a + 1].Turn);
            }
            float hang = wall ? 1 : leap * (s.Lift > 1.5f ? 1 - s.Ease : 0);
            if (hang <= 0) return;
            // Head down on the stone, everything above turned with it.
            Quaternion over = Q(hang * PI / 2);
            for (int i = 0; i < b.Length; i++)
            {
                b[i].At = Vector3.Transform(b[i].At - V(0, .3f, 0), over) + V(0, .3f * (1 - hang), -.45f * hang);
                b[i].Turn = over * b[i].Turn;
            }
        }

        static void PaleMother(Flesh f, in Stance s, Bone[] b)
        {
            const int n = FoesForms.SlugBones;
            float t = s.Seconds, go = Rules.Clamp(s.Pace / .8f, 0, 1), sweep = 0, swept = 0, slam = 0, slammed = 0, spit = 0, spat = 0, call = 0, sleep = s.Still ? 1 : 0, sunk = 0;
            if (s.Is(FoeState.Sweep)) Timing(s, 3, out sweep, out swept);
            if (s.Is(FoeState.Slam)) Timing(s, 3, out slam, out slammed);
            if (s.Is(FoeState.Cast)) Timing(s, 6, out spit, out spat);
            if (s.Is(FoeState.Summon)) call = s.Ease;
            if (s.Is(FoeState.Notice)) { sleep = 1 - Rules.Ease(Rules.Clamp(s.Progress * 2, 0, 1)); call = .5f * Sin(PI * Rules.Clamp(s.Progress * 1.5f - .5f, 0, 1)); }
            if (s.Is(FoeState.Sunk)) sunk = Rules.Ease(Rules.Clamp(s.Progress * 5, 0, 1));
            float tired = s.Is(FoeState.Recover) ? 1 - s.Ease : 0, salt = s.Is(FoeState.Exposed) ? 1 : 0, dead = s.Dead;
            var j = f.Joints;
            // She bends as one length: how far forward and how far to the side each part of her leans.
            float ahead = .06f + .08f * Sin(t * .7f) + .22f * sleep - .42f * slam + 1.42f * slammed - .3f * spit + .5f * spat - .2f * call + .4f * tired + .75f * salt + 1.3f * dead;
            float over = .05f * Sin(t * .53f) + .6f * sweep - .75f * swept + .2f * salt * Sin(t * 7);
            float tall = 1 + .16f * slam - .16f * Max(sleep, tired) - .3f * salt + .1f * spit + .012f * Sin(t * 1.2f);
            var at = new Vector3[n];
            float wave = s.Walked * 4.2f;
            for (int i = 0; i < 4; i++)
            {
                // The foot goes in ripples from the tail to the front.
                float share = 1 - i / 3f;
                at[i] = j[i] + V(.1f * share * Sin(t * .6f + i), .09f * go * Sin(wave + i * 1.7f) * (i == 0 ? .3f : 1), .13f * go * share * Cos(wave + i * 1.7f) + .18f * slammed + .2f * share * slam);
                at[i].Y *= i == 3 ? 1 - .25f * Max(tired, sleep) * .6f : 1;
            }
            for (int i = 4; i < n; i++)
            {
                float share = (i - 3f) / (n - 4f), nod = ahead * (.35f + .3f * (i - 4)), lean = over * (.4f + .25f * (i - 4));
                Vector3 step = (j[i] - j[i - 1]) * tall;
                at[i] = at[i - 1] + Vector3.Transform(step, Q(nod, lean * .5f, -lean));
                at[i].Y = Max(at[i].Y, .3f + .05f * share);
            }
            float under = sunk * 1.9f + s.Sink * .7f;
            for (int i = 0; i < n; i++)
            {
                Vector3 rest = i + 1 < n ? j[i + 1] - j[i] : j[i] - j[i - 1] + V(0, .1f, 0), way = i + 1 < n ? at[i + 1] - at[i] : at[i] - at[i - 1] + V(0, .1f, 0);
                Quaternion turn = Aim(rest, X, way, Vector3.Transform(X, Q(0, over * .5f * i / n, -over * .3f * i / n)));
                if (i == 3)
                {
                    // Her weight stays on the floor while the rest of her leans over it.
                    turn = Quaternion.Slerp(Quaternion.Identity, turn, .3f);
                    at[i].Y -= .28f * Max(slammed, dead) + .1f * sleep;
                }
                float swell = 1 + .035f * Sin(t * 1.4f - i * .8f) + .09f * go * Sin(wave + i * 1.7f + 1) * (i < 4 ? 1 : 0) + .12f * call;
                b[i] = new Bone(at[i] - Y * under, turn) { Size = V(swell, 1, swell) };
            }
            b[n - 1].Turn = Quaternion.Normalize(b[n - 1].Turn * Q(.25f * sleep - .3f * slammed - .3f * call, .2f * Sin(t * .8f), .12f * Sin(t * .6f)));
            for (int k = 0; k < 2; k++)
            {
                int a = FoesForms.Stalks + k * 2, side = k == 0 ? -1 : 1;
                float shy = Max(sleep, Max(salt, slammed)) * .9f;
                Carry(f, b, a, n - 1, Q(.16f * Sin(t * 1.3f + k) - .4f * spit + shy, 0, -side * (.14f * Sin(t * 1.1f + k * 2) - .3f * call)));
                b[a].Size = V(1, 1 - .5f * shy, 1);
                Carry(f, b, a + 1, a, Q(.3f * Sin(t * 1.7f + k * 3), 0, .25f * Sin(t * 1.5f + k)));
            }
            for (int i = 0; i < FoesForms.SlugArms; i++)
            {
                int side = i % 2 == 0 ? -1 : 1, tier = i / 2, by = tier < 2 ? 3 : tier < 4 ? 4 : 5;
                // Folded in prayer. They open from the lowest up when she means harm.
                float open = Max(Max(sweep, slam), Max(spit * .7f, call)), late = Rules.Ease(Rules.Clamp(open * 1.8f - tier * .16f, 0, 1)), idle = .07f * Sin(t * 1.1f + i * 1.7f);
                float grab = Max(swept, slammed);
                Carry(f, b, FoesForms.Arms + i, by, Q(-.75f * late + .45f * grab + idle + .1f * salt * Sin(t * 15 + i) + .2f * Sin(i * 2.3f), side * (1.0f * late - .15f * grab) + idle + .22f * Sin(i * 3.7f), side * .3f * late + .24f * Sin(i * 1.9f + 1)));
            }
        }

        static void Carillon(Flesh f, in Stance s, Bone[] b)
        {
            const int bell = 0;
            var j = f.Joints;
            float t = s.Seconds, go = Rules.Clamp(s.Pace / .9f, 0, 1), sweep = 0, swept = 0, slam = 0, slammed = 0, toll = 0, tolled = 0, sleep = s.Still ? 1 : 0;
            if (s.Is(FoeState.Sweep)) Timing(s, 3, out sweep, out swept);
            if (s.Is(FoeState.Slam)) Timing(s, 3, out slam, out slammed);
            if (s.Is(FoeState.Cast)) Timing(s, 3, out toll, out tolled);
            if (s.Is(FoeState.Notice)) sleep = 1 - Rules.Ease(Rules.Clamp(s.Progress * 1.7f, 0, 1));
            // After the great blow it has to be lifted off the ground again.
            float stuck = s.Is(FoeState.Recover) && Whole(s) > 38 ? 1 - Rules.Ease(Rules.Clamp(s.Progress * 2 - .7f, 0, 1)) : 0, tired = s.Is(FoeState.Recover) ? 1 - s.Ease : 0, dumb = s.Is(FoeState.Exposed) ? 1 : 0, dead = s.Dead;
            float low = Max(sleep, Max(slammed, Max(stuck * .72f, dead))), rock = Sin(s.Walked * 3.4f);
            float ring = (tolled + tired) * Sin(s.Seconds * 41) * .02f + dumb * Sin(t * 6) * .2f;
            Vector3 at = j[bell] + V(.07f * rock * go, -1.07f * low + .42f * slam - .1f * sweep - .05f * dumb + .04f * Abs(rock) * go - s.Sink * .8f + .015f * Sin(t * 1.3f) * (1 - low), -.16f * slam + .3f * swept);
            b[bell] = new Bone(at, Q(-.3f * slam + .1f * sweep + .16f * swept + .05f * go + ring, .5f * sweep - .55f * swept, .06f * rock * go + .16f * dead + ring * .6f + .05f * sleep));
            Bone cast = b[bell];
            float swing = .16f * Sin(t * 2.2f) * (1 - sleep) + .35f * rock * go + .6f * (tolled + dumb) * Sin(t * 9);
            Carry(f, b, FoesForms.Bell.Tongue, bell, Q(swing * .6f - .3f * slam + .3f * swept, 0, swing));
            b[FoesForms.Bell.Tongue].Size = V(1, 1 - .5f * low, 1);
            Carry(f, b, FoesForms.Bell.Yoke, bell, Q(.05f * Sin(t * 1.1f)));
            for (int i = 0; i < 4; i++)
            {
                float late = Sin(t * (3.1f + .4f * i) + i * 1.9f) * (.08f + .3f * go + .9f * (tolled + tired * .6f) + .6f * dumb);
                Vector3 top = b[FoesForms.Bell.Yoke].Out(j[FoesForms.Bell.Chimes + i] - j[FoesForms.Bell.Yoke]);
                b[FoesForms.Bell.Chimes + i] = new Bone(top, Q(late * .7f - .3f * slam, 0, late));
            }
            for (int i = 0; i < 4; i++)
            {
                int hip = FoesForms.Bell.Legs + i * 3;
                Vector3 from = cast.Out(j[hip] - j[bell]), foot = j[hip + 2], away = Vector3.Normalize(V(foot.X, 0, foot.Z));
                Vector3 to = foot + Step(s.Walked, .95f, .64f, (i % 2) * .5f + (i / 2) * .08f, .3f, out _) * go + away * (.34f * low + .12f * slam) + away * (.05f * dumb * Sin(t * 5 + i));
                to.Y -= s.Sink * .4f;
                Vector3 end = Reach(b, j, hip, hip + 1, hip + 2, from, to, Y * .8f + away, Vector3.Normalize(Y * .8f + away));
                b[hip + 2] = new Bone(end, Quaternion.Identity);
            }
            for (int k = 0; k < 2; k++)
            {
                int side = k == 0 ? -1 : 1, arm = FoesForms.Bell.Arms + k * 3;
                Vector3 from = cast.Out(j[arm] - j[bell]);
                Vector3 P(float x, float y, float z) => cast.Out(V(side * x, y - j[bell].Y, z));
                Vector3 hand = P(1.08f, 1.5f, .45f + .06f * Sin(t * 1.2f + k)) + V(0, 0, .25f * rock * side * go), haft = V(side * .1f, -.8f, .5f);
                // To ring itself it takes both arms out as far as they go.
                hand = To(To(hand, P(1.75f, 2.35f, .5f), toll), P(1.02f, 1.92f, .55f), tolled); haft = To(To(haft, V(side * .7f, .75f, .2f), toll), V(-side * .55f, -.12f, -.1f), tolled);
                if (side > 0) { hand = To(To(hand, P(1.6f, 2.0f, -.75f), sweep), P(-.2f, 1.55f, 1.65f), swept); haft = To(To(haft, V(.6f, .5f, -.8f), sweep), V(-.9f, -.3f, .7f), swept); }
                else { hand = To(hand, P(1.2f, 1.7f, .8f), sweep); }
                hand = To(hand, P(1.35f, 2.75f, .4f), slam); haft = To(haft, V(side * .4f, 1, .1f), slam);
                hand = To(hand, V(side * 1.35f, .5f, .5f), low * (1 - slammed * .4f)); haft = To(haft, V(side * .5f, -.4f, .8f), low);
                Vector3 pole = V(side, .1f, -.7f), rest = Vector3.Normalize(j[arm + 1] - j[arm]);
                Vector3 bend = Vector3.Normalize(V(side * .6f, 0, -.6f) - rest * Vector3.Dot(V(side * .6f, 0, -.6f), rest));
                Vector3 end = Reach(b, j, arm, arm + 1, arm + 2, from, hand, pole, bend);
                if (haft.LengthSquared() < .02f) haft = -Y;
                Vector3 way = Vector3.Normalize(haft), down = Vector3.Normalize(j[arm + 2] - j[arm + 1]);
                // Heads stay off the floor.
                if (end.Y + way.Y * .7f < .16f) { way.Y = Min(0, (.16f - end.Y) / .7f); way = Vector3.Normalize(way); }
                b[arm + 2] = new Bone(end, Aim(down, Z, way, Abs(way.Z) > .9f ? Y : Z));
            }
        }

        static void BlindKing(Flesh f, in Stance s, Bone[] b)
        {
            var g = Gesture.Rest(f);
            var j = f.Joints;
            float t = s.Seconds, go = Rules.Clamp(s.Pace / 1.2f, 0, 1), sweep = 0, swept = 0, cry = 0, cried = 0, sleep = s.Still ? 1 : 0;
            bool aloft = s.Is(FoeState.Hover), dive = s.Is(FoeState.Swoop);
            if (s.Is(FoeState.Sweep)) Timing(s, 3, out sweep, out swept);
            if (s.Is(FoeState.Cast)) Timing(s, 5, out cry, out cried);
            if (s.Is(FoeState.Notice)) { sleep = 1 - Rules.Ease(Rules.Clamp(s.Progress * 2, 0, 1)); cry = .6f * Sin(PI * Rules.Clamp(s.Progress * 1.4f - .4f, 0, 1)); }
            float down = s.Is(FoeState.Exposed) ? 1 : 0, dead = s.Dead, fly = aloft ? Rules.Ease(Rules.Clamp(s.Progress * 4, 0, 1)) : 0, dart = dive ? Rules.Ease(Rules.Clamp(s.Progress * 6, 0, 1)) : 0;
            float beat = Sin(t * 8.5f), wail = cried * Sin(s.Seconds * 52);
            g.Hip = V(0, -.08f - .1f * sleep + .05f * fly * -beat - .45f * down + .1f * dart, .14f * swept);
            g.Lean = .14f + .1f * go + .05f * fly + 1.02f * dart + .35f * down; g.Bend = .3f + .25f * sleep - .2f * cry + .3f * cried - .1f * sweep + .45f * swept - .15f * dart + .5f * down; g.Turn = .5f * sweep - .6f * swept;
            // His ears lead. The rest of him turns after them.
            g.Look = (.45f * Sin(t * 1.3f) + .2f * Sin(t * 3.1f)) * (1 - Max(dart, Max(cry, Max(cried, sleep)))); g.Cock = .3f * Sin(t * .9f) * (1 - dart); g.Nod = -.28f + .7f * sleep - .3f * cry - .45f * cried - .75f * dart + .5f * down;
            g.Jaw = .08f + .35f * cry + .85f * cried + .06f * wail + .45f * dart + .4f * swept;
            g.HandL = V(-.34f, -.02f, .3f); g.HandR = V(.34f, -.02f, .3f); g.PoleL = V(-.7f, -.7f, -.5f); g.PoleR = V(.7f, -.7f, -.5f);
            g.Walk(f, s, .85f, 1.2f, .08f);
            g.Breathe(s, 1.6f, .025f);
            float spread = Max(Max(fly, dart), Max(cry, Max(cried, down * .8f)));
            // Folded like a cloak, or thrown out as wide as they go.
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 hand = side < 0 ? g.HandL : g.HandR;
                hand = To(hand, V(side * .16f, .2f, .42f), sleep);
                hand = To(hand, V(side * .88f, .28f + .42f * beat, .05f), fly); hand = To(hand, V(side * .74f, .3f, -.36f), dart);
                hand = To(hand, V(side * .92f, .4f + .02f * wail, .12f), Max(cry, cried)); hand = To(hand, V(side * .86f, -.55f, .3f), down);
                if (side > 0) hand = To(To(hand, V(.85f, .42f, -.3f), sweep), V(-.2f, -.25f, .85f), swept);
                if (side < 0) g.HandL = hand; else g.HandR = hand;
            }
            if (aloft || dive) { g.FootL = V(0, .24f - .1f * dart, -.14f - .75f * dart); g.FootR = V(0, .2f - .1f * dart, -.2f - .75f * dart); g.ToeL = g.ToeR = .8f + .5f * dart; }
            g.Pose(f, b, s);
            Quaternion trunk = b[Man.Chest].Turn;
            for (int k = 0; k < 2; k++)
            {
                int side = k == 0 ? -1 : 1, hand = k == 0 ? Man.HandL : Man.HandR, first = FoesForms.Fingers + k * 4, hem = FoesForms.Hems + k * 4;
                float open = spread, flap = fly * Cos(t * 8.5f) * .5f - .5f * dart;
                if (side > 0) open = Max(open, Max(sweep, swept * .85f));
                open = Max(open * (1 - dead), .1f + .06f * Sin(t * 1.9f + k) + .1f * go);
                Vector3 wrist = b[hand].At;
                for (int i = 0; i < 4; i++)
                {
                    int me = Math.Min(i, 2);
                    Vector3 rest = i == 3 ? Y : Vector3.Normalize(FoesForms.Finger(default, side, me, 1));
                    float fan = Mix(.1f + .1f * (2 - me), 1.72f - .55f * me, open), back = Mix(.3f - .14f * me, .12f + .1f * me, open) + .7f * dart - .3f * swept * (side > 0 ? 1 : 0);
                    Vector3 way = V(side * Sin(fan), -Cos(fan) + flap * Sin(fan), -back);
                    if (i == 3) way = V(-side * .1f, .8f, .6f);
                    Vector3 face = To(V(side, 0, .15f), V(0, 0, 1) + Y * flap * .6f, open);
                    way = Vector3.Normalize(Vector3.Transform(way, trunk)); face = Vector3.Transform(face, trunk);
                    // On the ground the tips slide over it.
                    float far = me == 0 ? 1.3f : me == 1 ? 1.15f : .95f;
                    if (i < 3 && !aloft && !dive && wrist.Y + way.Y * far < .06f) { way.Y = (.06f - wrist.Y) / far; way = Vector3.Normalize(V(way.X, 0, way.Z) + V(side * .001f, 0, -.001f)) * Sqrt(Max(.02f, 1 - Min(.98f, way.Y * way.Y))) + Y * Max(-.99f, way.Y); }
                    b[first + i] = new Bone(wrist, Aim(rest, Z, way, face));
                }
                Vector3 tipRest = FoesForms.Finger(j[hand], side, 2, 1), foot = b[Man.Pelvis].Out(V(side * .24f, .5f, -.1f) - j[Man.Pelvis]), tip = b[first + 2].Out(tipRest - j[hand]);
                for (int i = 0; i < 4; i++)
                {
                    float u = (i + 1) / 5f;
                    Vector3 sag = V(0, .14f * Sin(PI * u) * open, -(.16f + .1f * Sin(t * 2 + i)) * Sin(PI * u) * (1 - open));
                    b[hem + i] = new Bone(To(tip, foot, u) + sag, b[Man.Pelvis].Turn);
                }
                float listen = .35f * Sin(t * 2.7f + k * 2) * (1 - sleep) + .3f * Sin(t * 7 + k) * (1 - spread) * .3f;
                Carry(f, b, FoesForms.Ears + k, Man.Head, Q(.7f * dart + .5f * cried - .15f * listen + .5f * sleep, side * listen, -side * (.1f * listen - .3f * cry)));
            }
        }
    }
}
