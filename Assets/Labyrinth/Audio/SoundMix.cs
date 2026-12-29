using System;
using Labyrinth.Contracts;

namespace Labyrinth.Audio
{
    // Single audio-thread owner. Times are absolute DSP sample frames, never
    // interleaved sample indices or render ticks. Rendering requires no heap work.
    public sealed class SoundMix
    {
        struct Arrival
        {
            public SoundContact Hit;
            public long Frame;
        }

        internal const int MaxArrivals = 128;
        readonly Arrival[] arrivals = new Arrival[MaxArrivals];
        readonly ContactVoice[] voices = new ContactVoice[32];
        readonly Waterline score;
        readonly Atmosphere field;
        readonly ulong seed;
        int pending, active;
        AcousticScene scene;
        public int Rate { get; }
        public int Discarded { get; private set; }
        public int PeakVoices { get; private set; }
        public int LimitedSamples { get; private set; }

        public SoundMix(int sampleRate, ulong seed, ContactTimbres timbres = null)
        {
            if (sampleRate < 16000 || sampleRate > 192000)
                throw new ArgumentOutOfRangeException(nameof(sampleRate));
            Rate = sampleRate; this.seed = seed;
            for (int i = 0; i < voices.Length; ++i) voices[i] = new ContactVoice(sampleRate, timbres);
            score = new Waterline(sampleRate, seed);
            field = new Atmosphere(sampleRate, seed);
        }

        public void SetScene(in AcousticScene observation)
        {
            scene = observation;
            for (int i = 0; i < active; ++i) voices[i].Aim(scene);
            field.Listen(scene);
        }

        public bool Schedule(in SoundContact contact, long emissionFrame)
        {
            if (contact.Energy <= 0) return true;
            float distance = contact.Distance(scene);
            long frame = emissionFrame + (long)Math.Round(distance * (double)Rate / 343.0);
            if (pending == arrivals.Length)
            {
                // A queue of quiet distant contacts must not hide a close
                // voice or the single strike of the cradle.
                ++Discarded;
                int quiet = -1;
                float threshold = contact.Priority(distance);
                for (int i = 0; i < pending; ++i)
                {
                    var old = arrivals[i].Hit;
                    float priority = old.Priority(old.Distance(scene));
                    if (priority >= threshold) continue;
                    quiet = i; threshold = priority;
                }
                if (quiet < 0) return false;
                --pending;
                for (int i = quiet; i < pending; ++i) arrivals[i] = arrivals[i + 1];
            }
            // Latest first. A later close strike can arrive before a distant bell.
            int p = pending++;
            while (p > 0 && arrivals[p - 1].Frame <= frame)
            {
                arrivals[p] = arrivals[p - 1];
                --p;
            }
            arrivals[p] = new Arrival { Hit = contact, Frame = frame };
            return true;
        }

        int Start(in SoundContact hit, bool duck = true)
        {
            int slot = active;
            float distance = hit.Distance(scene);
            if (active == voices.Length)
            {
                ++Discarded;
                slot = 0;
                for (int i = 1; i < active; ++i)
                    if (voices[i].Importance < voices[slot].Importance) slot = i;
                if (hit.Priority(distance) <= voices[slot].Importance) return -1;
            }
            else
            {
                ++active;
                PeakVoices = Math.Max(active, PeakVoices);
            }
            if (hit.Guardian != GuardianKind.None || hit.Speech.Speaker != 0)
                for (int i = 0; i < active; ++i)
                    if (i != slot) voices[i].Release(hit);
            var voice = voices[slot];
            voice.Begin(hit, seed, scene);
            float prominence = hit.Kind switch
            {
                Cue.Bank => 0.72f, Cue.Discovery => 0.59f, Cue.Call => 0.64f,
                Cue.Lift => 0.48f, Cue.Latch => 0.52f,
                Cue.Wake => 0.8f, Cue.Growl => 0.45f, Cue.Chime => 0.4f, _ => 0
            };
            if (duck && prominence > 0)
                score.Duck(prominence * hit.Energy / (1 + distance * distance / 256f));
            return slot;
        }

