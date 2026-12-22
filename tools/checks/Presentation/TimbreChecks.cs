using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckSampledAudio(string[] args)
        {
            if (args.Length > 1 && args[1] == "--timbres")
            {
                Require(args.Length == 4, "Expected presentation --timbres STREAMING_ASSETS INDEX_SHA256");
                byte[] Read(string path)
                {
                    using var input = File.OpenRead(Path.Combine(args[2], path));
                    int limit = path == IngredientLibrary.IndexPath ? IngredientLibrary.IndexLimit :
                        IngredientLibrary.FamilyLimit;
                    Require(input.Length > 0 && input.Length <= limit, "ingredient size");
                    var data = new byte[(int)input.Length];
                    input.ReadExactly(data);
                    return data;
                }
                var family = IngredientLibrary.Open(Read, args[3]).Load("timbres");
                CheckMixExport(args, CheckContactTimbres(family));
            }

            // Short, distinct impulses expose a wrong name, a second attack ramp
            // or a clock that advances once per channel instead of once per frame.
            var sounds = new List<IngredientSound>();
            foreach (var name in new[] { "earth", "timber", "stone", "grass", "water", "bell",
                                        "wheel", "mechanism", "latch", "lift", "discovery", "bank" })
            {
                var pcm = new short[960];
                pcm[0] = (short)(1100 + 100 * sounds.Count);
                pcm[480] = 12000;
                pcm[959] = -3000;
                sounds.Add(new IngredientSound(name, MixRate, pcm));
            }
            var timbres = CheckContactTimbres(new IngredientFamily(sounds: sounds.ToArray()));
            CheckBrowserMix(timbres);
            Reject(() => new ContactTimbres(null), "missing sample provider");
            Reject(() => new ContactTimbres(_ => (44100, sounds[0].Mono)), "wrong source rate");
            Reject(() => new ContactTimbres(_ => (MixRate, Array.Empty<short>())), "empty strike");
            foreach (int rate in new[] { 16000, 44100, MixRate, 96000, 192000 })
            {
                var voice = new ContactVoice(rate, timbres);
                voice.Begin(new SoundContact(Cue.Bank, default, 0), 33, default);
                int count = 0, peak = 0;
                float maximum = 0;
                while (voice.Playing)
                {
                    float l = 0, r = 0;
                    voice.Add(ref l, ref r);
                    if (count == 0) Require(l > 0 && r > 0, "late strike onset");
                    if (l > maximum) { maximum = l; peak = count; }
                    ++count;
                }
                // The causal 15.8 kHz air filter moves the peak one frame at 192 kHz.
                int lag = peak - rate / 100;
                Require(count == rate / 50 && lag >= 0 && lag <= 1,
                        $"20 ms strike or 10 ms peak at {rate} Hz, {count} frames and {lag} frames of lag");
            }
        }

        static ContactTimbres CheckContactTimbres(IngredientFamily family)
        {
            int reads = 0;
            var timbres = new ContactTimbres(name =>
            {
                ++reads;
                var sound = family.Sound(name);
                return (sound.Rate, sound.Mono);
            });
            Require(reads == 12 && family.Sounds.Count == reads, "incomplete contact bank");

            // At the recording position each ear should recover every PCM frame,
            // including the end of the sustained bell and the answering chord.
            var voice = new ContactVoice(MixRate, timbres);
            float error = 0;
            void Compare(string name, Cue kind, Footing surface = Footing.Earth)
            {
                ulong id = ((ulong)kind << 8) | (byte)surface;
                var hit = new SoundContact(kind, default, 0, id: id, surface: surface);
                voice.Begin(hit, 0, default);
                foreach (short frame in family.Sound(name).Mono)
                {
                    Require(voice.Playing, "truncated contact");
                    float l = 0, r = 0;
                    voice.Add(ref l, ref r);
                    error = MathF.Max(error, MathF.Max(MathF.Abs(l - frame / 32767f), MathF.Abs(r - frame / 32767f)));
                }
                Require(!voice.Playing && error < 0.000001f, $"wrong PCM, length or gain for {name}");
            }
            foreach (var surface in Enum.GetValues<Footing>())
                Compare(surface.ToString().ToLowerInvariant(), Cue.Foot, surface);
            foreach (var kind in Enum.GetValues<Cue>())
                if (kind < Cue.Thrust && kind != Cue.Foot && kind != Cue.Call && kind != Cue.Bird)
                    Compare(kind.ToString().ToLowerInvariant(), kind);
            // The sounds of a run are synthesized. Each must be heard, end by
            // itself and stay inside the mix, at every tone it is asked for.
            foreach (var kind in Enum.GetValues<Cue>())
                for (byte tone = 0; kind > Cue.Thrust && tone < 5; tone++)
                {
                    voice.Begin(new SoundContact(kind, default, 0, 1, id: tone, tone: tone), 7, default);
                    float loudest = 0;
                    int frames = 0;
                    for (; voice.Playing && frames < 6 * MixRate; frames++)
                    {
                        float l = 0, r = 0;
                        voice.Add(ref l, ref r);
                        Require(float.IsFinite(l) && float.IsFinite(r), $"broken sample in {kind}");
                        loudest = MathF.Max(loudest, MathF.Max(MathF.Abs(l), MathF.Abs(r)));
                    }
                    Require(!voice.Playing && loudest > .02f && loudest < 1.5f, $"{kind} tone {tone}, peak {loudest}, {frames} frames");
                }

            const int emission = 117, offset = 37;
            var edited = (short[])family.Sound("timber").Mono.Clone();
            edited[offset] = (short)(edited[offset] > 0 ? -8192 : 8192);
            var changed = new ContactTimbres(name => (MixRate, name == "timber" ? edited : family.Sound(name).Mono));
            edited[offset] = family.Sound("timber").Mono[offset]; // The bus owns its samples now.
            float[] Render(ContactTimbres bank, SoundContact hit, AcousticScene scene = default, ulong seed = 0)
            {
                var patch = new AudioPatch(MixRate, seed, bank);
                patch.Publish(scene);
                Require(patch.Emit(hit, emission), "contact admission");
                var result = new float[2048];
                long before = GC.GetAllocatedBytesForCurrentThread();
                patch.Read(result, 2, 0);
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Require(allocated == 0, $"first audio block allocated {allocated} bytes");
                return result;
            }

            var at = new Point(2, 0);
            var foot = SoundContact.Step(at, 0, Footing.Timber, 1, 0, 1);
            var first = Render(timbres, foot);
            var second = Render(changed, foot);
            int arrival = emission + (int)Math.Round(2 * MixRate / 343.0);
            int difference = 2 * (arrival + offset) + 1;
            Require(first.AsSpan(0, difference).SequenceEqual(second.AsSpan(0, difference)) &&
                    MathF.Abs(first[difference] - second[difference]) > 0.05f, "wrong timber frame or ear");
            var thrust = new SoundContact(Cue.Thrust, at, 0, 0.6f, 1);
            var attack = Render(timbres, thrust);
            var changedAttack = Render(changed, thrust);
            var muffled = Render(timbres, new SoundContact(Cue.Thrust, at, 0, 0.6f, 1, obstruction: 0.93f));
            Require(attack.AsSpan(0, difference).SequenceEqual(changedAttack.AsSpan(0, difference)) &&
                    MathF.Abs(attack[difference] - changedAttack[difference]) > 0.02f &&
                    Power(attack, 1) > Power(attack) * 4 && Power(muffled, 1) < Power(attack, 1) * 0.14 &&
                    !attack.AsSpan().SequenceEqual(Render(timbres, new SoundContact(Cue.Lift, at, 0, 0.6f, 1))),
                    "spear attack lost its shaft transient, arrival or direction");
            var light = Render(timbres, SoundContact.Step(at, 0, Footing.Timber, 0.5f, 0, 1));
            var wet = Render(timbres, SoundContact.Step(at, 0, Footing.Timber, 1, 1, 1));
            var blocked = Render(timbres, new SoundContact(Cue.Foot, at, 0, 1, 1, Footing.Timber, 0, 0.93f));
            var reversed = Render(timbres, foot, new AcousticScene(default, 0, MathF.PI));
            double level = Power(first, 1);
            Require(level > 4 * Power(first) && Power(reversed) > 4 * Power(reversed, 1) &&
                    Math.Abs(Power(light, 1) / level - 0.25) < 0.0001 && Power(wet, 1) > 0.1 * level &&
                    Power(wet, 1) < level && Power(blocked, 1) < 0.14 * level, "sampled contact response");
            var next = SoundContact.Step(at, 0, Footing.Timber, 1, 0, 2);
            var bell = new SoundContact(Cue.Bell, default, 0);
            var reward = new SoundContact(Cue.Bank, default, 0);
            Require(!first.AsSpan().SequenceEqual(Render(timbres, next)) &&
                    !Render(timbres, bell).AsSpan().SequenceEqual(Render(timbres, bell, seed: 33)) &&
                    Render(timbres, reward).AsSpan().SequenceEqual(Render(timbres, reward, seed: 33)),
                    "step, bell or chord lost its tuning");
            var harbor = new AcousticScene(default, 0, 0, new Point(5, 0), 0.6f, harbor: 1);
            foreach (var hit in new[] { SoundContact.Step(at, 0, Footing.Stone, 1, 0, 1),
                                        reward,
                                        new SoundContact(Cue.Call, default, 0),
                                        new SoundContact(Cue.Bird, default, 0) })
            {
                var original = Render(timbres, hit, harbor);
                Require(original.AsSpan().SequenceEqual(Render(changed, hit, harbor)), "unrelated sound changed");
                if (hit.Kind == Cue.Call || hit.Kind == Cue.Bird)
                    Require(original.AsSpan().SequenceEqual(Render(null, hit, harbor)), "call or score replaced");
            }
            CheckAudioBridge(timbres);
            Require(reads == 12, "sample lookup on the audio thread");
            Console.WriteLine($"Twelve contact strikes, maximum PCM error {error:G3}, timber change at frame {difference / 2}");
            return timbres;
        }
    }
}
