using System;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;
using static Labyrinth.World.Terrain;

namespace Labyrinth.World
{
    // One north-up survey. The structural field never depends on the landing,
    // the port economy, the masonry stream or the current season's rain.
    internal static class Watershed
    {
        internal static Terrain Build(ulong seed, int scale, float rainScale, Action<string> report,
                                      CancellationToken token)
        {
            ulong weather = Rules.Stream(seed, 101);
            float latitude = Quantize(Signed(weather, 1) * 1.03f, 10000);
            float heat = Quantize(29 - MathF.Abs(latitude) * 18 + 2 * Signed(weather, 2), 10);
            float rain = Quantize((68 + 252 * Rules.Unit(weather, 3)) * rainScale, 10);
            var climate = new Climate(rain, latitude, Quantize(12 + latitude * 2.7f, 100),
                                      Quantize(Saturate(0.32f + rain / 510), 1000), heat);
            var land = new Terrain(seed, scale, climate, Bearings[Rules.Stream(weather, 4) % 32]);
            Uplift(land, token);
            report("Weathering the slopes");
            var drainage = new Drainage();
            for (int pass = 0; pass < 2; pass++)
            {
                drainage.Route(land.Cells, token);
                drainage.Erode(land.Cells);
            }
            report("Tracing catchments and flood plains");
            drainage.Route(land.Cells, token);
            drainage.Inundate(land.Cells, rain);
            report("Surveying soil and habitats");
            HabitatSurvey(land, token);
            return land;
        }

        readonly struct Massif
        {
            readonly Point center, strike;
            readonly float length, width, lift;
            internal Massif(Point center, Point strike, float length, float width, float lift)
            {
                this.center = center;
                this.strike = strike;
                this.length = length;
                this.width = width;
                this.lift = lift;
            }

            internal float Rise(Point p)
            {
                Point d = p - center;
                float u = d.Dot(strike) / length, v = d.Dot(strike.Right) / width;
                if (MathF.Abs(u) >= 1 || MathF.Abs(v) > 1.65f) return 0;
                // Asymmetric dip and bending of the fold along strike.
                v = (v + 0.24f * u * u) * (1 + u * 0.27f);
                return lift * MathF.Max(0, 1 - u * u - v * v);
            }
        }

