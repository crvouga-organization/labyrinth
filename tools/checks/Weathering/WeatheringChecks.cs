using System;
using System.Runtime.InteropServices;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static class WeatheringChecks
    {
        public static void Run(IngredientLibrary library)
        {
            var tiles = new DistrictTiles(library);
            var glazes = library.Load("glazes");
            Require(ReferenceEquals(tiles.Stone, glazes.Tile("stone")) &&
                    ReferenceEquals(tiles.Timber, glazes.Tile("timber")) &&
                    ReferenceEquals(tiles.Linen, glazes.Tile("linen")) &&
                    ReferenceEquals(tiles.Clouds, library.Load("cumulus").Tile("clouds")) &&
                    ReferenceEquals(tiles.Wetness, library.Load("pigments").Tile("wetness")),
                    "district replaced a mounted tile");
            var dyes = new PigmentRows(tiles);
            byte[] palette = tiles.Wetness.Rgba;
            string digest = IngredientLibrary.Digest(palette);
            Swatches(dyes, palette);
            var ship = library.Load("flagship").Model("schooner").Geometry;
            var frond = library.Load("leafage").Model("frond-0").Geometry;
            Upload(dyes, ship, frond);
            Swatches(dyes, palette);
            Require(IngredientLibrary.Digest(palette) == digest, "upload changed the mounted pigments");
            Drift();
            Console.WriteLine($"Weathering checked five mounted tiles, {DistrictTiles.Rows} dyes, " +
                $"{ship.Vertices.Length} ship vertices, all leaf weights and a turning wind.");
        }

        static void Swatches(PigmentRows dyes, byte[] rgba)
        {
            for (int row = 0; row < DistrictTiles.Rows; ++row)
            {
                int dry = row * DistrictTiles.Steps * 4, wet = dry + (DistrictTiles.Steps - 1) * 4;
                Require(dyes.Row(rgba[dry], rgba[dry + 1], rgba[dry + 2]) == row + 1,
                    "dry dye selected another ramp");
                Require(rgba[wet] + rgba[wet + 1] + rgba[wet + 2] < rgba[dry] + rgba[dry + 1] + rgba[dry + 2],
                    "soaked pigment did not darken");
            }
        }

        static void Upload(PigmentRows dyes, Chunk ship, Chunk frond)
        {
            Require(Marshal.SizeOf<DistrictCorner>() == 32 &&
                    Marshal.OffsetOf<DistrictCorner>(nameof(DistrictCorner.Normal)).ToInt32() == 12 &&
                    Marshal.OffsetOf<DistrictCorner>(nameof(DistrictCorner.R)).ToInt32() == 24 &&
                    Marshal.OffsetOf<DistrictCorner>(nameof(DistrictCorner.LeafFlex)).ToInt32() == 28,
                    "district vertex layout changed");
            foreach (ref readonly var v in ship.Vertices.AsSpan())
            {
                var corner = new DistrictCorner(v, dyes, 255, false);
                Require(corner.Position.X == v.X && corner.Position.Y == v.Y && corner.Position.Z == v.Z &&
                        corner.Normal.X == v.NX && corner.Normal.Y == v.NY && corner.Normal.Z == v.NZ &&
                        corner.Material == v.Material && corner.LeafFlex == 0 && corner.Wheel == 0 &&
                        corner.Pigment > 0 && corner.Pigment <= DistrictTiles.Rows &&
                        corner.R == MeshPolicy.Channel(v.R) && corner.G == MeshPolicy.Channel(v.G) &&
                        corner.B == MeshPolicy.Channel(v.B), "hull position, normal, pigment or material changed");
            }
            var leaf = frond.Vertices[0];
            var pinned = new DistrictCorner(leaf, dyes, 0, false);
            for (int i = 0; i <= byte.MaxValue; ++i)
            {
                var tip = new DistrictCorner(leaf, dyes, (byte)i, false);
                Require(tip.Material == 4 && tip.LeafFlex == i && tip.Pigment == pinned.Pigment &&
                        tip.Position == pinned.Position && tip.Normal == pinned.Normal, "flex changed the leaf");
            }
            var rotating = new DistrictCorner(ship.Vertices[0], dyes, 0, true);
            Require(rotating.Wheel == 255 && rotating.LeafFlex == 0, "wheel lost the local water level");
        }

        static void Drift()
        {
            var wind = new Point(5, -2);
            var deck = new CloudDrift();
            Point first = deck.Advance(4000, wind);
            Point turn = new Point(0, 6);
            Require(first.Equals(deck.Advance(4000, turn)), "wind teleported the cloud deck while paused");
            Point second = deck.Advance(4001, turn);
            Require(first.X == second.X && MathF.Abs(second.Z - first.Z - 6 * 0.71f * CloudDrift.TilesPerMetre) < 1e-6f,
                    "crosswind applied to the whole voyage");
            Require(deck.Advance(0, default).Equals(default), "rewind retained cloud travel");
            var steady = deck.Advance(30, wind);
            foreach (int hz in new[] { 30, 60, 120 })
            {
                deck = default;
                Point at = default;
                for (int i = 1; i <= 30 * hz; ++i) at = deck.Advance((double)i / hz, wind);
                Require(at.Distance(steady) < 0.000001f, "frame rate changed steady cloud travel");
            }
            Reject(() => deck.Advance(double.NaN, wind), "invalid sky time");
            Reject(() => deck.Advance(1, new Point(float.PositiveInfinity, 0)), "invalid wind");
        }
    }
}
