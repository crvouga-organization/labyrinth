using System;
using System.Collections.Generic;
using Labyrinth.Audio;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckGuardianSound()
        {
            var island = new AcousticRoute();
            var scene = new AcousticScene(new Point(-2, 0), 1.6f, 0);
            var open = new SoundContact(Cue.Call, new Point(2, 0), 1.6f, .72f, 51, guardian: GuardianKind.Vey);
            Require(open.Screened(island, scene).Obstruction == 0, "guardian's line to visitor");
            island.Walls = new[] { new Block(default, new Point(.5f, 2), 2.5f) };
            var screened = open.Screened(island, scene);
            Require(screened.Obstruction > .7f && screened.Guardian == open.Guardian && screened.Id == open.Id,
                    "screening replaced the guardian");
            Reject(() => new SoundContact(Cue.Bank, default, 0, guardian: GuardianKind.Orro), "guardian reward");
            var takes = new List<(SoundMix Mix, float[] Samples, int Block)>();
            float[] Take(SoundContact hit, int block)
            {
                var mix = new SoundMix(MixRate, 7);
                mix.SetScene(scene);
                Require(mix.Schedule(hit, 0), "dropped guardian");
                var result = new float[3 * MixRate];
                takes.Add((mix, result, block));
                return result;
            }
            void RenderAll()
            {
                foreach (var (mix, samples, block) in takes)
                {
                    for (int i = 0; i < samples.Length; i += block)
                        mix.Render(samples.AsSpan(i, Math.Min(samples.Length - i, block)), 2, i / 2);
                    Require(mix.LimitedSamples == 0 && mix.Discarded == 0, "guardian callback headroom");
                }
            }
            Take(open, 960);
            RenderAll();
            takes.Clear();
            var a = Take(open, 960);
            var b = Take(new SoundContact(Cue.Call, open.At, open.Y, .72f, 51, guardian: GuardianKind.Orro), 960);
            var muted = Take(screened, 960);
            var sailor = new SoundContact(Cue.Call, open.At, open.Y, open.Energy, open.Id);
            var ordinary = Take(sailor, 960);
            var small = Take(open, 274);
            long bytes = MeasuredBytes(RenderAll);
            Require(bytes == 0, $"guardian callbacks allocated {bytes} bytes");
            Require(!a.AsSpan().SequenceEqual(ordinary) && !b.AsSpan().SequenceEqual(ordinary) &&
                    sailor.Guardian == GuardianKind.None, "a distinct source for a sailor's voice");
            Require(a.AsSpan().SequenceEqual(small) && !a.AsSpan().SequenceEqual(b) &&
                    Power(a, 1) > 4 * Power(a) && Power(b, 1) > 4 * Power(b) &&
                    Power(muted, 1) < .2 * Power(a, 1), "guardian timbre, listener, wall or callback boundary");
            Require(Array.FindIndex(a, x => x != 0) / 2 == (int)Math.Round(4 * MixRate / 343.0) + 1,
                    "guardian sound missed the travel time");
            // Interrupt a sounding reply, then introduce a third call
            // 200 ms later. Only a different throat should still be active.
            int Together(GuardianKind first)
            {
                var mix = new SoundMix(MixRate, 7);
                void Ask(GuardianKind who, float level, int at) =>
                    Require(mix.Schedule(new SoundContact(Cue.Call, default, 0, level, (ulong)at + 1,
                        guardian: who), at), "lost a close answer");
                Ask(first, .68f, 0);
                Ask(GuardianKind.Vey, .94f, MixRate * 4 / 5);
                Ask(GuardianKind.Orro, .94f, MixRate);
                mix.Render(new float[3 * MixRate], 2, 0);
                Require(mix.Discarded == 0 && mix.LimitedSamples == 0, "lost a successive voice");
                return mix.PeakVoices;
            }
            Require(Together(GuardianKind.Vey) == 2 && Together(GuardianKind.Orro) == 3,
                    "overlapping phrases or one guardian silenced the other");
            foreach (var kind in new[] { GuardianKind.Vey, GuardianKind.Orro })
            foreach (float level in new[] { .24f, .38f, .68f, .72f, .94f })
            {
                var call = new GuardianCall(kind, level);
                if (call.Mood == GuardianMood.Answer)
                    Require(call.Intake(.34f) > .8f && call.Mouth(.34f) == 0 && call.Intake(.70f) == 0 &&
                            call.Mouth(.70f) > 0, "sang over the first syllable of the caller");
                int starts = 0;
                bool shut = true;
                for (int i = 0; i < 2000; i++)
                {
                    float mouth = call.Mouth(i * .001f);
                    Require(mouth >= 0 && mouth <= 1, "jaw outside its sweep");
                    if (shut && mouth > .01f) ++starts;
                    shut = mouth <= .01f;
                }
                Require(shut && starts == (level < .5f ? 1 : level < .85f ? 2 : 3), "missed guardian syllable");
                foreach (int rate in new[] { 16000, 44100, MixRate, 96000 })
                {
                    var voice = new ContactVoice(rate);
                    voice.Begin(new SoundContact(Cue.Call, default, 0, level, 51, guardian: kind), 7, default);
                    double power = 0;
                    float last = 0;
                    int age = 0;
                    while (voice.Playing)
                    {
                        float l = 0, r = 0;
                        voice.Add(ref l, ref r);
                        power += l * l;
                        last = l;
                        ++age;
                    }
                    Require(power / age > 1e-7 && power / age < .05 && MathF.Abs(last) < .00001f &&
                            age > call.Seconds * rate && age < 2 * rate, $"guardian voice at {rate} Hz");
                }
            }
            Console.WriteLine($"Guardian answers, right ear RMS {Math.Sqrt(Power(a, 1)):F4}/{Math.Sqrt(Power(b, 1)):F4}, " +
                              $"screen {10 * Math.Log10(Power(muted, 1) / Power(a, 1)):F1} dB, 0 B in callbacks");
        }
    }
}
