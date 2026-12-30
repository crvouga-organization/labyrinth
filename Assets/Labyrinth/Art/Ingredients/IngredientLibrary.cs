using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Labyrinth.Contracts;

namespace Labyrinth.Art
{
    public sealed class IngredientInfo
    {
        public readonly string Family, Recipe, Sha256;
        public readonly int Bytes;
        public string Path => "Ingredients/" + Sha256 + ".ingredient";

        internal IngredientInfo(string family, string recipe, string sha256, int bytes)
        {
            Family = family; Recipe = recipe; Sha256 = sha256; Bytes = bytes;
        }
    }

    // One catalogue per installed build. The caller supplies its trusted digest.
    // Mount on a loading thread and keep the decoded family for the whole scene.
    public sealed class IngredientLibrary
    {
        public const string IndexPath = "Ingredients/ingredients.index";
        public const int IndexLimit = 8192, FamilyLimit = 16 << 20;
        internal const string IndexTag = "LABART01", FamilyTag = "LABKIT05";
        readonly Func<string, byte[]> read;
        readonly Dictionary<string, IngredientFamily> loaded = new Dictionary<string, IngredientFamily>();
        public readonly IReadOnlyList<IngredientInfo> Entries;

        IngredientLibrary(Func<string, byte[]> read, IngredientInfo[] entries)
        {
            this.read = read;
            Entries = Array.AsReadOnly(entries);
        }

        internal static void Check(bool condition)
        {
            if (!condition) throw new InvalidDataException("Invalid or damaged ingredient data.");
        }

        internal static string Digest(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return Hex(sha.ComputeHash(bytes));
        }

        static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();

        internal static byte[] Exact(BinaryReader reader, int count)
        {
            Check(count >= 0 && count <= reader.BaseStream.Length - reader.BaseStream.Position);
            return reader.ReadBytes(count);
        }

        internal static string Name(BinaryReader reader)
        {
            int length = reader.ReadByte();
            Check(length >= 1 && length <= 48);
            var value = Encoding.ASCII.GetString(Exact(reader, length));
            foreach (char c in value)
                Check(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-');
            return value;
        }

        public static IngredientLibrary Open(Func<string, byte[]> read, string expectedDigest)
        {
            if (read == null) throw new ArgumentNullException(nameof(read));
            byte[] raw = read(IndexPath);
            Check(raw != null && raw.Length <= IndexLimit && Digest(raw) == expectedDigest);
            using var reader = new BinaryReader(new MemoryStream(raw, false));
            Check(Encoding.ASCII.GetString(Exact(reader, 8)) == IndexTag);
            int count = reader.ReadByte();
            Check(count > 0 && count <= 64);
            var entries = new IngredientInfo[count];
            int total = 0;
            for (int i = 0; i < count; i++)
            {
                string family = Name(reader);
                Check(i == 0 || string.CompareOrdinal(entries[i - 1].Family, family) < 0);
                var entry = new IngredientInfo(family, Hex(Exact(reader, 32)), Hex(Exact(reader, 32)), reader.ReadInt32());
                Check(entry.Bytes > 0 && entry.Bytes <= FamilyLimit);
                total += entry.Bytes;
                Check(total <= 96 << 20);
                entries[i] = entry;
            }
            Check(reader.BaseStream.Position == raw.Length);
            return new IngredientLibrary(read, entries);
        }

        public IngredientFamily Load(string family) =>
            loaded.TryGetValue(family, out var value) ? value : LoadSteps(family).Last();

        // One owner per library. A null result is a safe place for the
        // browser to pause. Nothing enters the cache until the last step.
        public IEnumerable<IngredientFamily> LoadSteps(string family)
        {
            if (loaded.TryGetValue(family, out var value))
            {
                yield return value;
                yield break;
            }
            foreach (var entry in Entries)
            {
                if (entry.Family != family) continue;
                foreach (var part in DecodeSteps(entry, read(entry.Path)))
                {
                    if (part != null) loaded.Add(family, part);
                    yield return part;
                }
                yield break;
            }
            throw new KeyNotFoundException(family);
        }

        // For a family that has gone to the graphics card or to the voices for
        // good. A browser has no file left to read it from a second time.
        public void Forget(string family) => loaded.Remove(family);

        internal static IngredientFamily Decode(IngredientInfo entry, byte[] bytes) =>
            DecodeSteps(entry, bytes).Last();

        static IEnumerable<IngredientFamily> DecodeSteps(IngredientInfo entry, byte[] bytes)
        {
            Check(bytes != null && bytes.Length == entry.Bytes && bytes.Length <= FamilyLimit &&
                  Digest(bytes) == entry.Sha256);
            using var reader = new BinaryReader(new MemoryStream(bytes, 0, bytes.Length, false, true));
            Check(Encoding.ASCII.GetString(Exact(reader, 8)) == FamilyTag &&
                  Name(reader) == entry.Family && Hex(Exact(reader, 32)) == entry.Recipe);
            yield return null;
            foreach (var part in IngredientReader.Read(reader))
            {
                if (part != null) Check(reader.BaseStream.Position == bytes.Length);
                yield return part;
            }
        }

        // The ship uses a fixed world transform. The launch stays in boat space
        // with its deck at the same absolute height as the crew's supports.
        public IEnumerable<Chunk> Fleet(Harbor harbor)
        {
            var ships = Load("flagship");
            if (harbor.Davits)
            {
                yield return Aboard(ships.Model("coastal").Geometry, harbor);
                var cutter = ships.Model("cutter").Geometry;
                Check(cutter.Group == 1);
                yield return cutter.Rigged(TenderPart.Cutter);
                yield break;
            }
            var source = ships.Model("schooner").Geometry;
            var launch = ships.Model("launch").Geometry;
            Check(launch.Group == 1);
            yield return Aboard(source, harbor);
            yield return launch;
        }

        internal IEnumerable<Chunk> Tackle(Harbor harbor)
        {
            var ships = Load("flagship");
            yield return Aboard(ships.Model("davits").Geometry, harbor);
            for (TenderPart part = TenderPart.Shutter; part <= TenderPart.Drums; part++)
            {
                var rigging = ships.Model(TenderRig.Name(part)).Geometry;
                Check(rigging.Group == 1);
                yield return rigging.Rigged(part);
            }
        }

        internal Chunk Quarters(Harbor harbor) => Aboard(Load("flagship").Model("quarters").Geometry, harbor);

        internal Chunk HaulWheel()
        {
            var source = Load("flagship").Model("traction").Geometry;
            Check(source.Group == 1);
            return source.TurningOnLine();
        }

        static Chunk Aboard(Chunk source, Harbor harbor)
        {
            Check(source.Group == 0);
            var vertices = new Vertex[source.Vertices.Length];
            var at = harbor.Ship;
            for (int i = 0; i < vertices.Length; i++)
            {
                var v = source.Vertices[i];
                int rgb = ((int)(v.R * 255 + .5f) << 16) | ((int)(v.G * 255 + .5f) << 8) | (int)(v.B * 255 + .5f);
                vertices[i] = new Vertex(new Vector3(at.X + v.X, MathF.Max(v.Y, ShipLayout.Keel(harbor)), at.Z + v.Z),
                    new Vector3(v.NX, v.NY, v.NZ), rgb, (int)v.Material);
            }
            return new Chunk(0, vertices, source.Indices);
        }
    }
}
