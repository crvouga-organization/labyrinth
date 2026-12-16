using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Labyrinth.Contracts;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Labyrinth.Editor
{
    // The runner binds the same read-only source identity to every target.
    // Runtime code reads a TextAsset. No build number comes from player input.
    [Serializable]
    sealed class BuildIdentity
    {
        const string Input = "/run/labyrinth-build.json";
        const string Generated = "Assets/Generated";
        const string Resource = Generated + "/Resources/Labyrinth/Build.json";
        const string IndexDigest = Generated + "/Resources/Labyrinth/Ingredients.txt";
        const string IslandDigest = Generated + "/Resources/Labyrinth/Islands.txt";

        [Serializable]
        sealed class ContentInput
        {
            public string ingredients = "";
            public string islands = "";
        }

        public ulong id = 0;
        public string revision = "";
        public int protocol;
        public string content = "";
        public uint generator;
        public int schema;

        public static void Bake(bool release)
        {
            string input = File.ReadAllText(Input);
            var value = JsonUtility.FromJson<BuildIdentity>(input);
            var indexes = JsonUtility.FromJson<ContentInput>(input);
            if (value == null || (value.id > 0) != release ||
                !Regex.IsMatch(indexes?.ingredients ?? "", @"\A[0-9a-f]{64}\z") ||
                !Regex.IsMatch(indexes?.islands ?? "", @"\A[0-9a-f]{64}\z") ||
                !Regex.IsMatch(value.revision ?? "", @"\A[0-9a-f]{40}\z") ||
                !Regex.IsMatch(value.content ?? "", @"\A[0-9a-f]{64}\z"))
                throw new BuildFailedException("Missing or incorrect validated build identity.");
            value.protocol = Rules.Protocol;
            value.generator = Rules.Generator;
            value.schema = Rules.Schema;
            var json = JsonUtility.ToJson(value);

            if (!AssetDatabase.IsValidFolder(Generated) ||
                AssetDatabase.GetAllAssetPaths().Any(path => {
                    string resource = Path.ChangeExtension(path, null);
                    return resource.EndsWith("/Resources/Labyrinth/Build", StringComparison.OrdinalIgnoreCase) ||
                        resource.EndsWith("/Resources/Labyrinth/Islands", StringComparison.OrdinalIgnoreCase) ||
                        resource.EndsWith("/Resources/Labyrinth/Ingredients", StringComparison.OrdinalIgnoreCase);
                }))
                throw new BuildFailedException("Expected a fresh generated directory and unique build resource.");
            AssetDatabase.CreateFolder(Generated, "Resources");
            AssetDatabase.CreateFolder(Generated + "/Resources", "Labyrinth");
            Write(Resource, json);
            Write(IndexDigest, indexes.ingredients);
            Write(IslandDigest, indexes.islands);
            File.WriteAllText("/evidence/identity.json", json, new UTF8Encoding(false));
        }

        static void Write(string path, string value)
        {
            File.WriteAllText(path, value, new UTF8Encoding(false));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            if (!asset || asset.text != value)
                throw new BuildFailedException("Compiled identity differs from the requested resource.");
        }
    }
}
