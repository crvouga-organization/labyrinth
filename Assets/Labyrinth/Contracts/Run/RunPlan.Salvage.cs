using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // The original camp was a broken hull regardless of the land around it.
    // Keep its number and that of every store in an expedition already at sea.
    public enum Wreckage : byte { Hull, Cart, Packs }

    public sealed partial class RunPlan
    {
        // Metres of rise per metre right and forward through the load.
        public Point WreckGrade { get; private set; }
        public int SalvageTrail { get; private set; } = -1;
        // A walker can cross ankle-deep flats on a spur off the road.
        // The search itself still needs a dry place to stand.
        public const float TrailDepth = .30f;
        public const float AxleHalf = .69f;
        public const float AxleZ = -.17f;

        public static float SalvageRadius(Wreckage kind) =>
            kind == Wreckage.Hull ? 1.66f : kind == Wreckage.Cart ? 1.45f : 1.16f;

        void Wreck(Wreckage kind, Point at, Point face)
        {
            Put(SpotKind.Wreck, Ring.None, at, face, Edition >= 3 ? SalvageRadius(kind) : 1.5f,
                (int)kind, -1, 6, new Lot(Ware.Jerkin), new Lot(Ware.Salt), new Lot(Ware.Bandage));
            for (int i = 0; i < 3; i++)
                lairs.Add(new FoeDen(FoeKind.Rat, at + face * (2.2f + .5f * i) + face.Right * (i - 1), -1));
        }

        // Compare evidence of a fall from the road with evidence of a
        // stranding. Both need room for the load, burrows and a dry landing.
        // Keep a porter's lost packs if neither accident fits this island.
        IEnumerable<object> Salvage(Pitches land, List<Point> chosen, Point bestAt, Point face)
        {
            Point[] path = trails[trails.Count - 1];
            trails.RemoveAt(trails.Count - 1);
            float best = 0;
            Wreckage result = Wreckage.Packs;

            void Consider(Wreckage kind, float merit, Point p, Point dir)
            {
                if (merit <= best || !land.Clear(p, 1.75f) || !Apart(p, 2.5f)) return;
                for (int i = 0; i + 1 < chosen.Count; i++)
                    if (p.Distance(chosen[i]) < 14) return;
                if (!Lodged(land, p, dir, land.Level(p, out _))) return;
                Point foot = p + dir * 2.1f;
                Point[] route = land.Trail(Nearest(foot), foot);
                if (route == null || !ClearSalvage(route, p)) return;
                best = merit;
                result = kind;
                bestAt = p;
                face = dir;
                path = route;
            }

            Spills(land, Consider);
            yield return null;
            foreach (var _ in Strand(land, Consider)) yield return null;
            chosen[chosen.Count - 1] = bestAt;
            SalvageTrail = trails.Count;
            trails.Add(path);
            float Rise(Point span) => (island.Sample(bestAt + span).Y - island.Sample(bestAt - span).Y) / (2 * span.Length);
            WreckGrade = new Point(Rise(face.Right * .74f), Rise(face * 1.22f));
            land.Keep(bestAt, 2.25f);
            Wreck(result, bestAt, face);
        }

        // Read both directions of travel. A run downhill into a turn
        // favours a broken axle on the outside, below a worn shoulder.
        void Spills(Pitches land, Action<Wreckage, float, Point, Point> consider)
        {
            float length = roadLength;
            for (float d = 10; d + 10 < length; d += 5)
            {
                Point a = Along((d - 8) / length, out _), p = Along(d / length, out _);
                Point b = Along((d + 8) / length, out _);
                if (p.Distance(island.Port.Center) < 36 || a.Distance(b) < 8) continue;
                var lane = island.Sample(p);
                float descent = MathF.Max(land.Level(a, out _), land.Level(b, out _)) - lane.Y;
                for (int side = -1; side <= 1; side += 2)
                {
                    Point outwards = (b - a).Unit.Right * side;
                    float bend = ((p - a).Unit - (b - p).Unit).Dot(outwards);
                    if (bend < -.05f || descent < .35f && bend < .18f) continue;
                    Point q = p + outwards * 6;
                    if (Maze.Contains(q) || land.RoadGap(q) < 4.5f) continue;
                    float fall = lane.Y - land.Level(q, out _);
                    if (fall < -.06f || !land.Walk(p, q, .85f)) continue;
                    float risk = .24f * Rules.Clamp(descent / 1.7f, 0, 1) + .30f * Rules.Clamp(bend, 0, 1) +
                        .28f * Rules.Clamp(fall / .9f, 0, 1) + .18f * lane.Wear;
                    consider(Wreckage.Cart, risk, q, outwards * -1);
                }
            }
        }

        const int ShoreReach = 120;

        // A stranding must be within 120 m of the road. In survey
        // coordinates every segment lies between its endpoints.
        // Keep a spare cell for rotation and rounding at the limit.
        internal (int Left, int Right, int First, int Last) ShoreBounds(Geography frame)
        {
            const int n = SurveyGrid.Side, margin = ShoreReach / SurveyGrid.Step + 1;
            int left = n, right = 0, first = n, last = 0;
            foreach (Point bend in roadLine)
            {
                Point p = frame.ToGeographic(bend);
                int x = SurveyGrid.Half + (int)MathF.Round(p.X / SurveyGrid.Step);
                int z = SurveyGrid.Half + (int)MathF.Round(p.Z / SurveyGrid.Step);
                left = Math.Min(left, x - margin);
                right = Math.Max(right, x + margin);
                first = Math.Min(first, z - margin);
                last = Math.Max(last, z + margin);
            }
            return (Math.Max(1, left), Math.Min(n - 2, right), Math.Max(1, first), Math.Min(n - 2, last));
        }

        // Start on the unoccupied coast. Find the run of sea a fragment
        // could have crossed before asking if a crew can reach it on foot.
        IEnumerable<object> Strand(Pitches land, Action<Wreckage, float, Point, Point> consider)
        {
            if (island is not ILayeredIsland layer || layer.Atlas == null) yield break;
            var map = layer.Atlas.Land;
            var frame = layer.Frame;
            const int n = SurveyGrid.Side;
            var (left, right, first, last) = ShoreBounds(frame);
            // Eight bearings across an actual land/sea boundary, with
            // room to check the shallows and the wave approach beyond.
            int approaches = 0;
            for (int row = first; row <= last; row++)
            for (int cell = row * n + left; cell <= row * n + right; cell++)
            {
                LandCell bank = map[cell];
                if ((bank.Form & (Landform.Sea | Landform.Channel | Landform.Lake | Landform.Cliff)) != 0 ||
                    bank.BedCm < Harbor.Sea * 100 || bank.BedCm > (Harbor.Sea + 1.85f) * 100) continue;
                Point shore = frame.ToWorld(SurveyGrid.At(cell));
                if (shore.Distance(island.Port.Landing) < 15 || Maze.Contains(shore)) continue;
                float distance = -1;
                for (int z = -1; z <= 1; z++)
                for (int x = -1; x <= 1; x++)
                {
                    LandCell sea = map[cell + x + n * z];
                    if ((sea.Form & Landform.Sea) == 0) continue;
                    if (distance < 0) distance = Nearest(shore).Distance(shore);
                    if (distance > ShoreReach) break;
                    Point outward = new Point(x, z).Unit;
                    Point dir = (frame.North.Right * -x + frame.North * -z).Unit;
                    // A creek or a pool is not an approach from the sea.
                    int fetch = 0;
                    for (int step = 2; step <= 16; step++)
                    {
                        Point p = SurveyGrid.At(cell) + outward * (step * SurveyGrid.Step);
                        int site = SurveyGrid.Index(p);
                        if (site < 0 || (map[site].Form & Landform.Sea) == 0) break;
                        fetch += SurveyGrid.Step;
                    }
                    if (fetch < 16) continue;
                    // Each possible approach can try four laden walks
                    // from the road, with up to eleven routes apiece.
                    if (++approaches % 3 == 0) yield return null;
                    for (int k = 0; k < 4; k++)
                    {
                        Point p = shore + dir * (k * 1.4f);
                        float bed = land.Level(p, out float water);
                        float height = bed - Harbor.Sea;
                        if (height < .35f || height > 1.65f || water > bed) continue;
                        if (!SeaRun(land, p, bed, dir, out float shoal)) continue;
                        float risk = .22f * fetch / (15 * SurveyGrid.Step) + .16f * bank.Salt / 255 +
                            .16f * bank.Wind / 255 + .22f * shoal + .14f * (1 - MathF.Abs(height - .72f)) +
                            .10f * (1 - distance / ShoreReach);
                        consider(Wreckage.Hull, risk, p, dir);
                    }
                }
            }
        }

        bool SeaRun(Pitches land, Point at, float last, Point inland, out float shoal)
        {
            // Sample the finished bank as well. A shallow bar can catch
            // a keel. Dry ground, a jetty or a second shore stop the run.
            shoal = 0;
            bool wet = false;
            for (int i = 1; i <= 15; i++)
            {
                Point p = at - inland * i;
                float bed = land.Level(p, out float water);
                if ((!wet && bed > last + .18f) || water > Harbor.Sea + .05f ||
                    PlantSupport.OnTimber(island.Port.Harbor, p, .9f)) return false;
                last = bed;
                float depth = water - bed;
                if (depth > .12f)
                {
                    wet = true;
                    if (i >= 8) shoal += MathF.Max(0, 1 - depth / 2) / 8;
                }
                else if (wet || i >= 10) return false;
            }
            return last < Harbor.Sea - .55f;
        }

        bool Lodged(Pitches land, Point p, Point dir, float y)
        {
            // Test the keel, broken frames and wheel seats against the
            // finished bank. Keep a dry refuge behind the scattered goods.
            for (int i = -1; i <= 1; i++)
            {
                for (int side = -1; side <= 1; side++)
                {
                    Point edge = p + dir * (i * 1.22f) + dir.Right * (side * .74f);
                    if (MathF.Abs(land.Level(edge, out _) - y) > .2f) return false;
                }
                Point burrow = p + dir * (2.7f + .5f * i) + dir.Right * i;
                if (!land.Clear(burrow, .46f, false) || !land.Walk(p + dir * 2.1f, burrow, .35f)) return false;
            }
            return true;
        }

        static bool ClearSalvage(Point[] path, Point p)
        {
            for (int i = 1; i < path.Length; ++i)
            {
                Point a = path[i - 1], edge = path[i] - a;
                Point q = a + edge * Rules.Clamp((p - a).Dot(edge) / MathF.Max(edge.Squared, .0001f), 0, 1);
                if (q.Distance(p) < 2) return false;
            }
            return true;
        }
    }
}
