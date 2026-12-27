using System;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // How each dye of the port darkens in the rain. The library owns these
    // bottom-row-first bytes. No image data is copied or edited.
    internal readonly struct DistrictTiles
    {
        public const int Steps = 32, Rows = 15;
        public readonly IngredientTile Wetness;

        public DistrictTiles(IngredientLibrary library)
        {
            if (library == null) throw new ArgumentNullException(nameof(library));
            Wetness = library.Load("pigments").Tile("wetness");
            if (Wetness.Width != Steps || Wetness.Height != Rows || Wetness.Linear || Wetness.Rgba.Length != Steps * Rows * 4)
                throw new InvalidDataException("Incompatible district texture " + Wetness.Name);
        }
    }

    // Keep every painted vertex colour. Choose the closest dry swatch only
    // for its response to rain. Most neighbouring corners share a dye.
    internal sealed class PigmentRows
    {
        readonly byte[] swatches;
        readonly uint[] cache = new uint[4096];

        public PigmentRows(in DistrictTiles tiles) => swatches = tiles.Wetness.Rgba;

        // Return a one-based row. Skins without rigid surface data use zero.
        public byte Row(byte r, byte g, byte b)
        {
            uint rgb = (uint)(r << 16 | g << 8 | b);
            uint slot = unchecked(rgb * 2654435761u) >> 20;
            uint hit = cache[slot];
            if (hit == 0 || hit >> 8 != rgb)
            {
                int nearest = int.MaxValue, row = 0;
                for (int i = 0; i < DistrictTiles.Rows; ++i)
                {
                    int offset = 4 * DistrictTiles.Steps * i;
                    int dr = r - swatches[offset], dg = g - swatches[offset + 1], db = b - swatches[offset + 2];
                    int distance = dr * dr + dg * dg + db * db;
                    if (distance >= nearest) continue;
                    nearest = distance;
                    row = i;
                    if (distance == 0) break;
                }
                hit = cache[slot] = (rgb << 8) | (uint)(row + 1);
            }
            return (byte)(hit & 255);
        }
    }

    internal struct DistrictExtent
    {
        public Vector3 Min { get; private set; }
        public Vector3 Max { get; private set; }
        bool started;

        public void Include(in Vector3 point)
        {
            if (!started) { Min = Max = point; started = true; return; }
            Min = Vector3.Min(Min, point);
            Max = Vector3.Max(Max, point);
        }
    }

    // A panel in the workshop is a pair of flat triangles with four distinct
    // corners. Fit the grain to the longer edge, distinguish a tall limewash
    // panel from rough ashlar and preserve the dark-to-light glazing gradient.
    // Shared or split faces keep their ordinary projection.
    internal static class DistrictPanels
    {
        public const byte Clay = 20, Timber = 24, CrossGrain = 28, Plaster = 32, Pane = 36, Lamp = 40, Drum = 44, Stone = 48, Flame = 52,
            Glow = 56, Rill = 60; // a steady light in its own colour, and running water
        // Charcoal on fire, where the panel is glass. Its lumps have no joints.
        public const byte Coal = Stone;
        // A shelf's worth of books on one panel of cloth.
        public const byte Books = 8;
        // A way into a thick wall, on one panel of stone. The shader draws the
        // jambs, the sill and a dim room, or the back of a niche.
        public const byte Opening = 12, Niche = Opening | 64;
        // A window with nobody home. The shader reads the high bits as well.
        public const byte DarkPane = Pane | 64;

        static bool TaperedWall(in Vertex a, in Vertex b, in Vertex c, in Vertex d)
        {
            // The daymark narrows as it rises. Ordinary blocks and rectangular
            // courses keep their bedding even when they have the same colour.
            if (a.Y != b.Y || c.Y != d.Y || a.Y >= c.Y ||
                a.NX != d.NX || b.NX != c.NX || a.NZ != d.NZ || b.NZ != c.NZ) return false;
            float x0 = b.X-a.X, z0 = b.Z-a.Z, x1 = c.X-d.X, z1 = c.Z-d.Z;
            return x1*x1+z1*z1 < .96f*(x0*x0+z0*z0);
        }

        internal static byte[] Fit(Chunk chunk)
        {
            // A ground face takes its finish from the occupied stage.
            if (chunk.Waterline.Length > 0) return chunk.Waterline;
            var v = chunk.Vertices;
            var f = chunk.Indices;
            if (chunk.Bark || chunk.Group == 2 || chunk.LeafCorners.Length > 0 ||
                f.Length < 6 || v.Length == 0 || v[0].Material == 7) return Array.Empty<byte>();
            // Coincident corners can be welded to a different panel, even
            // across a doorway. Reject either panel if one corner also serves
            // another triangle. Otherwise the provoking corner on one side of
            // a diagonal could select a finish from an adjacent panel.
            var marks = new byte[v.Length];
            for (int i = 0; i < f.Length; i++)
                if (marks[f[i]] < 3) ++marks[f[i]];
            for (int i = 0; i + 5 < f.Length; i += 3)
            {
                int a = f[i], b = f[i + 1], c = f[i + 2], d = f[i + 5];
                if (b != a + 1 || c != a + 2 || d != a + 3 || f[i + 3] != a || f[i + 4] != c) continue;
                if (marks[a] != 2 || marks[b] != 1 || marks[c] != 2 || marks[d] != 1) continue;
                ref readonly var foot = ref v[a];
                ref readonly var head = ref v[c];
                if (foot.Material > 1 && foot.Material != Finishes.SlateClad || head.Material != foot.Material) continue;
                bool flat = foot.NX == head.NX && foot.NY == head.NY && foot.NZ == head.NZ;
                if (!flat && (foot.Material != 0 || foot.NY < .01f || foot.NY > .05f ||
                    head.Y-foot.Y < 1.8f || !TaperedWall(foot,v[b],head,v[d]))) continue;
                float x = MathF.Abs(foot.X - head.X), y = MathF.Abs(foot.Y - head.Y);
                float z = MathF.Abs(foot.Z - head.Z);
                float up = MathF.Abs(foot.NY);
                byte kind;
                if (foot.Material == 1)
                {
                    bool top = up >= MathF.Max(MathF.Abs(foot.NX), MathF.Abs(foot.NZ));
                    kind = (top ? z > x : y > MathF.Max(x, z)) ? CrossGrain : Timber;
                }
                else if (!flat) kind = Drum;
                else if (up > .001f && up < .01f && y >= 1.8f && head.R > .62f && head.G > .52f)
                    kind = Plaster;
                // The smallest casement light stands 330 mm high and
                // the widest reveal spans 449 mm to the mullion. Require
                // a narrow, level pane. Wet slate can reflect the same
                // gradient across a broad ashlar or a sloping cut.
                else if (up < .01f && foot.B > foot.R && head.B > head.R &&
                         head.G - foot.G > .24f && head.B - foot.B > .22f &&
                         v[d].Y - foot.Y >= .30f && head.Y - v[b].Y >= .30f &&
                         foot.Y == v[b].Y && head.Y == v[d].Y &&
                         x*x + z*z <= .45f*.45f)
                    kind = Pane;
                else if (foot.NY > .49f && foot.NY < .9999f && y < .42f &&
                         head.G > foot.G && head.R > foot.R)
                    kind = Clay;
                else kind = Stone;
                // Keep the same source for each of the four corners of a cut.
                // The top two bits offset individual boards and masonry courses.
                int cut = (int)(foot.X * 71 + foot.Y * 83 + foot.Z * 47);
                // Wrap the same surface across four adjacent drum panels.
                if (kind == Drum)
                    cut = (int)MathF.Round(MathF.Atan2(foot.NX + head.NX,foot.NZ + head.NZ) *
                                           (District.DaymarkFaces / (2*MathF.PI)));
                int shift = (cut & 3) << 6;
                // Stone uses the last four kinds for the mirror and dip of
                // its bedding plane. All corners share the same quarry cut.
                if (kind == Stone) shift |= cut & 12;
                for (int k = 0; k < 4; ++k) marks[a + k] = (byte)(shift | kind | k);
                i += 3;
            }
            for (int i = 0; i < marks.Length; ++i)
                if (marks[i] < Clay) marks[i] = 0;
            return marks;
        }
    }

    // Ordered like the sections of a finished mesh. An ordinary section
    // may contain any finish, including glass, flame and moving water.
    internal enum Coating { Ordinary, Planks, Iron, Plaster, Count }

    // The mesh uploads this 32-byte layout directly. Tint and material stay
    // in COLOR. TEXCOORD0 holds four normalized bytes, including exact zero
    // at the roots of fronds and at their attachments to masonry.
    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct DistrictCorner
    {
        public readonly Vector3 Position, Normal;
        public readonly byte R, G, B;
        // Family seven has a dedicated ground pass. Keep the whole byte
        // for standing cover above that family, never an extra attribute.
        readonly byte finish;
        public byte Material => Math.Min((byte)7, finish);
        public readonly byte LeafFlex, Pigment, Wheel, Detail;
        // The occupied surface uses 0..89 for grazing and 255 for crop.
        // Exposed stone can name its mineral and intact fraction in 96..223,
        // only when tillage was zero. Read blue as paint on everything else.
        const int Bed = 96;
        public byte PaintBlue => finish >= 8 && B >= Bed && B < Bed+128 ? (byte)0 : B;

        // Outside the _PLAIN shader variant: water, glass, a wet mill wheel
        // and the window finish. Tailored bodies have their own upload.
        // Pigment names the scan of a built surface, one above its slice.
        // Rigid scans keep bit 7 for a fitted roof over this face.
        public const byte Roofed = 128;
        // LeafFlex holds the cut and lean of its grain where nothing sways.
        // On a leaf card Wheel names the scanned leaf.
        public bool Plain => Material != 5 && Material != 6 && Material != 7 && Wheel == 0 && ((Detail >> 2) & 15) != 9;
        // Only a fixed family and scan may take the corresponding shorter
        // shader. Keep the dye, grain, cut and shelter of each individual face.
        public Coating Coat
        {
            get
            {
                if (Wheel != 0) return Coating.Ordinary;
                int kind = (Detail >> 2) & 15, skin = Pigment & 31;
                if (kind == 9) return Coating.Ordinary;
                if (finish == 1 && skin == Finishes.Planks + 1) return Coating.Planks;
                if (finish == 2 && skin == Finishes.Iron + 1 && kind != 15) return Coating.Iron;
                if (finish == 0 && skin == Finishes.Plaster + 1 && kind != 3) return Coating.Plaster;
                return Coating.Ordinary;
            }
        }

        public DistrictCorner(in Vertex v, PigmentRows dyes, byte flex, bool wheel, byte leafCorner = 0,
                              bool bark = false, bool meadow = false, byte panel = 0, byte hem = 0,
                              ILayeredIsland water = null, byte cut = 0, byte quarry = 0, byte leaf = 0, bool roofed = false)
        {
            Position = new Vector3(v.X, v.Y, v.Z);
            Normal = new Vector3(v.NX, v.NY, v.NZ);
            R = MeshPolicy.Channel(v.R);
            G = MeshPolicy.Channel(v.G);
            B = MeshPolicy.Channel(v.B);
            finish = Finishes.Family((int)v.Material);
            if (finish == 6)
            {
                var field = new WaterFlow(water,new Point(v.X,v.Z),v.Y);
                LeafFlex = field.X;
                Pigment = field.Z;
                Wheel = field.Exposure;
                Detail = field.Agitation;
                return;
            }
            if (finish == 7)
            {
                var p = new Point(v.X,v.Z);
                var facts = new GroundFacts(water,p,v.Y,v.NY);
                if (water?.Atlas?.StandHistory == true)
                {
                    finish = (byte)(8 + (int)(RegionalCover.Standing(facts) * 247 + .5f));
                    // A clip through the turned field can leave a partial
                    // value in this range. Keep the ordinary field encoding
                    // there. StandingGrass is already zero above one third.
                    if (B >= Bed && B < Bed+128) finish = 7;
                    else if (B == 0 && G != 0 && GroundFacts.Outcrop(water,p,v.Y,out var rock,out float intact))
                        B = (byte)(Bed + 16*(int)rock + (int)(intact*15+.5f));
                }
                LeafFlex = WaterBrook.Sounding(water,p,v.Y,panel);
                Pigment = facts.Sand;
                Wheel = facts.Litter;
                Detail = facts.Moisture;
                return;
            }
            LeafFlex = finish == 4 ? flex : finish == 3 ? hem : cut;
            Pigment = finish == 4 ? dyes.Row(R, G, B) : quarry != 0 && v.Material == 0 ? quarry : Finishes.Of((int)v.Material, panel, bark, R, G, B, meadow);
            if (roofed && finish < 4 && Pigment != 0 && v.Material != Finishes.StillWater) Pigment |= Roofed;
            Wheel = wheel ? byte.MaxValue : finish == 4 ? leaf : (byte)0;
            // Card corners 1–16 and tree bark 17 share a byte. Bit 5 marks
            // non-shadowing ground cover, including broadleaves and ferns.
            Detail = (int)v.Material == Finishes.StillWater ? DistrictPanels.Rill :
                finish == 5 ? DistrictPanels.Lamp : bark && finish == 1 ? (byte)17 : finish == 4 && leafCorner != 0
                ? (byte)(leafCorner | (meadow ? 32 : 0)) : (int)v.Material == Finishes.RopeClad ? Finishes.Lay : panel;
        }

        // The same paint somewhere else.
        public DistrictCorner(in DistrictCorner from, Vector3 at)
        {
            this = from;
            Position = at;
        }

        // The same corner, facing another way.
        public DistrictCorner(Vector3 facing, in DistrictCorner from)
        {
            this = from;
            Normal = facing;
        }

        public DistrictCorner(in Fittings.Vertex v, PigmentRows dyes)
        {
            Position = v.Position;
            Normal = v.Normal;
            R = (byte)(v.Color >> 16);
            G = (byte)(v.Color >> 8);
            B = (byte)v.Color;
            finish = Finishes.Family(v.Material);
            Pigment = finish == 4 ? dyes.Row(R, G, B) : Finishes.Of(v.Material, v.Detail, false, R, G, B);
            // A card names its leaf and moves at the tips. Its foot is rooted.
            bool card = finish == 4 && v.Detail > 0 && v.Detail <= 4;
            LeafFlex = card ? v.Detail > 2 ? (byte)80 : (byte)0 : v.Lean;
            Wheel = card ? v.Lean : (byte)0;
            Detail = v.Detail;
        }
    }
}
