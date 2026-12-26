using System;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Player;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The authority confirms every reply, even when the visitor turns
        // the page before the speaker can finish the previous syllable.
        static void CheckHumanVoice(IIsland island, HuntCast cast)
        {
            var view = new PlaySnapshot { Island = island, Run = 1 };
            const Person owner = Person.Sedge;
            int id = RunStory.VoiceSource(owner);
            PlayContact Say(ulong at, float pressure, int who) =>
                new PlayContact(at, at << 10, ContactKind.Voice, who, default, 0, pressure);
            var first = Say(7078, .45f, id);
            var reply = Say(7092, .45f, id);
            var look = new VoiceObservation();
            view.Tick = first.Tick;
            var greeting = look.Speak(view, first, cast);
            var walls = new AcousticRoute { Walls = new[] { new Block(new Point(1, 0), new Point(.23f, 2), 2.5f) } };
            var heard = greeting.Screened(walls, new AcousticScene(new Point(2, 0), 0, 0));
            Require(heard.Obstruction > .7f && heard.Speech.Speaker == id && heard.Speech.Seconds == greeting.Speech.Seconds &&
                    heard.Tone == CallShape.Tone(cast.Voice[(int)owner]), "lost personal voice behind a wall");
            view.Tick = reply.Tick;
            var answer = look.Speak(view, reply, cast);
            var again = look.Speak(view, reply, cast);
            Require(greeting.Speech.How == HumanCall.Delivery.Greeting && answer.Speech.How == HumanCall.Delivery.Answer &&
                    answer.Speech.Seconds < .3f && answer.Speech.Seconds == again.Speech.Seconds &&
                    answer.Tone == greeting.Tone && answer.Id == reply.Sequence, "overlapping reply or changed register");

            // Receiving a batch without audio yields the same visible face.
            var batch = new[] { first, reply };
            var silent = new VoiceObservation();
            for (int i = 0; i <= 30; ++i)
            {
                double t = reply.Tick / (double)Rules.Hz + i / 60.0;
                float a = look.Observe(view, owner, t, batch);
                float b = silent.Observe(view, owner, t, batch);
                Require(a == b && MathF.Abs(a - reply.Loudness * answer.Speech.Mouth(i / 60f)) < .0001f &&
                        (i != 5 || a > 0) && (i != 30 || a == 0), $"mouth lost reply at {i}");
            }
            var wait = new VoiceObservation();
            view.Tick = 7134;
            wait.Speak(view, first, cast);
            var later = wait.Speak(view, Say(7128, .45f, id), cast);
            var tired = wait.Speak(view, Say(7131, .34f, id), cast);
            var alarm = wait.Speak(view, Say(7134, .6f, id), cast);
            Require(later.Speech.Seconds > answer.Speech.Seconds && tired.Speech.How == HumanCall.Delivery.Rousing &&
                    alarm.Speech.How == HumanCall.Delivery.Warning && tired.Speech.Seconds > alarm.Speech.Seconds &&
                    tired.Tone == alarm.Tone, "lost the breath of a rested, roused or alarmed speaker");
            view.Run++;
            view.Tick = first.Tick;
            Require(look.Speak(view, first, cast).Speech.How == HumanCall.Delivery.Greeting, "another island remembered a reply");

            // Only the speaker changes. A matching face register, syllable
            // and position must not cut off somebody else in the room.
            int other = RunStory.VoiceSource(Person.Peddler);
            var neighbour = new SoundContact(Cue.Call, greeting.At, greeting.Y, greeting.Energy, greeting.Id,
                tone: greeting.Tone, speech: new HumanCall(other, greeting.Energy, greeting.Id));
            int gap = (int)(reply.Tick - first.Tick) * (MixRate / Rules.Hz);
            float[] Pair(SoundContact a, SoundContact b)
            {
                var mix = new SoundMix(MixRate, 7);
                mix.SetScene(new AcousticScene(default, 0, 0));
                Require(mix.Schedule(a, 0) && mix.Schedule(b, gap), "dropped voice");
                var result = new float[MixRate * 2];
                Span<int> onsets = stackalloc int[2];
                int total = mix.InsertContacts(result, 0, onsets);
                Require(mix.Discarded == 0 && mix.LimitedSamples == 0 && total == (a.Energy > 0 ? 1 : 0) + (b.Energy > 0 ? 1 : 0) &&
                        (b.Energy == 0 || onsets[total - 1] == gap), "moved or clipped the reply");
                return result;
            }
            var lead = Pair(greeting, default);
            var tail = Pair(default, answer);
            var one = Pair(greeting, answer);
            var both = Pair(neighbour, answer);
            int release = gap + MixRate / 100;
            Require(one.AsSpan(0, gap * 2).SequenceEqual(lead.AsSpan(0, gap * 2)) &&
                    one.AsSpan(release * 2).SequenceEqual(tail.AsSpan(release * 2)), "two voices from one mouth");
            float overlap = 0;
            for (int i = release * 2; i < both.Length; i++)
            {
                overlap = MathF.Max(overlap, MathF.Min(MathF.Abs(lead[i]), MathF.Abs(tail[i])));
                Require(MathF.Abs(both[i] - (lead[i] + tail[i])) < .00001f, "different voices cut each other off");
            }
            Require(overlap > .002f, "no actual overlap to check");

            var voice = new ContactVoice(MixRate);
            void Speak()
            {
                voice.Begin(alarm, 7, default);
                float left = 0, right = 0;
                while (voice.Playing) voice.Add(ref left, ref right);
            }
            Speak();
            long bytes = MeasuredBytes(Speak);
            Require(bytes == 0, $"personal voice allocated {bytes} bytes per reply");
            Console.WriteLine($"Personal calls, greeting {greeting.Speech.Seconds:F3} s, answer {answer.Speech.Seconds:F3} s, " +
                $"rested {later.Speech.Seconds:F3} s, alarm {alarm.Speech.Seconds:F3} s, independent overlap {overlap:F4}");
        }
    }
}
