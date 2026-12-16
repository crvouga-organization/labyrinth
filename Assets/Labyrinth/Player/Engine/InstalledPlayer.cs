using System;
using System.IO;
using System.IO.Pipes;
using System.Threading.Tasks;
using Labyrinth.Contracts;
using PlayMode = Labyrinth.Contracts.PlayMode;
using UnityEngine;

namespace Labyrinth.Player
{
    // The bootstrap supplies inherited pipe handles only to an installed player.
    // It validates and stages versions; this process has no updater or launch path.
    internal sealed class InstalledPlayer : IDisposable
    {
        [Serializable]
        sealed class Build
        {
            public long id;
            public string revision, content;
            public int protocol, generator, schema;
            public PlayBuild Identity => new PlayBuild(id, revision, protocol, content, generator, schema);
            public static Build Observed(PlayBuild value) => new Build
            {
                id = value.Id, revision = value.Revision, protocol = value.Protocol, content = value.Content,
                generator = value.Generator, schema = value.Schema
            };
        }

        [Serializable]
        sealed class Challenge
        {
            public Build build = null;
            public string nonce = null, profile = null, data = null, lease = null;
            public bool hosted = false;
        }

        [Serializable]
        sealed class Ready
        {
            public string nonce, profile, progress;
            public Build running, authority;
            public bool hosted;
            public int frame;
        }

        readonly Build running;
        readonly AnonymousPipeClientStream input, output;
        readonly object lifetime = new object();
        internal readonly DocumentInbox Documents;
        internal readonly LauncherController Launcher;
        FileStream lease;
        bool closed;
        Challenge trial;
        public string Data => trial.data;
        public string HostedRoot() => Activation.HostedRoot(trial.data, trial.lease);
        public PlayBuild Running => running.Identity;
        public bool Active => Launcher.Active;

        public static InstalledPlayer Connect(InstalledLaunch launch, StartOptions options)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || LABYRINTH_VALIDATION || UNITY_INCLUDE_TESTS
            return null;
#else
            if (!launch.Installed(Application.dataPath, Debug.isDebugBuild || options.CustomRoot ||
                options.Offscreen || options.ReviewOutput != null)) return null;
            var resource = Resources.Load<TextAsset>("Labyrinth/Build");
            Build own = resource == null ? null : JsonUtility.FromJson<Build>(resource.text);
            if (own == null || !Activation.Matches(own.Identity, own.Identity)) throw new InvalidDataException();
            return new InstalledPlayer(own, launch);
#endif
        }

        InstalledPlayer(Build own, InstalledLaunch launch)
        {
            running = own;
            Launcher = new LauncherController(Time.realtimeSinceStartupAsDouble, Exchange);
            input = new AnonymousPipeClientStream(PipeDirection.In, launch.Input);
            try
            {
                output = new AnonymousPipeClientStream(PipeDirection.Out, launch.Output);
                Documents = launch.Listen(Console.OpenStandardInput);
            }
            catch { input.Dispose(); output?.Dispose(); throw; }
        }

        Task<string> Exchange(string message) => Task.Run(() =>
        {
            Activation.Write(output, message);
            return Activation.Read(input);
        });

        public async Task<PlayRequest> Prepare(PlayRequest requested)
        {
            string message = await Task.Run(() => Activation.Read(input));
            new LauncherRecord(message).CheckChallenge();
            Challenge c = JsonUtility.FromJson<Challenge>(message);
            if (c?.build == null || !Activation.Matches(running.Identity, c.build.Identity) ||
                !Activation.Hex(c.nonce, 64) || !Activation.ProfileId(c.profile) ||
                !StartOptions.LocalPath(c.data) || !StartOptions.LocalPath(c.lease) ||
                Path.GetFullPath(c.data) != c.data || Path.GetFullPath(c.lease) != c.lease ||
                Path.GetFileName(c.lease) != "player.lock" ||
                (c.hosted ? requested?.Mode != PlayMode.Join || requested.Ticket != null : requested != null))
                throw new InvalidDataException();
            bool fresh = await Task.Run(() =>
            {
                if ((File.GetAttributes(c.lease) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
                var acquired = new FileStream(c.lease, FileMode.Open, FileAccess.Write, FileShare.None);
                lock (lifetime)
                {
                    if (closed) { acquired.Dispose(); throw new ObjectDisposedException(nameof(InstalledPlayer)); }
                    lease = acquired;
                }
                return Activation.Fresh(c.data, c.profile);
            });
            trial = c;
            return c.hosted ? requested : fresh ? null : PlayRequest.Continue(c.profile);
        }

        // Called after endCameraRendering with the first seated view. Do not
        // advance the candidate until the bootstrap has committed the trial.
        public async Task<string> Activate(PlayBuild observed, int frame)
        {
            if (frame < 1 || !Activation.Matches(observed, running.Identity)) throw new InvalidDataException();
            var ready = new Ready
            {
                nonce = trial.nonce, profile = trial.profile, running = running, authority = Build.Observed(observed),
                hosted = trial.hosted, frame = frame, progress = await Task.Run(() => Activation.Progress(trial.data))
            };
            return await Exchange(JsonUtility.ToJson(ready));
        }

        public void Confirm(string acknowledgement) => Launcher.Confirm(trial.nonce, acknowledgement);

        public void Dispose()
        {
            lock (lifetime)
            {
                closed = true;
                lease?.Dispose();
            }
            Documents?.Dispose();
            input.Dispose();
            output.Dispose();
        }
    }
}
