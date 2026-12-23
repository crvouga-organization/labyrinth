using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Rendering;
using UnityEngine;

namespace Labyrinth.Player
{
    // Everybody a run adds who stands on two legs. Views are kept per
    // outfit and handed on, because cutting the mesh costs a frame.
    internal sealed class HuntFolk : IDisposable
    {
        const float Near = 52;

        sealed class Standing
        {
            public Outfit Outfit;
            public BodyMotion Motion;
            public BodyView View;
            public bool Seen;
        }

        readonly HuntCast cast;
        readonly RunPlan plan;
        readonly IIsland island;
        readonly Crowd crowd;
        readonly Material surface;
        readonly Mesh cudgel, ember;
        readonly Dictionary<int, Standing> shown = new Dictionary<int, Standing>();
        readonly List<Standing> spare = new List<Standing>();
        readonly List<int> gone = new List<int>();

        public HuntFolk(HuntCast cast, RunPlan plan, IIsland island, Crowd crowd, Material surface, Mesh cudgel, Mesh ember)
        {
            this.cast = cast; this.plan = plan; this.island = island;
            this.crowd = crowd; this.surface = surface; this.cudgel = cudgel; this.ember = ember;
        }

        Standing Get(int key, Outfit outfit, Mesh weapon)
        {
            if (shown.TryGetValue(key, out var figure) && figure.Outfit == outfit) { figure.Seen = true; return figure; }
            if (figure != null) spare.Add(figure);
            int found = spare.FindIndex(x => x.Outfit == outfit);
            if (found >= 0) { figure = spare[found]; spare.RemoveAt(found); }
            else figure = new Standing { Outfit = outfit, View = new BodyView(outfit, crowd, surface, weapon) };
            figure.Motion = new BodyMotion(outfit);
            figure.Seen = true;
            shown[key] = figure;
            return figure;
        }

        void Show(Standing figure, BodyInput input, in ViewFrame frame, float dt, ContactShade shade)
        {
            input.Wind = frame.Wind;
            input.Rain = frame.Rain;
            var pose = figure.Motion.Step(input, dt);
            figure.View.Show(pose, new Vector3(frame.Eye.X, frame.Height, frame.Eye.Z));
            shade.Foot(pose.LeftFoot.Sole, pose.LeftFoot.Forward, pose.LeftFoot.Normal, pose.LeftFoot.Pressure);
            shade.Foot(pose.RightFoot.Sole, pose.RightFoot.Forward, pose.RightFoot.Normal, pose.RightFoot.Pressure);
        }

        public void Show(in ViewFrame frame, float dt, ContactShade shade)
        {
            var view = frame.Current;
            var run = view.Hunt;
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var spot = plan.Spots[i];
                if (spot.Kind != SpotKind.Person || (spot.At - frame.Eye).Squared > Near * Near) continue;
                var who = (Person)spot.Arg;
                if (!run.Present(i)) continue;
                Point at = spot.At + spot.Facing * (who <= Person.Keeper ? -.12f : 0) + spot.Facing.Right * (who is Person.Peddler or Person.Quint ? -.25f : 0);
                bool speaking = false;
                Point gaze = spot.Facing * 4;
                float close = 7 * 7;
                for (int seat = 0; seat < Rules.Crew; seat++)
                {
                    var p = view.Crew[seat];
                    if (!p.Active) continue;
                    speaking |= run.Crew[seat].Speaker == i;
                    if ((p.Position - at).Squared >= close) continue;
                    close = (p.Position - at).Squared;
                    gaze = p.Position - at;
                }
                float turn = 0;
                if (close < 25)
                {
                    float d = gaze.Yaw - spot.Facing.Yaw;
                    turn = Rules.Clamp(MathF.Atan2(MathF.Sin(d), MathF.Cos(d)), -.6f, .6f);
                }
                var support = FootSupport.Ground(island, at);
                float t = (float)(frame.Seconds % 1000);
                var input = new BodyInput(at, spot.Y, spot.Facing.Yaw + turn, default, support, support)
                {
                    Life = Condition.Awake, Gaze = gaze,
                    Speaking = speaking ? .12f + .38f * MathF.Abs(MathF.Sin(t * 7.1f) * MathF.Sin(t * 2.3f + i)) : 0,
                    Cheer = speaking ? .7f : close < 25 ? .35f : 0
                };
                Show(Get(i, cast.People[(int)who], null), input, frame, dt, shade);
            }

