using System;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using Labyrinth.Art;

namespace Labyrinth.Rendering
{
    // Resolve every tile before allocating any scene resources. The library
    // owns these bottom-row-first bytes. No image data is copied or edited.
    internal readonly struct DistrictTiles
    {
        public const int GlazeSize = 256, CloudSize = 512, CutoutSize = 512, Steps = 32, Rows = 15;
        public readonly IngredientTile[] Glazes;
        public readonly IngredientTile Wetness, Clouds, Cutouts;
        public IngredientTile Stone => Glazes[0];
        public IngredientTile Timber => Glazes[1];
        public IngredientTile Linen => Glazes[2];
        public readonly Vector3 MeanRoughness;

        public DistrictTiles(IngredientLibrary library)
        {
            if (library == null) throw new ArgumentNullException(nameof(library));
            var glazes = library.Load("glazes");
            // Shared with LabyrinthDistrict.shader. One array and sampler for
            // seven normal/dye pairs and the periodic wind-aligned wave slopes.
            string[] names = { "stone", "timber", "linen", "grass", "soil", "bark", "moss" };
            Glazes = new IngredientTile[15];
            for (int i = 0; i < names.Length; ++i)
            {
                Glazes[i] = Check(glazes.Tile(names[i]), GlazeSize, GlazeSize, true);
                Glazes[i + 8] = Check(glazes.Tile(names[i] + "-dye"), GlazeSize, GlazeSize, true);
            }
            Glazes[7] = Check(glazes.Tile("ripples"), GlazeSize, GlazeSize, true);
            Wetness = Check(library.Load("pigments").Tile("wetness"), Steps, Rows, false);
            Clouds = Check(library.Load("cumulus").Tile("clouds"), CloudSize, CloudSize, true);
            Cutouts = Check(library.Load("leafage").Tile("cutouts"), CutoutSize, CutoutSize, true);
            MeanRoughness = new Vector3(MeanAlpha(Glazes[0].Rgba), MeanAlpha(Glazes[1].Rgba), MeanAlpha(Glazes[2].Rgba));
        }

        // The same mean centres close-up shading and replaces the tile once
        // its relief falls below the pixel footprint. Alpha is linear UNorm.
        internal static float MeanAlpha(ReadOnlySpan<byte> rgba)
        {
            if (rgba.Length != GlazeSize * GlazeSize * 4)
                throw new InvalidDataException("Invalid relief tile.");
            int total = 0;
            for (int i = 3; i < rgba.Length; i += 4) total += rgba[i];
            return total / (255f * GlazeSize * GlazeSize);
        }

        static IngredientTile Check(IngredientTile tile, int width, int height, bool linear)
        {
            if (tile.Width != width || tile.Height != height || tile.Linear != linear ||
                tile.Rgba.Length != width * height * 4)
                throw new InvalidDataException("Incompatible district texture " + tile.Name);
            return tile;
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

        public DistrictCorner(in Vertex v, PigmentRows dyes, byte flex, bool wheel, byte leafCorner = 0,
                              bool bark = false, bool meadow = false)
        {
            Position = new Vector3(v.X, v.Y, v.Z);
            Normal = new Vector3(v.NX, v.NY, v.NZ);
            R = MeshPolicy.Channel(v.R);
            G = MeshPolicy.Channel(v.G);
            B = MeshPolicy.Channel(v.B);
            Material = (byte)v.Material;
            LeafFlex = Material == 4 ? flex : (byte)0;
            Pigment = Material == 6 ? (byte)0 : dyes.Row(R, G, B);
            Wheel = wheel ? byte.MaxValue : (byte)0;
            // Card corners 1–16 and tree bark 17 share a byte. Bit 5 marks
            // non-shadowing ground cover, including broadleaves and ferns.
            Detail = bark && Material == 1 ? (byte)17 : Material == 4 && leafCorner != 0
                ? (byte)(leafCorner | (meadow ? 32 : 0)) : (byte)0;
        }

        public DistrictCorner(in Fittings.Vertex v, PigmentRows dyes)
        {
            Position = v.Position;
            Normal = v.Normal;
            R = (byte)(v.Color >> 16);
            G = (byte)(v.Color >> 8);
            B = (byte)v.Color;
            Material = v.Material;
            Pigment = dyes.Row(R, G, B);
            LeafFlex = Wheel = Detail = 0;
        }
    }
}
