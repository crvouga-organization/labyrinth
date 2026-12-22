using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    // One scanned thing that lies or grows on the land. Turned about the
    // upright only, scaled evenly.
    internal readonly struct Strewn
    {
        public readonly V At;
        public readonly float Yaw, Size;
        public readonly float Girth, Reach;     // metres round its middle, metres it is drawn from
        public readonly short Part;

        internal Strewn(V at, float yaw, float size, int part)
        {
            ref readonly var scan = ref Scans.At(part);
            At = at; Yaw = yaw; Size = size; Part = (short)part;
            float wide = Max(scan.MaxX - scan.MinX, scan.MaxZ - scan.MinZ) * size, tall = scan.MaxY * size;
            Girth = .5f * Sqrt(wide * wide + tall * tall);
            Reach = Rules.Clamp(14 + 62 * Max(tall, .42f * wide), 20, 130);
        }

        // Nearer parts keep more of the scan. Bigger ones keep it for longer.
        internal int Level(float away)
        {
            int levels = Scans.At(Part).Levels;
            if (levels < 3) return levels > 1 && away > 7 + 9 * Girth ? 1 : 0;
            return away < 7 + 10 * Girth ? 0 : away < 15 + 21 * Girth ? 1 : 2;
        }
    }

    // Undergrowth, loose stones and what the sea throws up. The survey says
    // which fern or bush grows where. The rest follows from moisture, litter,
    // sand and running water. Nothing here blocks the way: rocks too big to
    // step over come from Stones, which the authority knows too.
    internal sealed class CoverScatter
    {
        const int Tile = SurveyGrid.Chunk, Across = 32, Cells = Across * Across;
        const float Cell = Tile / (float)Across, Near = 52;
        const ulong Salt = 0x534341545445UL;

        sealed class Bed
        {
            public readonly List<Strewn> Small = new List<Strewn>(), Large = new List<Strewn>();
            public Point Middle;
            public int Done;            // cells read so far
            public bool Whole;
        }

        readonly IIsland island;
        readonly ILayeredIsland layered;
        readonly CoverSurvey survey;
        readonly PlantCut plants;
        readonly Dictionary<int, Bed> beds = new Dictionary<int, Bed>();
        readonly Dictionary<int, List<Stone>> rocks = new Dictionary<int, List<Stone>>();
        readonly List<PlantObservation> patch = new List<PlantObservation>();
        readonly List<int> old = new List<int>();
        readonly Maze maze;

        public CoverScatter(IIsland island, CoverSurvey survey, Stones stones)
        {
            this.island = island;
            this.survey = survey;
            layered = island as ILayeredIsland;
            maze = Maze.For(island);
            if (layered?.Atlas?.Regrowth != null) plants = new PlantCut(layered);
            foreach (var rock in stones.All)
            {
                int tile = SurveyGrid.Owner(island.Frame.ToGeographic(rock.At));
                if (!rocks.TryGetValue(tile, out var list)) rocks.Add(tile, list = new List<Stone>());
                list.Add(rock);
            }
            foreach (var body in stones.Bodies) survey.Mark(body.At, body.Radius * .95f);
        }

        // Plans at most so many cells round the eye. True once all is laid.
        public bool Follow(Point eye, int cells)
        {
            if (plants == null) return true;
            Point geo = island.Frame.ToGeographic(eye);
            int cx = (int)Floor((geo.X + SurveyGrid.Span) / Tile), cz = (int)Floor((geo.Z + SurveyGrid.Span) / Tile);
            // The tile underfoot first, then the rings round it.
            for (int ring = 0; ring <= 2; ring++)
            for (int j = -ring; j <= ring; j++)
            for (int i = -ring; i <= ring; i++)
            {
                if (Math.Max(Math.Abs(i), Math.Abs(j)) != ring) continue;
                int x = cx + i, z = cz + j;
                if ((uint)x >= SurveyGrid.Chunks || (uint)z >= SurveyGrid.Chunks) continue;
                int tile = z * SurveyGrid.Chunks + x;
                if (!beds.TryGetValue(tile, out var bed))
                {
                    Point corner = SurveyGrid.Corner(tile);
                    beds.Add(tile, bed = new Bed { Middle = island.Frame.ToWorld(corner + new Point(Tile * .5f, Tile * .5f)) });
                }
                if (bed.Whole) continue;
                if (bed.Done == 0) { Grown(tile, bed); cells -= 96; }
                while (bed.Done < Cells && cells-- > 0) Washed(tile, bed.Done++, bed);
                if (bed.Done < Cells) return false;
                bed.Whole = true;
                if (cells <= 0) return false;
            }
            if (beds.Count <= 40) return true;
            old.Clear();
            foreach (var pair in beds) if (pair.Value.Middle.Distance(eye) > 3.5f * Tile) old.Add(pair.Key);
            foreach (int tile in old) beds.Remove(tile);
            return true;
        }

        static void Put(Bed bed, V at, float yaw, float size, int part)
        {
            var thing = new Strewn(at, yaw, size, part);
            (thing.Reach > Near ? bed.Large : bed.Small).Add(thing);
        }

        // Seats it on the lowest ground under its rim, so nothing floats.
        bool Seat(Point p, float reach, float steep, out V at)
        {
            float here = survey.Level(p), low = here, top = here;
            for (int k = 0; k < 4; k++)
            {
                float y = survey.Level(p + Point.Forward(k * PI / 2) * reach);
                low = Min(low, y); top = Max(top, y);
            }
            at = new V(p.X, .55f * low + .45f * here, p.Z);
            return top - low <= steep * 2 * reach;
        }

        // Which slice of the material library gives a part its grain close to,
        // and whether moss takes to it. Slices are numbered as the shaders do.
        internal static (int Slice, float Moss) Grain(ScanKind kind) => kind switch
        {
            ScanKind.Boulder => (15, 1), ScanKind.CoastRock => (16, .5f), ScanKind.Stone => (16, .6f),
            ScanKind.Log or ScanKind.Stump or ScanKind.Root or ScanKind.Bark => (6, 1), ScanKind.Driftwood => (6, 0),
            _ => (-1, 0)
        };

        static bool Any(ScanKind kind) => Scans.Of(kind).Count > 0;
        // Variants share a stem and end in a letter.
        static int[] Named(string stem)
        {
            var found = new List<int>();
            for (int i = 0; i < Scans.Count; i++)
                if (Scans.At(i).Name.StartsWith(stem + "-", StringComparison.Ordinal)) found.Add(i);
            return found.ToArray();
        }
        static readonly int[] Shrubs = Named("shrub"), Docks = Named("dock"), Nettles = Named("nettle"), Broad = Named("anthurium"),
            Calatheas = Named("calathea"), Shingle = Named("shingle"), Loose = Named("stone");
        static int From(int[] parts, ulong key) => parts.Length == 0 ? -1 : parts[(int)((key >> 32) % (ulong)parts.Length)];

        // Ferns and bushes stand where the survey grew them.
        void Grown(int tile, Bed bed)
        {
            if (rocks.TryGetValue(tile, out var stones))
                foreach (var rock in stones)
                {
                    Put(bed, new V(rock.At.X, rock.Y, rock.At.Z), rock.Yaw, rock.Size, rock.Part);
                    // Splinters lie about its foot.
                    ulong own = Rules.Stream(island.Seed ^ Salt, (ulong)(uint)(rock.At.X * 64) << 32 | (uint)(int)(rock.At.Z * 64));
                    int count = 2 + (int)(4 * Rules.Unit(own, 1));
                    for (int k = 0; k < count; k++)
                    {
                        ulong id = Rules.Stream(own, (ulong)k + 5);
                        Point p = rock.At + Point.Forward(2 * PI * Rules.Unit(id, 1)) * (rock.Radius * (1.05f + .55f * Rules.Unit(id, 2)));
                        if (survey.Lane(p) > 1.4f && Seat(p, .12f, 1.2f, out var at)) Pebble(bed, at, id, .7f);
                    }
                }
            patch.Clear();
            plants.Read(tile, patch);
            foreach (var plant in patch)
            {
                if (plant.Tier == PlantTier.Tree || plant.Support is Rooting.Masonry or Rooting.Tree or Rooting.StillWater) continue;
                var species = FieldGuide.Plant(plant.Site.Subtype);
                ulong key = Rules.Stream(island.Seed ^ Salt, (ulong)(8 * plant.Sample + (int)plant.Tier));
                Point root = island.Frame.ToWorld(plant.Site.At);
                if (plant.Tier == PlantTier.Litter) { Fallen(bed, root, key, plant); continue; }
                if (species.Form == GrowthForm.Fern) Ferns(bed, root, key, plant);
                else if (species.Form == GrowthForm.Shrub) Bush(bed, root, key, plant);
            }
        }

        bool Open(Point p, float radius, out CoverSpot spot)
        {
            spot = survey.At(p);
            return spot.Room > .25f && spot.Wear < .30f && spot.Lane > radius + 1.5f;
        }

        void Ferns(Bed bed, Point root, ulong key, in PlantObservation plant)
        {
            if (!Any(ScanKind.Fern)) return;
            // A stand of one kind: the frond differs from place to place.
            int count = 1 + (int)(plant.Cover / 255f * 3.4f * (.5f + Rules.Unit(key, 1)));
            for (int k = 0; k < count; k++)
            {
                ulong id = Rules.Stream(key, (ulong)k + 11);
                Point p = root + Point.Forward(2 * PI * Rules.Unit(id, 1)) * (k == 0 ? .2f : .5f + 1.3f * Rules.Unit(id, 2));
                if (!Open(p, .5f, out _) || !Seat(p, .3f, .9f, out var at)) continue;
                int part = Scans.Pick(ScanKind.Fern, (uint)(Rules.Stream(id, 3) >> 32));
                float tall = Min(plant.Site.Height, .85f) * (.62f + .6f * Rules.Unit(id, 4));
                Put(bed, at, 2 * PI * Rules.Unit(id, 5), Rules.Clamp(tall / Scans.At(part).Height, .55f, 1.9f), part);
            }
        }

        void Bush(Bed bed, Point root, ulong key, in PlantObservation plant)
        {
            bool lush = plant.Site.Subtype == 24, low = plant.Site.Height < .75f;
            bool other = Rules.Unit(key, 1) < .5f;
            int part = From(lush ? other ? Broad : Calatheas : low ? other ? Docks : Nettles : Shrubs, key);
            if (part < 0) return;
            ref readonly var scan = ref Scans.At(part);
            float size = Rules.Clamp(plant.Site.Height * (.8f + .4f * Rules.Unit(key, 2)) / scan.Height, .5f, 2.1f);
            float girth = .5f * (scan.MaxX - scan.MinX) * size;
            if (!Open(root, girth, out _) || !Seat(root, .3f, 1, out var at)) return;
            // Herbs come in patches, a bush alone.
            if (low && !lush)
                for (int k = 0; k < 5; k++)
                {
                    ulong id = Rules.Stream(key, (ulong)k + 41);
                    Point p = root + Point.Forward(2 * PI * Rules.Unit(id, 1)) * (.18f + .5f * Rules.Unit(id, 2));
                    if (Open(p, .2f, out _) && Seat(p, .1f, 1, out var by)) Put(bed, by, 2 * PI * Rules.Unit(id, 3), size * (.7f + .5f * Rules.Unit(id, 4)), part);
                }
            // Nothing tall grows in the courts. It would hide what hunts there.
            if (maze != null && maze.Contains(root) && scan.Height * size > .7f) return;
            Put(bed, at, 2 * PI * Rules.Unit(key, 3), size, part);
        }

        void Fallen(Bed bed, Point root, ulong key, in PlantObservation plant)
        {
            float mass = plant.Cover / 255f, draw = Rules.Unit(key, 1);
            var at = default(V);
            if (draw < .055f * mass + .01f && Any(ScanKind.Log)) Timber(bed, root, key, ScanKind.Log, .44f);
            else if (draw < .11f * mass && Any(ScanKind.Stump))
            {
                int part = Scans.Pick(ScanKind.Stump, (uint)(key >> 32));
                float size = Min(1, .42f / Scans.At(part).Height);
                if (Open(root, .6f, out _) && Seat(root, .35f, .7f, out at)) Put(bed, at, 2 * PI * Rules.Unit(key, 3), size, part);
            }
            else if (draw < .42f * mass && Any(ScanKind.Bark))
            {
                if (Open(root, .3f, out _) && Seat(root, .15f, .8f, out at))
                    Put(bed, at, 2 * PI * Rules.Unit(key, 3), .8f + .8f * Rules.Unit(key, 4), Scans.Pick(ScanKind.Bark, (uint)(key >> 32)));
            }
            else if (draw < .60f * mass && plant.Moisture > 105 && Any(ScanKind.Mushroom))
            {
                if (Open(root, .3f, out _) && Seat(root, .12f, .8f, out at))
                    Put(bed, at, 2 * PI * Rules.Unit(key, 3), .8f + .7f * Rules.Unit(key, 4), Scans.Pick(ScanKind.Mushroom, (uint)(key >> 32)));
            }
        }

        // Rolls to rest across the slope. Kept below the knee, so that nobody
        // needs to walk round it.
        void Timber(Bed bed, Point p, ulong key, ScanKind kind, float knee)
        {
            int part = Scans.Pick(kind, (uint)(Rules.Stream(key, 7) >> 32));
            ref readonly var scan = ref Scans.At(part);
            float size = Min(1.5f, knee * (.65f + .35f * Rules.Unit(key, 8)) / scan.Height), half = .5f * (scan.MaxX - scan.MinX) * size;
            if (!Open(p, half, out _)) return;
            float east = survey.Level(p + new Point(1, 0)) - survey.Level(p - new Point(1, 0)), north = survey.Level(p + new Point(0, 1)) - survey.Level(p - new Point(0, 1));
            Point down = new Point(east, north), along = down.Squared > .003f ? down.Unit.Right : Point.Forward(2 * PI * Rules.Unit(key, 9));
            float a = survey.Level(p + along * (half * .8f)), b = survey.Level(p - along * (half * .8f)), mid = survey.Level(p);
            if (Abs(a - b) > .22f || mid > Max(a, b) + .15f || mid < Min(a, b) - .25f) return;
            // The part lies along its own X.
            float yaw = -Atan2(along.Z, along.X);
            Put(bed, new V(p.X, Min(mid, .5f * (a + b)) - .02f, p.Z), yaw, size, part);
        }

        void Pebble(Bed bed, V at, ulong key, float scale)
        {
            int part = From(Loose, key);
            if (part < 0) return;
            float draw = Rules.Unit(key, 21), high = (.07f + .10f * draw + .20f * draw * draw * draw) * scale;
            float size = Rules.Clamp(high / Scans.At(part).Height, .25f, 2.2f);
            if (Scans.At(part).Height * size < Stones.Knee * .9f) Put(bed, at - new V(0, .15f * high, 0), 2 * PI * Rules.Unit(key, 22), size, part);
        }

        // What water, weather and wheels have left on two metres of ground.
        void Washed(int tile, int cell, Bed bed)
        {
            ulong key = Rules.Stream(island.Seed ^ Salt, (ulong)tile << 16 | (uint)cell);
            Point geo = SurveyGrid.Corner(tile) + new Point(cell % Across + Rules.Unit(key, 1), cell / Across + Rules.Unit(key, 2)) * Cell;
            Point p = island.Frame.ToWorld(geo);
            var spot = survey.At(p);
            float above = spot.Height - Harbor.Sea, draw = Rules.Unit(key, 3), yaw = 2 * PI * Rules.Unit(key, 4);
            if (above < -1.1f || spot.Room < .2f && above > .1f) return;
            var ground = island.Sample(p);
            bool fresh = ground.Water > Harbor.Sea + .06f;
            float depth = ground.Water - ground.Y;
            var at = default(V);
            uint pick = (uint)(key >> 32);
            if (fresh && depth > -.35f && depth < .8f)
            {
                // Bed and banks of a brook.
                if (draw < .10f && Shingle.Length > 0 && Seat(p, .5f, .5f, out at))
                    Put(bed, at, yaw, .55f + .4f * Rules.Unit(key, 5), From(Shingle, key));
                else if (draw < .62f)
                    for (int k = 0; k < 2; k++)
                    {
                        ulong id = Rules.Stream(key, (ulong)k + 31);
                        Point q = p + Point.Forward(2 * PI * Rules.Unit(id, 1)) * (.7f * k);
                        if (Seat(q, .1f, 1.5f, out at)) Pebble(bed, at, id, 1.5f);
                    }
                return;
            }
            if (spot.Sand > .25f && above < 2.2f)
            {
                // The highest wave of the last days leaves a line of wrack.
                float line = 1 - Min(1, Abs(above - .72f - .16f * Sin(p.X * .31f + 1.7f * Sin(p.Z * .19f))) * 4.2f);
                if (above < -.05f)
                {
                    if (draw < .05f && Seat(p, .1f, 1, out at)) Pebble(bed, at, key, 1.2f);
                    return;
                }
                if (spot.Wear > .35f) return;
                if (draw < .52f * line && Any(ScanKind.Seaweed)) { if (Seat(p, .3f, .5f, out at)) Put(bed, at, yaw, .6f + .7f * Rules.Unit(key, 5), Scans.Pick(ScanKind.Seaweed, pick)); }
                else if (draw < .52f * line + .09f * Rules.Clamp(line + .3f, 0, 1) && Any(ScanKind.Driftwood)) Timber(bed, p, key, ScanKind.Driftwood, .30f);
                else if (draw > .93f && line > .05f && Any(ScanKind.Shell)) { if (Seat(p, .08f, .6f, out at)) Put(bed, at, yaw, .7f + .5f * Rules.Unit(key, 5), Scans.Pick(ScanKind.Shell, pick)); }
                else if (draw > .86f && Seat(p, .1f, 1, out at)) Pebble(bed, at, key, 1);
                return;
            }
            if (above < .2f) return;
            // Kicked aside on the road, weathered out of thin soil, or turned
            // up by nothing in particular in the meadow.
            float slope = .5f * (Abs(survey.Level(p + new Point(1, 0)) - survey.Level(p - new Point(1, 0))) + Abs(survey.Level(p + new Point(0, 1)) - survey.Level(p - new Point(0, 1))));
            float chance = spot.Lane > 1.25f && spot.Lane < 2.4f ? .16f : spot.Lane < 1.25f ? .015f : .012f + .38f * Rules.Ease((slope - .28f) * 3) + .05f * spot.Litter;
            if (draw < chance && Seat(p, .1f, 1.6f, out at)) Pebble(bed, at, key, spot.Lane < 2.4f ? .7f : 1);
        }

        // Sorts what shows from here by part and level. near is the camera's
        // test of a ball. Things shrink into the grass before they go.
        public void Choose(V eye, Func<V, float, bool> seen, List<Strewn>[] sorted)
        {
            foreach (var list in sorted) list.Clear();
            var from = new Point(eye.X, eye.Z);
            foreach (var bed in beds.Values)
            {
                float gap = bed.Middle.Distance(from) - Tile * .7072f;
                if (gap > 130) continue;
                Take(bed.Large);
                if (gap < Near) Take(bed.Small);
            }

            void Take(List<Strewn> things)
            {
                for (int i = 0; i < things.Count; i++)
                {
                    var t = things[i];
                    float away = (t.At - eye).Length();
                    if (away > t.Reach || !seen(t.At, t.Girth * 1.1f)) continue;
                    float share = Rules.Ease((t.Reach - away) / (.16f * t.Reach));
                    sorted[3 * t.Part + t.Level(away)].Add(share >= 1 ? t : new Strewn(t.At, t.Yaw, t.Size * share, t.Part));
                }
            }
        }

        // For the studio and for checks.
        internal IEnumerable<Strewn> All
        {
            get
            {
                foreach (var bed in beds.Values)
                {
                    foreach (var t in bed.Small) yield return t;
                    foreach (var t in bed.Large) yield return t;
                }
            }
        }
    }
}
