using System;
using System.Numerics;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Player;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckQuietAttention()
        {
            var input = new BodyInput(default, 0, 0, default, default, default);
            var motion = new BodyMotion(BodyShape.Resident(7, 1.69f));
            var start = motion.Step(input, 0);
            var replay = motion.Copy();
            float lo = 1, hi = -1;
            int closed = 0, last = -2;
            bool different = false;
            int previous = 0;
            for (int frame = 1; frame <= 24 * 60; ++frame)
            {
                var p = motion.Step(input, 1f / 60);
                Require(p.Equals(replay.Step(input, 1f / 60)) && p.Blink >= 0 && p.Blink <= 1,
                        "idle eye movement failed checkpoint replay");
                float drift = MathF.Max(Vector3.Distance(p.LeftFoot.Sole, start.LeftFoot.Sole),
                                        Vector3.Distance(p.RightFoot.Sole, start.RightFoot.Sole));
                Require(drift < 0.000001f, "idle eye movement changed the stance");
                lo = MathF.Min(lo, p.EyeYaw);
                hi = MathF.Max(hi, p.EyeYaw);
                if (p.Blink < 0.9f) continue;
                if (frame != last + 1)
                {
                    if (closed >= 2 && Math.Abs(previous - (frame - last)) > 2) different = true;
                    previous = frame - last;
                    closed++;
                }
                last = frame;
            }
            Require(hi - lo > 0.12f && hi - lo < 0.30f && closed >= 3 && closed <= 10 && different,
                    "fixed stare, excessive gaze or metronomic blink");
        }

        static void CheckObservedTurn()
        {
            // Change the observed bearing at fixed support and replay the
            // same two speakers. No camera state is supplied to the pose.
            float worst = 0, pitchRange = 0;
            for (ulong id = 0; id < 8; ++id)
            {
                var shape = BodyShape.Resident(id, 1.74f);
                var input = new BodyInput(default, 0, 0, default, default, default);
                var a = new BodyMotion(shape);
                a.Step(input, 0);
                var b = a.Copy();
                float lo = 1, hi = -1;
                for (int i = 0; i < 480; ++i)
                {
                    input.Gaze = Point.Forward(0.63f);
                    var right = a.Step(input, 1f / 60);
                    input.Gaze = Point.Forward(-0.63f);
                    var left = b.Step(input, 1f / 60);
                    Require(right.LeftFoot.Sole == left.LeftFoot.Sole && right.RightFoot.Sole == left.RightFoot.Sole &&
                            right.Blink == left.Blink, "turn changed support or blink clock");
                    if (i < 20) continue;
                    float error = MathF.Max(MathF.Abs(left.EyeYaw + 0.63f), MathF.Abs(right.EyeYaw - 0.63f));
                    worst = MathF.Max(worst, error);
                    lo = MathF.Min(lo, right.EyePitch);
                    hi = MathF.Max(hi, right.EyePitch);
                    Require(MathF.Abs(right.EyeYaw - right.HeadYaw) < .5f && MathF.Abs(right.EyePitch - right.HeadPitch) < .3f,
                            "the eyes turned further than their sockets");
                }
                Require(hi - lo > 0.035f, "fixed stare at observed point");
                pitchRange = MathF.Max(pitchRange, hi - lo);
            }
            Require(worst < 0.12f && pitchRange < 0.2f, "gaze drift");
        }

        static void CheckGreeting()
        {
            var source = new Point(42, 31);
            var other = new Point(43, 33);
            var view = new PlaySnapshot
            {
                Run = 7, Tick = Rules.Hz, Crew = new[] { new Sailor { Online = true, Position = other } }
            };
            var person = new ActorPose(0, ActorKind.Resident, new PropPose(source, 0), default, other);
            var greeting = new PlayContact(view.Tick, 793, ContactKind.Voice, 0, source, 1.4f, 0.55f);
            var contacts = new[]
            {
                new PlayContact(view.Tick, 790, ContactKind.Voice, 1, source, 1.4f, 1),
                new PlayContact(view.Tick, 791, ContactKind.Voice, 0, other, 1.5f, 1),
                new PlayContact(view.Tick, 792, ContactKind.Foot, 0, source, 0, 1)
            };
            var pose = new VoiceObservation();
            Require(pose.Observe(view, person, 1.1, contacts) == 0, "answered another actor's call");
            contacts[0] = greeting;
            Require(pose.Observe(view, person, 1.1, contacts) == 0.55f, "missed the resident's greeting");
            var checkpoint = pose;
            var silent = Array.Empty<PlayContact>();
            var replying = new BodyMotion(BodyShape.Resident(7, 1.69f));
            var walking = replying.Copy();
            float nod = 0;
            for (int i = 0; i < 90; ++i)
            {
                float t = i / 60f;
                float mouth = pose.Observe(view, person, 1.1 + t, silent);
                Require(mouth == checkpoint.Observe(view, person, 1.1 + t, contacts) &&
                        MathF.Abs(mouth - 0.55f * CallShape.At(0.1f + t)) < 0.00001f,
                        "repeat packet or checkpoint changed the greeting");
                var travel = Point.Forward(0);
                var at = source + travel * t;
                var input = new BodyInput(at, 0, 0, travel, default, default) { Gaze = other - at };
                var a = walking.Step(input, 1f / 60);
                input.Speaking = mouth;
                var b = replying.Step(input, 1f / 60);
                nod = MathF.Max(nod, MathF.Abs(b.HeadPitch - a.HeadPitch));
                Require(a.Mouth == 0 && b.Mouth == mouth && a.Blink == b.Blink &&
                        a.LeftFoot.Sole == b.LeftFoot.Sole && a.RightFoot.Sole == b.RightFoot.Sole,
                        "reply moved the feet, reset the blink or lost the spoken accent");
            }
            Require(nod > 0.008f && nod < 0.04f, "missing or excessive speaking nod");
            Require(CallShape.At(0.37f) < 0.01f && CallShape.At(0.5f) == 1 && CallShape.At(0.88f) == 0,
                    "two-syllable greeting lost its rest, release or second accent");
            ++view.Run;
            Require(pose.Observe(view, person, 1.5, silent) == 0, "old voice followed into a new landing");
        }
    }
}
