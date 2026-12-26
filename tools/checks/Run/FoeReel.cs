using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.Simulation;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        // Lets one foe loose. The Hunter keeps the solver's body, the others their own.
        internal void Loose(int index, Foe f)
        {
            run.Foes[index] = f;
            run.Minds[index] = default;
            if (index == HunterIndex) bodies[(int)BodyId.Hunter] = new Body(f.At, f.Y + .02f, f.Yaw, support: Support.Ground);
        }
    }
}

namespace Labyrinth.Checks.Run
{
    internal sealed partial class HuntTrials
    {
        // One tick of a meeting, for whoever wants to look at it.
        internal readonly struct Moment
        {
            internal readonly Foe Foe;
            internal readonly Mind Mind;
            internal readonly Vector3 Sailor;
            internal readonly float Ground;
            internal readonly bool Struck;
            readonly IIsland land;
            internal Moment(in Foe foe, in Mind mind, Vector3 sailor, IIsland island, bool struck)
            {
                Foe = foe; Mind = mind; Sailor = sailor; land = island;
                Ground = land.Sample(foe.At).Y; Struck = struck;
            }

            internal bool Show(FoeActor actor, in Foe previous, int tick) =>
                actor.Show(1, previous, Foe, Mind, Ground, 1, tick / (float)Rules.Hz, Rules.Seconds,
                    Sailor + new Vector3(0, 1.6f, 0), land: land);
        }

        // Somebody stands in a court and one foe comes for them. The authority
        // decides all of it. Nothing here is acted.
        internal List<Moment> Reel(FoeKind kind, Point sailor, Point from, int ticks)
        {
            using var g = Mount(start);
            var run = g.Hunt;
            float Floor(Point at) => MathF.Max(chart.First.Sample(at).Y, g.HuntPlan.Built.Footing(at, chart.First.Sample(at).Y + 1, run, 0, out _));
            g.Place(0, sailor, Floor(sailor));
            int i = kind == FoeKind.Hunter ? 0 : run.FoeCount - 1;
            g.Loose(i, new Foe
            {
                Kind = kind, State = FoeState.Chase, Timer = 180, Home = -1, Target = 0, At = from, Anchor = Foes.Boss(kind) || kind == FoeKind.Doorward ? sailor : from,
                Y = Floor(from), Yaw = (sailor - from).Yaw, Health = Foes.Card(kind).Health, Woken = true
            });
            var reel = new List<Moment>();
            for (int t = 0; t < ticks; t++)
            {
                run.Crew[0].Health = run.Crew[0].Most;
                Tick(g, look: run.Foes[i].At - g[0].Position, verb: Noisy(kind, t));
                bool struck = false;
                foreach (var e in g.Events) struck |= e.Kind == VoyageEventKind.Struck && e.Seat == 0;
                reel.Add(new Moment(run.Foes[i], run.Minds[i], new Vector3(g[0].Position.X, g[0].Y, g[0].Position.Z), chart.First, struck));
            }
            return reel;
        }

        // Where somebody waits in a court on the way in, and what comes at them from beyond it.
        internal (Point Sailor, Point From) Court(int nth)
        {
            var plan = game.HuntPlan;
            Point at = plan.Maze.Bays[plan.Way[nth]].At, step = plan.Maze.Bays[plan.Way[nth + 1]].At - at, side = step.Unit.Right;
            return (at - side, at + step * .55f - side * .5f);
        }

        // Where to begin, so that it still has a way to walk before it draws back.
        internal static int Cue(List<Moment> reel, int before, FoeState? how = null)
        {
            int blow = reel.FindIndex(m => how is FoeState one ? m.Foe.State == one : m.Foe.State is FoeState.Windup or FoeState.Sweep or FoeState.Slam or FoeState.Cast);
            return blow < 0 ? -1 : Math.Max(1, blow - before);
        }

        // The largest share of the body that is inside the person it fights, at
        // one moment, and how much further back it would have to be drawn to
        // leave them alone. The person is a post of sixteen centimetres.
        internal static (float Share, FoeState When, float Back) Within(FoeKind kind, List<Moment> reel)
        {
            var actor = new FoeActor();
            var worst = new float[13];
            var when = FoeState.Rest;
            for (int t = 1; t < reel.Count; t++)
            {
                var m = reel[t];
                if (!m.Show(actor, reel[t - 1].Foe, t)) break;
                if (Vector3.Distance(m.Sailor, actor.At) > actor.Flesh.Reach + 1.5f) continue;
                var ahead = Vector3.Transform(Vector3.UnitZ, actor.Turn);
                var inside = new int[worst.Length];
                foreach (ref readonly var c in actor.Flesh.Corners.AsSpan())
                {
                    Vector3 d = actor.At + Vector3.Transform(Flesh.Place(c, actor.Flesh.Joints, actor.Bones), actor.Turn) - m.Sailor;
                    if (d.Y < .2f || d.Y > 1.7f) continue;
                    for (int k = 0; k < inside.Length; k++, d -= ahead * .1f) if (d.X * d.X + d.Z * d.Z < .16f * .16f) inside[k]++;
                }
                for (int k = 0; k < worst.Length; k++)
                {
                    float share = inside[k] / (float)actor.Flesh.Corners.Length;
                    if (share <= worst[k]) continue;
                    worst[k] = share;
                    if (k == 0) when = m.Foe.State;
                }
            }
            int enough = Array.FindIndex(worst, x => x < .02f);
            return (worst[0], when, enough < 0 ? 9 : enough * .1f);
        }

