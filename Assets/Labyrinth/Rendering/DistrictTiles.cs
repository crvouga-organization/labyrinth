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

    // The mesh uploads this 32-byte layout directly. Tint and material stay
    // in COLOR. TEXCOORD0 holds four normalized bytes, including exact zero
    // at the roots of fronds and at their attachments to masonry.
    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct DistrictCorner
    {
        public readonly Vector3 Position, Normal;
        public readonly byte R, G, B, Material;
        public readonly byte LeafFlex, Pigment, Wheel, Detail;

        // Outside the _PLAIN shader variant: water, glass, a wet mill wheel
        // and the window finish. Tailored bodies have their own upload.
        // Pigment names the scan of a built surface, one above its slice.
        // LeafFlex holds the cut and lean of its grain where nothing sways.
        // On a leaf card Wheel names the scanned leaf.
        public bool Plain => Material != 5 && Material != 6 && Material != 7 && Wheel == 0 && ((Detail >> 2) & 15) != 9;

        public DistrictCorner(in Vertex v, PigmentRows dyes, byte flex, bool wheel, byte leafCorner = 0,
                              bool bark = false, bool meadow = false, byte panel = 0, byte hem = 0,
                              ILayeredIsland water = null, byte cut = 0, byte quarry = 0, byte leaf = 0)
        {
            Position = new Vector3(v.X, v.Y, v.Z);
            Normal = new Vector3(v.NX, v.NY, v.NZ);
            R = MeshPolicy.Channel(v.R);
            G = MeshPolicy.Channel(v.G);
            B = MeshPolicy.Channel(v.B);
            Material = Finishes.Family((int)v.Material);
            if (Material == 6)
            {
                var field = new WaterFlow(water,new Point(v.X,v.Z),v.Y);
                LeafFlex = field.X;
                Pigment = field.Z;
                Wheel = field.Exposure;
                Detail = field.Agitation;
                return;
            }
            if (Material == 7)
            {
                var facts = new GroundFacts(water,new Point(v.X,v.Z),v.Y,v.NY);
                LeafFlex = WaterBrook.Sounding(water,new Point(v.X,v.Z),v.Y,panel);
                Pigment = facts.Sand;
                Wheel = facts.Litter;
                Detail = facts.Moisture;
                return;
            }
            LeafFlex = Material == 4 ? flex : Material == 3 ? hem : cut;
            Pigment = Material == 4 ? dyes.Row(R, G, B) : quarry != 0 && v.Material == 0 ? quarry : Finishes.Of((int)v.Material, panel, bark, R, G, B);
            Wheel = wheel ? byte.MaxValue : Material == 4 ? leaf : (byte)0;
            // Card corners 1–16 and tree bark 17 share a byte. Bit 5 marks
            // non-shadowing ground cover, including broadleaves and ferns.
            Detail = Material == 5 ? DistrictPanels.Lamp : bark && Material == 1 ? (byte)17 : Material == 4 && leafCorner != 0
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
            Material = Finishes.Family(v.Material);
            Pigment = Material == 4 ? dyes.Row(R, G, B) : Finishes.Of(v.Material, v.Detail, false, R, G, B);
            // A card names its leaf and moves at the tips. Its foot is rooted.
            bool card = Material == 4 && v.Detail > 0 && v.Detail <= 4;
            LeafFlex = card ? v.Detail > 2 ? (byte)80 : (byte)0 : v.Lean;
            Wheel = card ? v.Lean : (byte)0;
            Detail = v.Detail;
        }
    }
}