        static void Uplift(Terrain land, CancellationToken token)
        {
            ulong rock = Rules.Stream(land.Seed, 201);
            var strike = Bearings[Rules.Stream(rock, 1) % 32];
            var center = new Point(44 * Signed(rock, 2), 44 * Signed(rock, 3));
            float length = 476 + 44 * Signed(rock, 4), width = 316 + 45 * Signed(rock, 5);
            float lift = 70 + 8 * Signed(rock, 6);
            // Same fold, four masses. A centred belt was making every island the same oval.
            float spurScale = 1;
            switch ((int)(Rules.Stream(rock, 40) % 4))
            {
                case 1:
                    length *= 1.35f;
                    width *= 0.72f;
                    center += strike * (90 * Signed(rock, 41));
                    spurScale = 0.72f;
                    break;
                case 2:
                    length *= 0.92f;
                    width *= 1.28f;
                    lift *= 0.72f;
                    spurScale = 0.58f;
                    break;
                case 3:
                    center += new Point(120 * Signed(rock, 42), 100 * Signed(rock, 43));
                    lift *= 0.88f;
                    spurScale = 1.08f;
                    break;
            }
            var belt = new Massif(center, strike, length, width, lift);
            var spurs = new Massif[8];
            for (int i = 0; i < spurs.Length; i++)
            {
                ulong id = Rules.Stream(rock, (ulong)(30 + i));
                Point along = strike * (Signed(id, 1) * 320);
                Point across = strike.Right * ((i % 2 == 0 ? 1 : -1) * (135 + 200 * Rules.Unit(id, 2)));
                spurs[i] = new Massif(center + along + across, Bearings[Rules.Stream(id, 3) % 32],
                    176 + 85 * Signed(id, 4), 102 + 52 * Signed(id, 5), (47 + 15 * Signed(id, 6)) * spurScale);
            }
            var fault = Bearings[Rules.Stream(rock, 7) % 32];
            float offset = 140 * Signed(rock, 8);
            float scale = 1 / (1 + land.Scale * 0.10f);
            token.ThrowIfCancellationRequested();
            var fold = new NoiseGrid(rock + 9, 192, scale);
            var fracture = new NoiseGrid(rock + 10, 88, scale);
            var slipField = new NoiseGrid(rock + 11, 100, scale);
            var hardRock = new NoiseGrid(rock + 12, 110, scale);
            var grain = new NoiseGrid(rock + 13, 39, scale);
            var joint = new NoiseGrid(rock + 14, 78, scale);
            var seam = new NoiseGrid(rock + 15, 28, scale);
            var vein = new NoiseGrid(rock + 16, 12, scale);
            var shearX = new NoiseGrid(rock + 17, 99, scale);
            var splitX = new NoiseGrid(rock + 18, 42, scale);
            var crackX = new NoiseGrid(rock + 19, 17, scale);
            var shearZ = new NoiseGrid(rock + 20, 99, scale);
            var splitZ = new NoiseGrid(rock + 21, 42, scale);
            var crackZ = new NoiseGrid(rock + 22, 17, scale);
            var coast = new NoiseGrid(rock + 23, 210, scale);
            var bay = new NoiseGrid(rock + 24, 96, scale);
            var headland = new NoiseGrid(rock + 25, 54, scale);
            for (int i = 0; i < Length; i++)
            {
                if (i % (Size * 8) == 0) token.ThrowIfCancellationRequested();
                int x = i % Size, z = i / Size;
                Point p = At(i) * scale;
                float bend = fold[x, z] * 56 + fracture[x, z] * 14;
                Point folded = p + strike.Right * bend;
                float d = (p - center).Dot(fault) + offset + 32 * slipField[x, z];
                float slip = Rules.Ease(0.5f + d / 21) - 0.5f;
                folded += fault.Right * (slip * 32);
                // Cross-joints split younger spurs more strongly than the
                // older basement. The two displacement fields are independent.
                Point shear = new Point(
                    29 * shearX[x, z] + 9 * splitX[x, z] + 3 * crackX[x, z],
                    29 * shearZ[x, z] + 9 * splitZ[x, z] + 3 * crackZ[x, z]);
                float core = belt.Rise(folded);
                float uplift = belt.Rise(folded + shear * (0.21f + 0.64f * Rules.Ease((48 - core) / 22)));
                foreach (var spur in spurs)
                {
                    float height = spur.Rise(folded + shear);
                    uplift = MathF.Max(uplift, height) + MathF.Min(uplift, height) * 0.087f;
                }
                float hard = Saturate(0.5f + hardRock[x, z] * 0.48f +
                                      grain[x, z] * 0.23f);
                float joints = joint[x, z] * 5 + seam[x, z] * 1.45f +
                               vein[x, z] * 0.34f;
                float ridge = MathF.Max(0, 1 - MathF.Abs(d) / 34);
                float heightM = uplift - 26 + joints + (hard - 0.5f) * 7 +
                                (slip * 11 + ridge * ridge * 14) * hard;
                // Broad alluvial benches and resistant teeth, with a submerged
                // apron fading to constant open water outside the survey.
                if (heightM > 0) heightM *= 0.55f + 0.009f * heightM;
                // A chebyshev apron cut a square coast on every seed. The radial
                // mix takes the corners off. The inner 260 m stays one mass.
                Point here = At(i);
                float radial = here.Length;
                float chebyshev = MathF.Max(MathF.Abs(here.X), MathF.Abs(here.Z));
                float warp = 22 * coast[x, z] + 14 * bay[x, z] + 7 * headland[x, z];
                float inland = Extent - (0.38f * chebyshev + 0.62f * radial) + warp;
                float apron = Rules.Ease(inland / 64);
                float mass = Rules.Ease((260 - radial) / 70);
                apron = MathF.Max(apron, mass);
                heightM = (heightM + 36) * apron * Rules.Ease((uplift + 5) / 19) - 36;
                float acrossFault = MathF.Abs(here.Dot(fault) - offset * 0.2f);
                float seaward = here.Dot(fault.Right);
                float notch = Rules.Ease((26 - acrossFault) / 14) * Rules.Ease((seaward - 140) / 46);
                heightM -= notch * (1 - mass) * 32;
                ref var earth = ref land.Cells[i];
                earth.Rock = earth.Bed = Cm(Harbor.Sea + heightM);
                earth.Resistance = Fraction(hard);
            }
        }

