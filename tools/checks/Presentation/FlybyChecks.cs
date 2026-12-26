using System;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Player;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckFlightBehind(AnimalSpecies songbird)
        {
            var site = new TrailIsland(songbird, population: 1, meal: new Point(40, 0));
            var routes = new WildlifeRoutes(site);
            var route = routes.Ranges[0];
            var visual = new WildBatch(site.Frame, routes);
            var flight = new FlightCalls(site, new AnimalNews(), null, routes);
            for (int tick = 30; tick < Rules.Day; tick += 7)
            {
                if (!route.ObserveSlot(tick, 0, out _, out var p) || p.Support != WildSupport.Air ||
                    p.Action != WildAction.Outward || p.Speed < 1 || p.WingRoom < .5f) continue;
                Point ear = p.At - p.Forward * 3;
                int heard = 0;
                for (int i = 0; i < 12; ++i)
                {
                    int time = tick + i;
                    flight.Clear();
                    visual.Show(ear, p.Y, p.Forward.Yaw + MathF.PI, 0, time, time / (float)Rules.Hz,
                                .55f, flight: flight.Observe);
                    if (visual.Bodies != 0) break;
                    heard += flight.Count;
                }
                if (heard > 0) return;
            }
            throw new InvalidOperationException("a bird flying behind the ear made no wing strokes");
        }

        static void CheckFlyby()
        {
            var species = GuideForm(Creature.Gull);
            var island = new TrailIsland(species, population: 18, meal: new Point(152, 0));
            var walled = new TrailIsland(species, wall: true, population: 18, meal: new Point(152, 0));
            var routes = new WildlifeRoutes(island);
            var range = routes.Ranges[0];
            var news = new AnimalNews();
            Point towards = new Point(1, 0), eye = new Point(5.1f, 0);
            var pose = new WildPose(new Point(2.6f, .25f), 4, towards, 0, 6, 5,
                WildAction.Outward, WildSupport.Air, 0);
            var open = new FlightCalls(island, news, null, routes);
            var blocked = new FlightCalls(walled, news, null, routes);
            news.Eye = new Vector3(5.1f, 3.9f, 0);
            Require(open.Attend(species, pose).Equals(pose), "the camera alarmed a bird");
            news.Add(Presence.Crew, eye, 2.45f, 4);
            var interested = open.Attend(species, pose);
            Require(interested.Alert > .4f && interested.Glance != 0 &&
                    interested.At.Equals(pose.At) && interested.Speed == pose.Speed && interested.Travel == pose.Travel &&
                    blocked.Attend(species, pose).Equals(pose), "bird failed to look, saw through masonry or left its flight");

            news.Eye = new Vector3(-12, 9, 5);
            Require(open.Attend(species, pose).Equals(interested), "a different listener redirected the bird");
            news.Clear();
            news.Add(Presence.Folk, eye, 2.45f, 4);
            Require(open.Attend(species, pose).Equals(interested) && blocked.Attend(species, pose).Equals(pose),
                    "a resident on the same ground received a different response");

            SoundContact rush = default, alarm = default;
            int beats = 0, voices = 0;
            for (int frame = 0; frame <= 90; ++frame)
            {
                float now = frame / 60f, previous = frame == 0 ? float.NegativeInfinity : (frame - 1) / 60f;
                var mood = new Mood { Beat = now * AnimalWild.Beats(species.Form), Fly = 1, Power = .95f };
                news.Tick = (ulong)(frame / 2);
                open.Clear();
                open.Sheet(range, 0, interested, previous, now, ref mood);
                for (int i = 0; i < open.Count; ++i)
                {
                    var hit = FlightVoice.Sound(open[i]);
                    if (hit.Kind == Cue.Wing) { ++beats; rush = hit; }
                    else { ++voices; alarm = hit; }
                }
            }
            Require(beats == 4 && voices == 1 && alarm.Kind == Cue.Beast,
                    $"gull strokes {beats}, cries {voices}, visitors {range.Slots}");
            news.Tick = 1;
            open.Clear();
            var restart = new Mood { Beat = AnimalWild.Beats(species.Form) / 30f, Fly = 1, Power = .95f };
            open.Sheet(range, 0, interested, 1 / 60f, 1 / 30f, ref restart);
            Require(open.Count == 2 && FlightVoice.Sound(open[1]).Equals(alarm),
                    "restoring the first loaded stroke changed the gull's warning");
            var ear = new AcousticScene(eye, 3.92f, 0);
            float[] Signal(SoundContact hit)
            {
                var mix = new SoundMix(MixRate, 41);
                mix.SetScene(ear);
                Require(mix.Schedule(hit, 37), "the flight contact was rejected");
                var samples = new float[MixRate * 2];
                mix.Render(samples, 2, 0);
                return samples;
            }
            foreach (var hit in new[] { rush, alarm })
            {
                var clear = hit.Screened(island, ear);
                var muffled = hit.Screened(walled, ear);
                var heard = Signal(clear);
                Require(Power(heard) > 1e-9 && Power(heard) > 3 * Power(Signal(muffled)) &&
                        heard.AsSpan().SequenceEqual(Signal(clear)) &&
                        muffled.Obstruction > clear.Obstruction && muffled.Gain(3) < clear.Gain(3),
                        $"a wall did not screen {hit.Kind} {clear.Obstruction} {muffled.Obstruction}");
            }
            open.Clear();
            var idle = new Mood { Beat = .07f, Fly = 1, Power = .05f };
            open.Sheet(range, 0, pose, .2f, .24f, ref idle);
            Require(open.Count == 0, "a gliding wing made an impact");

            int StrokeCount(int rate)
            {
                int n = 0;
                var witness = new FlightCalls(island, new AnimalNews(), null, routes);
                for (int i = 1; i <= rate * 10; ++i)
                {
                    float now = 860 + i / (float)rate, prior = 860 + (i - 1f) / rate;
                    var sample = new Mood { Beat = now * AnimalWild.Beats(species.Form) + .12f,
                                            Own = .12f, Fly = 1, Power = 1 };
                    witness.Clear();
                    witness.Sheet(range, 1, pose, prior, now, ref sample);
                    n += witness.Count;
                }
                return n;
            }
            Require(StrokeCount(24) == 27 && StrokeCount(60) == 27 && StrokeCount(120) == 27,
                    $"sheet cadence drift {StrokeCount(24)} / {StrokeCount(60)} / {StrokeCount(120)}");

            var f = GuideForm(Creature.Songbird);
            var small = new WildlifeRoutes(new TrailIsland(f, population: 8)).Ranges[0];
            var rig = new WildBody(f, true);
            var calm = new AnimalSkin.Frame[rig.Coat.Length];
            var startled = new AnimalSkin.Frame[calm.Length];
            var look = open.Attend(f, pose);
            rig.Pose(pose, 1, 1, calm);
            rig.Pose(look, 1, 1, startled);
            float turn = 0;
            for (int i = 0; i < calm.Length; ++i)
                turn = MathF.Max(turn, Vector3.Distance(calm[i].At, startled[i].At));
            Require(turn > .02f * f.Length && look.At.Equals(pose.At) && look.Y == pose.Y &&
                    look.Speed == pose.Speed && look.Travel == pose.Travel,
                    $"the warning failed to move the head independently of the flight ({turn})");
            int Count(int rate)
            {
                int n = 0;
                for (int i = 1; i <= rate * 2; ++i)
                    if (WildBody.Downstroke(f, pose, 1, (i - 1f) / rate, (float)i / rate, out _, out _)) n++;
                return n;
            }
            Require(Count(30) > 8 && Count(30) == Count(60) && Count(60) == Count(120) &&
                    !WildBody.Downstroke(f, pose, 1, 0, 1, out _, out _),
                    "frame intervals or checkpoint skip repeated or lost wing sounds");
            var perched = new WildPose(pose.At, pose.Y, pose.Forward, 0, 0, pose.Travel,
                WildAction.Rest, WildSupport.Perch, 0);
            open.Clear();
            open.Observe(small, 1, perched, .11f, .17f);
            Require(open.Count == 0, "roosting visitor flapped or called");
            var folded = new WildPose(pose.At, pose.Y, pose.Forward, pose.Slope, pose.Speed,
                pose.Travel, pose.Action, pose.Support, pose.Effort, tucked: 255);
            for (int i = 1; i < 90; i++) open.Observe(small, 1, folded, (i - 1f) / 60, i / 60f);
            Require(open.Count == 0, "a wing pinned by a narrow opening made a stroke");
            CheckFlightBehind(f);
            Console.WriteLine($"Farmland flight, {voices} gull alarm, {beats} strokes, {Count(60)} small-bird beats in 2s.");
        }
    }
}
