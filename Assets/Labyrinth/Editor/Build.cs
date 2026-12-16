using System;
using System.IO;
using System.Linq;
using Labyrinth.Contracts;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Labyrinth.Editor
{
    // Each invocation runs with its own initially empty Generated and Builds folders
    // and a disposable copy of ProjectSettings. No Editor window or saved scene is needed.
    public static class Build
    {
        const string Scene = "Assets/Generated/Startup.unity";
        const string Identifier = "dev.chrisvouga.labyrinth";
        // Local validation runs in a private copy next to its own input
        // and output files. The protected build uses the fixed runner mounts.
        static bool Native => Array.IndexOf(Environment.GetCommandLineArgs(), "-labNative") >= 0;
        internal static string Evidence => Native ? "../run/" : "/evidence/";
        internal static string Input => Native ? "../build-input.json" : "/run/labyrinth-build.json";

        static bool ApprovedEditor(BuildTarget platform, bool server)
        {
            if (!Native)
                return EditorApplication.applicationPath == $"/opt/unity/editors/{Application.unityVersion}/Editor/Unity";
            // The native release producer can build only the two halves of a
            // browser deployment. The local test entry point never requests this.
            bool browser = Array.IndexOf(Environment.GetCommandLineArgs(), "-labBrowserRelease") >= 0;
            if (Release != browser || (Release && !server && platform != BuildTarget.WebGL) ||
                (platform != BuildTarget.StandaloneLinux64 && platform != BuildTarget.WebGL) ||
                Application.unityVersion != "6000.7.0f1" ||
                !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")) ||
                !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CI"))) return false;
            using var sha = System.Security.Cryptography.SHA256.Create();
            using var editor = File.OpenRead(EditorApplication.applicationPath);
            return BitConverter.ToString(sha.ComputeHash(editor)).Replace("-", "").ToLowerInvariant() ==
                "a33efdaf964280781f1235adbfbf29baae9028d1f994d816a3a70864f200a5f5";
        }

        public static void Server() => Compile(BuildTarget.StandaloneLinux64, true, "Builds/Server/LabyrinthServer");
        public static void Linux() => Compile(BuildTarget.StandaloneLinux64, false, "Builds/Linux/Labyrinth");
        public static void Web() => Compile(BuildTarget.WebGL, false, "Builds/Web");
        public static void Mac() => Compile(BuildTarget.StandaloneOSX, false, "Builds/Mac/Labyrinth.app");

        // The Test Framework owns its player build. Prepare the same graphics settings
        // before -runTests in a separate process, so startup never races test discovery.
        public static void PreparePlay()
        {
            Require(!Release, "Test players must use the validation build identity.");
            Prepare(BuildTarget.StandaloneLinux64, false);
            // The Test Framework builds in a second process and supplies its
            // own BuildPlayerOptions. Only this disposable project is changed.
            var target = NamedBuildTarget.Standalone;
            PlayerSettings.GetScriptingDefineSymbols(target, out string[] symbols);
            PlayerSettings.SetScriptingDefineSymbols(target, symbols.Union(new[] { "LABYRINTH_VALIDATION" }).ToArray());
            AssetDatabase.SaveAssets();
        }

        static bool Release => Array.IndexOf(Environment.GetCommandLineArgs(), "-labRelease") >= 0;

        static void Require(bool valid, string message)
        {
            if (!valid) throw new BuildFailedException(message);
        }

        static ScriptingImplementation Prepare(BuildTarget platform, bool server)
        {
            // The runner verifies the package, archive member and executable hash
            // before launch. A generic Editor with -nographics is never an input.
            Require(Application.isBatchMode && Application.platform == RuntimePlatform.LinuxEditor &&
                    ApprovedEditor(platform, server) && File.Exists(Evidence + "editor.json"),
                    "Run through the verified Headless Editor.");
            bool web = platform == BuildTarget.WebGL;
            Require(EditorUserBuildSettings.activeBuildTarget == platform &&
                    BuildPipeline.IsBuildTargetSupported(web ? BuildTargetGroup.WebGL : BuildTargetGroup.Standalone, platform),
                    "The active target must match the installed module before compilation.");
            var subtarget = server ? StandaloneBuildSubtarget.Server : StandaloneBuildSubtarget.Player;
            Require(web || EditorUserBuildSettings.standaloneBuildSubtarget == subtarget, "Incorrect standalone subtarget.");
            Require(Mathf.Abs(Time.fixedDeltaTime - Rules.Seconds) < 1e-7f, "Authority and project clock disagree.");

            var target = web ? NamedBuildTarget.WebGL : server ? NamedBuildTarget.Server : NamedBuildTarget.Standalone;
            if (Release)
            {
                PlayerSettings.GetScriptingDefineSymbols(target, out string[] symbols);
                Require(!symbols.Contains("LABYRINTH_VALIDATION") && !symbols.Contains("UNITY_INCLUDE_TESTS"),
                        "Unexpected validation settings in a release build.");
            }
            var backend = ScriptingImplementation.IL2CPP;
            if (web)
            {
                PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
                PlayerSettings.WebGL.decompressionFallback = false;
                PlayerSettings.WebGL.dataCaching = false;
                PlayerSettings.WebGL.nameFilesAsHashes = false;
                PlayerSettings.SetIl2CppCodeGeneration(target, Il2CppCodeGeneration.OptimizeSize);
                PlayerSettings.SetApplicationIdentifier(target, Identifier);
            }
            if (platform == BuildTarget.StandaloneOSX)
            {
                Require(!Release, "Unity 6.7 Mac CoreCLR is for isolated validation only.");
#if UNITY_STANDALONE_OSX
                UnityEditor.OSXStandalone.UserBuildSettings.architecture = OSArchitecture.ARM64;
                Require(UnityEditor.OSXStandalone.UserBuildSettings.architecture == OSArchitecture.ARM64,
                        "Could not select Apple Silicon.");
                backend = ScriptingImplementation.CoreCLR;
                PlayerSettings.SetUseDefaultGraphicsAPIs(platform, false);
                PlayerSettings.SetGraphicsAPIs(platform, new[] { GraphicsDeviceType.Metal });
                Require(PlayerSettings.GetGraphicsAPIs(platform).SequenceEqual(new[] { GraphicsDeviceType.Metal }),
                        "Metal is required for native Mac validation.");
#else
                throw new BuildFailedException("Missing macOS build support.");
#endif
            }
            PlayerSettings.SetScriptingBackend(target, backend);
            Require(PlayerSettings.GetScriptingBackend(target) == backend, "Requested scripting backend unavailable.");
            BuildIdentity.Bake(Release);
            if (server)
            {
                PlayerSettings.dedicatedServerOptimizations = true;
                Require(GraphicsSettings.defaultRenderPipeline == null && QualitySettings.renderPipeline == null,
                        "Unexpected rendering pipeline on the dedicated server.");
            }
            else
            {
#if !ENABLE_INPUT_SYSTEM
                Require(false, "The player requires the Input System.");
#endif
                Require(PlayerSettings.GetApplicationIdentifier(target) == Identifier, "Desktop identity changed.");
                Require(PlayerSettings.colorSpace == ColorSpace.Linear, "The authored palette requires linear lighting.");
                PlayerSettings.enableFrameTimingStats = true;
                Presentation.Create();
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Require(scene.rootCount == 0 && EditorSceneManager.SaveScene(scene, Scene),
                    "Unable to create the empty runtime bootstrap scene.");
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
            AssetDatabase.SaveAssets();
            Require(AssetDatabase.LoadAssetAtPath<SceneAsset>(Scene) != null, "Bootstrap import failed.");
            return backend;
        }

        static string[] CheckAssemblies(bool server)
        {
            var assemblies = CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies)
                .Where(a => a.name.StartsWith("Labyrinth.", StringComparison.Ordinal)).ToArray();
            var names = assemblies.Select(a => a.name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            string[] forbidden = { "Labyrinth.Editor", "Labyrinth.Tests", "Labyrinth.PlayTests" };
            string[] presentation = { "Labyrinth.Player", "Labyrinth.Rendering", "Labyrinth.Motion",
                                      "Labyrinth.Audio", "Labyrinth.Art" };
            Require(!names.Intersect(forbidden).Any(), "Editor or test code entered a shipped assembly.");
            Require(!server || !names.Intersect(presentation).Any(), "Presentation entered the dedicated server.");
            foreach (var assembly in assemblies.Where(a => !presentation.Contains(a.name)))
                Require(!assembly.assemblyReferences.Any(r => presentation.Contains(r.name) ||
                        r.name.StartsWith("Unity.RenderPipelines.", StringComparison.Ordinal)),
                        $"Presentation dependency in {assembly.name}.");
            string startup = server ? "Labyrinth.Session" : "Labyrinth.Player";
            Require(names.Contains("Labyrinth.Session") && names.Contains("Labyrinth.Simulation") &&
                    names.Contains(startup), "Missing authority or runtime entry assembly.");
            var methods = TypeCache.GetMethodsWithAttribute<RuntimeInitializeOnLoadMethodAttribute>();
            void Entry(string assembly, string type, string name)
            {
                Require(methods.Any(method =>
                        method.DeclaringType?.Assembly.GetName().Name == assembly &&
                        method.DeclaringType.FullName == assembly + "." + type && method.Name == name &&
                        method.IsStatic && method.GetParameters().Length == 0 && method.ReturnType == typeof(void)),
                        $"The startup scene requires {type}.{name} in {assembly}.");
            }
            Entry("Labyrinth.Session", "SessionStartup", "Install");
            if (server) Entry(startup, "DedicatedServer", "StartServer");
            else Entry(startup, "DesktopPlayer", "Boot");
            return names;
        }

        static void Compile(BuildTarget platform, bool server, string output)
        {
            var backend = Prepare(platform, server);
            var assemblies = CheckAssemblies(server);
            var subtarget = server ? StandaloneBuildSubtarget.Server : StandaloneBuildSubtarget.Player;
            var compression = Release ? BuildOptions.CompressWithLz4HC : BuildOptions.CompressWithLz4;
            var defines = Release ? Array.Empty<string>() : new[] { "LABYRINTH_VALIDATION" };
            // Each authority creates and synchronously steps its own ECS world.
            // The default PlayerLoop world would tick separately while empty.
            if (server) defines = defines.Append("UNITY_DISABLE_AUTOMATIC_SYSTEM_BOOTSTRAP_RUNTIME_WORLD").ToArray();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { Scene },
                target = platform,
                subtarget = (int)subtarget,
                locationPathName = output,
                options = BuildOptions.StrictMode | BuildOptions.DetailedBuildReport | compression,
                extraScriptingDefines = defines
            });
            var summary = report.summary;
            Require(summary.result == BuildResult.Succeeded && summary.totalErrors == 0 &&
                    summary.totalSize > 0 && summary.platform == platform &&
                    (platform == BuildTarget.WebGL || summary.GetSubtarget<StandaloneBuildSubtarget>() == subtarget) &&
                    Path.GetFullPath(summary.outputPath).TrimEnd('/') == Path.GetFullPath(output),
                    $"Player build failed or emitted the wrong product ({summary.result}, {summary.totalErrors} errors).");
            File.WriteAllText(Evidence + "build.json", JsonUtility.ToJson(new Receipt
            {
                editor = Application.unityVersion, platform = platform.ToString(), subtarget = subtarget.ToString(),
                backend = backend.ToString(), release = Release, output = output, assemblies = assemblies,
                unityBuildId = summary.guid.ToString(), size = summary.totalSize, warnings = summary.totalWarnings,
                seconds = summary.totalTime.TotalSeconds
            }));
        }

        [Serializable]
        sealed class Receipt
        {
            public string editor, platform, subtarget, backend, output, unityBuildId;
            public bool release;
            public string[] assemblies;
            public ulong size;
            public int warnings;
            public double seconds;
            public int protocol = Rules.Protocol, schema = Rules.Schema, hz = Rules.Hz;
            public uint generator = Rules.Generator;
        }
    }
}
