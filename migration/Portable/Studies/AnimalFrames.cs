using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Life;

namespace Labyrinth.Checks
{
    // The portable wildlife skins already return deformed world-space vertices.
    // Keep exact actor roots. Quantizing offsets to 1/4096 m limits each axis
    // error to 0.123 mm and allows streaming one observation at a time.
    internal sealed class AnimalFrames : IDisposable
    {
        readonly BinaryWriter writer;
        readonly AnimalSkin[] sheep, birds;
        short[] samples = Array.Empty<short>();

        public AnimalFrames(ulong seed, Village village, string file, int ticks)
        {
            if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("Little endian study file");
            sheep = new AnimalSkin[village.Sheep.Length];
            birds = new AnimalSkin[village.Birds.Length];
            foreach (Sheep s in village.Sheep)
                sheep[s.Id] = Wildlife.Sheep(Rules.Stream(seed, 0x45574500 + (ulong)s.Id), s.Size);
            foreach (Bird b in village.Birds)
                birds[b.Id] = Wildlife.Martin(Rules.Stream(seed, 831 + (ulong)b.Id));
            writer = new BinaryWriter(File.Create(file));
            writer.Write(Encoding.ASCII.GetBytes("LABWILD1"));
            writer.Write(ticks);
            writer.Write(sheep.Length + birds.Length);
            foreach (var skin in sheep) Panel(skin);
            foreach (var skin in birds) Panel(skin);
        }

        public void Dispose() => writer.Dispose();

        void Panel(AnimalSkin skin)
        {
            var mesh = skin.Mesh;
            writer.Write(mesh.Vertices.Length);
            writer.Write(mesh.Indices.Length);
            if (samples.Length < mesh.Vertices.Length * 6) samples = new short[mesh.Vertices.Length * 6];
            foreach (var v in mesh.Vertices)
            {
                writer.Write(checked((byte)MathF.Round(v.R * 255f)));
                writer.Write(checked((byte)MathF.Round(v.G * 255f)));
                writer.Write(checked((byte)MathF.Round(v.B * 255f)));
                writer.Write(checked((byte)v.Material));
            }
            foreach (int i in mesh.Indices) writer.Write(i);
        }

        static short Position(float metres) => checked((short)MathF.Round(metres * 4096f));
        static short Normal(float axis) => checked((short)MathF.Round(axis * 32767f));

        void Deform(AnimalSkin skin, Point root, float y)
        {
            writer.Write(root.X); writer.Write(y); writer.Write(root.Z);
            int i = 0;
            foreach (var p in skin.Mesh.Vertices)
            {
                samples[i++] = Position(p.X - root.X);
                samples[i++] = Position(p.Y - y);
                samples[i++] = Position(p.Z - root.Z);
                samples[i++] = Normal(p.NX);
                samples[i++] = Normal(p.NY);
                samples[i++] = Normal(p.NZ);
            }
            writer.Write(MemoryMarshal.AsBytes(samples.AsSpan(0, i)));
        }

        public void Record(Village village)
        {
            float seconds = village.Tick / (float)Rules.Hz;
            foreach (Sheep s in village.Sheep)
            {
                var skin = sheep[s.Id];
                skin.PoseSheep(s.Position, s.Y, s.Yaw, s.Phase, s.Speed, s.Motion.Slope,
                    s.Motion.Gaze, (byte)s.Pose, seconds);
                Deform(skin, s.Position, s.Y);
            }
            foreach (Bird b in village.Birds)
            {
                var skin = birds[b.Id];
                skin.PoseMartin(b.Position, b.Y, b.Yaw, b.Phase, b.Speed, b.Climb,
                    b.Airborne, b.Feeding, b.Singing, seconds);
                Deform(skin, b.Position, b.Y);
            }
        }
    }
}
