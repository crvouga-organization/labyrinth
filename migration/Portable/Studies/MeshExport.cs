using System.IO;
using System.Text;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    // Streaming little-endian study interchange. A batch need not survive the next yield.
    public static class MeshExport
    {
        public static void Write(IIsland island, string path)
        {
            using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 65536);
            using var writer = new BinaryWriter(file);
            writer.Write(Encoding.ASCII.GetBytes("LABMESH1"));
            uint count = 0;
            writer.Write(count);
            foreach (var chunk in District.Build(island))
            {
                writer.Write(chunk.Group);
                writer.Write((uint)chunk.Vertices.Length);
                writer.Write((uint)chunk.Indices.Length);
                foreach (var v in chunk.Vertices)
                {
                    writer.Write(v.X); writer.Write(v.Y); writer.Write(v.Z);
                    writer.Write(v.NX); writer.Write(v.NY); writer.Write(v.NZ);
                    writer.Write(v.R); writer.Write(v.G); writer.Write(v.B);
                    writer.Write(v.Material);
                }
                foreach (int index in chunk.Indices) writer.Write(checked((uint)index));
                count++;
            }
            writer.Seek(8, SeekOrigin.Begin);
            writer.Write(count);
        }
    }
}
