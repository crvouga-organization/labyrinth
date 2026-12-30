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
        public int Sensitivity = 100, Volume = 85, DeckMotion = 100, FieldOfView = 67, Quality = 2;
        public bool InvertY, Prompts = true;
        // Auto uses the High assets, with room to adjust the 3D resolution.
        // The four fixed grades keep their original numbers on disk.
        bool automatic = true;
        public bool AutoResolution => Quality == 2 && automatic;
        public int PictureOption
        {
            get => Quality < 2 || AutoResolution ? Quality : Quality + 1;
            set
            {
                automatic = value == 2;
                Quality = value > 2 ? value - 1 : value;
            }
        }

        public static Preferences Load(string root)
        {
            string path = Path.Combine(root, FileName);
            if (!File.Exists(path)) return new Preferences();
            using var input = File.OpenRead(path);
            if (input.Length > 256) throw new InvalidDataException();
            using var reader = new StreamReader(input, Encoding.UTF8);
            var fields = reader.ReadToEnd().TrimEnd().Split(' ');
            bool graded = fields.Length == 8 && fields[0] == "v2";
            if (!graded && (fields.Length != 7 || fields[0] != "v1")) throw new InvalidDataException();
            int Read(int i, int min, int max) =>
                int.TryParse(fields[i], NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= min && n <= max
                    ? n : throw new InvalidDataException();
            return new Preferences
            {
                Sensitivity = Read(1, 25, 300), Volume = Read(2, 0, 100), DeckMotion = Read(3, 0, 100),
                FieldOfView = Read(4, 50, 90), InvertY = Read(5, 0, 1) == 1, Prompts = Read(6, 0, 1) == 1,
                Quality = graded ? Read(7, 0, 3) : 2, automatic = !graded
            };
        }

        public void Save(string root)
        {
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, FileName);
            string temp = path + "." + Guid.NewGuid().ToString("N");
            try
            {
                // The usual quality keeps the older line, which an earlier
                // player can still read after a rollback.
                string version = AutoResolution ? "v1" : "v2", grade = AutoResolution ? "" : " " + Quality;
                File.WriteAllText(temp, FormattableString.Invariant(
                    $"{version} {Sensitivity} {Volume} {DeckMotion} {FieldOfView} {(InvertY ? 1 : 0)} {(Prompts ? 1 : 0)}{grade}\n"));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { File.Delete(temp); }
        }
    }
}
