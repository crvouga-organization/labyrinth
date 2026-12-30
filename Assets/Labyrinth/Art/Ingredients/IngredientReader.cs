using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using static Labyrinth.Art.IngredientLibrary;

namespace Labyrinth.Art
{
    internal static class IngredientReader
    {
        internal static IEnumerable<IngredientFamily> Read(BinaryReader input)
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
            // Only the final geometry leaves the reader. Reuse its unpacked
            // columns for the next model, image channels and sound samples.
            var column = new int[11][];
            for (int i = 0; i < meshes; i++)
            {
                models[i] = Model(input, Key(), column);
                yield return null;
            }
            for (int i = 0; i < images; i++)
            {
                string name = Key();
                int w = input.ReadUInt16(), h = input.ReadUInt16(), flags = input.ReadByte();
                Check(w > 0 && w <= 512 && h > 0 && h <= 512 && flags <= 5);
                byte[] rgba;
                if (flags >> 1 == 0) rgba = Exact(input, 4 * w * h);
                else if (flags >> 1 == 2)
                {
                    rgba = new byte[4 * w * h];
                    for (int c = 0; c < 4; c++)
                    {
                        var run = column[0] = Run(input, w * h, column[0]);
                        for (int k = 0; k < w * h; k++)
                        {
                            Check((run[k] & ~255) == 0);
                            rgba[4 * k + c] = (byte)run[k];
                        }
                    }
                }
                else
                {
                    int size = input.ReadInt32();
                    Check(size >= 64 && size <= SurfaceLimit);
                    var stream = new SurfaceStream(Exact(input, size), 0);
                    Check(stream.Size == w && w == h);
                    foreach (bool _ in stream.Decode()) { }
                    rgba = stream.Texels;
                }
                tiles[i] = new IngredientTile(name, w, h, (flags & 1) == 1, rgba);
                yield return null;
            }
            for (int i = 0; i < clips; i++)
            {
                string name = Key();
                int rate = input.ReadInt32(), size = input.ReadInt32();
                Check(rate >= 8000 && rate <= 96000 && size > 0 && size <= rate * 8);
                var run = column[0] = Run(input, size, column[0]);
                var pcm = new short[size];
                int peak = 0;
                for (int s = 0; s < size; s++)
                {
                    Check(run[s] > short.MinValue && run[s] < short.MaxValue);
                    pcm[s] = (short)run[s];
                    peak = Math.Max(peak, Math.Abs(run[s]));
                }
                Check(peak > 0);
                sounds[i] = new IngredientSound(name, rate, pcm);
                yield return null;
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
            Check(scans == 0 || parts == 0 && scans > 0 && scans <= ScanPack.Limit);
            var pack = Exact(input, scans);
            int runs = input.ReadInt32();
            Check(runs == 0 ? parts > 0 || scans > 0 : runs > 0 && scans == 0 && runs <= RunLimit);
            yield return new IngredientFamily(models, tiles, sounds, surfaces, pack, Exact(input, runs));
        }

        const int SurfaceLimit = 2 << 20, RunLimit = 2 << 20;

        // Every run ends where the next part begins.
        static int[] Run(BinaryReader input, int count, int[] scratch = null)
        {
            var bytes = ((MemoryStream)input.BaseStream).GetBuffer();
            int at = (int)input.BaseStream.Position;
            var run = PackedRun.Read(bytes, ref at, count, scratch);
            input.BaseStream.Position = at;
            return run;
        }

        static Vector3 Point(BinaryReader input) =>
            new Vector3(input.ReadSingle(), input.ReadSingle(), input.ReadSingle());

        static IngredientModel Model(BinaryReader input, string name, int[][] column)
        {
            ulong identity = input.ReadUInt64();
            float height = input.ReadSingle();
            byte group = input.ReadByte(), bones = input.ReadByte();
            int count = input.ReadInt32(), length = input.ReadInt32();
            Check(group <= 3 && bones <= 64 && (bones == 0 ? height == 0 : height > 0 && height <= 4));
            Check(count >= 3 && count <= 250000 && length >= 3 && length <= 1500000 && length % 3 == 0);
            var vertices = new Vertex[count];
            var joints = bones > 0 ? new byte[count] : Array.Empty<byte>();
            var bound = new bool[bones];
            // Corners are stored by column. Place, facing, red, green, blue,
            // material and on a body the bone.
            int columns = bones > 0 ? 11 : 10;
            for (int c = 0; c < columns; c++) column[c] = Run(input, count, column[c]);
            float Real(int c, int i) => BitConverter.Int32BitsToSingle(PackedRun.Order(column[c][i]));
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = new Vector3(Real(0, i), Real(1, i), Real(2, i)), n = new Vector3(Real(3, i), Real(4, i), Real(5, i));
                int r = column[6][i], g = column[7][i], b = column[8][i], material = column[9][i];
                Check(p.LengthSquared() <= 256 * 256 && Math.Abs(n.LengthSquared() - 1) < .01f);
                Check(((r | g | b) & ~255) == 0 && (material >= 0 && material <= 6 || material >= 8 && material <= 13));
                vertices[i] = new Vertex(p, n, r << 16 | g << 8 | b, material);
                if (bones == 0) continue;
                int bone = column[10][i];
                Check(bone >= 0 && bone < bones);
                bound[bone] = true;
                joints[i] = (byte)bone;
            }
            foreach (bool used in bound) Check(used);
            Vector3 Position(int index)
            {
                var v = vertices[index];
                return new Vector3(v.X, v.Y, v.Z);
            }
            var indices = Run(input, length);
            for (int i = 0; i < length; i += 3)
            {
                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                Check((uint)a < count && (uint)b < count && (uint)c < count);
                Check(a != b && a != c && b != c);
                // A skirt can join the waist and thigh. Only compare positions
                // here if all three vertices share the same coordinate frame.
                if (bones != 0 && (joints[a] != joints[c] || joints[b] != joints[c])) continue;
                Vector3 p = Position(a);
                Check(Vector3.Cross(Position(b) - p, Position(c) - p).LengthSquared() > 1e-20f);
            }
            return new IngredientModel(name, identity, new Chunk(group, vertices, indices), joints, bones, height);
        }
    }
}