        // Priority-Flood from ocean-connected cells. Every receiver is already
        // settled. Flat ponds therefore have an outlet and accumulation order
        // is acyclic even at centimetre precision.
        sealed class Drainage
        {
            readonly int[] next = new int[Length], order = new int[Length], area = new int[Length];
            readonly short[] level = new short[Length];
            readonly Frontier open = new Frontier(Length);
            int count;

            internal void Route(Earth[] cells, CancellationToken token)
            {
                const int unknown = -2, ocean = -1;
                Array.Fill(next, unknown);
                int tail = 1;
                order[0] = 0;
                next[0] = ocean;
                for (int j = 0; j < tail; j++)
                {
                    int i = order[j];
                    for (int k = 0; k < 4; k++)
                    {
                        int n = i + Adjacent[k];
                        if ((uint)n >= Length || next[n] != unknown) continue;
                        if (cells[n].Bed <= Tide)
                        {
                            order[tail++] = n;
                            next[n] = ocean;
                        }
                        else
                        {
                            level[n] = cells[n].Bed;
                            next[n] = i;
                            open.Offer(n, level[n]);
                        }
                    }
                }
                count = 0;
                while (open.Count > 0)
                {
                    if ((count & 4095) == 0) token.ThrowIfCancellationRequested();
                    int i = open.Take();
                    order[count++] = i;
                    area[i] = 1;
                    int steepest = 0;
                    for (int k = 0; k < Adjacent.Length; k++)
                    {
                        int n = i + Adjacent[k];
                        if (next[n] == unknown)
                        {
                            level[n] = Math.Max(level[i], cells[n].Bed);
                            next[n] = i;
                            open.Offer(n, level[n]);
                        }
                        else
                        {
                            int fall = level[i] - (next[n] == ocean ? Tide : level[n]);
                            int slope = fall * (k < 4 ? 1000 : 707);
                            if (slope > steepest) { steepest = slope; next[i] = n; }
                        }
                    }
                }
                for (int j = count - 1; j >= 0; j--)
                {
                    int i = order[j];
                    if (next[next[i]] != ocean) area[next[i]] += area[i];
                }
            }

            internal void Erode(Earth[] cells)
            {
                var change = new int[Length];
                for (int j = 0; j < count; j++)
                {
                    int i = order[j], n = next[i];
                    float drop = MathF.Max(0, cells[i].Height - cells[n].Height);
                    float grade = drop / At(i).Distance(At(n));
                    // A bounded storm cuts soft rock and leaves some fines at
                    // the next footslope. Steep faces also shed loose talus.
                    float cut = MathF.Min(0.65f, MathF.Sqrt(area[i]) * grade *
                                          (0.13f - cells[i].Resistance * 0.00036f));
                    float loose = MathF.Max(0, grade - 0.58f) * 0.65f;
                    int removed = Cm(MathF.Min(drop * 0.36f, cut + loose));
                    change[i] -= removed;
                    change[n] += removed / 3;
                }
                for (int i = 0; i < Length; i++) cells[i].Bed += (short)change[i];
            }

