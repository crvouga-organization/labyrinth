using System;
using System.Collections.Generic;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        sealed class AcousticRoute : IIsland
        {
            public ulong Seed => 33;
            public Geography Frame => new Geography(default, new Point(0, 1));
            public IReadOnlyList<Block> Walls { get; set; } = Array.Empty<Block>();
            public IReadOnlyList<Plot> Plots { get; set; } = Array.Empty<Plot>();
            public IReadOnlyList<Stem> Trees => Array.Empty<Stem>();
            public IReadOnlyList<Point> Road => Array.Empty<Point>();
            public Farm Farm => default;
            public Climate Climate => new Climate(45, 0.63f, 12, 0.7f, 21);
            public Point Well = new Point(-22, -6);
            public Port Port => new Port(new Point(0, 24), new Point(0, -12), new Point(22, -6), default, Well,
                default, default, default, default, default, Supplier.Shop, 1, 1, false);
            public Works Works => new Works(new Portal(new Point(0, 168), new Point(0, 1), 12),
                default, default, default, default, default, default, default, default, default,
                default, default, default);
            public bool Ridge;
            public Surface Sample(Point p)
            {
                float ridge = Ridge && MathF.Abs(p.X) < 1.25f ? 3 : 0;
                return new Surface(p.Z * 0.1f + ridge, -6.4f, 0.3f, 0.2f, 0, 0.5f, 0.1f, default);
            }
        }

        static void CheckAcousticRoute()
        {
            var island = new AcousticRoute();
            var listener = new Point(-6, 0);
            var from = new Point(6, 0);
            var scene = AcousticScene.Observe(island, listener, 1.6f, 0, default, 0, false);
            var inland = AcousticScene.Observe(island, new Point(0, 169), 18, 0, default, 0, true);
            Require(scene.Harbor > 0.9f && scene.Works == 0 && inland.Harbor == 0 && inland.Works == 1 &&
                    scene.Surf > inland.Surf, "music or surf detached from sites");
            var floor = FootSupport.Ground(island, listener);
            var call = new SoundContact(Cue.Call, from, 1.6f, id: 700);
            var open = call.Screened(island, scene);
            Point bank = island.Well;
            island.Well = default;
            var screened = call.Screened(island, scene);
            Require(open.Obstruction == 0 && screened.Obstruction >= .78f &&
                    new SoundContact(Cue.Bird, from, 8).Screened(island, scene).Obstruction == 0 &&
                    screened.Energy == open.Energy && screened.Id == open.Id, "Well lost the posts or screened a high bird");
            island.Well = bank;
            island.Walls = new[] { new Block(default, new Point(0.5f, 3), 2.4f) };
            var through = call.Screened(island, scene);
            var above = new SoundContact(Cue.Bird, from, 8).Screened(island, scene);
            Require(open.Obstruction == 0 && through.Obstruction >= 0.75f && above.Obstruction == 0 &&
                    open.At.Equals(through.At) && open.Id == through.Id && open.Energy == through.Energy &&
                    floor.Equals(FootSupport.Ground(island, listener)) &&
                    MathF.Abs(floor.Gradient.Z - 0.1f) < 0.0001f, "wall changed unrelated facts or failed to screen");
            var self = new SoundContact(Cue.Latch, default, 1).Screened(island, scene);
            Require(self.Obstruction == 0, "leaf muffled its own latch");

            island.Walls = Array.Empty<Block>();
            island.Ridge = true;
            Require(call.Screened(island, scene).Obstruction > 0.6f &&
                    floor.Equals(FootSupport.Ground(island, listener)), "bank did not screen a distant caller");
            island.Ridge = false;
            island.Plots = new[] { new Plot(new Block(from, new Point(2, 2), 3), new Point(6, 2), Trade.Inn) };
            float outside = call.Screened(island, scene).Obstruction;
            float inside = new SoundContact(Cue.Call, listener, 1.6f).Screened(
                island, new AcousticScene(from, 1.6f, 0)).Obstruction;
            Require(outside == inside && inside > 0.55f, "house only screened one way");
        }
    }
}
