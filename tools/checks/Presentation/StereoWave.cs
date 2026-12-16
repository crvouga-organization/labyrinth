using System;
using System.IO;
using System.Text;

namespace Labyrinth.Checks
{
    // Export the same interleaved samples used by the player. No playback device
    // or third-party encoder is involved. Caller owns the destination stream.
    public static class StereoWave
    {
        public static void Write(Stream output, ReadOnlySpan<float> interleaved, int rate)
        {
            if (rate < 16000 || rate > 192000 || (interleaved.Length & 1) != 0 ||
                interleaved.Length > (int.MaxValue - 36) / 2)
                throw new ArgumentException("Expected stereo samples and a valid device rate");
            int bytes = interleaved.Length * 2;
            using var file = new BinaryWriter(output, Encoding.ASCII, true);
            file.Write(0x46464952); // RIFF
            file.Write(36 + bytes);
            file.Write(0x45564157); // WAVE
            file.Write(0x20746d66); // fmt
            file.Write(16);
            file.Write((ushort)1);
            file.Write((ushort)2);
            file.Write(rate);
            file.Write(rate * 4);
            file.Write((ushort)4);
            file.Write((ushort)16);
            file.Write(0x61746164); // data
            file.Write(bytes);
            foreach (float value in interleaved)
            {
                if (!float.IsFinite(value)) throw new InvalidDataException("Nonfinite mix sample");
                file.Write((short)Math.Clamp(MathF.Round(value * 32768), -32768, 32767));
            }
        }
    }
}
