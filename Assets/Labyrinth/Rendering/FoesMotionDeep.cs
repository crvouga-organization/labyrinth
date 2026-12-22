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
        // Stalking, it goes low with its head level and each foot set down by
        // itself. When it has decided, it does not care who hears.
        static void Hunter(Flesh f, in Stance s, Bone[] b)
        {
            float wind = s.Wind, hit = s.Hit, t = s.Seconds + s.Own, slow = 1 - Rules.Clamp((s.Pace - 1.6f) / 2.4f, 0, 1);
            bool heed = s.Is(FoeState.Notice), stalk = s.Is(FoeState.Prowl);
            float low = (stalk ? .8f : heed ? .6f : .12f) * slow * (1 - wind) * (1 - hit);
            var g = new Gait { Stride = .95f, Bound = 1, Neck = .14f, Nod = .06f, Jaw = .08f, Tail = -.12f };
            g.Dive = -.24f * low - .4f * wind + .16f * hit; g.Drop = -.13f * low - .2f * wind + .16f * hit;
            g.Shift = V(0, .22f * hit, -.24f * wind + .22f * hit); g.Arch = .06f + .24f * wind - .32f * hit;
            g.Neck += .42f * low + .62f * wind - .5f * hit; g.Nod += -.4f * low - .52f * wind - .12f * hit;
            g.Jaw += .3f * wind + .8f * hit + .05f * Sin(t * 5) + (heed ? .12f : 0);
            // A growl goes through all of it before it jumps.
            g.Look = .24f * Sin(t * .8f) * low + .1f * Sin(s.Seconds * 27) * wind; g.Cock = heed ? .22f * Sin(t * 1.1f) : 0;
            g.Tail += -.35f * wind + .25f * hit;
            g.FrontL = V(-.03f, .24f * hit, .16f * wind + .5f * hit); g.FrontR = V(.03f, .32f * hit, .24f * wind + .44f * hit);
            g.HindL = V(0, .02f * hit, .06f * wind - .4f * hit); g.HindR = V(0, .02f * hit, .14f * wind - .32f * hit);
            if (s.Is(FoeState.Flee)) { g.Neck += .3f; g.Tail = .5f; g.Look = .5f * Sin(t * 2); }
            if (s.Still)
            {
                g.Dive = -.52f; g.Drop = -.52f; g.Neck = .7f; g.Nod = -.35f; g.Jaw = .02f; g.Tail = .4f; g.TailTurn = .9f; g.Look = .2f * Sin(t * .5f);
                g.FrontL.Z += .32f; g.FrontR.Z += .28f; g.HindL.Z += .3f; g.HindR.Z += .28f; g.Shift.Y += .012f * Sin(t * 1.3f);
            }
            Four(f, s, b, g);
            for (int i = 0; i < 3; i++)
            {
                Carry(f, b, FoesForms.Shafts + i, i == 1 ? Cat.Hips : Cat.Chest, Q(.05f * Sin(s.Walked * 4 + i)));
                b[FoesForms.Shafts + i].Size = Vector3.One * (s.Phase > i ? 1 : .001f);
            }
        }

        // Under the water only its back shows. Then the water rises, and it.
        static void Lurker(Flesh f, in Stance s, Bone[] b)
        {
            const int n = FoesForms.EelBones;
            float wind = s.Wind, t = s.Seconds + s.Own * 9, hit = s.Hit, out1 = s.Is(FoeState.Strike) ? 1 : 0, dead = s.Dead;
            float progress = s.Progress, stranded = s.State is FoeState.Recover or FoeState.Stunned ? 1 : 0, back = s.Is(FoeState.Flee) ? 1 : 0, under = 1 - Max(wind, Max(out1, Max(stranded, Max(back, dead > 0 ? 1 : 0))));
            Vector3 At(float u)
            {
                // Round in a ring just under the surface, one coil of it above.
                float a = t * .9f + u * 4.6f;
                Vector3 ring = V(Sin(a) * .52f, -.16f + .13f * Sin(a * 2 + t) + .05f * Sin(t * 1.7f), Cos(a) * .52f);
                Vector3 tail = V(Sin(u * 5 + t * 2) * .3f * (1 - u), -.6f, -.8f + .7f * u);
                float up = Rules.Ease(Rules.Clamp((u - .25f) / .75f, 0, 1));
                Vector3 rear = To(tail, V(.07f * Sin(t * 9) * u, -.3f + 1.4f * up, .3f * Sin(up * 2 * PI) * up - .42f * Sin(PI * up) + .1f * up), up);
                Vector3 fling = V(.1f * Sin(u * 5), -.35f + 1.05f * Sin(PI * Min(1, u * .82f + .1f)) - .15f * u, -1.7f + 2.2f * u);
                Vector3 lie = V((.24f * Sin(u * 6.5f + t * (stranded > 0 ? 5 : 1)) * (1 - .4f * u)) * (1 - .6f * dead), .11f - .35f * Rules.Clamp(1 - u * 3, 0, 1) + .1f * stranded * Pow(u, 6) * (1 + Sin(t * 7)), -1.45f + 1.75f * u);
                Vector3 at = ring * under + rear * wind;
                float rest = 1 - Min(1, under + wind);
                return at + (out1 > 0 ? To(rear, fling, Rules.Ease(Rules.Clamp(progress * 2.6f, 0, 1))) : lie) * rest;
            }
            // Even steps along whatever curve that is.
            var road = new Vector3[41];
            float whole = 0;
            for (int i = 0; i < road.Length; i++) { road[i] = At(i / 40f); if (i > 0) whole += (road[i] - road[i - 1]).Length(); }
            float reach = Min(whole, 2.05f), done = 0;
            int k = n - 1;
            Vector3 last = road[40], ahead = Vector3.Normalize(road[40] - road[38]);
            var spots = new Vector3[n];
            spots[k--] = last;
            for (int i = 39; i >= 0 && k >= 0; i--)
            {
                float step = (road[i + 1] - road[i]).Length();
                while (k >= 0 && done + step >= reach / (n - 1) * (n - 1 - k)) { float u = (reach / (n - 1) * (n - 1 - k) - done) / Max(1e-5f, step); spots[k--] = To(road[i + 1], road[i], u); }
                done += step;
            }
            for (; k >= 0; k--) spots[k] = spots[k + 1] * 2 - spots[k + 2];
            Vector3 beside = X;
            for (int i = 0; i < n; i++)
            {
                Vector3 way = i + 1 < n ? spots[i + 1] - spots[i] : ahead, on = Vector3.Normalize(way);
                // Carried along from the tail, so that it bends and never twists.
                beside = i == 0 ? Vector3.Cross(Y, on) : beside - on * Vector3.Dot(beside, on);
                beside = beside.LengthSquared() < 1e-4f ? X : Vector3.Normalize(beside);
                b[i] = new Bone(spots[i] - Y * s.Sink * .4f, Aim(Z, X, way, beside)) { Size = V(1, 1, i + 1 < n ? way.Length() / .2f : 1) };
            }
            // The head keeps its eyes, if it had any, on where you walked last.
            float nod = -.35f * wind + .3f * hit;
            b[n - 1].Turn = Quaternion.Normalize(Quaternion.Slerp(b[n - 1].Turn, Q(nod + .35f * wind), .7f * wind) * Q(nod));
            Carry(f, b, n, n - 1, Q(.06f + .75f * wind + .95f * out1 + stranded * (.4f + .3f * Sin(t * 7)) + .3f * dead));
        }

        static void Crawler(Flesh f, in Stance s, Bone[] b)
        {
            float wind = s.Wind, hit = s.Hit, dead = s.Dead, t = s.Seconds + s.Own * 9, go = Rules.Clamp(s.Pace / 1, 0, 1), leap = s.Is(FoeState.Leap) ? 1 : 0;
            bool wall = s.Lift > 1 && leap == 0;
            float hang = wall ? 1 : leap * (1 - Rules.Ease(Rules.Clamp(s.Progress * 1.4f, 0, 1))), reel = s.Dizzy;
            // Head down against the stone, or flat on the floor.
            Quaternion turn = Q(hang * PI / 2 + leap * (1 - hang) * .1f, 0, dead * 2.7f + .1f * reel * Sin(t * 7));
            Vector3 mid = V(0, .33f * (1 - hang), -.36f * hang);
            Bone frame = new Bone(mid, turn);
            float crouch = -.1f * wind * (wall ? -.9f : 1) + .02f * Sin(t * 2.1f) - .05f * hit;
            Vector3 Out(Vector3 p) => frame.Out(p - V(0, .33f, 0));
            Quaternion body = turn * Q(.12f * wind - .1f * hit, .05f * Sin(s.Walked * 7) * go);
            b[FoesForms.Bug.Body] = new Bone(Out(V(0, .33f + crouch + dead * .1f, -.07f * wind + .08f * hit)), body);
            Carry(f, b, FoesForms.Bug.Head, FoesForms.Bug.Body, Q(-.25f * wind + .15f * hit, .25f * Sin(t * 1.3f) * (1 - wind)));
            Carry(f, b, FoesForms.Bug.Rear, FoesForms.Bug.Body, Q(.08f * Sin(t * 1.7f) - .55f * wind * (wall ? .5f : 1)));
            float snap = wind * (.5f + .3f * Sin(s.Seconds * 40)) + .1f * Sin(t * 3) - .3f * hit;
            Carry(f, b, FoesForms.Bug.FangL, FoesForms.Bug.Head, Q(0, -snap)); Carry(f, b, FoesForms.Bug.FangR, FoesForms.Bug.Head, Q(0, snap));
            for (int i = 0; i < 6; i++)
            {
                int a = FoesForms.Bug.Legs + i * 3, side = i % 2 == 0 ? -1 : 1;
                Vector3 tip = f.Joints[a + 2], hip = b[FoesForms.Bug.Body].Out(f.Joints[a] - f.Joints[FoesForms.Bug.Body]);
                // Three feet always hold on.
                Vector3 step = Step(s.Walked, .62f, .55f, (i + i / 2) % 2 * .5f, .13f, out _) * go;
                Vector3 to = Out(tip + step);
                if (i < 2 && wind > 0) to = To(to, b[FoesForms.Bug.Body].Out(V(side * .3f, .42f, .42f)), wind); // the front pair goes up
                if (leap > 0) to = To(to, b[FoesForms.Bug.Body].Out(V(tip.X * 1.05f, -.24f, tip.Z * 1.2f + .16f)), .85f);
                if (dead > 0) to = To(to, b[FoesForms.Bug.Body].Out(V(side * .16f, -.34f, f.Joints[a].Z)), dead);
                Vector3 rest = f.Joints[a + 1] - f.Joints[a], out1 = Vector3.Normalize(V(rest.X, 0, rest.Z));
                Reach(b, f.Joints, a, a + 1, a + 2, hip, to, Vector3.Transform(Y + out1 * .3f, body), Vector3.Normalize(Y + out1 * .3f));
                b[a + 2] = new Bone(to, b[a + 1].Turn);
            }
            for (int i = 0; s.Sink > 0 && i < b.Length; i++) b[i].At.Y -= s.Sink * .3f;
        }

        static void FeverSac(Flesh f, in Stance s, Bone[] b)
        {
            float t = s.Seconds + s.Own * 9, go = Rules.Clamp(s.Pace / 1, 0, 1), dead = s.Dead;
            // It fills, faster and faster, and then there is nothing left to fill.
            float full = s.Is(FoeState.Windup) ? s.Progress * s.Progress : 0, throb = Sin(s.Seconds * (4 + 22 * full)) * (.02f + .05f * full), burst = s.Is(FoeState.Strike) || dead > 0 ? 1 : 0;
            float size = 1 + .55f * full + throb, waddle = Sin(s.Walked * 7);
            if (burst > 0) size = Mix(1.5f, .42f, Rules.Clamp(dead > 0 ? s.Progress * 14 : s.Progress * 2, 0, 1));
            if (s.Is(FoeState.Recover)) size = Mix(.42f, .8f, s.Progress);
            Vector3 at = f.Joints[0] + V(.05f * waddle * go, .04f * Abs(waddle) * go - .05f * full - .24f * dead - s.Sink * .4f, 0);
            b[0] = new Bone(at, Q(.1f * go + .05f * Sin(t * 1.7f), 0, .12f * waddle * go + .06f * Sin(t * 1.3f))) { Size = V(size, 1 + (size - 1) * .75f, size) };
            Carry(f, b, 1, 0, Q(.12f * Sin(t * 2.1f), 0, .14f * Sin(t * 1.6f + 1) - .1f * waddle * go));
            b[1].Size = Vector3.One * (1 + .7f * full - .3f * burst);
            for (int i = 0; i < FoesForms.SacLegs; i++)
            {
                int hip = 2 + i * 2;
                Vector3 from = b[0].Out(f.Joints[hip] - f.Joints[0]), to = f.Joints[hip + 1] + Step(s.Walked, .42f, .6f, i * .4f, .08f, out _) * go;
                to.Y = Max(.02f, to.Y) - s.Sink * .3f;
                Quaternion lean = Aim(f.Joints[hip + 1] - f.Joints[hip], Y, to - from, Y);
                b[hip] = new Bone(from, lean); b[hip + 1] = new Bone(to, lean);
            }
        }

        // Asleep, it is a coffer. Almost.
        static void FalseCoffer(Flesh f, in Stance s, Bone[] b)
        {
            float wind = s.Wind, hit = s.Hit, dead = s.Dead, t = s.Seconds + s.Own * 9, go = Rules.Clamp(s.Pace / 1.2f, 0, 1);
            float up = s.State is FoeState.Rest or FoeState.Prowl && s.Pace < .1f ? 0 : s.Is(FoeState.Notice) ? s.Ease : 1 - dead, chew = Max(0, Sin(t * 6)) * .16f * up;
            float breath = up == 0 && dead == 0 ? .035f * Pow(Max(0, Sin(t * .8f)), 4) : 0, waddle = Sin(s.Walked * 6);
            Vector3 at = V(.05f * waddle * go, .2f * up + .03f * Abs(waddle) * go - .1f * wind + .16f * hit - s.Sink * .4f, -.16f * wind + .28f * hit);
            b[0] = new Bone(at, Q(-.3f * wind + .42f * hit - .06f * up, .08f * waddle * go, .09f * waddle * go + .08f * s.Dizzy * Sin(t * 5)));
            float open = breath + up * (.3f + chew) + .75f * wind + .1f * hit + (s.Dizzy + dead) * .5f;
            if (s.Is(FoeState.Strike)) open = Mix(1.1f, .12f, Rules.Clamp(s.Progress * 2.2f - .3f, 0, 1));
            Carry(f, b, FoesForms.Box.Lid, 0, Q(-open));
            // The tongue tastes the air first.
            float lick = Max(up * .55f, Max(wind, hit)) * (1 - dead * .5f);
            Quaternion last = b[0].Turn;
            Vector3 root = b[0].Out(f.Joints[2] - f.Joints[0]);
            for (int i = 0; i < FoesForms.Box.Bones; i++)
            {
                Quaternion turn = last * Q(i == 0 ? -.55f * lick : (.28f - .5f * wind) * lick, (.35f * Sin(t * 2.6f - i) + .2f * Sin(t * 5 - i)) * lick);
                b[2 + i] = new Bone(root, turn) { Size = V(.6f + .4f * lick, .6f + .4f * lick, .35f + 1.25f * lick + .5f * hit) };
                if (i + 1 < FoesForms.Box.Bones) root = b[2 + i].Out(f.Joints[3 + i] - f.Joints[2 + i]);
                last = turn;
            }
            float show = Rules.Clamp(up * 3, 0, 1);
            if (dead > 0) show = 1;
            for (int i = 0; i < 4; i++)
            {
                int a = FoesForms.Box.Arms + i * 3, side = i % 2 == 0 ? -1 : 1;
                Vector3 from = b[0].Out(f.Joints[a] - f.Joints[0]), to = f.Joints[a + 2] + Step(s.Walked, .7f, .58f, (i == 0 || i == 3 ? 0 : .5f) + i * .05f, .12f, out _) * go + V(side * .15f * dead, 0, 0);
                if (i < 2) to += V(side * .06f, .3f, .2f) * wind + V(-side * .1f, .05f, .34f) * hit;
                to = To(V(from.X, .04f, from.Z), to, show);
                to.Y -= s.Sink * .3f;
                Vector3 rest = f.Joints[a + 1] - f.Joints[a], bend = Vector3.Normalize(V(side, 1.2f, 0));
                Vector3 end = Reach(b, f.Joints, a, a + 1, a + 2, from, to, bend, bend);
                b[a + 2] = new Bone(end, Q(.4f * wind * (i < 2 ? -1 : 0)));
                for (int k = 0; k < 3; k++) b[a + k].Size = Vector3.One * Max(.001f, show);
            }
        }
    }
}
