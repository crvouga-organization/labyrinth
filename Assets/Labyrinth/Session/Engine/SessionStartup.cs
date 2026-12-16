using System;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using UnityEngine;

[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace Labyrinth.Session
{
    internal static class SessionStartup
    {
        [Serializable]
        sealed class Identity
        {
            public long id = 0;
            public string revision = "", content = "";
            public int protocol = 0, generator = 0, schema = 0;
        }

        // Read the build once on the main thread before either scene bootstrap.
        // Room admission never takes an identity from the launcher or an invite.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void Install()
        {
            PlaySession.Configure(null);
            try
            {
                var asset = Resources.Load<TextAsset>("Labyrinth/Build");
                var islands = Resources.Load<TextAsset>("Labyrinth/Islands");
                if (!asset || !islands) throw new InvalidDataException();
                var build = JsonUtility.FromJson<Identity>(asset.text);
#if UNITY_EDITOR || LABYRINTH_VALIDATION || UNITY_INCLUDE_TESTS
                const bool loopback = true;
#else
                const bool loopback = false;
                if (build.id <= 0) throw new InvalidDataException();
#endif
                var identity = new PlayBuild(build.id, build.revision, build.protocol, build.content,
                                             build.generator, build.schema);
#if UNITY_WEBGL && !UNITY_EDITOR
                // The Worker sends both authoritative pages. Only the index
                // receipt is needed from the local build to verify their origin.
                PlaySession.Configure(new SessionRuntime(identity, null, islands.text,
                    _ => throw new InvalidOperationException("Browser clients only join rooms."), loopback));
#else
                PlaySession.Configure(new SessionRuntime(identity,
                    Path.Combine(Application.streamingAssetsPath, "Labyrinth"), islands.text,
                    life => new UnityContacts(world => life.Village.Attach(world)), loopback));
#endif
            }
            catch (Exception)
            {
                Debug.LogError("Unable to load the game's build identity.");
                Application.Quit(1);
            }
        }
    }
}
