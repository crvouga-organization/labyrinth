using System;
using System.IO;
using System.IO.Pipes;
using System.Threading.Tasks;
using Labyrinth.Contracts;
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
            public int frame = 1;
        }

        [Serializable]
        sealed class PreviousRequest
        {
            public string command = "previous", nonce;
        }

        [Serializable]
        sealed class PreviousReply
        {
            public string command = null, nonce = null;
            public bool accepted = false;
        }

        readonly Build running;
        readonly AnonymousPipeClientStream input, output;
        FileStream lease;
        Challenge trial;
        public string Data => trial.data;
        public bool Active { get; private set; }

        public static InstalledPlayer Connect(bool customRoot)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || LABYRINTH_VALIDATION
            return null;
#else
            string source = Environment.GetEnvironmentVariable("LABYRINTH_BOOTSTRAP_IN");
            string destination = Environment.GetEnvironmentVariable("LABYRINTH_BOOTSTRAP_OUT");
            if (customRoot || Debug.isDebugBuild || (source == null && destination == null)) return null;
            for (var directory = new DirectoryInfo(Application.dataPath); directory != null; directory = directory.Parent)
            {
                string git = Path.Combine(directory.FullName, ".git");
                if (File.Exists(git) || Directory.Exists(git)) return null;
            }
            var resource = Resources.Load<TextAsset>("Labyrinth/Build");
            Build own = resource == null ? null : JsonUtility.FromJson<Build>(resource.text);
            if (own == null || !Activation.Matches(own.Identity, own.Identity) ||
                string.IsNullOrEmpty(source) || string.IsNullOrEmpty(destination)) throw new InvalidDataException();
            return new InstalledPlayer(own, source, destination);
#endif
        }

        InstalledPlayer(Build own, string source, string destination)
        {
            running = own;
            input = new AnonymousPipeClientStream(PipeDirection.In, source);
            try { output = new AnonymousPipeClientStream(PipeDirection.Out, destination); }
            catch { input.Dispose(); throw; }
        }

        public Task<PlayRequest> Prepare(PlayRequest requested) => Task.Run(() =>
        {
            Challenge c = JsonUtility.FromJson<Challenge>(Activation.Read(input));
            if (c?.build == null || !Activation.Matches(running.Identity, c.build.Identity) ||
                !Activation.Hex(c.nonce, 64) || !Guid.TryParseExact(c.profile, "D", out var profile) ||
                profile == Guid.Empty || !StartOptions.LocalPath(c.data) || !StartOptions.LocalPath(c.lease) ||
                Path.GetFileName(c.lease) != "player.lock" ||
                (File.GetAttributes(c.lease) & FileAttributes.ReparsePoint) != 0 ||
                (c.hosted ? requested?.Mode != PlayMode.Join : requested != null))
                throw new InvalidDataException();
            lease = new FileStream(c.lease, FileMode.Open, FileAccess.Write, FileShare.None);
            trial = c;
            return c.hosted ? requested : PlayRequest.Continue(profile.ToString("D"));
        });

        // Called after endCameraRendering with the first seated view. Do not
        // advance the candidate until the bootstrap has committed the trial.
        public Task Activate(PlayBuild observed) => Task.Run(() =>
        {
            if (!Activation.Matches(observed, running.Identity)) throw new InvalidDataException();
            var ready = new Ready
            {
                nonce = trial.nonce, profile = trial.profile, running = running, authority = Build.Observed(observed),
                hosted = trial.hosted, progress = Activation.Progress(trial.data)
            };
            Activation.Write(output, JsonUtility.ToJson(ready));
            if (Activation.Read(input) != "true") throw new InvalidDataException();
            Active = true;
        });

        public Task<bool> Previous() => Task.Run(() =>
        {
            if (!Active) return false;
            Activation.Write(output, JsonUtility.ToJson(new PreviousRequest { nonce = trial.nonce }));
            var reply = JsonUtility.FromJson<PreviousReply>(Activation.Read(input));
            return reply?.command == "previous" && reply.nonce == trial.nonce && reply.accepted;
        });

        public void Dispose()
        {
            input.Dispose();
            output.Dispose();
            lease?.Dispose();
        }
    }
}
