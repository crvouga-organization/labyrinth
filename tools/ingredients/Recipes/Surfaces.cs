using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        static byte UNorm(float x) => (byte)Byte(255 * x);

        // Integer lattice periods keep the first derivative continuous at a
        // wrap. Sample texel centres and never duplicate the end row or column.
        static float Field(ulong seed, float u, float v, int period)
        {
            int i = (int)Floor(u), j = (int)Floor(v);
            int Wrap(int n) => (n % period + period) % period;
            float Corner(int x, int y) => Rules.Unit(seed, (ulong)(Wrap(x) + period * Wrap(y)));
            float a = Rules.Ease(u - i), b = Rules.Ease(v - j);
            float p = (1 - a) * Corner(i, j) + a * Corner(i + 1, j);
            float q = (1 - a) * Corner(i, j + 1) + a * Corner(i + 1, j + 1);
            return (1 - b) * p + b * q;
        }

        internal static IngredientFamily Clouds(ulong seed)
        {
            const int n = 512;
            var rgba = new byte[n * n * 4];
            // A moist front breaks into banks, rolled edges and smaller wisps.
            // Bake all the turbulence. The sky, sun and water share one moving field.
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + .5f) / n, v = (y + .5f) / n;
                float bank = Field(seed, 5 * u, 5 * v, 5);
                float p = u + .037f * bank + .014f * Field(seed ^ 0x83ae, 25 * u, 25 * v, 25);
                float q = v + .034f * Field(seed ^ 0x1978, 8 * u, 8 * v, 8);
                float mass = Field(seed ^ 0xf027, 12 * p, 12 * q, 12);
                float fold = Field(seed ^ 0x8cc7, 20 * p + 15 * q, 20 * q - 15 * p, 5);
                float billow = Field(seed ^ 0x96bf, 57 * p, 57 * q, 57);
                float wisp = .65f * Field(seed ^ 0xa2d3, 109 * u, 109 * v, 109) +
                             .35f * Field(seed ^ 0x9347, 239 * u, 239 * v, 239);
                int at = (x + y * n) * 4;
                rgba[at] = UNorm(.21f * bank + .42f * mass + .19f * fold + .12f * billow + .06f * wisp);
                rgba[at + 1] = UNorm(.35f * bank + .65f * mass);
            }
            // Shade each moving bank from the live sun angle. Store its
            // central differences on the same periodic field. Six texels
            // are about 23 m at the usual cloud deck scale.
            int Mass(int x, int y) => rgba[4 * ((x & (n - 1)) + n * (y & (n - 1)))];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int at = (x + y * n) * 4;
                rgba[at + 2] = (byte)((256 + Mass(x - 6, y) - Mass(x + 6, y)) / 2);
                rgba[at + 3] = (byte)((256 + Mass(x, y - 6) - Mass(x, y + 6)) / 2);
            }
            return new IngredientFamily(tiles: new[] { new IngredientTile("clouds", n, n, true, rgba) });
        }

        const int SwatchSize = 256, Pixels = SwatchSize * SwatchSize;

        static int Pixel(int x, int y) => (x & (SwatchSize - 1)) + SwatchSize * (y & (SwatchSize - 1));

        // Finer grains release first in small pockets of weathered stone.
        // Use one continuous field for the depth, occlusion and chipped rim.
        static float[] Pits(ulong seed)
        {
            var pit = new float[Pixels];
            for (int i = 0; i < Pixels; i++)
            {
                float u = (i % SwatchSize + .5f) / SwatchSize, v = (i / SwatchSize + .5f) / SwatchSize;
                float binder = Field(seed, 13 * u, 13 * v, 13);
                float grain = Field(seed ^ 0x6869, 103 * u, 103 * v, 103);
                float breakage = .65f * grain + .17f * binder + .18f * Rules.Unit(seed ^ 0x94cb, (ulong)i);
                pit[i] = Rules.Ease((breakage - .625f) * 4.4f);
            }
            return pit;
        }

        // Centre a single 12 cm patch around neutral reflectance. Only the
        // relief comes from the reference. Pigment is the resident's own.
        internal static IngredientTile Skin(ulong seed)
        {
            using var input = typeof(Workshop).Assembly.GetManifestResourceStream("Swatches/HumanSkin001.swatch")
                ?? throw new InvalidDataException("Missing skin relief");
            using var unpack = new BrotliStream(input, CompressionMode.Decompress);
            var height = new byte[Pixels];
            unpack.ReadExactly(height);
            if (unpack.ReadByte() != -1) throw new InvalidDataException("Unexpected skin data");
            var rgba = new byte[4 * Pixels];
            for (int i = 0; i < Pixels; ++i)
            {
                int x = i % SwatchSize, y = i / SwatchSize;
                float u = (x + .5f) / SwatchSize, v = (y + .5f) / SwatchSize;
                // Wrapped central differences follow the same shallow creases
                // that weaken reflections. Around 19 microns per code step.
                var n = V.Normalize(new V((height[Pixel(x-1,y)] - height[Pixel(x+1,y)]) * .020f,
                                          (height[Pixel(x,y-1)] - height[Pixel(x,y+1)]) * .020f, 1));
                float grain = height[i] - 128;
                float flush = Field(seed, 11 * u, 11 * v, 11) - .5f;
                float spots = Max(0, Field(seed ^ 0xfe71, 59 * u, 59 * v, 59) - .84f);
                rgba[4*i] = UNorm(.5f + n.X * .5f);
                rgba[4*i+1] = UNorm(.5f + n.Y * .5f);
                rgba[4*i+2] = UNorm((1 + grain * .012f + .21f * flush - 1.65f * spots) / 3);
                rgba[4*i+3] = UNorm(.58f - .014f * grain);
            }
            return new IngredientTile("skin", SwatchSize, SwatchSize, true, rgba);
        }

        // Each normal + roughness tile is paired with a *linear* colour ratio
        // and the fraction of diffuse sky visible from the same surface point.
        // 85/255 is neutral. Mips retain the island's dye and measured wear.
        internal static IngredientFamily Glazes(ulong seed, int grain)
        {
            var tiles = new List<IngredientTile>();
            void AddPair(string name, byte[] relief, byte[] dye)
            {
                tiles.Add(new IngredientTile(name, SwatchSize, SwatchSize, true, relief));
                tiles.Add(new IngredientTile(name + "-dye", SwatchSize, SwatchSize, true, dye));
            }
            void Surface(string name, string source, float depth, float roughness, float contrast)
            {
                using var input = typeof(Workshop).Assembly.GetManifestResourceStream("Swatches/" + source + ".swatch")
                    ?? throw new InvalidDataException("Missing " + source);
                using var unpack = new BrotliStream(input, CompressionMode.Decompress);
                var data = new byte[Pixels * 7];
                unpack.ReadExactly(data);
                if (unpack.ReadByte() != -1) throw new InvalidDataException(source);
                V Color(int at)
                {
                    int g = data[at];
                    var rgb = new V((g + data[Pixels + at]) & 255, g, (g + data[2 * Pixels + at]) & 255);
                    // The ratios cancel the common 255^2 factor.
                    return rgb * rgb;
                }
                V mean = V.Zero;
                for (int i = 0; i < Pixels; ++i) mean += Color(i);
                mean /= Pixels;
                var relief = new byte[4 * Pixels];
                var dye = new byte[4 * Pixels];
                var pits = name == "stone" ? Pits(seed ^ 0x7104) : null;
                for (int i = 0; i < Pixels; ++i)
                {
                    float nx = data[3 * Pixels + i] / 127.5f - 1;
                    float ny = data[4 * Pixels + i] / 127.5f - 1;
                    float rough = data[5 * Pixels + i] / 255f;
                    float occlusion = data[6 * Pixels + i] / 255f;
                    V color = V.One + (Color(i) / mean - V.One) * contrast;
                    if (pits != null)
                    {
                        // Retain the scan's chips and fine bedding. Compress
                        // the broad veins, which would otherwise read as deep
                        // fissures through every dressed course of a wall.
                        int x = i % SwatchSize, y = i / SwatchSize;
                        V broad = V.Zero;
                        for (int row = -3; row <= 3; ++row)
                        for (int col = -3; col <= 3; ++col)
                            broad += Color(Pixel(x+col, y+row));
                        color -= (broad / (49 * mean) - V.One) * .55f;
                        float cavity = pits[i];
                        color *= 1.032f - .38f * cavity;
                        occlusion = .71f + .29f * occlusion - .405f * cavity;
                        nx = nx * .57f + .35f * (pits[Pixel(x+1, y)] - pits[Pixel(x-1, y)]);
                        ny = ny * .57f + .35f * (pits[Pixel(x, y+1)] - pits[Pixel(x, y-1)]);
                        rough += .13f * cavity;
                    }
                    else if (name == "timber")
                    {
                        // The scanned fibres run along U. Restore fine growth
                        // rings underneath abrasion with the study's grain pitch.
                        float u = (i % SwatchSize + .5f) / SwatchSize, v = (i / SwatchSize + .5f) / SwatchSize;
                        float phase = Tau * (grain * v + .65f * Field(seed, 4 * u, 4 * v, 4));
                        float band = Sin(phase);
                        ny += .038f * Cos(phase);
                        color *= 1 + .07f * band;
                        rough -= .03f * band;
                    }
                    V normal = V.Normalize(new V(nx * depth, ny * depth, Sqrt(Max(.06f, 1 - nx * nx - ny * ny))));
                    WriteSurface(relief, dye, i, normal, Max(.16f, roughness + (rough - .54f) * 1.3f), color, occlusion);
                }
                if (name == "plaster" || name == "patina")
                {
                    // Pigments come from the household and the alloy. Pack the
                    // worn surface into one lookup with a neutral luminance,
                    // the normal slopes and the roughness of the chip.
                    for (int i = 0; i < dye.Length; i += 4)
                        relief[i + 2] = (byte)((dye[i + 1] * dye[i + 3] + 127) / 255);
                    tiles.Add(new IngredientTile(name, SwatchSize, SwatchSize, true, relief));
                }
                else AddPair(name, relief, dye);
            }

            Surface("stone", "Rock051", 1.18f, .76f, .93f);
            Surface("timber", "Wood049", 1.42f, .55f, 1.05f);
            Surface("grass", "Grass001", 2.08f, .87f, 1.48f);
            Surface("soil", "Ground074", 1.84f, .81f, 1.21f);
            Surface("bark", "Bark007", .94f, .82f, 1.24f);
            Surface("moss", "Rock057", 1.42f, .86f, .88f);
            Surface("plaster", "PaintedPlaster006", 1.37f, .79f, 1.06f);
            tiles.Add(Skin(seed ^ 0x506f7265));
            Surface("patina", "Metal015", 3.3f, .51f, 1.41f);

            var linen = new byte[Pixels * 4];
            var yarn = new byte[Pixels * 4];
            for (int i = 0; i < Pixels; ++i)
            {
                float u = (i % SwatchSize + .5f) / SwatchSize, v = (i / SwatchSize + .5f) / SwatchSize;
                float fuzz = Field(seed ^ 0x5941, 104 * u, 104 * v, 104) - .5f;
                // Uneven flax yarn takes up more dye between the slubs.
                // Keep the coarser colour streaks after the threads minify.
                float slub = Field(seed ^ 0x2465, 32 * u, 4 * v, 4) - .5f;
                float fold = Field(seed ^ 0xaef1, 7 * u, 7 * v, 7) - .5f;
                float warp = Tau * (32 * u + .42f * fold), weft = Tau * (32 * v + .28f * slub);
                float over = .5f + .43f * Sin(warp * .5f) * Sin(weft * .5f);
                var normal = V.Normalize(new V(.49f * over * Sin(warp), .49f * (1 - over) * Sin(weft), 1));
                float ridge = Cos(warp) * over + Cos(weft) * (1 - over);
                float thread = .21f * ridge + .29f * fuzz + .19f * slub + .22f * fold;
                WriteSurface(linen, yarn, i, normal, .76f + .19f * fuzz + .16f * slub, new V(1 + thread),
                             .89f + .11f * ridge);
            }
            AddPair("linen", linen, yarn);
            tiles.Add(Ripples(seed));
            return new IngredientFamily(tiles: tiles.ToArray());
        }

        static void WriteSurface(byte[] relief, byte[] dye, int i, V normal, float rough, V color, float openness)
        {
            int at = i * 4;
            relief[at] = UNorm(.5f + normal.X * .5f);
            relief[at + 1] = UNorm(.5f + normal.Y * .5f);
            relief[at + 2] = UNorm(.5f + normal.Z * .5f);
            relief[at + 3] = UNorm(rough);
            dye[at] = UNorm(color.X / 3);
            dye[at + 1] = UNorm(color.Y / 3);
            dye[at + 2] = UNorm(color.Z / 3);
            dye[at + 3] = UNorm(openness);
        }

        // A periodic, wind-aligned slope spectrum over a six-metre patch.
        // Integral wave counts close the seam, including the crosswind trains.
        static IngredientTile Ripples(ulong seed)
        {
            var waves = new V[24];
            for (int j = 0; j < waves.Length; ++j)
            {
                // Spread the shorter wave vectors more widely about the
                // wind. Side lobes stop a swell turning into a comb of lines.
                float k = 4 + 1.85f * j;
                float heading = (Rules.Unit(seed ^ 0x5be3, (ulong)j) - .5f) * (1.65f + .083f * j);
                waves[j] = new V(Round(k * Cos(heading)), Round(k * Sin(heading)),
                                 Tau * Rules.Unit(seed ^ 0xf51b, (ulong)j));
            }
            var rgba = new byte[Pixels * 4];
            var displacement = new float[Pixels];
            for (int i = 0; i < Pixels; ++i)
            {
                float u = (i % SwatchSize + .5f) / SwatchSize, v = (i / SwatchSize + .5f) / SwatchSize;
                // Local gusts shift the crests within a packet. A periodic
                // warp prevents a straight crest from crossing the whole bay.
                float p = u + .073f * Field(seed ^ 0x9b26, 6 * u, 6 * v, 6) +
                          .017f * Field(seed ^ 0x594c, 19 * u, 19 * v, 19);
                float q = v + .081f * Field(seed ^ 0x4734, 6 * u, 6 * v, 6) +
                          .017f * Field(seed ^ 0x06b3, 19 * u, 19 * v, 19);
                float height = 0;
                foreach (var wave in waves)
                {
                    float phase = Tau * (wave.X * p + wave.Y * q) + wave.Z;
                    float k = Sqrt(wave.X * wave.X + wave.Y * wave.Y);
                    height += Sin(phase) / (k * (k + 12));
                }
                displacement[i] = height;
                int at = 4 * i;
                rgba[at + 2] = UNorm(.5f + 13.7f * height);
                rgba[at + 3] = UNorm(.54f * Field(seed ^ 0xb261, 7 * u, 7 * v, 7) +
                                      .27f * Field(seed ^ 0x7c92, 16 * u, 16 * v, 16) +
                                      .19f * Field(seed ^ 0xa726, 49 * u, 49 * v, 49));
            }
            // Derive the slopes after warping so the specular highlights
            // and the crest height used by the foam stay in registration.
            const float rise = 1.55f * SwatchSize / (2 * Tau);
            for (int y = 0; y < SwatchSize; y++)
            for (int x = 0; x < SwatchSize; x++)
            {
                int at = 4 * Pixel(x, y);
                rgba[at] = UNorm(.5f + rise * (displacement[Pixel(x+1, y)] - displacement[Pixel(x-1, y)]));
                rgba[at+1] = UNorm(.5f + rise * (displacement[Pixel(x, y+1)] - displacement[Pixel(x, y-1)]));
            }
            return new IngredientTile("ripples", SwatchSize, SwatchSize, true, rgba);
        }

        internal static IngredientFamily Pigments()
        {
            int[] paint = { Tar, Iron, Pine, Jade, Gold, Brass, Copper, Red, Linen, Hemp, Teak, Oak, Pitch, Umber, Glow };
            const int n = 32;
            var colors = new byte[paint.Length * n * 4];
            for (int y = 0; y < paint.Length; y++)
            for (int x = 0; x < n; x++)
            {
                float wet = x / (n - 1f);
                int c = Tint(Mix(paint[y], Iron, .12f * wet), 1 - .25f * wet);
                int at = (x + y * n) * 4;
                colors[at] = (byte)(c >> 16);
                colors[at + 1] = (byte)(c >> 8);
                colors[at + 2] = (byte)c;
                colors[at + 3] = 255;
            }
            return new IngredientFamily(tiles: new[] { new IngredientTile("wetness", n, paint.Length, false, colors) });
        }
    }
}
