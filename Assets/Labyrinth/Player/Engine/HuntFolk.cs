using System;
using System.Collections.Generic;
using Labyrinth.Audio;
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
        readonly VoiceObservation[] voices = new VoiceObservation[(int)Person.Count];
        VoiceObservation provisioner;
        readonly RunPlan plan;
        readonly IIsland island;
        readonly Crowd crowd;
        readonly SpearSpace walls;
        readonly Mesh[] chattels;
        readonly DayLife.Held[] held = new DayLife.Held[DayLife.Most];
        readonly Material surface;
        readonly Mesh cudgel, ember, spear;
        readonly Dictionary<int, Standing> shown = new Dictionary<int, Standing>();
        readonly List<Standing> spare = new List<Standing>();
        readonly List<int> gone = new List<int>();

        public HuntFolk(HuntCast cast, RunPlan plan, IIsland island, SpearSpace walls, Crowd crowd,
                        Material surface, Mesh[] chattels, Mesh cudgel, Mesh ember, Mesh spear)
        {
            this.cast = cast; this.plan = plan; this.island = island; this.walls = walls;
            this.chattels = chattels; this.spear = spear;
            this.crowd = crowd; this.surface = surface; this.cudgel = cudgel; this.ember = ember;
        }

        public SoundContact Voice(PlaySnapshot view, in PlayContact call)
        {
            var person = RunStory.VoiceOwner(call.Source);
            if (person != Person.Count) return voices[(int)person].Speak(view, call, cast);
            if ((uint)(call.Source - RunStory.FirstRival) < cast.RivalVoice.Length)
                return provisioner.Speak(view, call, cast);
            return VoiceObservation.Sound(view, call);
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

        void Show(Standing figure, BodyInput input, in ViewFrame frame, float dt, ContactShade shade, HuntScene scene = null, Ware food = Ware.None)
        {
            input.Wind = frame.Wind;
            input.Rain = frame.Rain;
            var pose = figure.Motion.Step(input, dt);
            figure.View.Wear(figure.Motion.Clothing(figure.Outfit));
            figure.View.Show(pose, new Vector3(frame.Eye.X, frame.Height, frame.Eye.Z));
            if (food != Ware.None) scene.Bundle(food, HuntScavenger.Held(pose, food));
            if (input.Work.Seller.HasValue && (frame.Eye - input.Position).Squared < 25 * 25)
            {
                var draw = new RenderParams(surface)
                {
                    receiveShadows = true, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On,
                    lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off
                };
                int n = DayLife.Have(pose, input, figure.Motion.Height, held);
                for (int i = 0; i < n; ++i)
                    Graphics.RenderMesh(draw, chattels[(int)held[i].What], 0, HuntScene.Convert(held[i].At));
            }
            shade.Foot(pose.LeftFoot.Sole, pose.LeftFoot.Forward, pose.LeftFoot.Normal, pose.LeftFoot.Pressure);
            shade.Foot(pose.RightFoot.Sole, pose.RightFoot.Forward, pose.RightFoot.Normal, pose.RightFoot.Pressure);
        }

        public void Show(in ViewFrame frame, float dt, ContactShade shade, IReadOnlyList<PlayContact> contacts, HuntScene scene)
        {
            var view = frame.Current;
            var run = view.Hunt;
            var prior = frame.Previous;
            // A new expedition can use a different set of addresses.
            var last = prior.Run == view.Run && prior.HuntPlan == view.HuntPlan ? prior.Hunt : null;
            int ticks = last == null ? 0 : (int)(view.Tick - prior.Tick);
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                var spot = plan.Spots[i];
                if (spot.Kind != SpotKind.Person || (spot.At - frame.Eye).Squared > Near * Near) continue;
                var who = (Person)spot.Arg;
                if (!run.Present(i)) continue;
                bool home = who == Person.Sedge && plan.Hut != null;
                var cart = plan.Keeper(spot);
                Point at = home || cart != null ? run.Address(spot, out _) : spot.PersonAt;
                var clothes = cast.People[(int)who];
                int customer = CounterWork.Customer(spot, i, clothes.Shape.Height, view, walls);
                var support = spot.AtCounter || cart != null ? new FootSupport(at, spot.Y) : FootSupport.Ground(island, at);
                Point visitor = customer < 0 ? default : view.Crew[customer].Position - at;
                bool speaking = customer >= 0 && run.Crew[customer].Speaker == i;
                float voice = voices[spot.Arg].Observe(view, who, frame.Seconds, contacts);
                var figure = Get(i, clothes, who == Person.Issa ? spear : null);
                var input = cart != null ? CartWork.Observe(island, figure.Motion, cart,
                    last?.Spots[i] ?? run.Spots[i], run.Spots[i], ticks, frame.Alpha,
                    view.Clock, frame.Seconds, run.Surge, visitor, speaking, voice) :
                    home ? CounterWork.AtHome(plan.Hut, last?.Host ?? run.Host, run.Host,
                        ticks, frame.Alpha, frame.Seconds, visitor, speaking, voice) :
                    CounterWork.Observe(spot, clothes.Shape.Identity, frame.Seconds, support, support, visitor, speaking, voice);
                // Her outfit can be handed straight from the quay to the
                // company. Reserve the same weapon mount in both roles.
                Show(figure, input, frame, dt, shade);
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
                var kind = mate >= 0 && f.Kind == FoeKind.Porter ? run.Party[mate].Kind : MateKind.None;
                if (kind != MateKind.None) outfit = cast.Mates[(int)kind];
                if (f.Home == RunPlan.QuayWatch) outfit = cast.Mates[(int)MateKind.Friend];
                var challenger = plan.Challenger(f);
                if (challenger != Person.Count) outfit = cast.People[(int)challenger];
                float sink = f.Alive ? 0 : Rules.Ease((f.Timer - FoeMotion.Remains * .6f) / (FoeMotion.Remains * .4f)) * .6f;
                var support = FootSupport.Ground(island, at);
                var input = new BodyInput(at, y - sink, yaw, f.Alive ? velocity : default, support, support)
                {
                    Life = f.Alive ? Condition.Awake : Condition.Down,
                    Gaze = f.Target >= 0 ? view.Crew[f.Target].Position - at : Point.Forward(yaw) * 5,
                    Fatigue = f.State == FoeState.Stunned ? 1 : 0
                };
                float left = f.Timer + 1 - frame.Alpha;
                if (f.Alive && challenger != Person.Count)
                    input.Speaking = voices[(int)challenger].Observe(view, challenger, frame.Seconds, contacts);
                if (Scavenger.Is(f) && plan.Supply != null)
                {
                    var traveller = Get(1000 + i, outfit, cudgel);
                    HuntScavenger.Observe(island, traveller.Motion, plan, run, i, frame.Alpha, ref input, before?.Minds[i].Clock ?? 0);
                    input.Speaking = provisioner.Rival(view, i, frame.Seconds, contacts);
                    Show(traveller, input, frame, dt, shade, scene, run.Minds[i].Loot);
                    continue;
                }
                if (f.Alive && kind > MateKind.Bram)
                {
                    var space = kind == MateKind.Issa ? walls.AroundCompanion(frame, i, at, y) : null;
                    HuntCompanion.Observe(ref input, run, i, kind, frame.Alpha, space, scene.Torso(run.Minds[i].Step));
                    var who = Mates.Card(kind).Who;
                    if (who != Person.Count) input.Speaking = voices[(int)who].Observe(view, who, frame.Seconds, contacts);
                }
                else if (f.Alive && sling)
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
                Mesh hand = kind == MateKind.Issa ? spear : sling ? ember : cudgel;
                Show(Get(1000 + i, outfit, hand), input, frame, dt, shade);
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