            internal void Inundate(Earth[] cells, float rain)
            {
                for (int i = 0; i < Length; i++) cells[i].Stage = Tide;
                for (int j = 0; j < count; j++)
                {
                    int i = order[j], n = next[i];
                    ref Earth e = ref cells[i];
                    e.Catchment = (ushort)Math.Min(area[i], ushort.MaxValue);
                    if (level[i] > e.Bed) e.Stage = level[i];
                    if (area[i] < 360) continue;
                    // Perennial channels are incised by long-term catchment.
                    // This season's supply changes velocity, not old rock.
                    e.Stage = level[i];
                    e.Bed = (short)Math.Min(e.Bed, e.Stage - 44 - Math.Min(45, area[i] / 52));
                    float fall = MathF.Max(0, e.Stage - cells[n].Stage) / 100;
                    float velocity = MathF.Min(2.9f, (0.48f + MathF.Sqrt(fall) * 0.78f +
                                     0.009f * MathF.Sqrt(area[i])) * MathF.Sqrt(rain / 160));
                    var v = (At(n) - At(i)).Unit * velocity;
                    e.Vx = (sbyte)Round(v.X * 40);
                    e.Vz = (sbyte)Round(v.Z * 40);
                }
                // Interpolate a wet cross-section to both dry banks, including
                // the otherwise dry corners of diagonal river steps.
                for (int j = 0; j < count; j++)
                {
                    int i = order[j];
                    if (!cells[i].Wet) continue;
                    foreach (int step in Adjacent)
                    {
                        ref Earth bank = ref cells[i + step];
                        if (bank.Wet) continue;
                        bank.Stage = (short)Math.Max(bank.Stage, Math.Min(cells[i].Stage, bank.Bed - 75));
                    }
                }
            }
        }

        static void HabitatSurvey(Terrain land, CancellationToken token)
        {
            var cells = land.Cells;
            ulong seed = Rules.Stream(land.Seed, 301);
            float rain = land.Climate.RainMm / 300;
            for (int i = 0; i < Length; i++)
            {
                if (i % (Size * 12) == 0) token.ThrowIfCancellationRequested();
                ref Earth e = ref cells[i];
                if (e.Bed <= Tide && e.Catchment == 0)
                {
                    e.Moisture = e.Flood = e.Exposure = 255;
                    continue;
                }
                var p = At(i);
                float grade = 0, shadow = 0, water = 0;
                for (int k = 0; k < 4; k++)
                    grade = MathF.Max(grade, MathF.Abs(e.Height - cells[i + Adjacent[k]].Height) / Step);
                for (int m = 8; m <= 96; m += 16)
                {
                    Point up = p - land.Wind * m;
                    if (Inside(up, Step))
                        shadow = MathF.Max(shadow, (cells[Index(up)].Height - e.Height) / m);
                }
                for (int z = -2; z <= 2; z++)
                for (int x = -2; x <= 2; x++)
                {
                    var near = cells[i + z * Size + x];
                    if (!near.Wet) continue;
                    float head = MathF.Max(0, e.Height - near.Stage * 0.01f);
                    water = MathF.Max(water, 1 / (1 + head * 0.85f + 0.35f * (x * x + z * z)));
                }
                float exposure = Saturate(0.76f - 2.5f * shadow + 0.2f * Noise(seed, p, 110));
                float fine = Saturate(MathF.Sqrt(e.Catchment) * 0.07f);
                float humus = 0.14f * Noise(seed + 1, p, 56);
                float wet = Saturate(0.12f + rain * 0.66f + water * 0.44f + fine * 0.25f -
                                      grade * 0.26f - exposure * 0.1f + humus);
                float flood = Saturate(water * 0.8f + fine * 0.16f + rain * 0.08f - grade * 0.2f);
                float soil = Saturate(0.78f + humus + fine * 0.28f - grade * 0.66f -
                                       e.Resistance * 0.001f - flood * 0.47f - MathF.Abs(wet - 0.58f) * 0.34f);
                float canopy = 0.42f * Noise(seed + 2, p, 94) + wet * 0.65f + soil * 0.61f -
                               exposure * 0.24f - grade * 0.3f - flood * 0.27f;
                e.Exposure = Fraction(exposure);
                e.Moisture = Fraction(e.Wet ? 1 : wet);
                e.Fertility = Fraction(e.Wet ? 0 : soil);
                e.Flood = Fraction(e.Wet ? 1 : flood);
                e.Cover = Fraction(e.Wet ? 0 : canopy);
            }
        }
    }
}
