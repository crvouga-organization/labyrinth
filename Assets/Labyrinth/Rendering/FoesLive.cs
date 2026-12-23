using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;
using Bone = Labyrinth.Rendering.Flesh.Bone;

namespace Labyrinth.Rendering
{
    public static class FoeMotion
    {
        // How long a fallen foe is still worth drawing, in ticks.
        public const int Remains = 150;
    }

    public static class FoeShelf
    {
        // Before the first maze is drawn. Without them nothing with foes loads.
        public static void Open(IngredientLibrary library) => FoesForms.Open(library.Load("foes"));
    }

    internal static partial class FoesForms
    {
        static readonly Flesh[] grown = new Flesh[(int)FoeKind.Count], distant = new Flesh[(int)FoeKind.Count];
        static Func<FoeKind, Flesh, Flesh> source;
        static object opened;

        // One body for each kind, for as long as the game runs.
        public static Flesh Grown(FoeKind kind) => Has(kind) ? grown[(int)kind] ??= Source(kind, null) : null;

        // For twenty metres and more. A third of the triangles.
        public static Flesh Distant(FoeKind kind) => Has(kind) ? distant[(int)kind] ??= Source(kind, Grown(kind)) : null;

        static Flesh Source(FoeKind kind, Flesh near) => (source ?? throw new InvalidOperationException("Nobody opened the foes."))(kind, near);

        // The game only reads bodies. They come with the content.
        internal static void Open(IngredientFamily baked)
        {
            if (opened == baked) return;
            if (baked.Runs.Count != FoesStock.Runs) throw new InvalidDataException("Other foes.");
            Take(baked, (kind, near) => near == null ? FoesStock.Near(run => baked.Runs[run], kind) : FoesStock.Far(run => baked.Runs[run], kind, near));
        }

        // A check or a study without the content grows them on the spot.
        internal static void Afresh() => Take(null, (kind, near) => near == null ? Make(kind) : Off(near));

        static void Take(object from, Func<FoeKind, Flesh, Flesh> bodies)
        {
            opened = from; source = bodies;
            Array.Clear(grown, 0, grown.Length); Array.Clear(distant, 0, distant.Length);
        }

        // Whatever may turn up in this run.
        public static IEnumerable<FoeKind> Cast(RunPlan plan)
        {
            var seen = new bool[(int)FoeKind.Count];
            void See(FoeKind kind)
            {
                if (seen[(int)kind]) return;
                seen[(int)kind] = true;
                // What a keeper calls to its side.
                if (kind == FoeKind.Rootmother) See(FoeKind.Briar);
                if (kind == FoeKind.PaleMother) See(FoeKind.FeverSac);
            }
            See(FoeKind.Rat); See(FoeKind.Hound);
            See(plan.Edition < 2 ? FoeKind.Warden : FoeKind.Hunter);
            See(plan.Boss);
            foreach (var den in plan.Lairs) See(den.Kind);
            if (plan.Edition > 1)
            {
                // By day and by night, from behind the hedge, on somebody's
                // errand and along the way out: RunIsland.cs and RunMazeFolk.cs.
                foreach (var den in plan.Walkers) See(den.Kind);
                foreach (var hide in plan.Ambushes) See(hide.Kind);
                foreach (var job in plan.Jobs) if (job.Card.Foes > 0) See(job.Card.Foe);
                See(plan.Card.Day); See(plan.Card.Night); See(FoeKind.Moth);
                for (int i = 0; i < plan.Maze.Bays.Count; i++)
                    if (plan.AreaOf(i) is AreaKind.Hedges) See(FoeKind.Briar);
                    else if (plan.AreaOf(i) is AreaKind.Halls or AreaKind.Clock) See(FoeKind.Sentinel);
            }
            for (int i = 0; i < seen.Length; i++) if (seen[i] && Has((FoeKind)i)) yield return (FoeKind)i;
        }

        // Reads them while the island loads, one body at a time. What cannot
        // turn up on this island stays in the content.
        public static IEnumerable<object> Prepare(RunPlan plan)
        {
            foreach (var kind in Cast(plan))
            {
                if (distant[(int)kind] != null) continue;
                Grown(kind);
                yield return null;
                Distant(kind);
                yield return null;
            }
        }
    }

    // One foe between two of the authority's ticks: its place, its pose, the
    // way from the last pose into the next, and the jolt of a blow that landed.
    internal sealed class FoeActor
    {
        public Flesh Flesh { get; private set; }
        public Bone[] Bones { get; private set; } = Array.Empty<Bone>();
        public Vector3 At { get; private set; }
        public Quaternion Turn { get; private set; }
        FoeKind kind;
        FoeState state;
        Bone[] from = Array.Empty<Bone>();
        int began, health;
        float mixed, walked, pace, jolt;
        Vector3 last, way;
        bool known;

        // How long each pose takes to give way to the next, in seconds.
        static float Blend(FoeState to) => to switch
        {
            FoeState.Strike => .05f, FoeState.Stunned => .08f, FoeState.Dead => .1f, FoeState.Rest or FoeState.Prowl => .3f, _ => .14f
        };

        public void Forget() => known = false;