        void Finish(int slot)
        {
            var voice = voices[slot];
            voices[slot] = voices[--active];
            voices[active] = voice;
        }

        float Limit(float x)
        {
            float over = MathF.Abs(x) - 0.70f;
            if (over <= 0) return x;
            ++LimitedSamples;
            // Linear at the knee, with headroom for downstream resampling.
            return MathF.Sign(x) * (0.70f + over / (1 + 4 * over));
        }

        public void Render(float[] output, int channels, long firstFrame)
        {
            if (output == null) throw new ArgumentException("Expected interleaved audio frames");
            Render(output.AsSpan(), channels, firstFrame);
        }

        // A slow display can leave a long stretch of already mixed Web audio.
        // Add only newly arriving direct sound there. Previously mixed voices,
        // score and reflections already stand at the end of this interval.
        // Surviving voices continue normally from that exact sample.
        internal int InsertContacts(Span<float> stereo, long firstFrame, Span<int> onsets)
        {
            int prior = active, inserted = 0;
            for (int i = 0; i < stereo.Length; i += 2, ++firstFrame)
            {
                while (pending > 0 && arrivals[pending - 1].Frame <= firstFrame)
                {
                    // The score is already rendered. Ducking its current
                    // cursor would dip the music long after this attack.
                    int slot = Start(arrivals[--pending].Hit, duck: false);
                    if (slot < 0) continue;
                    onsets[inserted++] = i / 2;
                    // A high priority hit may displace a prior voice. Keep
                    // the remaining prior voices together, outside this pass.
                    if (slot >= prior) continue;
                    --prior;
                    (voices[slot], voices[prior]) = (voices[prior], voices[slot]);
                }
                if (active == prior)
                {
                    if (pending == 0) break;
                    continue;
                }
                float l = stereo[i], r = stereo[i + 1];
                for (int v = active - 1; v >= prior; --v)
                {
                    var voice = voices[v];
                    voice.Add(ref l, ref r);
                    if (!voice.Playing) Finish(v);
                }
                stereo[i] = Limit(l);
                stereo[i + 1] = Limit(r);
            }
            return inserted;
        }

        internal void Render(Span<float> output, int channels, long firstFrame)
        {
            if (channels < 1 || output.Length % channels != 0)
                throw new ArgumentException("Expected interleaved audio frames");
            // Until the next arrival or release the voice order is fixed.
            // Mix one voice at a time for that span, still last to first.
            // A new sound can duck the score at its first sample, so finish
            // the whole span before starting it.
            Span<float> scratch = channels == 2 ? default : stackalloc float[256];
            long frame = firstFrame;
            while (!output.IsEmpty)
            {
                while (pending > 0 && arrivals[pending - 1].Frame <= frame)
                    Start(arrivals[--pending].Hit);
                int count = output.Length / channels;
                if (channels != 2) count = Math.Min(count, scratch.Length / 2);
                if (pending > 0 && arrivals[pending - 1].Frame < frame + count)
                    count = (int)(arrivals[pending - 1].Frame - frame);
                for (int v = 0; v < active; ++v) count = Math.Min(count, voices[v].Remaining);

                // The browser writes straight into its stereo buffer.
                var pair = (channels == 2 ? output : scratch).Slice(0, 2 * count);
                pair.Clear();
                for (int v = active - 1; v >= 0; --v)
                {
                    var voice = voices[v];
                    for (int j = 0; j < pair.Length; j += 2)
                        voice.Add(ref pair[j], ref pair[j + 1]);
                    if (!voice.Playing) Finish(v);
                }
                for (int j = 0, i = 0; j < pair.Length; j += 2, i += channels)
                {
                    float l = pair[j], r = pair[j + 1];
                    score.Add(scene, ref l, ref r);
                    field.Add(ref l, ref r);
                    if (channels == 1) output[i] = Limit((l + r) * 0.5f);
                    else
                    {
                        output[i] = Limit(l); output[i + 1] = Limit(r);
                        for (int k = 2; k < channels; ++k) output[i + k] = 0;
                    }
                }
                frame += count;
                output = output.Slice(count * channels);
            }
        }
    }
}
