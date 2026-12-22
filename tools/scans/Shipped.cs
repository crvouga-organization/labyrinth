using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Scanning
{
    // Says for every part of the committed pack where it comes from. The pack
    // itself is read, not the recipes: a part without a recipe, a download
    // without a pin or a credit, and a byte that belongs to nobody stop it.
    static class Shipped
    {
        internal const string List = "tools/scans/shipped.tsv", Pack = "tools/ingredients/Scans/scans.pack";
        const string Site = "https://polyhaven.com/a/", Files = "https://dl.polyhaven.org/file/ph-assets/Models/";

        internal static string Read(byte[] pack, IReadOnlyCollection<Sources.Pin> pins, string readme)
        {
            void Hold(bool rule, string what) { if (!rule) throw new InvalidDataException(what); }
            string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
            var scans = new ScanPack(pack);
            int count = scans.Count, pages = scans.Pages.Count;
            int Start(int i) => i < count + 2 * pages ? BitConverter.ToInt32(pack, 20 + 4 * i) : pack.Length;
            Hold(Start(0) == 20 + 4 * (count + 2 * pages), "bytes between the index and the first part");
            var recipes = Catalogue.Shipped;
            Hold(recipes.Select(r => r.Name).SequenceEqual(Scans.All.Select(s => s.Name)), "the pack and the catalogue name different parts");
            // | [Title](https://polyhaven.com/a/model) | Authors | parts |
            var credits = readme.Split('\n').Where(l => l.StartsWith("| [", StringComparison.Ordinal) && l.Contains("](" + Site)).Select(l => l.Split('|', StringSplitOptions.TrimEntries))
                .ToDictionary(c => c[1][(c[1].IndexOf(Site, StringComparison.Ordinal) + Site.Length)..].TrimEnd(')'), c => (Authors: c[2], Parts: c[3].Split(", ")));
            var used = new HashSet<int>();
            var text = new StringBuilder();
            text.Append("# What tools/ingredients/Scans/scans.pack holds. Written by `list`, compared by `check`.\n");
            text.Append($"# pack\t{pack.Length} bytes\t{Hash(pack)}\n");
            text.Append("# part, source, licence, authors, pinned files, SHA-256 over their digests in pins.tsv, page, bytes of shape, SHA-256 of the shape\n");
            for (int i = 0; i < count; i++)
            {
                var recipe = recipes[i];
                int page = scans.Part(i).Page;
                used.Add(page);
                string source = "tools/scans/Made.cs", licence = "made here", authors = "-", files = "0", digest = "-";
                if (!recipe.Asset.StartsWith(Made.Mark, StringComparison.Ordinal))
                {
                    var from = pins.Where(p => p.Path.StartsWith(recipe.Asset + "/", StringComparison.Ordinal)).OrderBy(p => p.Path, StringComparer.Ordinal).ToList();
                    Hold(from.Count > 2 && from.All(p => p.Sha256.Length == 64 && p.Url.StartsWith(Files, StringComparison.Ordinal) && p.Url.Contains("/" + recipe.Asset + "/")), recipe.Name + " has no pinned source");
                    Hold(credits.TryGetValue(recipe.Asset, out var credit) && credit.Authors.Length > 0 && credit.Parts.Contains(recipe.Name), recipe.Name + " has no credit in the README");
                    source = Site + recipe.Asset; licence = "CC0 1.0"; authors = credit.Authors; files = from.Count.ToString();
                    digest = Hash(Encoding.UTF8.GetBytes(string.Concat(from.Select(p => p.Sha256 + "\n"))));
                }
                int at = Start(i), size = Start(i + 1) - at;
                text.Append(string.Join('\t', recipe.Name, source, licence, authors, files, digest, page, size, Hash(pack.AsSpan(at, size)))).Append('\n');
            }
            text.Append("# page, parts painted on it, bytes, SHA-256\n");
            for (int p = 0; p < pages; p++)
            {
                Hold(used.Contains(p), $"nobody uses page {p}");
                int at = Start(count + 2 * p), size = Start(count + 2 * p + 2) - at;
                text.Append(string.Join('\t', "page-" + p, string.Join(' ', Enumerable.Range(0, count).Where(i => scans.Part(i).Page == p).Select(i => recipes[i].Name)), size, Hash(pack.AsSpan(at, size)))).Append('\n');
            }
            return text.ToString();
        }
    }
}
