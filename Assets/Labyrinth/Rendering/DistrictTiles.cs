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

    // Ordered like the sections of a finished mesh. An ordinary section
    // may contain any finish, including glass, flame and moving water.
    internal enum Coating { Ordinary, Planks, Iron, Plaster, Paint, Cloth, Count }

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
                if (finish == 1 && skin == Finishes.Paint + 1) return Coating.Paint;
                if (finish == 3 && skin == Finishes.Cloth + 1) return Coating.Cloth;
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