        // False if there is nothing left of it to draw. Where it is and how far
        // it has walked are always kept. Its joints only move if they are seen to.
        public bool Show(int index, in Foe before, in Foe foe, in Mind mind, float ground, float alpha, float time, float dt, Vector3? prey, bool bend = true)
        {
            if (!foe.Alive && foe.Timer >= FoeMotion.Remains) { known = false; return false; }
            bool steady = before.Kind == foe.Kind && before.At.Distance(foe.At) < 2;
            Vector3 at = Lift(foe);
            if (steady) at = Vector3.Lerp(Lift(before), at, alpha);
            bool fresh = !known || kind != foe.Kind;
            if (fresh)
            {
                Flesh = FoesForms.Grown(foe.Kind);
                if (Flesh == null) return false;
                kind = foe.Kind; state = foe.State; began = foe.Timer; health = foe.Health;
                known = true; last = at; way = Vector3.UnitZ; walked = index * 1.7f; pace = jolt = 0; mixed = 1;
                Bones = new Bone[Flesh.Joints.Length]; from = new Bone[Bones.Length];
            }
            else if (foe.State != state)
            {
                state = foe.State; began = foe.Timer + 1;
                Array.Copy(Bones, from, Bones.Length);
                mixed = 0;
            }
            if (foe.Timer > began) began = foe.Timer;
            if (foe.Health < health && foe.Alive) jolt = Foes.Boss(kind) ? .3f : 1;
            health = foe.Health;

            var step = at - last;
            last = at; step.Y = 0;
            float moved = step.Length();
            if (moved < 2 && dt > 0)
            {
                // A longer stride at a run must not throw the feet into another
                // part of the step, so what lies behind it stretches as well.
                float was = Stretch();
                pace += (moved / dt - pace) * (1 - Exp(-12 * dt));
                walked = (walked * Stretch() / was + moved) % 1000;
                if (moved > .002f)
                {
                    var ahead = Vector3.Transform(step / moved, Quaternion.CreateFromYawPitchRoll(-foe.Yaw, 0, 0));
                    way = Vector3.Lerp(way, ahead, 1 - Exp(-14 * dt));
                }
            }

            // The card knows a common foe's timing, even for somebody who has just joined.
            var card = Foes.Card(kind);
            int span = began;
            if (!Foes.Boss(kind))
            {
                int due = state switch { FoeState.Windup => card.Windup, FoeState.Strike => card.Strike, FoeState.Recover => card.Recover, _ => 0 };
                if (due > 0 && (fresh || Math.Abs(due - began) < 5)) span = Math.Max(due, foe.Timer);
            }
            bool count = foe.Timer < 0; // a charge under way counts up to nothing
            float ticks = count ? foe.Timer - 1 + alpha : foe.Timer + 1 - alpha;
            float yaw = foe.Yaw;
            if (steady) yaw = before.Yaw + Angle(foe.Yaw - before.Yaw) * alpha;
            var stance = new Stance
            {
                Kind = kind, State = state, Ticks = ticks, Walked = walked, Pace = pace, Seconds = time,
                Progress = !foe.Alive ? (foe.Timer + alpha) / FoeMotion.Remains : count ? Rules.Clamp(1 + ticks / 26, 0, 1) : Rules.Clamp(1 - ticks / Math.Max(1, span), 0, 1),
                Drift = Atan2(way.X, way.Z), Phase = mind.Phase, Own = index * .618034f % 1, Lift = at.Y - ground < .3f ? 0 : at.Y - ground
            };
            if (prey is Vector3 p && foe.Alive)
            {
                Vector3 d = p - at;
                float flat = Sqrt(d.X * d.X + d.Z * d.Z);
                if (flat > .3f)
                {
                    stance.Look = Rules.Clamp(Angle(Atan2(d.X, d.Z) - yaw), -1.1f, 1.1f);
                    stance.Rise = Rules.Clamp(Atan2(d.Y - card.Height * .85f, flat), -.7f, .7f);
                }
            }
            if (mixed < 1) mixed = Min(1, mixed + dt / Blend(state));
            if (bend || fresh) FoesMotion.Pose(Flesh, stance, Bones);
            if (mixed < 1 && (bend || fresh))
            {
                float share = Rules.Ease(mixed);
                for (int i = 0; i < Bones.Length; i++)
                {
                    ref var to = ref Bones[i];
                    to.At = Vector3.Lerp(from[i].At, to.At, share);
                    to.Turn = Quaternion.Slerp(from[i].Turn, to.Turn, share);
                    to.Size = Vector3.Lerp(from[i].Size, to.Size, share);
                }
            }
            jolt = Max(0, jolt - dt * 5);
            float back = Rules.Ease(jolt);
            Turn = Quaternion.CreateFromYawPitchRoll(yaw, -.2f * back, .06f * back * (index % 2 == 0 ? 1 : -1));
            At = at - new Vector3(Sin(yaw), 0, Cos(yaw)) * (.07f * back + Behind(kind));
            return true;
        }

        // The authority keeps the middle of a foe clear of people. What goes on
        // four legs carries its head far in front of the middle of its body, so
        // it is drawn that much further back. "foes --reel" holds it to that.
        internal static float Behind(FoeKind kind) => kind switch { FoeKind.Hunter => .55f, FoeKind.Hound => .3f, _ => 0 };

        float Stretch() => kind switch
        {
            FoeKind.Hound or FoeKind.Hunter or FoeKind.Rat => Rig.Stretch(pace, true),
            FoeKind.Pilferer or FoeKind.Listener or FoeKind.Tethered or FoeKind.Crier or FoeKind.Doorward or FoeKind.Sentinel or FoeKind.Warden or FoeKind.BlindKing => Rig.Stretch(pace, false),
            _ => 1
        };

        // Where one of its joints is now, in the world.
        public Vector3 Joint(int joint) => At + Vector3.Transform(Bones[joint].At, Turn);

        static Vector3 Lift(in Foe f) => new Vector3(f.At.X, f.Y, f.At.Z);
        static float Angle(float a) => a - 2 * PI * Round(a / (2 * PI));
    }
}
