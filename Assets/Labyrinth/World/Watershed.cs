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
                                      CancellationToken token, float runoffScale = 1)
        {
            ulong weather = Rules.Stream(seed, 101);
            float latitude = Quantize(Signed(weather, 1) * 1.03f, 10000);
            float heat = Quantize(29 - Scalar.Abs(latitude) * 18 + 2 * Signed(weather, 2), 10);
            float normal = 68 + 252 * Rules.Unit(weather, 3);
            float rain = Quantize(normal * rainScale, 10);
            var climate = new Climate(rain, latitude, Quantize(12 + latitude * 2.7f, 100),
                                      Quantize(Saturate(0.32f + rain / 510), 1000), heat);
            var land = new Terrain(seed, scale, climate, Bearings[Rules.Stream(weather, 4) % 32]);
            var survey = new LandCell[Length];
            Uplift(land, survey, token);
            report("Weathering the slopes");
            var drainage = new Drainage(land.Cells);
            for (int pass = 0; pass < 2; pass++)
            {
                drainage.Route(token);
                drainage.Erode(normal * runoffScale);
            }
            report("Tracing catchments and flood plains");
            drainage.Route(token);
            drainage.Inundate(survey, rain);
            land.FitBanks(survey);
            report("Surveying soil and habitats");
            land.Survey = Geology.Finish(land, survey, token);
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
                if (Scalar.Abs(u) >= 1 || Scalar.Abs(v) > 1.65f) return 0;
                // Asymmetric dip and bending of the fold along strike.
                v = (v + 0.24f * u * u) * (1 + u * 0.27f);
                return lift * Scalar.Max(0, 1 - u * u - v * v);
            }
        }

        static void Uplift(Terrain land, LandCell[] survey, CancellationToken token)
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
            float pressure = Rules.Unit(rock, 26);
            float dip = 0.05f * Signed(rock, 27);
            float cycle = 19 + 10 * Rules.Unit(rock, 28);
            int feeder = -1;
            float supply = 0;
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
                    uplift = Scalar.Max(uplift, height) + Scalar.Min(uplift, height) * 0.087f;
                }
                float hard = Saturate(0.5f + hardRock[x, z] * 0.48f +
                                      grain[x, z] * 0.23f);
                float joints = joint[x, z] * 5 + seam[x, z] * 1.45f +
                               vein[x, z] * 0.34f;
                float ridge = Scalar.Max(0, 1 - Scalar.Abs(d) / 34);
                float heightM = uplift - 26 + joints + (hard - 0.5f) * 7 +
                                (slip * 11 + ridge * ridge * 14) * hard;
                // Broad alluvial benches and resistant teeth, with a submerged
                // apron fading to constant open water outside the survey.
                if (heightM > 0) heightM *= 0.55f + 0.009f * heightM;
                // Keep a marine margin around the last complete sampling stencil.
                Point here = At(i);
                float radial = here.Length;
                float chebyshev = Scalar.Max(Scalar.Abs(here.X), Scalar.Abs(here.Z));
                float warp = 22 * coast[x, z] + 14 * bay[x, z] + 7 * headland[x, z];
                float inland = Extent - (0.38f * chebyshev + 0.62f * radial) + warp;
                float apron = Rules.Ease(inland / 64) * Rules.Ease((Extent - chebyshev - 2 * Step) / 32);
                heightM = (heightM + 36) * apron * Rules.Ease((uplift + 5) / 19) - 36;

                // The crushed fault zone drowns where the overburden thins.
                // Its width follows the joints, its depth the local resistance.
                float crushed = Rules.Ease((26 + 7 * seam[x, z] - Scalar.Abs(d)) / 20);
                float open = Rules.Ease((46 - uplift) / 23) * Rules.Ease((heightM + 22) / 19);
                heightM -= crushed * open * (26 - 17 * hard);

                // A dipping sedimentary sequence displaced on the two sides of
                // the fault. Resistant crystalline basement can break through it.
                float section = heightM - (p - center).Dot(strike.Right) * dip - 0.16f * bend - 9 * slip;
                float strata = section / cycle;
                strata -= MathF.Floor(strata);
                Lithology bed = hard > 0.71f && uplift > 39 ? Lithology.Granite :
                    strata < 0.32f ? Lithology.Sandstone : strata < 0.69f ? Lithology.Limestone : Lithology.Shale;
                float strength = bed == Lithology.Granite ? 0.94f : bed == Lithology.Sandstone ? 0.64f :
                    bed == Lithology.Limestone ? 0.55f : 0.24f;
                ref var earth = ref land.Cells[i];
                earth.Rock = earth.Bed = Cm(Harbor.Sea + heightM);
                earth.Resistance = Fraction(0.62f * hard + 0.38f * strength - 0.08f * crushed);
                survey[i].Rock = heightM < -14 ? Lithology.Sediment : bed;

                // Only the most open intersection of the fault and a cross-joint
                // relieves the magma pressure. The same feeder builds the flanks.
                float conduit = ridge * (0.62f + 0.38f * fracture[x, z]) * Rules.Ease(heightM / 18);
                float excess = pressure * conduit - 0.41f - 0.24f * hard;
                if (excess > supply) { supply = excess; feeder = i; }
            }
            if (feeder >= 0) Erupt(land, survey, feeder, supply, fault.Right, scale);
        }

        static void Erupt(Terrain land, LandCell[] survey, int feeder, float supply, Point strike, float scale)
        {
            float height = 8 + 46 * supply;
            float width = 36 + 3.5f * height;
            int reach = (int)MathF.Ceiling(1.25f * width / (scale * Step));
            float basement = land.Cells[feeder].Height;
            float collapse = Rules.Ease(supply * 5);
            float mobility = 1.1f - 0.56f * collapse;
            for (int z = -reach; z <= reach; z++)
            for (int x = -reach; x <= reach; x++)
            {
                Point offset = new Point(x, z) * Step;
                Point p = At(feeder) + offset;
                if (!Inside(p, 3 * Step)) continue;
                int i = feeder + z * Size + x;
                ref Earth e = ref land.Cells[i];
                float along = offset.Dot(strike) * (0.82f + 0.16f * collapse), across = offset.Dot(strike.Right);
                float r = MathF.Sqrt(along * along + across * across) * scale / width;
                if (r >= 1) continue;
                // The lip survives around the collapsed core. Lava pools in
                // lows, pinches out on older highs and thins at the flow front.
                float slope = 1.16f + 0.39f * e.Resistance / 255;
                float sag = Rules.Ease(1 - r / (0.16f + 0.11f * collapse)) * (0.12f + 0.47f * collapse);
                float obstacle = (e.Height - basement) * mobility;
                float thickness = (height * (1 - slope * r - sag) - obstacle) * Rules.Ease((1 - r) / 0.47f);
                if (thickness < 0.12f) continue;
                bool vent = r < 0.10f;
                bool lava = vent || (int)(thickness * 0.62f) % 3 != 0;
                if (vent) survey[i].Form |= Landform.Vent;
                survey[i].Rock = lava ? Lithology.Basalt : Lithology.Tuff;
                e.Resistance = Fraction((lava ? 0.73f : 0.21f) + 0.22f * e.Resistance / 255);
                e.Rock = e.Bed = Cm(e.Height + thickness);
            }
        }
    }
}
