using System;
using System.Numerics;
using Labyrinth.Checks.Voyage;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Player;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Walk on the dry or wet ship, using the measured contact world. The
        // room emits one event at each support change. Consume that same pair
        // of snapshots at several rates and count actual sole landings.
        static void CheckResolvedFootfalls()
        {
            float drift = 0, depth = 0, repeated = 0;
            (int count, Point end) Cross(int frames, float rain)
            {
                using var w = new Walk();
                w.Game.Join(0);
                w.Village.Rain = rain;
                w.Wait(1);
                var body = new BodyMotion(BodyShape.For(0));
                var deck = FootSupport.Deck(w.Harbor.Ship, 2);
                var controls = new Controls();
                var prefs = new Preferences { DeckMotion = 0 };
                var a = OnDeck(w.Site, w.Game.Tick);
                ((Sailor[])a.Crew)[0] = w.Game[0];
                var pose = body.Step(BodyInput.Crew(w.Game[0], default, deck, deck), 0);
                int total = 0;
                for (int tick = 0; tick < 4 * Rules.Hz; ++tick)
                {
                    w.Step(w.Input(walk: new Point(0, 1.35f / 4)));
                    var b = OnDeck(w.Site, w.Game.Tick);
                    ((Sailor[])b.Crew)[0] = w.Game[0];
                    bool hit = HasEvent(w.Game, VoyageEventKind.Foot);
                    int landings = 0;
                    for (int sub = 1; sub <= frames; ++sub)
                    {
                        var view = new ViewFrame(a, b, (float)sub / frames, controls, prefs);
                        var root = view.SailorAt(0, out var speed);
                        var input = BodyInput.Crew(root, speed, deck, deck);
                        input.Rain = rain;
                        input.WalkCycle = view.CrewCycle(0);
                        var next = body.Step(input, Rules.Seconds / frames);
                        void Count(FootPose old, FootPose foot)
                        {
                            if (old.Planted && foot.Planted)
                                drift = MathF.Max(drift, Vector3.Distance(old.Sole, foot.Sole));
                            if (!foot.Landed) return;
                            Require(foot.Planted && hit, "strike outside confirmed support");
                            depth = MathF.Max(depth, MathF.Abs(foot.Sole.Y - Harbor.Deck));
                            landings++;
                        }
                        Count(pose.LeftFoot, next.LeftFoot);
                        Count(pose.RightFoot, next.RightFoot);
                        Require(next.LeftFoot.Planted || next.RightFoot.Planted, "no weight-bearing boot");
                        pose = next;
                        if (sub == frames)
                        {
                            // Late network updates can repeat the same sample.
                            var stale = new ViewFrame(b, b, 1, controls, prefs);
                            var frozen = stale.SailorAt(0, out var stationary);
                            var idle = BodyInput.Crew(frozen, stationary, deck, deck);
                            idle.Rain = rain;
                            idle.WalkCycle = stale.CrewCycle(0);
                            var hold = body.Copy().Step(idle, Rules.Seconds);
                            repeated = MathF.Max(repeated, MathF.Max(
                                Vector3.Distance(next.LeftFoot.Sole, hold.LeftFoot.Sole),
                                Vector3.Distance(next.RightFoot.Sole, hold.RightFoot.Sole)));
                            Require(!hold.LeftFoot.Landed && !hold.RightFoot.Landed, "replayed a striding contact");
                        }
                    }
                    Require(landings == (hit ? 1 : 0), $"sound and gait disagree at {w.Game.Tick}");
                    total += landings;
                    a = b;
                }
                return (total, w.Game[0].Position);
            }

            var dry = Cross(1, 0);
            var wet = Cross(1, 1);
            Require(wet.count > dry.count && dry.count >= 10 && wet.end.Equals(dry.end),
                "rain changed travel or did not shorten steps");
            foreach (int rate in new[] { 2, 4 })
                Require(Cross(rate, 0).Equals(dry) && Cross(rate, 1).Equals(wet), "frame-dependent contacts");
            Require(Walking.Blend(0.99f, 1, 1) == 0 && Walking.Blend(1, 0.02f, 0) == 0,
                "rounded resident phase did not wrap");
            Console.WriteLine($"Resolved boot strikes at 30/60/120 Hz in 4 s: dry {dry.count}, wet {wet.count}, " +
                $"max slide {1000 * drift:F3} mm, deck gap {1000 * depth:F3} mm, repeated frame {1000 * repeated:F3} mm");
            Require(drift < 0.002f && depth < 0.002f, "paced boot lost support");
            Require(repeated < 0.002f, "late snapshot displaced a boot");
        }
    }
}
