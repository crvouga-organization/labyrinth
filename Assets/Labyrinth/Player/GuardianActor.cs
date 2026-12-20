using System;
using System.Collections.Generic;
using System.Threading;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;
using static System.MathF;

namespace Labyrinth.Player
{
    // Owns only the soft tissue's response to an observation. Remember the
    // last delivered contact beyond the short snapshot history, even when
    // culled. Turning the camera can neither wake a voice nor silence it.
    internal sealed class GuardianActor
    {
        internal readonly GuardianHome Home;
        internal readonly GuardianSkin Near, Far;
        internal readonly float Bottom;
        readonly float bearing, center, radius;
        GuardianGesture from, to;
        GuardianCall call;
        PlayContact last;
        internal PlayContact Onset { get; private set; }
        bool ready, detailed;
        uint run;
        ulong tick;

        internal static GuardianActor[] Prepare(IIsland island, CancellationToken token,
                                                IReadOnlyList<Chunk> district = null)
        {
            var homes = Guardians.For(island);
            if (homes.Count == 0) return Array.Empty<GuardianActor>();
            var actors = new GuardianActor[homes.Count];
            for (int i = 0; i < homes.Count; ++i)
            {
                token.ThrowIfCancellationRequested();
                actors[i] = new GuardianActor(island, homes[i], district);
            }
            return actors;
        }

        internal GuardianActor(IIsland island, GuardianHome home, IReadOnlyList<Chunk> district = null)
        {
            Home = home;
            GuardianSkin.Bind(island, home, district, out Near, out Far);
            Bottom = Min(Near.Bottom, Far.Bottom);
            bearing = Home.Forward.Yaw;
            center = .5f * (Bottom + home.Y + home.Height);
            float dy = center - Bottom;
            radius = Sqrt(dy * dy + home.Radius * home.Radius);
        }

        GuardianGesture Aim(PlaySnapshot view)
        {
            var pose = Home.Observe(view);
            float turn = pose.Body.Yaw - bearing;
            turn = Atan2(Sin(turn), Cos(turn));
            float elevation = 0;
            if (pose.Mood != GuardianMood.Rest)
            {
                // Match only the visitor already selected by the observation.
                // Neither a spectator nor the local seat gets priority.
                for (int i = 0; i < view.Crew.Count; ++i)
                {
                    var p = view.Crew[i];
                    if (!p.Active || !p.Position.Equals(pose.Attention)) continue;
                    float dy = p.Y + 1.60f - Home.Mouth - .11f;
                    elevation = Clamp(Atan2(dy, p.Position.Distance(Home.At)), -.24f, .30f);
                    break;
                }
            }
            return new GuardianGesture
            {
                Phase = pose.Phase, Open = pose.Open, Watch = pose.Mood == GuardianMood.Rest ? 0 : 1,
                BodyYaw = turn * .77f, HeadYaw = turn * .96f, GazeYaw = turn, Elevation = elevation
            };
        }

        void Observe(in ViewFrame frame)
        {
            var view = frame.Current;
            if (!ready || view.Run != run || view.Tick < tick)
            {
                last = default;
                call = default;
                run = view.Run;
                tick = frame.Previous.Tick;
                from = to = Aim(frame.Previous);
                ready = true;
            }
            if (tick == view.Tick) return;
            // Work at snapshot rate. The eyes dart first, followed by the
            // neck and finally the load-bearing stem. A skipped tick gets
            // its real elapsed time, never one step per display frame.
            float seconds = (view.Tick - tick) / (float)Hz;
            float Follow(float initial, float goal, float rate) => goal + (initial - goal) * Exp(-rate * seconds);
            from = to;
            to = Aim(view);
            to.GazeYaw = Follow(from.GazeYaw, to.GazeYaw, 29);
            to.HeadYaw = Follow(from.HeadYaw, to.HeadYaw, 10);
            to.BodyYaw = Follow(from.BodyYaw, to.BodyYaw, 5);
            to.Elevation = Follow(from.Elevation, to.Elevation, 12);
            to.Open = Follow(from.Open, to.Open, 6);
            to.Watch = Follow(from.Watch, to.Watch, 8);
            tick = view.Tick;
        }

        internal GuardianGesture React(in ViewFrame frame, IReadOnlyList<PlayContact> contacts)
        {
            Observe(frame);
            Onset = default;
            for (int i = 0; i < contacts.Count; ++i)
            {
                var hit = contacts[i];
                // The chart and home can be mounted on different runtimes.
                // Allow a few millimetres for the computed bearing.
                if (hit.Kind != ContactKind.Voice || hit.Source != Home.Source || hit.Tick > tick ||
                    (hit.At - Home.At).Squared > .005f * .005f) continue;
                if (hit.Tick < last.Tick || (hit.Tick == last.Tick && hit.Sequence <= last.Sequence)) continue;
                // One throat can sustain one phrase. Let a reply interrupt
                // an idle breath and a trade interrupt either, even across
                // several ordered contacts delivered in a single frame.
                var next = new GuardianCall(Home.Kind, hit.Loudness);
                if (next.Mood <= call.Mood && (hit.Tick - last.Tick) / (float)Hz < call.Seconds) continue;
                last = Onset = hit;
                call = next;
            }
            float alpha = frame.Previous.Tick == tick ? 1 : frame.Alpha;
            float Blend(float a, float b) => a + (b - a) * alpha;
            float behind = (tick - frame.Previous.Tick) * (1 - alpha);
            float phase = to.Phase - behind / Home.BreathTicks;
            float age = ((tick - last.Tick) - behind) / Hz;
            float speaking = Ease(age / .24f) * Ease((call.Seconds + .32f - age) / .49f);
            float unfurl = Blend(from.Open, to.Open);
            float body = Blend(from.BodyYaw, to.BodyYaw);
            return new GuardianGesture
            {
                Phase = phase - Floor(phase),
                Open = Max(unfurl, last.Loudness * speaking), Voice = call.Mouth(age), Intake = call.Intake(age),
                Offer = call.Mood == GuardianMood.Exchange ? speaking : 0,
                Watch = Blend(from.Watch, to.Watch),
                BodyYaw = body, HeadYaw = Blend(from.HeadYaw, to.HeadYaw),
                GazeYaw = Blend(from.GazeYaw, to.GazeYaw), Elevation = Blend(from.Elevation, to.Elevation),
                Wind = frame.Wind.Dot(Point.Forward(bearing + body).Right)
            };
        }

        internal GuardianSkin Show(in ViewFrame frame, IReadOnlyList<PlayContact> contacts, float diagonalCosine)
        {
            var action = React(frame, contacts);
            Point d = Home.At - frame.Eye;
            float y = center - frame.Height;
            float square = d.Squared + y * y;
            if (square > 96 * 96) return null;
            // One radius for the closest possible corner and one for
            // the change of range. Stay conservative when inside the crown.
            float depth = d.Dot(Point.Forward(frame.Yaw)) * Cos(frame.Pitch) + y * Sin(frame.Pitch) + 2 * radius;
            if (depth < 0 || depth * depth < square * diagonalCosine * diagonalCosine) return null;
            detailed = square < (detailed ? 18 * 18 : 15 * 15);
            var skin = detailed ? Near : Far;
            skin.Pose(action);
            return skin;
        }
    }
}
