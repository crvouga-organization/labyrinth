using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Checks
{
    // Offline observer of the admitted landing commands. No device or playback.
    public static class CrossingStudy
    {
        const int Rate = 48000;
        const int Samples = Rate / Rules.Hz;

        internal static string Digest(string path)
        {
            using var source = File.OpenRead(path);
            return Convert.ToHexStringLower(SHA256.HashData(source));
        }

        public static void Write(string directory) => Export(directory, null);

        public static void Watch(string directory, int seconds)
        {
            if (seconds < 0 || seconds > 300) throw new ArgumentOutOfRangeException(nameof(seconds));
            Export(directory, seconds * Rules.Hz);
        }

        internal static void Export(string directory, int? watchTicks, IIsland survey = null)
        {
            string FileAt(string name) => Path.Combine(directory, name);
            var frames = new List<Landing.Observation>();
            IIsland island = null;
            Landing.Write(FileAt("landing.json"), (chart, observation) =>
            {
                island ??= chart;
                Program.Require(ReferenceEquals(island, chart) && (ulong)frames.Count == observation.Tick,
                    "Study requires a single chart and consecutive ticks");
                frames.Add(observation);
            }, watchTicks ?? 0, survey);
            Program.Require(frames.Count > 0 && Rate % Rules.Hz == 0, "Invalid observation rate");
            MeshExport.Write(island, FileAt("harbor.mesh"));
            using var watch = watchTicks.HasValue ?
                new DockWatch(island, FileAt("harbor.cast"), frames.Count) : null;
            var harbor = new Harbor(island.Port.Landing);
            var mount = District.Wheel(island);
            var paddle = new WheelSound();
            var body = new BodyMotion(BodyShape.For(0)); // Observer follows seat zero.
            var mix = new SoundMix(Rate, island.Seed);
            var block = new float[2 * Samples];
            var output = new float[block.Length * frames.Count];
            var events = new List<object>();
            double left = 0, right = 0;
            float peak = 0, minSurf = 1, maxSurf = 0, minRain = 1, maxRain = 0;
            float minWind = float.PositiveInfinity, maxWind = 0;
            int feet = 0, entries = 0;

            for (int index = 0; index < frames.Count; index++)
            {
                var frame = frames[index];
                var seat = frame.Seat;
                int phase = frame.Phase;
                ulong tick = (ulong)index;
                long sample = (long)index * Samples;
                Point at = seat.Position;
                watch?.Record(frame);
                Point wind = watch?.Weather.WindAt(at) ?? default;
                float rain = watch?.Weather.Rain ?? 0;
                var listener = AcousticScene.Observe(island, at, seat.Y + 1.6f, seat.Yaw, wind, rain, false);
                minSurf = MathF.Min(minSurf, listener.Surf);
                maxSurf = MathF.Max(maxSurf, listener.Surf);
                minRain = MathF.Min(minRain, rain);
                maxRain = MathF.Max(maxRain, rain);
                minWind = MathF.Min(minWind, wind.Length);
                maxWind = MathF.Max(maxWind, wind.Length);
                mix.SetScene(listener);
                void Emit(SoundContact hit, string source, int id)
                {
                    var sound = hit.Screened(island, listener);
                    Program.Require(mix.Schedule(sound, sample), "Dropped crossing contact");
                    events.Add(new { tick, sample, source, id, cue = sound.Kind.ToString(), footing = sound.Surface.ToString(),
                        x = sound.At.X, y = sound.Y, z = sound.At.Z, energy = sound.Energy,
                        obstruction = sound.Obstruction });
                }

                watch?.Sounds(Emit);
                bool Timber(Point p) => harbor.OnShip(p) || harbor.OnPier(p) || harbor.OnBoat(p, phase);
                var support = harbor.OnBoat(at, phase) ? FootSupport.Deck(harbor.Boat(phase), 2)
                    : Timber(at) ? FootSupport.Deck(default) : FootSupport.Ground(island, at);
                // World travel while riding the launch is not a stride.
                Point velocity = index == 0 || !seat.Moving ? default :
                    (at - (frames[index - 1].Seat.Position + frame.Drift)) * Rules.Hz;
                var input = BodyInput.Crew(seat, velocity, support, support);
                input.Wind = wind;
                input.Rain = rain;
                BodyPose pose = body.Step(input, index == 0 ? 0 : Rules.Seconds);
                void Foot(FootPose foot, ulong side)
                {
                    if (!foot.Landed || !foot.Planted || foot.Pressure <= 0) return;
                    Point p = new Point(foot.Sole.X, foot.Sole.Z);
                    bool timber = Timber(p);
                    Surface soil = island.Sample(p);
                    float y = timber ? Harbor.Deck : soil.Y;
                    // Count only a planted sole on an observed, reachable support.
                    Program.Require(MathF.Abs(foot.Sole.Y - y) <= .04f, $"Unresolved footfall at {tick}");
                    var floor = timber ? Labyrinth.Life.Footing.Planks : Labyrinth.Life.Footing.Soil;
                    float moisture = watch?.Weather.Wetness(soil, floor) ?? (timber ? 0 : soil.Moisture);
                    Emit(SoundContact.Step(p, y, timber ? Footing.Timber : Footing.Earth,
                        foot.Pressure, moisture, 2 * tick + side), "Crew", 0);
                    ++feet;
                }
                Foot(pose.LeftFoot, 0);
                Foot(pose.RightFoot, 1);
                if (paddle.Observe(tick, mount.Center, mount.Axle, mount.Axis, mount.Radius,
                    mount.Immersion, mount.Paddles, mount.Angle(index / (double)Rules.Hz), mount.Entry, out var hit))
                {
                    Emit(hit, "Wheel", 0);
                    ++entries;
                }
                mix.Render(block, 2, sample);
                for (int i = 0; i < block.Length; i += 2)
                {
                    float l = block[i], r = block[i + 1];
                    left += l * l; right += r * r;
                    peak = MathF.Max(peak, MathF.Max(MathF.Abs(l), MathF.Abs(r)));
                }
                block.CopyTo(output, index * block.Length);
            }
            Program.Require(peak > 0 && peak < 1 && mix.LimitedSamples == 0 && mix.Discarded == 0 &&
                left > 0 && right > 0 && minSurf < maxSurf && feet > 0, "Invalid crossing audio");
            int samples = output.Length / 2;
            watch?.Finish(FileAt("landing.life.json"), FileAt("landing.json"), FileAt("harbor.mesh"));
            using (var stream = File.Create(FileAt("landing.wav"))) StereoWave.Write(stream, output, Rate);
            File.WriteAllBytes(FileAt("landing.mix.json"), JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = 1, seed = island.Seed.ToString(System.Globalization.CultureInfo.InvariantCulture),
                hz = Rules.Hz, ticks = frames.Count, stereo_frames = samples, rate = Rate,
                route_sha256 = Digest(FileAt("landing.json")), wheel_sha256 = Digest(FileAt("harbor.wheel.json")),
                wav_sha256 = Digest(FileAt("landing.wav")),
                model = "SoundMix, chart surf and cover, outbound score, BodyMotion foot plants and paddle entries",
                limits = watch == null
                    ? "Level deck replay. No weather, live villagers, speech, device playback or Unity audio callback."
                    : "Life weather, measured resident steps and bird calls. No speech, device playback or Unity audio callback.",
                feet, entries, paddles = mount.Paddles, peak, rms = new[] { Math.Sqrt(left / samples), Math.Sqrt(right / samples) },
                surf = new[] { minSurf, maxSurf }, rain = new[] { minRain, maxRain }, wind_mps = new[] { minWind, maxWind },
                voices = mix.PeakVoices, lost = mix.Discarded, limited = mix.LimitedSamples,
                events
            }));
            Console.WriteLine($"Crossing mix {samples} stereo frames at {Rate} Hz, {feet} footfalls, " +
                $"{entries} paddle entries, peak {peak:F4}, no drops or limiting");
        }
    }
}
