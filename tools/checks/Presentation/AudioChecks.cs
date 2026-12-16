using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Labyrinth.Audio;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        const int MixRate = 48000;

        static double Power(float[] stereo, int channel = 0)
        {
            double sum = 0;
            for (int i = channel; i < stereo.Length; i += 2) sum += stereo[i] * stereo[i];
            return sum * 2 / stereo.Length;
        }

        static void CheckAudio(string[] args)
        {
            CheckMechanicalContacts();
            CheckAcousticRoute();
            CheckSampledAudio(args);
            var scene = new AcousticScene(default, 0, 0);
            var foot = SoundContact.Step(new Point(2, 0), 0, Footing.Timber, 1, 0, 17);
            float[] Strike(SoundContact sound, AcousticScene ears)
            {
                var mixer = new SoundMix(MixRate, 33);
                mixer.SetScene(ears);
                Require(mixer.Schedule(sound, 117), "dropped ordinary contact");
                var block = new float[MixRate * 2];
                mixer.Render(block, 2, 0);
                return block;
            }

            var right = Strike(foot, scene);
            var left = Strike(foot, new AcousticScene(default, 0, MathF.PI));
            var far = Strike(foot, new AcousticScene(new Point(-20, 0), 0, 0));
            var through = Strike(new SoundContact(Cue.Foot, foot.At, 0, 1, 17, Footing.Timber, 0, 0.93f), scene);
            double nearPower = Power(right, 1);
            Require(nearPower > 0.00001 && nearPower > 4 * Power(right) &&
                    Power(left) > 4 * Power(left, 1), "right ear or listener reversal");
            Require(Power(far, 1) < nearPower * 0.01 && Power(through, 1) < nearPower * 0.14,
                    "distance or material screening");
            int first = Array.FindIndex(right, x => x != 0) / 2;
            Require(first == 117 + (int)Math.Round(2 * MixRate / 343.0) + 1, "DSP arrival time");
            var wet = Strike(SoundContact.Step(foot.At, 0, Footing.Timber, 1, 1, 17), scene);
            Require(!wet.AsSpan().SequenceEqual(right), "wet foot kept dry attack");
            var timbres = new HashSet<string>();
            foreach (var ground in Enum.GetValues<Footing>())
            {
                var footfall = Strike(SoundContact.Step(default, 0, ground, 1, 0, 17), scene);
                Require(Power(footfall) > 0.000001 && timbres.Add(AudioHash(footfall)), "indistinct floor");
            }
            foreach (var kind in Enum.GetValues<Cue>())
            {
                var sound = Strike(new SoundContact(kind, default, 0, 1, 99), scene);
                Require(Power(sound) > 0.000001 && timbres.Add(AudioHash(sound)), $"inaudible or repeated {kind}");
            }
            var air = new Point(8, 2);
            float[] Bed(AcousticScene listener)
            {
                var mix = new SoundMix(MixRate, 32);
                mix.SetScene(listener);
                var samples = new float[MixRate * 4];
                mix.Render(samples, 2, 0);
                return samples;
            }
            var wind = Bed(new AcousticScene(default, 0, 0, air, 0, 0.78f));
            var rain = Bed(new AcousticScene(default, 0, 0, air, 1, 0.78f));
            var indoors = Bed(new AcousticScene(default, 0, 0, air, 1, 0.78f, shelter: 1));
            Require(Power(Bed(scene)) == 0 && Power(wind) > 0 && Power(rain) > Power(wind) &&
                    Power(indoors) < Power(rain) / 3, "ambient masking or absent weather");
            var home = Bed(new AcousticScene(default, 0, 0, harbor: 1));
            var returning = Bed(new AcousticScene(default, 0, 0, harbor: 1, returning: true));
            var works = Bed(new AcousticScene(default, 0, 0, works: 1));
            Require(Power(home) > 0 && Power(works) > 0 && !home.AsSpan().SequenceEqual(returning) &&
                    !home.AsSpan().SequenceEqual(works), "adaptive score");
            Console.WriteLine($"DSP arrival frame {first}, right/left {10 * Math.Log10(nearPower / Power(right)):F1} dB, " +
                              $"screened {10 * Math.Log10(Power(through, 1) / nearPower):F1} dB, " +
                              $"near/far {10 * Math.Log10(nearPower / Power(far, 1)):F1} dB");
            CheckAudioBridge();
            CheckMixExport(args);
        }

        static string AudioHash(float[] samples) =>
            Convert.ToHexString(SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples.AsSpan())));

        static void CheckMechanicalContacts()
        {
            var gate = new GateSound();
            var site = new Portal(new Point(4, 0), new Point(0, 1), 3);
            Require(!gate.Observe(10, site, 0.21f, false, out _) &&
                    gate.Observe(11, site, 0.28f, false, out var moving) &&
                    moving.Kind == Cue.Mechanism && moving.At.Equals(site.Center) &&
                    !gate.Observe(11, site, 0.28f, false, out _) &&
                    !gate.Observe(12, site, 0.28f, false, out _) &&
                    gate.Observe(13, site, 0.28f, true, out var caught) && caught.Kind == Cue.Latch &&
                    !gate.Observe(100, site, 4, true, out _) && !gate.Observe(0, site, 0, false, out _),
                    "duplicated gate, stall, latch or reload contact");
            int Splashes(float immersion)
            {
                var wheel = new WheelSound();
                int hits = 0;
                for (int i = 0; i <= 240; ++i)
                {
                    if (!wheel.Observe((ulong)i, default, 5, new Point(1, 0), 2, immersion, 16,
                                       -2 * Math.PI * i / 240, out var hit)) continue;
                    Require(hit.Kind == Cue.Wheel && MathF.Abs(hit.Y - 3 - immersion) < 0.0001f &&
                            hit.At.Z < 0, "paddle entry side or elevation");
                    ++hits;
                }
                return hits;
            }
            Require(Splashes(0.4f) == 16 && Splashes(0) == 0, "wet versus dry wheel");
            foreach (int sign in new[] { 1, -1 })
            {
                var wheel = new WheelSound();
                const int paddles = 13;
                const float entry = 0.36f;
                float pitch = 2 * MathF.PI / paddles;
                int hits = 0;
                for (int tick = 0; tick <= 240; tick++)
                {
                    double phase = 0.49 + tick * 0.075;
                    double radians = sign * (phase * pitch - entry);
                    bool heard = wheel.Observe((ulong)tick, default, 4, new Point(-1, 0), 2, 0.38f,
                                               paddles, radians, entry, out var splash);
                    Require(heard == (tick != 0 && Math.Floor(phase) > Math.Floor(phase - 0.075)),
                            "mill phase lost a measured crossing");
                    if (!heard) continue;
                    ++hits;
                    Require(MathF.Abs(splash.At.Z + sign * 2 * MathF.Sin(entry)) < 0.0001f &&
                            MathF.Abs(splash.Y - 4 + 2 * MathF.Cos(entry)) < 0.0001f,
                            "splash missed the blade's entry arc");
                }
                Require(hits == 18, "reversed mill lost entries");
            }
        }

        static void CheckAudioBridge(ContactTimbres timbres = null)
        {
            var patch = new AudioPatch(MixRate, 0, timbres);
            var mix = new SoundMix(MixRate, 0, timbres);
            var scene = new AcousticScene(default, 0, 1.03f, new Point(2, 7), 0.4f, 0.27f, 0.13f, 1);
            for (int i = 0; i < 14; ++i) patch.Publish(new AcousticScene(default, 0, i));
            patch.Publish(scene);
            mix.SetScene(scene);
            var a = new float[2 * 512]; var b = new float[a.Length];
            var bell = new SoundContact(Cue.Bell, new Point(0.1f, 0), 0);
            Require(patch.Emit(bell, 0) && mix.Schedule(bell, 0), "bridge admission");
            patch.Read(a, 2, 0);
            mix.Render(b, 2, 0);
            Require(a.AsSpan().SequenceEqual(b), "game-to-DSP transfer mismatch");
            var hits = new List<SoundContact>();
            foreach (var surface in Enum.GetValues<Footing>())
                hits.Add(SoundContact.Step(default, 0, surface, 1, 0.7f, (ulong)hits.Count));
            foreach (var kind in Enum.GetValues<Cue>())
                if (kind != Cue.Foot) hits.Add(new SoundContact(kind, default, 0, id: (ulong)hits.Count));
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 1; i <= 200; ++i)
            {
                if (i <= hits.Count)
                {
                    patch.Publish(scene);
                    patch.Emit(hits[i - 1], i * 512);
                }
                patch.Read(a, 2, i * 512);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
            Require(allocated == 0 && patch.Dropped == 0, $"audio thread allocated {allocated} bytes or dropped events");
            var overflow = new SoundMix(44100, 0, timbres);
            for (int i = 0; i < 300; ++i)
                overflow.Schedule(new SoundContact(Cue.Latch, default, 0, 2), 0);
            overflow.Render(a, 2, 0);
            Require(overflow.Discarded > 0 && overflow.LimitedSamples > 0 &&
                    Array.TrueForAll(a, x => MathF.Abs(x) <= 0.951f), "overload protection");
            var busy = new SoundMix(MixRate, 33, timbres);
            for (int i = 0; i < 128; ++i)
                busy.Schedule(new SoundContact(Cue.Foot, new Point(80, i), 0), 0);
            var bank = new SoundContact(Cue.Bank, default, 0);
            Require(busy.Schedule(bank, 117), "distant footsteps hid a local bank");
            var quiet = new SoundMix(MixRate, 33, timbres);
            quiet.Schedule(bank, 117);
            quiet.Render(b, 2, 0);
            busy.Render(a, 2, 0);
            Require(a.AsSpan().SequenceEqual(b),
                    "busy mix dropped the bank strike");
            var bridge = new AudioPatch(MixRate, 33, timbres);
            bridge.Publish(default);
            var above = new SoundMix(MixRate, 33, timbres);
            for (int i = 0; i < 300; ++i)
            {
                var distant = new SoundContact(Cue.Foot, default, 80 + i);
                bridge.Emit(distant, 0);
                above.Schedule(distant, 0);
            }
            Require(above.Schedule(new SoundContact(Cue.Foot, default, 2), 0),
                    "the queue ignored a source's elevation");
            for (int i = 0; i < Rules.Crew; ++i)
                Require(bridge.Emit(new SoundContact(Cue.Call, default, 50, id: (ulong)i), 0),
                        "foot traffic filled the crew's places");
            Require(bridge.Emit(bank, 117), "foot traffic hid the bank at the audio thread boundary");
            bridge.Read(a, 2, 0);
            Require(a.AsSpan().SequenceEqual(b) && bridge.Dropped == 300 + Rules.Crew + 1 - 128,
                    "bank attack changed under queue pressure");
            foreach (int channels in new[] { 1, 2, 6 })
            {
                var audio = new float[channels * 1024];
                overflow.Render(audio, channels, 512);
                Require(Array.TrueForAll(audio, float.IsFinite), "device channel mapping");
            }
            Console.WriteLine($"Audio callback warm allocation {allocated} B/200 blocks, " +
                              $"overload kept {overflow.PeakVoices} of 300 simultaneous voices");
        }

        static void CheckMixExport(string[] args, ContactTimbres timbres = null)
        {
            const int duration = 16;
            float[] Render(int block, out SoundMix mix)
            {
                mix = new SoundMix(MixRate, ulong.MaxValue, timbres);
                mix.SetScene(new AcousticScene(default, 1.6f, 0, new Point(5, 3), 0.25f, 0.33f, 0.55f, 0.83f));
                int index = 0;
                foreach (var kind in Enum.GetValues<Cue>())
                {
                    var at = new Point((index % 2 == 0 ? 1 : -1) * 1.6f, 1);
                    mix.Schedule(new SoundContact(kind, at, 1, id: (ulong)(index + 1)), MixRate * index++);
                }
                var samples = new float[duration * MixRate * 2];
                var part = new float[block * 2];
                for (int i = 0; i < samples.Length; i += part.Length)
                {
                    mix.Render(part, 2, i / 2);
                    Array.Copy(part, 0, samples, i, Math.Min(part.Length, samples.Length - i));
                }
                return samples;
            }
            var first = Render(512, out var mix);
            var second = Render(137, out _);
            Require(first.AsSpan().SequenceEqual(second), "DSP callback boundaries changed music or contact timing");
            float peak = 0;
            foreach (float x in first) peak = MathF.Max(peak, MathF.Abs(x));
            Require(peak > 0.07f && peak < 0.7f && mix.LimitedSamples == 0 && mix.Discarded == 0,
                    "ordinary scene lacks headroom or sources");
            using var stream = new MemoryStream();
            StereoWave.Write(stream, first, MixRate);
            var wav = stream.ToArray();
            Require(wav.Length == first.Length * 2 + 44 && BitConverter.ToInt32(wav, 4) == wav.Length - 8 &&
                    BitConverter.ToInt32(wav, 24) == MixRate && BitConverter.ToUInt16(wav, 22) == 2 &&
                    BitConverter.ToUInt16(wav, 34) == 16 && BitConverter.ToInt32(wav, 40) == first.Length * 2,
                    "PCM16 stereo header");
            Reject(() => StereoWave.Write(Stream.Null, new float[3], MixRate), "half stereo frame");
            if (args.Length == 3 && args[1] == "--wav")
            {
                using var output = new FileStream(args[2], FileMode.CreateNew, FileAccess.Write);
                output.Write(wav);
            }
            string source = timbres == null ? "Synthetic" : "Sampled";
            Console.WriteLine($"{source} stereo study {duration} s at {MixRate} Hz, peak {peak:F4}, " +
                $"RMS {Math.Sqrt(Power(first)):F4}/{Math.Sqrt(Power(first, 1)):F4}, " +
                $"WAV {wav.Length} bytes SHA256 {Convert.ToHexString(SHA256.HashData(wav))}");
        }
    }
}
