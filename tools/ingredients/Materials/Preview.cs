using System;
using System.Diagnostics;
using System.IO;

namespace Labyrinth.Materials
{
    // Loose pictures for people. Nothing in the game reads them.
    internal static class Preview
    {
        internal static void Save(string folder, string name, byte[] a, byte[] b, int size)
        {
            Directory.CreateDirectory(Path.Combine(folder, "maps"));
            Png(Path.Combine(folder, "maps", name + "_a.png"), a, size);
            Png(Path.Combine(folder, "maps", name + "_b.png"), b, size);
        }

        internal static void Png(string path, byte[] rgba, int size) => Png(path, rgba, size, size);

        internal static void Png(string path, byte[] rgba, int wide, int high)
        {
            var start = new ProcessStartInfo("ffmpeg", $"-loglevel error -y -f rawvideo -pix_fmt rgba -s {wide}x{high} -i pipe:0 " +
                "-vf vflip -frames:v 1 -update 1 -compression_level 3 \"" + path + "\"")
                { UseShellExecute = false, RedirectStandardInput = true };
            using var ffmpeg = Process.Start(start) ?? throw new IOException("Missing ffmpeg.");
            ffmpeg.StandardInput.BaseStream.Write(rgba);
            ffmpeg.StandardInput.Close();
            ffmpeg.WaitForExit();
            if (ffmpeg.ExitCode != 0) throw new IOException("Cannot write " + path);
        }
    }
}
