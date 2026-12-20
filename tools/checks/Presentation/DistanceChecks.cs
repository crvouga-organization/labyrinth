using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Player;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Contracts
{
    public sealed partial class WildlifeRoutes
    {
        // A presentation fixture can put many distinct feeding points
        // in the same view without building a whole island around them.
        internal WildlifeRoutes(WildRange[] herd) { Ranges = Array.AsReadOnly(herd); }
    }
}

namespace Labyrinth.Art
{
    public sealed partial class WildBody
    {
        internal int PadTip(int leg)
        {
            for (int i = 0; i < bind.Length; ++i)
                if (bind[i].Joint == Leg + 4 * leg + 3 && bind[i].At.Y == 0) return i;
            return -1;
        }
    }
}

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckOutline(WildBody middle, WildBody outline)
        {
            var a = new AnimalSkin.Frame[middle.Coat.Length];
            var b = new AnimalSkin.Frame[outline.Coat.Length];
            float length = middle.Species.Length;
            float Edge(AnimalSkin.Frame[] points, V normal)
            {
                float reach = float.NegativeInfinity;
                foreach (var p in points) reach = Max(reach, V.Dot(p.At, normal));
                return reach;
            }
            for (int i = 0; i < 20; ++i)
            {
                float phase = i / 20f;
                var p = new WildPose(default, 0, new Point(0, 1), -.12f, length, phase * length,
                                     WildAction.Outward, WildSupport.Ground, 0, crossSlope: .1f);
                middle.Pose(p, phase, 0, a);
                outline.Pose(p, phase, 0, b);
                for (int leg = 0; leg < 4; ++leg)
                {
                    int old = middle.PadTip(leg), next = outline.PadTip(leg);
                    Require(old >= 0 && next >= 0 && a[old].At == b[next].At,
                            "distant stance moved the planted toe");
                }
                for (int j = 0; j < 16; ++j)
                {
                    float theta = j * PI / 8;
                    var side = new V(0, Sin(theta), Cos(theta));
                    var top = new V(Sin(theta), 0, Cos(theta));
                    Require(Abs(Edge(a, side) - Edge(b, side)) < .042f * length &&
                            Abs(Edge(a, top) - Edge(b, top)) < .042f * length,
                            "distant stride changed the profile by more than two pixels at 28 lengths");
                }
            }
        }

        static void CheckDistance(Geography frame)
        {
            AnimalSpecies deer = GuideForm(Creature.Deer);
            float size = deer.Length;
            var forward = new Point(0, 1);
            const int distant = 60;
            var herd = new WildRange[3 + distant];
            void Place(int i, Point point)
            {
                var home = new Colony { Home = Refuge.Lair, Species = deer.Id, Population = 1 };
                var trail = new WildTrail(new List<TrailPoint>
                {
                    new TrailPoint(point, 0, WildSupport.Ground)
                }, TrailEnd.Resource);
                herd[i] = new WildRange(i, home, default, deer, forward, trail, trail, TrailEnd.Resource);
            }
            // Two close companions lose priority if a farther visitor
            // in front of them in the census enters the cone first.
            Place(0, new Point(0, 5.5f * size));
            Place(1, new Point(-size, 2 * size));
            Place(2, new Point(size, 3 * size));
            for (int i = 0; i < distant; ++i)
                Place(3 + i, new Point(2 * (i % 10) - 9, 35 + i / 10 * 2) * size);
            var visitors = new WildlifeRoutes(herd);
            var batch = new WildBatch(frame, visitors);
            int tick = 0;
            while (tick < Rules.Day && !herd[0].ObserveSlot(tick, 0, out _, out _)) ++tick;
            Require(tick < Rules.Day, "no feeding visit");
            float seconds = (float)tick / Rules.Hz;
            var close = new WildBody(deer, true);
            var middle = new WildBody(deer, false);
            var distantBody = middle.Silhouette();
            var skin = new AnimalSkin.Frame[close.Coat.Length];
            var lookup = new AtlasWildlife(visitors);
            for (int angle = -2; angle <= 2; ++angle)
            {
                batch.Show(default, 1.6f, angle * PI / 180, 0, tick, seconds, .53f);
                Require(batch.Bodies == herd.Length && batch.Detailed == 2 && batch.Omitted == 0 &&
                        batch.Count == 2 * close.Coat.Length + middle.Coat.Length + distant * distantBody.Coat.Length &&
                        batch.Count <= 12288 && batch.Frames.Length == 20480, "distant herd displaced a close visitor");
                for (int i = 1; i <= 2; ++i)
                {
                    Require(herd[i].ObserveSlot(tick, 0, out int member, out var pose), "missing feeder");
                    close.Pose(pose, seconds, member, skin);
                    int start = (i - 1) * skin.Length;
                    for (int v = 0; v < skin.Length; ++v)
                        Require(batch.Frames[start + v].At == skin[v].At, "changed the closest animal during a pan");
                }
            }

            // A pick on any corner of the reduced leg, ear or horn
            // still names the same animal and physical clock.
            int offset = 2 * close.Coat.Length + middle.Coat.Length;
            var hit = new AtlasHit(herd[3].Food[0].At, 0, AtlasSurface.Animal, "Wildlife");
            for (int i = 0; i < distantBody.Coat.Length; ++i)
            {
                var trace = lookup.Resolve(hit, batch.Frames[offset + i].At, tick, seconds);
                Require(trace.Colony == herd[3].Index + 1 && trace.Member == 1 &&
                        trace.Pose.HasValue && trace.Pose.Value.At.Equals(herd[3].Food[0].At),
                        "compact silhouette lost the journey");
            }
        }
    }
}
