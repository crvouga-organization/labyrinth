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
            // Retain the direction of a turn across the back of the head.
            // Include the two floats just inside and outside a half turn.
            foreach (float angle in new[] { .000001f, .012f, 1.4f, MathF.BitDecrement(MathF.PI),
                                           MathF.PI, MathF.BitIncrement(MathF.PI), 6.21f, 8 * MathF.PI + .37f })
                foreach (float arc in new[] { angle, -angle })
                {
                    float before = MathF.Atan2(MathF.Sin(arc), MathF.Cos(arc));
                    float turn = BodyMotion.Delta(arc);
                    Require(MathF.Abs(before - turn) < .000001f && MathF.Abs(turn) <= MathF.PI &&
                            (angle >= MathF.PI || turn == arc), "gaze changed its short turn");
                }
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

        // Play the measured pause as a familiar listener, and at the
        // identical pace with no question. An acknowledgement is not speech.
        static void CheckListening(IIsland map, int id, float height, Point at, Point other, int delay)
        {
            float low = 1, high = 0, reach = 0;
            foreach (int hz in new[] { 30, 60, 120 })
            {
                float yaw = (other - at).Yaw, drop = 0, gesture = 0;
                var shape = BodyShape.Resident(Rules.Stream(map.Seed, (ulong)id), height);
                var calm = new BodyMotion(shape);
                var ready = new BodyMotion(shape);
                ActorPose Phase(int tick) => new ActorPose(id, ActorKind.Resident, new PropPose(at, 0, yaw),
                    default, other, phase: tick > 0 && tick < delay ? tick / (float)delay : 0, pose: DayLife.Greeting);
                int n = hz / Rules.Hz;
                for (int i = -hz; i <= delay * n + hz; ++i)
                {
                    int tick = i / n;
                    var input = new BodyInput(at, 0, yaw, default, default, default) { Gaze = other - at };
                    var prior = input;
                    DayLife.Observe(map, Phase(0), ref prior);
                    DayLife.Observe(map, Phase(tick + 1), ref input, Phase(tick), (i % n) / (float)n);
                    var a = calm.Step(prior, 1f / hz);
                    var b = ready.Step(input, 1f / hz);
                    float dip = a.HeadPitch - b.HeadPitch;
                    float shift = MathF.Max(Vector3.Distance(a.LeftArm.Hand, b.LeftArm.Hand),
                                            Vector3.Distance(a.RightArm.Hand, b.RightArm.Hand));
                    drop = MathF.Max(drop, dip);
                    gesture = MathF.Max(gesture, shift);
                    Require(dip >= -.0001f && a.Mouth == 0 && b.Mouth == 0 && a.Blink == b.Blink &&
                            a.LeftFoot.Sole == b.LeftFoot.Sole && a.RightFoot.Sole == b.RightFoot.Sole,
                            "listening changed the feet, blink or voice");
                    if (i == delay * n + hz) Require(dip < .0001f && shift < .0001f, "a nod persisted after the answer");
                }
                low = MathF.Min(low, drop);
                high = MathF.Max(high, drop);
                reach = MathF.Max(reach, gesture);
                Require(drop > .035f && drop < .086f && gesture > .015f && gesture < .115f,
                        $"unreadable or exaggerated nod {drop:F4} rad and {gesture:F4} m at {hz} Hz");
            }
            Console.WriteLine($"Listening at 30/60/120 Hz, nod {low:F3}–{high:F3} rad, wrist lead {reach:F3} m");
        }

        static void CheckGreeting()
        {
            var source = new Point(42, 31);
            var other = new Point(43, 33);
            var view = new PlaySnapshot
            {
                Run = 7, Tick = Rules.Hz, Crew = new[] { new Sailor { Online = true, Position = other } }
            };
            var who = ResidentAppearance.Local(7, 0);
            var person = new ActorPose(0, ActorKind.Resident, new PropPose(source, 0), default, other, appearance: who);
            view.Actors = new[] { person };
            var greeting = new PlayContact(view.Tick, 793, ContactKind.Voice, 0, source, 1.4f, 0.55f);
            var contacts = new[]
            {
                new PlayContact(view.Tick, 790, ContactKind.Voice, 1, source, 1.4f, 1),
                new PlayContact(view.Tick, 791, ContactKind.Voice, 0, other, 1.5f, 1),
                new PlayContact(view.Tick, 792, ContactKind.Foot, 0, source, 0, 1)
            };
            var sound = VoiceObservation.Sound(view, greeting);
            var speaker = new Life.Identity(7, 0);
            Require(sound.Kind == Cue.Call && sound.Tone == CallShape.Tone(speaker.Voice) &&
                    sound.Id == greeting.Sequence && sound.At.Equals(source) && sound.Y == greeting.Y &&
                    sound.Energy == greeting.Loudness, "changed the confirmed room event");
            var sailor = VoiceObservation.Sound(view, contacts[1]);
            Require(sailor.Tone == CallShape.Tone(ResidentAppearance.VoiceOf(0)) && sailor.Tone != sound.Tone,
                    "gave a resident's voice to the passing sailor");
            view.Seat = 1;
            Require(VoiceObservation.Sound(view, contacts[1]).Tone == sailor.Tone &&
                    VoiceObservation.Sound(view, greeting).Tone == sound.Tone, "voice depends on who is listening");
            view.Seat = 0;
            float low = CallShape.Pitch(sound.Tone, 0), high = CallShape.Pitch(sound.Tone, 1);
            Require(low < high && low > 200 * speaker.Voice && high < 212 * speaker.Voice,
                    "a different call changed the speaker's register");
            var child = new Life.Identity(7, 0, 10);
            var younger = new ResidentAppearance(child.Face, child.People, child.Age, child.Height, child.Complexion, default);
            view.Actors = new[] { new ActorPose(0, ActorKind.Resident, person.Body, default, other, appearance: younger) };
            var small = VoiceObservation.Sound(view, greeting);
            Require(small.Tone == CallShape.Tone(child.Voice) && CallShape.Pitch(small.Tone, 0) > high,
                    "a young resident has an adult voice");
            view.Actors = new[] { new ActorPose(0, ActorKind.Bird, person.Body, default, other) };
            Require(VoiceObservation.Sound(view, greeting).Kind == Cue.Bird, "bird used a resident's voice");
            view.Actors = new[] { person };
            var pose = new VoiceObservation();
            Require(pose.Observe(view, person, 1.1, contacts) == 0, "answered another actor's call");
            contacts[0] = greeting;
            var speech = sound.Speech;
            Require(speech.Speaker == 1 && sailor.Speech.Speaker == 0 && speech.How == HumanCall.Delivery.Greeting &&
                    speech.Seconds is >= .57f and <= .76f, "lost the first resident or changed a sailor's voice");
            var answer = VoiceObservation.Sound(view, new PlayContact(view.Tick, 794, ContactKind.Voice, 0, source, 1.4f, .26f));
            var warning = VoiceObservation.Sound(view, new PlayContact(view.Tick, 795, ContactKind.Voice, 0, source, 1.4f, .82f));
            Require(answer.Speech.How == HumanCall.Delivery.Answer && answer.Speech.Seconds < speech.Seconds &&
                    warning.Speech.How == HumanCall.Delivery.Warning && warning.Speech.Speaker == speech.Speaker &&
                    warning.Tone == sound.Tone && answer.Tone == sound.Tone, "speaker lost their individual answer or alarm");
            Require(pose.Observe(view, person, 1.1, contacts) > .1f, "missed the resident's greeting");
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
                        MathF.Abs(mouth - (.52f + .48f * greeting.Loudness) * speech.Mouth(.1f + t)) < .00001f,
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
