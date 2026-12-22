using System.IO;
using System.Numerics;

namespace Labyrinth.Materials
{
    // The committed file. Metres across one repeat, the mean linear colour,
    // then the two coded pictures. The recipe reads the same layout.
    internal static class Coded
    {
        internal static void Save(string path, float metres, Vector3 mean, byte[] a, byte[] b)
        {
            using var file = new BinaryWriter(File.Create(path));
            file.Write(metres);
            file.Write(mean.X); file.Write(mean.Y); file.Write(mean.Z);
            file.Write(a.Length); file.Write(b.Length);
            file.Write(a); file.Write(b);
        }

        internal static (float metres, Vector3 mean, byte[] a, byte[] b) Load(string path)
        {
            using var file = new BinaryReader(File.OpenRead(path));
            float metres = file.ReadSingle();
            var mean = new Vector3(file.ReadSingle(), file.ReadSingle(), file.ReadSingle());
            int a = file.ReadInt32(), b = file.ReadInt32();
            return (metres, mean, file.ReadBytes(a), file.ReadBytes(b));
        }
    }
}
