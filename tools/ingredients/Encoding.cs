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
                output.Write(tile.Linear);
                output.Write(tile.Rgba);
            }
            foreach (var clip in family.Sounds)
            {
                Name(output, clip.Name);
                output.Write(clip.Rate);
                output.Write(clip.Mono.Length);
                foreach (short sample in clip.Mono) output.Write(sample);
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
            output.Write(family.Scans.Length);
            output.Write(family.Scans);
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
            static byte Channel(float value) => checked((byte)(value * 255 + .5f));
            for (int i = 0; i < mesh.Vertices.Length; i++)
            {
                var v = mesh.Vertices[i];
                output.Write(v.X); output.Write(v.Y); output.Write(v.Z);
                output.Write(v.NX); output.Write(v.NY); output.Write(v.NZ);
                output.Write(Channel(v.R)); output.Write(Channel(v.G)); output.Write(Channel(v.B));
                output.Write(checked((byte)v.Material));
                if (model.JointCount != 0) output.Write(model.Joints[i]);
            }
            foreach (var index in mesh.Indices) output.Write(index);
        }
    }
}
