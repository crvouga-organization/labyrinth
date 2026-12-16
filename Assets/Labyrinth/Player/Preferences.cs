using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Labyrinth.Player
{
    // Settings belong to the chosen data root, not a particular save, user
    // account or global PlayerPrefs entry shared with an installed copy.
    public sealed class Preferences
    {
        const string FileName = "desktop.settings";
        public int Sensitivity = 100, Volume = 85, DeckMotion = 100, FieldOfView = 67;
        public bool InvertY, Prompts = true;

        public static Preferences Load(string root)
        {
            string path = Path.Combine(root, FileName);
            if (!File.Exists(path)) return new Preferences();
            using var input = File.OpenRead(path);
            if (input.Length > 256) throw new InvalidDataException();
            using var reader = new StreamReader(input, Encoding.UTF8);
            var fields = reader.ReadToEnd().TrimEnd().Split(' ');
            if (fields.Length != 7 || fields[0] != "v1") throw new InvalidDataException();
            int Read(int i, int min, int max) =>
                int.TryParse(fields[i], NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= min && n <= max
                    ? n : throw new InvalidDataException();
            return new Preferences
            {
                Sensitivity = Read(1, 25, 300), Volume = Read(2, 0, 100), DeckMotion = Read(3, 0, 100),
                FieldOfView = Read(4, 50, 90), InvertY = Read(5, 0, 1) == 1, Prompts = Read(6, 0, 1) == 1
            };
        }

        public void Save(string root)
        {
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, FileName);
            string temp = path + "." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temp, FormattableString.Invariant(
                    $"v1 {Sensitivity} {Volume} {DeckMotion} {FieldOfView} {(InvertY ? 1 : 0)} {(Prompts ? 1 : 0)}\n"));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { File.Delete(temp); }
        }
    }
}
