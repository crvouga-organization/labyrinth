using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Rendering;

namespace Labyrinth.Player
{
    // Loaded on one worker before admission. All scenes then share read-only
    // decoded geometry, textures and samples, including across a return to title.
    internal sealed class PlayerAssets
    {
        static readonly string[] Families =
        {
            "ashlar", "bower", "flagship", "foes", "foliage", "houses", "pigments", "scans", "skerries",
            "surfaces", "timbres", "trees", "weather"
        };

        public readonly IngredientLibrary Library;
        public readonly Figure Figure;
        public readonly Outfit BoatKeeper, Watch;
        readonly Outfit[] crew;
        const int Sets = 3;     // in their own clothes, in a jerkin and in mail
        public readonly ContactTimbres Timbres;

        public Outfit Crew(int seat, Ware armour = Ware.None) =>
            crew[seat * Sets + (armour == Ware.Mail ? 2 : armour == Ware.Jerkin ? 1 : 0)];

        PlayerAssets(IngredientLibrary library, Figure figure, Outfit keeper, Outfit watch, Outfit[] crew)
        {
            Library = library;
            Figure = figure;
            BoatKeeper = keeper;
            Watch = watch;
            this.crew = crew;
            var timbres = library.Load("timbres");
            Timbres = new ContactTimbres(name =>
            {
                var sample = timbres.Sound(name);
                return (sample.Rate, sample.Mono);
            });
            // They have copies of their own.
            library.Forget("timbres");
            FoeShelf.Open(library);
        }

        public static PlayerAssets Load(string root, string expected, byte[] figure, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(expected) || expected.Length != 64 ||
                !Path.IsPathRooted(root) || Linked(Path.Combine(root, "Ingredients")))
                throw new InvalidDataException("Missing game content.");
            var library = IngredientLibrary.Open(relative => Read(root, relative), expected);
            return Preload(library, figure, token);
        }

        public static PlayerAssets Preload(IngredientLibrary library, byte[] figure, CancellationToken token) =>
            Steps(library, figure, token).Last();

        // The last step alone publishes the whole set. On the Web, building
        // every crew member and armour change together holds the loading page.
        internal static IEnumerable<PlayerAssets> Steps(IngredientLibrary library, byte[] figure, CancellationToken token)
        {
            if (library.Entries.Count != Families.Length)
                throw new InvalidDataException("Incomplete game content.");
            for (int i = 0; i < Families.Length; ++i)
            {
                token.ThrowIfCancellationRequested();
                if (library.Entries[i].Family != Families[i])
                    throw new InvalidDataException("Incompatible game content.");
                library.Load(Families[i]);
            }
            token.ThrowIfCancellationRequested();
            var body = Figure.Read(figure ?? throw new InvalidDataException("Missing people."));
            yield return null;
            token.ThrowIfCancellationRequested();
            var keeper = Boatman.Dress(body).Packed();
            var watch = ShipWatch.Dress(body).Packed();
            yield return null;
            var crew = new Outfit[Rules.Crew * Sets];
            for (int i = 0; i < crew.Length; ++i)
            {
                token.ThrowIfCancellationRequested();
                var armour = (i % Sets) switch { 1 => Ware.Jerkin, 2 => Ware.Mail, _ => Ware.None };
                crew[i] = Outfit.Crew(body, i / Sets, armour).Packed();
                yield return null;
            }
            token.ThrowIfCancellationRequested();
            yield return new PlayerAssets(library, body, keeper, watch, crew);
        }

        static bool Linked(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

        // The library supplies only its constant index name or a path derived
        // from the verified binary digest. Read the very file we checked.
        static byte[] Read(string root, string relative)
        {
            string path = Path.Combine(root, relative);
            if (Linked(path)) throw new InvalidDataException("Linked game content.");
            int limit = relative == IngredientLibrary.IndexPath ? IngredientLibrary.IndexLimit :
                IngredientLibrary.FamilyLimit;
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            long length = file.Length;
            if (length <= 0 || length > limit) throw new InvalidDataException("Invalid game content length.");
            using var reader = new BinaryReader(file);
            var bytes = reader.ReadBytes((int)length);
            if (bytes.Length != length || file.ReadByte() != -1)
                throw new InvalidDataException("Game content changed during loading.");
            return bytes;
        }
    }
}
