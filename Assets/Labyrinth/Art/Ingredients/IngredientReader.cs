using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using static Labyrinth.Art.IngredientLibrary;

namespace Labyrinth.Art
{
    internal static class IngredientReader
    {
        internal static IngredientFamily Read(BinaryReader input)
        {
            int meshes = input.ReadByte(), images = input.ReadByte(), clips = input.ReadByte(), slices = input.ReadByte();
            int parts = meshes + images + clips + slices;
            Check(parts <= 64);
            var models = new IngredientModel[meshes];
            var tiles = new IngredientTile[images];
            var sounds = new IngredientSound[clips];
            var names = new HashSet<string>(StringComparer.Ordinal);
            string Key()
            {
                string name = Name(input);
                Check(names.Add(name));
                return name;
            }
            for (int i = 0; i < meshes; i++) models[i] = Model(input, Key());
            for (int i = 0; i < images; i++)
            {
                string name = Key();
                int w = input.ReadUInt16(), h = input.ReadUInt16(), linear = input.ReadByte();
                Check(w > 0 && w <= 512 && h > 0 && h <= 512 && linear <= 1);
                tiles[i] = new IngredientTile(name, w, h, linear == 1, Exact(input, 4 * w * h));
            }
            for (int i = 0; i < clips; i++)
            {
                string name = Key();
                int rate = input.ReadInt32(), size = input.ReadInt32();
                Check(rate >= 8000 && rate <= 96000 && size > 0 && size <= rate * 8);
                Check(2 * size <= input.BaseStream.Length - input.BaseStream.Position);
                var pcm = new short[size];
                int peak = 0;
                for (int s = 0; s < size; s++)
                {
                    pcm[s] = input.ReadInt16();
                    peak = Math.Max(peak, Math.Abs((int)pcm[s]));
                }
                Check(peak > 0 && peak < short.MaxValue);
                sounds[i] = new IngredientSound(name, rate, pcm);
            }
            var surfaces = new IngredientSurface[slices];
            for (int i = 0; i < slices; i++)
            {
                string name = Key();
                float metres = input.ReadSingle();
                var mean = Point(input);
                int colour = input.ReadInt32(), relief = input.ReadInt32();
                Check(metres >= 0 && metres <= 16 && mean.X > 0 && mean.Y > 0 && mean.Z > 0 &&
                      mean.X < 1 && mean.Y < 1 && mean.Z < 1);
                Check(colour >= 64 && colour <= SurfaceLimit && relief >= 64 && relief <= SurfaceLimit);
                surfaces[i] = new IngredientSurface(name, metres, mean, Exact(input, colour), Exact(input, relief));
            }
            int scans = input.ReadInt32();
            Check(scans == 0 ? parts > 0 : parts == 0 && scans > 0 && scans <= ScanPack.Limit);
            return new IngredientFamily(models, tiles, sounds, surfaces, Exact(input, scans));
        }

        const int SurfaceLimit = 2 << 20;

        static Vector3 Point(BinaryReader input) =>
            new Vector3(input.ReadSingle(), input.ReadSingle(), input.ReadSingle());

        static IngredientModel Model(BinaryReader input, string name)
        {
            ulong identity = input.ReadUInt64();
            float height = input.ReadSingle();
            byte group = input.ReadByte(), bones = input.ReadByte();
            int count = input.ReadInt32(), length = input.ReadInt32();
            Check(group <= 3 && bones <= 64 && (bones == 0 ? height == 0 : height > 0 && height <= 4));
            Check(count >= 3 && count <= 250000 && length >= 3 && length <= 1500000 && length % 3 == 0);
            Check(count * (bones > 0 ? 29 : 28) + 4 * length <= input.BaseStream.Length - input.BaseStream.Position);
            var vertices = new Vertex[count];
            var indices = new int[length];
            var joints = bones > 0 ? new byte[count] : Array.Empty<byte>();
            var bound = new bool[bones];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = Point(input), n = Point(input);
                int color = input.ReadByte() << 16 | input.ReadByte() << 8 | input.ReadByte();
                byte material = input.ReadByte();
                Check(p.LengthSquared() <= 256 * 256 && Math.Abs(n.LengthSquared() - 1) < .01f && (material <= 6 || material >= 8 && material <= 12));
                vertices[i] = new Vertex(p, n, color, material);
                if (bones == 0) continue;
                byte bone = input.ReadByte();
                Check(bone < bones);
                bound[bone] = true;
                joints[i] = bone;
            }
            foreach (bool used in bound) Check(used);
            Vector3 Position(int index)
            {
                var v = vertices[index];
                return new Vector3(v.X, v.Y, v.Z);
            }
            for (int i = 0; i < indices.Length; i++)
            {
                int index = input.ReadInt32();
                Check(index >= 0 && index < count);
                indices[i] = index;
                if (i % 3 != 2) continue;
                Check(index != indices[i - 2] && index != indices[i - 1] && indices[i - 2] != indices[i - 1]);
                // A skirt can join the waist and thigh. Only compare positions
                // here if all three vertices share the same coordinate frame.
                if (bones != 0 && (joints[indices[i - 2]] != joints[index] || joints[indices[i - 1]] != joints[index]))
                    continue;
                Vector3 a = Position(indices[i - 2]), b = Position(indices[i - 1]), c = Position(index);
                Check(Vector3.Cross(b - a, c - a).LengthSquared() > 1e-20f);
            }
            return new IngredientModel(name, identity, new Chunk(group, vertices, indices), joints, bones, height);
        }
    }
}
