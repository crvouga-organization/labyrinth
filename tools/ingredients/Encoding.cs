using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Labyrinth.Art;

namespace Labyrinth.Baking
{
    internal static class Encode
    {
        static void Name(BinaryWriter output, string name)
        {
            output.Write(checked((byte)name.Length));
            output.Write(Encoding.ASCII.GetBytes(name));
        }

        internal static byte[] Index(IReadOnlyList<IngredientInfo> entries)
        {
            using var buffer = new MemoryStream();
            using var output = new BinaryWriter(buffer);
            output.Write(Encoding.ASCII.GetBytes(IngredientLibrary.IndexTag));
            output.Write(checked((byte)entries.Count));
            foreach (var entry in entries)
            {
                Name(output, entry.Family);
                output.Write(Convert.FromHexString(entry.Recipe));
                output.Write(Convert.FromHexString(entry.Sha256));
                output.Write(entry.Bytes);
            }
            return buffer.ToArray();
        }

        internal static byte[] Family(string name, string recipe, IngredientFamily family)
        {
            using var buffer = new MemoryStream();
            using var output = new BinaryWriter(buffer);
            output.Write(Encoding.ASCII.GetBytes(IngredientLibrary.FamilyTag));
            Name(output, name);
            output.Write(Convert.FromHexString(recipe));
            output.Write(checked((byte)family.Models.Count));
            output.Write(checked((byte)family.Tiles.Count));
            output.Write(checked((byte)family.Sounds.Count));
            output.Write(checked((byte)family.Surfaces.Count));
            foreach (var model in family.Models) Model(output, model);
            foreach (var tile in family.Tiles)
            {
                Name(output, tile.Name);
                output.Write(checked((ushort)tile.Width));
                output.Write(checked((ushort)tile.Height));
                // Small pictures and ramps stay exact, larger ones are coded.
                bool coded = tile.Width == tile.Height && tile.Width >= 64 && (tile.Width & tile.Width - 1) == 0;
                output.Write((byte)((tile.Linear ? 1 : 0) | (coded ? 2 : 0)));
                if (!coded) { output.Write(tile.Rgba); continue; }
                var bytes = Slices.Tile(tile);
                output.Write(bytes.Length);
                output.Write(bytes);
            }
            foreach (var clip in family.Sounds)
            {
                Name(output, clip.Name);
                output.Write(clip.Rate);
                output.Write(clip.Mono.Length);
                Packing.Write(output, Array.ConvertAll(clip.Mono, sample => (int)sample));
            }
            foreach (var slice in family.Surfaces)
            {
                Name(output, slice.Name);
                output.Write(slice.Metres);
                output.Write(slice.Mean.X); output.Write(slice.Mean.Y); output.Write(slice.Mean.Z);
                output.Write(slice.Colour.Length);
                output.Write(slice.Relief.Length);
                output.Write(slice.Colour);
                output.Write(slice.Relief);
            }
            return buffer.ToArray();
        }

        static void Model(BinaryWriter output, IngredientModel model)
        {
            var mesh = model.Geometry;
            Name(output, model.Name);
            output.Write(model.Identity);
            output.Write(model.Height);
            output.Write(mesh.Group);
            output.Write(checked((byte)model.JointCount));
            output.Write(mesh.Vertices.Length);
            output.Write(mesh.Indices.Length);
            static int Channel(float value) => checked((byte)(value * 255 + .5f));
            static int Real(float value) => PackedRun.Order(BitConverter.SingleToInt32Bits(value));
            void Column(Func<Vertex, int> of) => Packing.Write(output, Array.ConvertAll(mesh.Vertices, v => of(v)));
            Column(v => Real(v.X)); Column(v => Real(v.Y)); Column(v => Real(v.Z));
            Column(v => Real(v.NX)); Column(v => Real(v.NY)); Column(v => Real(v.NZ));
            Column(v => Channel(v.R)); Column(v => Channel(v.G)); Column(v => Channel(v.B));
            Column(v => checked((byte)v.Material));
            if (model.JointCount != 0) Packing.Write(output, Array.ConvertAll(model.Joints, joint => (int)joint));
            Packing.Write(output, mesh.Indices);
        }
    }
}
