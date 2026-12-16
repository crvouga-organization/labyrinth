using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    // Streaming little-endian study interchange. A batch need not survive the next yield.
    public static class MeshExport
    {
        public static void Write(IIsland island, string path)
        {
            using var file = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 65536);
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
            writer.Flush();

            // Keep LABMESH1 readable by older study tools. Bind the drive to these
            // exact bytes so a rerun cannot silently reuse another wheel's pivot.
            file.Position = 0;
            WheelMount drive = District.Wheel(island);
            File.WriteAllBytes(Path.ChangeExtension(path, ".wheel.json"), JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = 1,
                seed = island.Seed.ToString(CultureInfo.InvariantCulture),
                mesh_sha256 = Convert.ToHexStringLower(SHA256.HashData(file)),
                pivot_m = new[] { drive.Center.X, drive.Axle, drive.Center.Z },
                axis = new[] { drive.Axis.X, 0f, drive.Axis.Z },
                radius_m = drive.Radius,
                immersion_m = drive.Immersion,
                initial_radians = drive.Angle(0),
                entry_radians = drive.Entry,
                paddles = drive.Paddles,
                radians_per_second = drive.RadiansPerSecond
            }));
        }
    }
}
