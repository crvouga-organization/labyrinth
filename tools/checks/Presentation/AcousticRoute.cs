using System;
using System.Collections.Generic;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        class AcousticRoute : IIsland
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
            public int Bays = Harbor.IssuedBays;
            public Port Port => new Port(new Point(0, 24), new Point(0, -12), new Point(22, -6), default, Well,
                default, default, default, default, default, Supplier.Shop, 1, 1, false, Bays);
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

        sealed class RaceRoute : AcousticRoute, ISettlement
        {
            public MillDrive Drive { get; set; }
            public IReadOnlyList<Residence> Homes => Array.Empty<Residence>();
            public int Attendant => -1;
            public IReadOnlyList<Point> ToCounter => Array.Empty<Point>();
            public Point FarmTrailhead => default;
            public IReadOnlyList<Point> Grazing => Array.Empty<Point>();
        }

        static void CheckAmbientSources()
        {
            var island = new RaceRoute();
            AcousticScene Hear(Point at, float y, float yaw = 0, float shelter = 0) =>
                AcousticScene.Observe(island, at, y, yaw, default, 0, false, shelter);
            foreach (int bays in new[] { Harbor.IssuedBays, Harbor.MaxBays })
            {
                island.Bays = bays;
                Point ship = island.Port.Harbor.Ship;
                Point cabin = ship + new Point(0, (ShipLayout.CabinFore + ShipLayout.CabinAft) / 2);
                float eye = ShipLayout.Floor + 1.6f;
                Require(Hear(ship, eye).Shelter == 1 && Hear(ship, Harbor.Deck + 1.6f).Shelter == 0 &&
                        Hear(ship + new Point(ShipLayout.Mid, ShipLayout.Toe), eye).Shelter == 0 &&
                        Hear(cabin, Harbor.Deck + 1.6f).Shelter == 1 && Hear(cabin, Harbor.Deck + 4).Shelter == 0 &&
                        Hear(ship, eye).Surf == 1, "ship shelter missed the berth, hatch or roof");
            }

            Point berth = island.Port.Harbor.Ship;
            float high = Harbor.Deck + 1.6f;
            float low = ShipLayout.Floor + 1.6f;
            float Across(Point from, float y, Point to, float top) =>
                new SoundContact(Cue.Call, berth + from, y).Screened(island, Hear(berth + to, top)).Obstruction;
            Point hatch = new Point(ShipLayout.Mid, ShipLayout.Toe);
            Point door = new Point((ShipLayout.JambL + ShipLayout.JambR) / 2, ShipLayout.CabinFore);
            Point panel = new Point(1, door.Z);
            Point step = new Point(0, 1);
            Require(Across(default, low, default, high) >= .63f && Across(hatch, low, hatch, high) == 0 &&
                    Across(door - step, high, door + step, high) == 0 &&
                    Across(panel - step, high, panel + step, high) >= .63f, "ship partitions lost their openings");

            // Render the environmental bus alone so the score cannot mask a reversed source.
            float[] Bed(AcousticScene scene)
            {
                var field = new Atmosphere(MixRate, island.Seed);
                field.Listen(scene);
                var samples = new float[2 * MixRate];
                for (int i = 0; i < samples.Length; i += 2) field.Add(ref samples[i], ref samples[i + 1]);
                return samples;
            }
            var center = new Point(0, 70);
            var ear = center + new Point(-4, 1);
            MillDrive Wheel(float rate) => new MillDrive(center, 2, 2, .5f, new Point(0, rate * 3),
                rate, .45f, MathF.PI / 6, 0, 16);
            island.Drive = Wheel(.4f);
            var near = Hear(ear, 1.6f);
            var right = Bed(near);
            var left = Bed(Hear(ear, 1.6f, MathF.PI));
            var quiet = Bed(Hear(ear, 1.6f, shelter: 1));
            Require(Power(right, 1) > .000001 && Power(right, 1) > 5 * Power(right) &&
                    Power(left) > 5 * Power(left, 1) && Power(quiet, 1) < .15 * Power(right, 1) &&
                    Hear(center + new Point(0, 26), 1.6f).Race == 0,
                    "mill wash lost direction, shelter or distance");
            island.Drive = Wheel(.1f);
            var slow = Hear(ear, 1.6f);
            Require(MathF.Abs(near.Race - 2 * slow.Race) < .00001f && near.RacePan == slow.RacePan &&
                    near.Surf == slow.Surf && near.Harbor == slow.Harbor, "current moved the wheel or shore");
            island.Drive = default;
            Require(Power(Bed(Hear(ear, 1.6f))) == 0, "wash without a drive");

            var ebb = new MazeVoice(MixRate, island.Seed);
            var flood = new MazeVoice(MixRate, island.Seed);
            ebb.Listen(new AcousticScene(default, 0, 0, area: AreaKind.Flood));
            flood.Listen(new AcousticScene(default, 0, 0, area: AreaKind.Flood, surge: 1));
            int sided = 0;
            double calm = 0, roar = 0;
            for (int i = 0; i < 2 * MixRate; ++i)
            {
                float el = 0, er = 0, fl = 0, fr = 0;
                ebb.Add(ref el, ref er);
                flood.Add(ref fl, ref fr);
                if (MathF.Abs(el - er) > .0001f) ++sided;
                Require(MathF.Abs((el - er) - (fl - fr)) < .000001f, "surge moved a droplet");
                calm += el * el;
                roar += fl * fl;
            }
            Require(sided > 100 && roar > 4 * calm, "flood lost droplet decay or rising water");

            foreach (int night in new[] { 0, 1 })
            {
                // Compare direct sound before unequal left and right reflections.
                var a = new MeadowVoice(MixRate, island.Seed);
                var b = new MeadowVoice(MixRate, island.Seed);
                a.Listen(new AcousticScene(default, 0, 0, song: 1, dark: night));
                b.Listen(new AcousticScene(default, 0, MathF.PI, song: 1, dark: night));
                double swap = 0, fixedEar = 0;
                for (int i = 0; i < 10 * MixRate; ++i)
                {
                    float al = 0, ar = 0, bl = 0, br = 0;
                    a.Add(ref al, ref ar);
                    b.Add(ref bl, ref br);
                    swap += Math.Abs(al - br);
                    fixedEar += Math.Abs(al - bl);
                }
                Require(fixedEar > 1 && swap < .001 * fixedEar, "wildlife followed head rotation");
            }
        }

        static void CheckAcousticRoute()
        {
            CheckAmbientSources();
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