            var before = frame.Previous.Hunt;
            for (int i = 0; i < run.FoeCount; i++)
            {
                var f = run.Foes[i];
                if (!Foes.Folk(f.Kind) || !f.Alive && f.Timer >= FoeMotion.Remains || (f.At - frame.Eye).Squared > Near * Near) continue;
                Point at = f.At, velocity = default;
                float y = f.Y, yaw = f.Yaw;
                if (before != null && i < before.FoeCount && before.Foes[i].Kind == f.Kind && before.Foes[i].At.Distance(f.At) < 1.5f)
                {
                    var pose = ViewFrame.Interpolate(new PropPose(before.Foes[i].At, before.Foes[i].Y, before.Foes[i].Yaw),
                        new PropPose(f.At, f.Y, f.Yaw), frame.Alpha);
                    if (view.Tick > frame.Previous.Tick) velocity = (f.At - before.Foes[i].At) * (Rules.Hz / (float)(view.Tick - frame.Previous.Tick));
                    at = pose.At; y = pose.Bottom; yaw = pose.Yaw;
                }
                bool sling = f.Kind == FoeKind.Acolyte;
                var card = Foes.Card(f.Kind);
                var outfit = sling ? cast.Acolytes[i % 2] : f.Kind == FoeKind.Rival ? cast.Rivals[i % 2] : cast.Mates[(int)MateKind.Bram];
                int mate = plan.Edition > 1 ? run.Mated(i) : -1;
                if (mate >= 0 && f.Kind == FoeKind.Porter) outfit = cast.Mates[(int)run.Party[mate].Kind];
                float sink = f.Alive ? 0 : Rules.Ease((f.Timer - FoeMotion.Remains * .6f) / (FoeMotion.Remains * .4f)) * .6f;
                var support = FootSupport.Ground(island, at);
                var input = new BodyInput(at, y - sink, yaw, f.Alive ? velocity : default, support, support)
                {
                    Life = f.Alive ? Condition.Awake : Condition.Down,
                    Gaze = f.Target >= 0 ? view.Crew[f.Target].Position - at : Point.Forward(yaw) * 5,
                    Fatigue = f.State == FoeState.Stunned ? 1 : 0
                };
                float left = f.Timer + 1 - frame.Alpha;
                if (f.Alive && sling)
                {
                    // The hand glows, and stays up, before it lets go.
                    if (f.State == FoeState.Windup) input.Spear = SpearMotion.Swing(Rules.Ease(1.6f * (1 - left / card.Windup)), 0);
                }
                else if (f.Alive && f.Kind == FoeKind.Rival || f.Alive && f.State == FoeState.Windup)
                {
                    float wound = f.State == FoeState.Windup ? Rules.Ease(1.4f * (1 - left / card.Windup)) : f.State == FoeState.Strike ? 1 : 0;
                    float drive = f.State == FoeState.Strike ? Rules.Clamp(1.3f * (1 - left / card.Strike), 0, 1) :
                        f.State == FoeState.Recover ? 1 - Rules.Ease(1.5f * (1 - left / card.Recover)) : 0;
                    input.Spear = SpearMotion.Swing(wound, drive);
                }
                Show(Get(1000 + i, outfit, sling ? ember : cudgel), input, frame, dt, shade);
            }

            foreach (var pair in shown)
            {
                if (!pair.Value.Seen) gone.Add(pair.Key);
                pair.Value.Seen = false;
            }
            foreach (int key in gone)
            {
                // Out of sight, not destroyed. The next one along may fit it.
                var figure = shown[key];
                shown.Remove(key);
                figure.View.Hide();
                spare.Add(figure);
            }
            gone.Clear();
        }

        public void Dispose()
        {
            foreach (var figure in shown.Values) figure.View.Dispose();
            foreach (var figure in spare) figure.View.Dispose();
            shown.Clear();
            spare.Clear();
        }
    }
}
