using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    // Match the player’s listener, contact routing and score. Mix every tick
    // before cutting an excerpt so arrivals, tails and music span the cuts.
    internal sealed class VoyageMix
    {
        const int Rate = 48000, Samples = Rate / Rules.Hz;
        readonly SoundMix mix;
        readonly IIsland site;
        readonly Harbor harbor;
        readonly WheelMount wheel;
        readonly GateSound[] gates = new GateSound[4];
        readonly float[] block = new float[Samples * 2];
        readonly List<object> events = new List<object>();
        readonly float[] output;
        WheelSound paddles;
        float peak;
        int ticks;

        internal VoyageMix(IIsland site, int count)
        {
            this.site = site;
            harbor = new Harbor(site.Port.Landing);
            wheel = District.Wheel(site);
            mix = new SoundMix(Rate, site.Seed);
            output = new float[checked(count * block.Length)];
        }

        internal void Record(PlaySnapshot view)
        {
            int sample = ticks++ * Samples;
            var who = view.Crew[0];
            float y = who.Y + 1.6f;
            float shelter = 0;
            foreach (var plot in site.Plots)
                if (plot.Walls.Contains(who.Position) && y < plot.Walls.Top) { shelter = 1; break; }
            var scene = AcousticScene.Observe(site, who.Position, y, who.Yaw, view.Wind, view.Rain,
                view.Grip != Grip.Free || view.Won, shelter);
            mix.SetScene(scene);
            void Emit(SoundContact hit)
            {
                SoundContact sound = hit.Screened(site, scene);
                bool accepted = mix.Schedule(sound, sample);
                events.Add(new { tick = view.Tick, sample, cue = sound.Kind.ToString(), id = sound.Id, accepted,
                    x = sound.At.X, y = sound.Y, z = sound.At.Z, energy = sound.Energy, occlusion = sound.Obstruction });
            }

            bool mechanism = false;
            foreach (var e in view.Contacts)
            {
                // Room frames retain six ticks of confirmed contacts. Every
                // step is observed here, so emit each tick only once.
                if (e.Tick != view.Tick || e.Kind == ContactKind.Secure && !view.Won) continue;
                if (e.Kind == ContactKind.Foot || e.Kind == ContactKind.Splash)
                {
                    var ground = site.Sample(e.At);
                    bool timber = MathF.Abs(e.Y - Harbor.Deck) < 0.32f &&
                        (harbor.OnShip(e.At) || harbor.OnBoat(e.At, view.Phase) || harbor.OnPier(e.At));
                    Footing floor = timber || site.Port.Bridge.Contains(e.At) ? Footing.Timber :
                        e.Kind == ContactKind.Splash || ground.Water > e.Y + 0.025f ? Footing.Water :
                        ground.Wear > 0.7f ? Footing.Stone : ground.Cover > 0.4f ? Footing.Grass : Footing.Earth;
                    Emit(SoundContact.Step(e.At, e.Y, floor, e.Loudness, timber ? scene.Rain : ground.Moisture, e.Sequence));
                    continue;
                }
                if (e.Kind == ContactKind.Mechanism) mechanism = true;
                Cue cue = e.Kind switch
                {
                    ContactKind.Voice => Cue.Call,
                    ContactKind.Bell => Cue.Bell,
                    ContactKind.Secure => Cue.Bank,
                    ContactKind.Chest => Cue.Discovery,
                    ContactKind.Grip => Cue.Lift,
                    ContactKind.Trade or ContactKind.Rescue => Cue.Latch,
                    _ => Cue.Mechanism
                };
                if (e.Kind == ContactKind.Voice)
                    foreach (var actor in view.Actors)
                        if (actor.Id == e.Source && actor.Kind == ActorKind.Bird) cue = Cue.Bird;
                Emit(new SoundContact(cue, e.At, e.Y, e.Loudness, e.Sequence));
            }
            void Gate(int index, Portal portal, float lift)
            {
                if (gates[index].Observe(view.Tick, portal, lift, false, out var hit) && !mechanism) Emit(hit);
            }
            var works = site.Works;
            Gate(0, works.Entrance, view.Entrance);
            Gate(1, works.Lock, view.Gate);
            Gate(2, works.Shortcut, view.Shortcut);
            Gate(3, works.Sluice, view.Sluice);
            if (paddles.Observe(view.Tick, wheel.Center, wheel.Axle, wheel.Axis, wheel.Radius, wheel.Immersion,
                wheel.Paddles, wheel.Angle(view.Tick / (double)Rules.Hz), wheel.Entry, out var paddle)) Emit(paddle);

            mix.Render(block, 2, sample);
            foreach (float value in block) peak = MathF.Max(peak, MathF.Abs(value));
            block.CopyTo(output, 2 * sample);
        }

        internal void Finish(string audio, string contacts)
        {
            Program.Require(peak > 0 && peak < 1 && ticks * block.Length == output.Length,
                "Empty, clipped or incomplete voyage audio");
            using (var stream = File.Create(audio)) StereoWave.Write(stream, output, Rate);
            File.WriteAllBytes(contacts, JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = 1, ticks, rate = Rate, hz = Rules.Hz, peak,
                voices = mix.PeakVoices, lost = mix.Discarded, limited = mix.LimitedSamples, events
            }));
            Console.WriteLine($"Voyage mix {ticks * Samples} stereo frames, {events.Count} emissions, " +
                $"peak {peak:F4}, discarded {mix.Discarded}, limited {mix.LimitedSamples}");
        }
    }
}