        internal static float Nearest(List<Moment> reel) => reel.Min(m => new Vector2(m.Sailor.X - m.Foe.At.X, m.Sailor.Z - m.Foe.At.Z).Length());

        // What an eye would object to: feet that slip, a back that never bends
        // and a blow that arrives no faster than it was drawn back.
        internal static string Judge(FoeKind kind, List<Moment> reel, int from, int ticks)
        {
            var actor = new FoeActor();
            int[] feet = kind switch
            {
                FoeKind.Hound or FoeKind.Hunter or FoeKind.Rat => new[] { Cat.FrontL + 2, Cat.FrontR + 2, Cat.HindL + 2, Cat.HindR + 2 },
                FoeKind.Pilferer or FoeKind.Listener or FoeKind.Tethered or FoeKind.Doorward or FoeKind.Sentinel or FoeKind.Warden or FoeKind.BlindKing => new[] { Man.FootL, Man.FootR }, _ => null
            };
            var last = Array.Empty<Vector3>();
            float slip = 0, gone = 0, drawn = 0, struck = 0, low = 9, high = -9, walked = 0, stands = 0, up1 = 0, down1 = 0, drag = 0;
            int walking = 0;
            string states = "";
            for (int t = Math.Max(1, from - 40); t < Math.Min(reel.Count, from + ticks); t++)
            {
                var m = reel[t];
                if (!m.Show(actor, reel[t - 1].Foe, t)) return $"{kind} is not there";
                var now = Enumerable.Range(0, actor.Bones.Length).Select(actor.Joint).ToArray();
                if (t >= from && last.Length > 0)
                {
                    if (m.Foe.State != reel[t - 1].Foe.State || t == from) states += $" {m.Foe.State}@{(t - from) / (float)Rules.Hz:F1}";
                    float fast = Enumerable.Range(0, now.Length).Max(j => (now[j] - last[j]).Length()) * Rules.Hz;
                    if (m.Foe.State == FoeState.Windup) drawn = MathF.Max(drawn, fast);
                    if (m.Foe.State is FoeState.Strike or FoeState.Sweep or FoeState.Slam or FoeState.Cast) struck = MathF.Max(struck, fast);
                    float moved = (now[0] - last[0]).Length();
                    walked += moved;
                    // How far it leaves the floor in a blow, how deep it goes when its weight comes down,
                    // and whether any foot of it holds the ground meanwhile.
                    float tall = (actor.Bones.Length > 1 ? MathF.Min(now[0].Y, now[1].Y) : now[0].Y) - m.Ground;
                    if (m.Foe.State == FoeState.Windup && stands == 0) stands = tall;
                    if (m.Foe.State == FoeState.Strike) up1 = MathF.Max(up1, tall - stands);
                    if (m.Foe.State == FoeState.Recover)
                    {
                        down1 = MathF.Max(down1, stands - tall);
                        if (feet != null && reel[t - 1].Foe.State == FoeState.Recover) drag += feet.Min(k => new Vector2(now[k].X - last[k].X, now[k].Z - last[k].Z).Length());
                    }
                    if (feet != null && m.Foe.State is FoeState.Chase or FoeState.Prowl && moved > .005f)
                    {
                        // The best planted foot. Two may be in the air at a run, never sliding on the ground.
                        var down = feet.Where(k => actor.Bones[k].At.Y < actor.Flesh.Joints[k].Y + .02f).ToArray();
                        if (down.Length > 0) { slip += down.Min(k => new Vector2(now[k].X - last[k].X, now[k].Z - last[k].Z).Length()); gone += moved; walking++; }
                    }
                    if (actor.Bones.Length > 1)
                    {
                        Vector3 up = Vector3.Transform(Vector3.UnitY, Quaternion.Conjugate(actor.Bones[0].Turn) * actor.Bones[1].Turn);
                        float bend = MathF.Atan2(up.Z, up.Y); low = MathF.Min(low, bend); high = MathF.Max(high, bend);
                    }
                }
                last = now;
            }
            return $"{kind,-12} walks {walked,4:F1} m, {(walking == 0 ? "no feet to judge" : $"slips {100 * slip / MathF.Max(.01f, gone),3:F0} cm in a metre")}, back bends through {(high - low) * 57.3f,3:F0} degrees, draws back at {drawn,4:F1} m/s and strikes at {struck,4:F1}, rises {100 * up1:F0} and sinks {100 * down1:F0} cm, drags its feet {100 * drag:F0}, comes within {Nearest(reel):F2} m:{states}";
        }
    }
}
