using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Labyrinth.Audio;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Session;
using Labyrinth.Simulation;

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

        static void CheckWings()
        {
            var ear = new AcousticScene(default, 1, 0);
            float[] Hear(in AcousticScene scene)
            {
                var voice = new MeadowVoice(MixRate, 8);
                voice.Listen(scene);
                var output = new float[MixRate / 2];
                for (int k = 0; k < output.Length; k += 2) voice.Add(ref output[k], ref output[k + 1]);
                return output;
            }

            var right = Hear(ear.WithWings(new Point(1, 0), 1, .5f));
            var left = Hear(ear.WithWings(new Point(-1, 0), 1, .5f));
            var below = Hear(ear.WithWings(new Point(1, 0), -3, .5f));
            var quiet = Hear(ear.WithWings(new Point(1, 0), 1, 0));
            Require(Power(right, 1) > 8 * Power(right) && Power(left, 1) == Power(right) &&
                    Power(left) == Power(right, 1) && Power(below, 1) < Power(right, 1) &&
                    Power(quiet) == 0 && Power(quiet, 1) == 0,
                    "a wing beat lost its elevation, stereo bearing or silent rest");
        }

        static void CheckAudio(string[] args)
        {
            CheckMechanicalContacts();
            CheckLaunchSound();
            CheckWings();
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
            double Scratch(Footing soil, float damp) =>
                Power(Strike(new SoundContact(Cue.Rooting, foot.At, 0, 1, 17, soil, damp), scene), 1);
            double leaves = Scratch(Footing.Grass, 0), dampLeaves = Scratch(Footing.Grass, 1);
            double dirt = Scratch(Footing.Earth, 0), mud = Scratch(Footing.Earth, 1);
            Console.WriteLine($"Rake power {leaves:E4} {dampLeaves:E4} {dirt:E4} {mud:E4}");
            Require(leaves > dampLeaves && leaves > dirt && dirt > mud && mud > 0,
                    "rooting lost the sound of stems or the damping of wet soil");
            var timbres = new HashSet<string>();
            foreach (bool coiled in new[] { false, true })
            {
                var cue = SoundContact.Rat(foot.At, coiled ? .26f : .04f, coiled, .5f, 417);
                var warning = Strike(cue, scene);
                // Reflections persist after the claws stop scratching. Bound
                // the direct voice by the motion, and test pan in the room.
                var dry = new SoundMix(MixRate, 33);
                dry.SetScene(scene);
                var direct = new float[warning.Length];
                var onset = new int[1];
                Require(dry.Schedule(cue, 117) && dry.InsertContacts(direct, 0, onset) == 1,
                    "Lost the warning in an already mixed block");
                int end = Array.FindLastIndex(direct, x => Math.Abs(x) > .0001f) / 2;
                Require(Power(warning, 1) > 1e-6 && Power(warning, 1) > 4 * Power(warning) &&
                    onset[0] == 117 + (int)Math.Round(cue.Distance(scene) * MixRate / 343.0) &&
                    end > onset[0] && end - onset[0] < MixRate * (coiled ? .32f : .26f) &&
                    timbres.Add(AudioHash(warning)) && Strike(cue, scene).AsSpan().SequenceEqual(warning),
                    $"Cellar rat warning misdirected, inaudible, late or repeated, coiled {coiled}");
            }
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

        // The runner can meet the weighing deck from either side. The
        // free cask has no timber track. Test every sleeper at actual pitch.
        static void CheckRunner(Portal site, Portal sluice, Point pan)
        {
            foreach (var axis in new[] { site.Outward, site.Outward.Right, -site.Outward.Right })
            foreach (var (travel, roll, count) in new[] { (4.5f, 3f, 7), (5.25f, 3.6f, 8), (6f, 4.2f, 10) })
            {
                Point plate = sluice.Along(-5);
                var w = new Works(default, site, default, pan, pan - axis * travel,
                    sluice, plate, plate - axis * roll, default, default, default, sluice.Along(1.6f), default);
                float length = Foundations.RunnerLength(travel), top = site.Base + Foundations.Lip;
                var bed = new BearingSound(w, sluice.Base, 6.3f, District.Sleepers(length));
                Require(District.Sleepers(length) == count && bed.Timber(w.Ballast, top) &&
                        !bed.Timber(w.Ballast - axis * (Foundations.BallastHalf + .01f), top) &&
                        !bed.Timber(w.Barrel, sluice.Base + Foundations.Lip),
                        "runner overran the shoe or followed the barrel");
                int hits = 0;
                for (int i = 0; i <= 120; i++)
                {
                    Point load = w.Ballast + axis * (travel * i / 120);
                    if (!bed.Slide((ulong)i, load, top, true, out var hit)) continue;
                    if (hits++ == 0) { Require(i == 1, "missing first push"); continue; }
                    float at = (hits - 1.5f) * length / count - Foundations.BallastHalf;
                    Require(hit.At.Distance(w.Ballast + axis * at) < .0001f && hit.Y == top,
                            "wrong sleeper took the load");
                }
                Require(hits == count + 1, "a tie went silent or the pan continued to slide");
            }
        }

        static void CheckPressure(Works works)
        {
            const float block = Mechanics.BallastKg, boot = Mechanics.SailorKg;
            float Strike(VoyageEventKind kind, Point at, Shutter before, Shutter after)
            {
                float value = kind == VoyageEventKind.PanChanged ? after.Load : after.Lift;
                var contact = new VoyageEvent(kind, 0, 12, 7, 1, 0, -1, (int)DoorId.Lock, at, 0, value);
                return VoyageGame.LockLevel(contact, works, before, after);
            }
            float Load(float from, float to) => Strike(VoyageEventKind.PanChanged, works.Pan,
                new Shutter(0, load: from), new Shutter(0, load: to));

            float empty = Load(boot, 0), off = Load(block + boot, block);
            float stone = Load(0, block), foot = Load(0, boot), both = Load(block, block + boot);
            Require(0 < empty && empty < off && off < stone && stone < foot && foot < both && both <= 1 &&
                    Load(boot, 2 * boot) == both, "the pan lost the change or direction of its load");

            var moving = new Shutter(.99f, .026f, load: boot);
            var falling = new Shutter(.05f, -1.5f);
            var closed = new Shutter(0);
            Point gate = works.Lock.Center;
            float poised = Strike(VoyageEventKind.Stopped, gate, moving, new Shutter(1, load: boot));
            float shut = Strike(VoyageEventKind.Stopped, gate, falling, closed);
            float blocked = Strike(VoyageEventKind.Stopped, gate,
                new Shutter(Mechanics.SailorHeight + .05f, -1.5f), new Shutter(Mechanics.SailorHeight));
            float held = Strike(VoyageEventKind.Stopped, gate,
                new Shutter(Mechanics.LockTravel - .016f, .48f, load: boot + block),
                new Shutter(Mechanics.LockTravel, stop: Mechanics.LockTravel, load: boot + block));
            Require(poised > 0 && poised < held && held < shut && shut <= 1 &&
                    Strike(VoyageEventKind.Caught, gate, moving, new Shutter(Mechanics.LockTravel)) == 1 &&
                    poised < blocked && blocked < shut &&
                    Strike(VoyageEventKind.Moving, gate, closed, new Shutter(.01f, .04f)) <
                    Strike(VoyageEventKind.Moving, gate, closed, new Shutter(.01f, .18f)) &&
                    Strike(VoyageEventKind.Stopped, works.Sluice.Center, falling, closed) == .7f,
                    "the spring settling, the catch and the falling shoe sounded alike");
        }

        static void CheckBearingSound(Portal site)
        {
            var forward = site.Outward;
            var side = forward.Right;
            Point pan = site.Along(-5) + side * 2;
            var sluice = new Portal(new Point(43, 8), side, 6);
            CheckRunner(site, sluice, pan);
            var works = new Works(default, site, default, pan, pan - forward * 6, sluice,
                sluice.Along(-4), default, default, default, default, sluice.Along(1.6f), default);
            CheckPressure(works);
            float length = Foundations.RunnerLength(works.Pan.Distance(works.Ballast));
            int count = District.Sleepers(length);
            float handle = 6.3f + District.LeverPivot;
            var bed = new BearingSound(works, 5.9f, handle, count);
            float deck = site.Base + Foundations.Lip;
            Require(bed.Timber(pan, deck) && bed.Timber(works.Plate, 5.9f + Foundations.Lip) &&
                    bed.Timber(works.Ballast, deck) && !bed.Timber(works.Ballast + side, deck) &&
                    !bed.Timber(pan, deck + .08f) && !bed.Timber(works.Plate, deck),
                    "the plates, their levels and the runner need separate tests");

            MechanismHit At(Point at, ulong tick, ulong id, int seat = -1) =>
                new MechanismHit(tick, id, seat, at, .7f);
            Require(bed.Strike(At(pan, 1, 11), out var weight) &&
                    weight.Kind == Cue.Thrust && weight.Y == deck && weight.Id == 11 &&
                    bed.Strike(At(works.Plate, 2, 12), out var plate) && plate.Y == 5.9f + Foundations.Lip &&
                    bed.Strike(At(works.Latch, 3, 13, 0), out var lever) &&
                    lever.Kind == Cue.Latch && lever.Y == handle && lever.Id == 13 &&
                    !bed.Strike(At(works.Latch, 3, 13), out _) &&
                    !bed.Strike(At(works.Latch + side * .1f, 3, 14, 0), out _),
                    "a load or lever moved away from its physical source");

            bool Slide(ulong tick, float travel, float up = 0) =>
                bed.Slide(tick, works.Ballast + forward * travel, deck + up, true, out _);
            Require(!Slide(10, 0) && Slide(11, .07f) && !Slide(11, .07f) &&
                    !Slide(12, .09f) && Slide(15, .44f) && !Slide(16, .44f) &&
                    Slide(17, .35f) && !Slide(18, .30f, .09f) && !Slide(19, .2f) &&
                    !Slide(70, 5.7f) && !Slide(71, 5.83f) && !Slide(0, 0) &&
                    !Slide(1, 4.8f) && !bed.Slide(2, works.Ballast, deck, false, out _) &&
                    !Slide(3, .025f), "an unsupported, stale or stationary ballast sounded");

            var line = new TransferSound();
            bool Runs(ulong tick, float travelled) => line.Observe(tick, travelled, District.TransferDrum, out _);
            float pitch = MathF.PI * District.TransferDrum;
            Require(!Runs(1, .47f * pitch) && Runs(2, .51f * pitch) && !Runs(2, .51f * pitch) &&
                    !Runs(3, .51f * pitch) && !Runs(7, 1.49f * pitch) && Runs(8, 1.51f * pitch) &&
                    Runs(9, 1.48f * pitch) && !Runs(50, 2) && !Runs(1, 1) && !Runs(2, 3.2f),
                    "stalled, reversed or corrected return line struck the wrong key");
            var test = new BearingSound(works, 5.9f, handle, count);
            bool OnTie(ulong tick, float d, out SoundContact hit) =>
                test.Slide(tick, works.Ballast + forward * d, deck, true, out hit);
            float centre = length / (2 * count);
            Require(!OnTie(5, 0, out _) && OnTie(6, .06f, out _) &&
                    !OnTie(8, centre-.025f, out _) &&
                    OnTie(9, centre+.025f, out var tap) &&
                    tap.At.Distance(works.Ballast + forward * (centre - Foundations.BallastHalf)) < .0001f &&
                    tap.Y == deck, "trailing shoe missed the first sleeper");

            var drive = new GateSound(District.LiftDrum, District.LowerTie, 0);
            bool Travel(ulong tick, float lift) =>
                drive.Observe(tick, sluice, lift, false, out _, out _);
            float turn = MathF.PI * District.LiftDrum;
            Require(!Travel(1, 0) && !drive.Strike(At(works.Latch, 2, 15, 0), sluice, .01f, out _) &&
                    Travel(2, .01f) && !Travel(3, .06f) &&
                    drive.Strike(At(sluice.Center, 4, 16), sluice, .12f, out var first) &&
                    drive.Strike(At(sluice.Center, 4, 17), sluice, .12f, out var extra) &&
                    first.Y == sluice.Base + .12f + District.LowerTie && first.Kind == Cue.Mechanism &&
                    extra.Kind == Cue.Latch && extra.Id == 17 && extra.Energy < first.Energy &&
                    !Travel(4, .12f) && !Travel(9, turn - .02f) && Travel(10, turn + .01f) &&
                    !Travel(11, turn + .01f) && Travel(12, turn - .01f),
                    "a different bearing silenced the drum, or a turn or paired strike lost its cause");

            var guest = new GateSound(District.LiftDrum, District.LowerTie, 0);
            Require(!guest.Observe(5, sluice, 0, false, out _) &&
                    guest.Strike(At(sluice.Center, 6, 18), sluice, .08f, out _) &&
                    !guest.Observe(8, sluice, .08f, false, out _) &&
                    !guest.Observe(11, sluice, .37f, false, out _) &&
                    guest.Observe(14, sluice, turn + .01f, false, out _),
                    "a between-snapshot contact doubled the onset or suppressed a later turn");

            var wet = new GateSound(District.LiftDrum, District.LowerTie, .25f);
            var dry = new GateSound(District.LiftDrum, District.LowerTie, 0);
            int splashes = 0;
            foreach (var (tick, lift) in new[] { (1, .22f), (2, .28f), (2, .28f), (3, .28f),
                                                  (4, .22f), (40, .28f), (0, .22f) })
            {
                bool a = wet.Observe((ulong)tick, sluice, lift, false, out var wa, out var spray);
                bool b = dry.Observe((ulong)tick, sluice, lift, false, out var da, out var none);
                Require(a == b && wa.Equals(da) && none.Energy == 0, "water changed dry running gear");
                if (spray.Energy == 0) continue;
                Require(spray.Kind == Cue.Wheel && spray.Y == sluice.Base + .25f, "spray missed surface");
                splashes++;
            }
            Require(splashes == 2, "a stall, rewind or stale crossing disturbed the water");
        }

        static void CheckMechanicalContacts()
        {
            var gate = new GateSound(District.LiftDrum, District.LowerTie, 0);
            var site = new Portal(new Point(4, 0), new Point(0, 1), 3);
            bool Roll(ulong tick, float lift, bool latch, out SoundContact hit) =>
                gate.Observe(tick, site, lift, latch, out hit, out _);
            Require(!Roll(10, .21f, false, out _) && Roll(11, .28f, false, out var moving) &&
                    moving.Kind == Cue.Mechanism && moving.At.Equals(site.Center) &&
                    !Roll(11, .28f, false, out _) && !Roll(12, .28f, false, out _) &&
                    Roll(13, .28f, true, out var caught) && caught.Kind == Cue.Latch &&
                    !Roll(100, 4, true, out _) && !Roll(0, 0, false, out _),
                    "duplicated gate, stall, latch or reload contact");
            CheckBearingSound(site);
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

        // Two steps arrive together, finish before the bell and leave
        // their slots for a fresh strike. Compare the whole span with
        // the original order, one sample per voice before advancing.
        static void CheckMixSpans(ContactTimbres timbres)
        {
            const int rate = 16000, frames = 12763;
            SoundMix Start()
            {
                var mix = new SoundMix(rate, 394, timbres);
                mix.SetScene(new AcousticScene(default, 0, .2f, new Point(3, 2), .3f, harbor: .35f));
                mix.Schedule(new SoundContact(Cue.Bell, new Point(-2, 1), .4f), 37);
                for (int j = 0; j < 2; ++j)
                    mix.Schedule(SoundContact.Step(new Point(j * 2 - 1, 0), 0, Footing.Timber, 1, 0, (ulong)j), 11);
                mix.Schedule(new SoundContact(Cue.Latch, new Point(3, 1), 0), 7107);
                mix.Schedule(new SoundContact(Cue.Bank, default, 0), 9211);
                return mix;
            }
            foreach (int channels in new[] { 1, 2, 6 })
            {
                float[] whole = new float[frames * channels], single = new float[whole.Length];
                Array.Fill(whole, float.NaN);
                var all = Start();
                var one = Start();
                all.Render(whole, channels, 0);
                for (int i = 0; i < frames; ++i)
                    one.Render(single.AsSpan(i * channels, channels), channels, i);
                Require(whole.AsSpan().SequenceEqual(single) && all.LimitedSamples == one.LimitedSamples &&
                    all.PeakVoices == one.PeakVoices && all.Discarded == one.Discarded,
                    $"contact span changed a sample or the sounding voices at {channels} channels");
            }
        }

        static void CheckAudioBridge(ContactTimbres timbres = null)
        {
            CheckMixSpans(timbres);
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
            const int duration = 20;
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
                    $"ordinary scene lacks headroom or sources, peak {peak:F2} at {Array.FindIndex(first, x => MathF.Abs(x) == peak) / 2f / MixRate:F2} s, {mix.LimitedSamples} limited, {mix.Discarded} discarded");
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
