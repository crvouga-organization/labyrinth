using System;
using System.IO;

namespace Labyrinth.Player
{
    // Consume the launcher's handles once, even when this build or location
    // disallows installed play. No document or ticket belongs in the environment.
    internal sealed class InstalledLaunch
    {
        const string Source = "LABYRINTH_BOOTSTRAP_IN";
        const string Destination = "LABYRINTH_BOOTSTRAP_OUT";
        const string Documents = "LABYRINTH_BOOTSTRAP_OPEN";
        internal readonly string Input, Output;
        readonly bool forward;

        InstalledLaunch(string input, string output, bool forward)
        {
            Input = input;
            Output = output;
            this.forward = forward;
        }

        internal static InstalledLaunch Take(Func<string, string> read, Action<string, string> set)
        {
            var launch = new InstalledLaunch(read(Source), read(Destination), read(Documents) == "1");
            set(Source, null);
            set(Destination, null);
            set(Documents, null);
            return launch;
        }

        internal bool Installed(string application, bool isolated)
        {
            if (isolated || Input == null && Output == null) return false;
            for (var directory = new DirectoryInfo(application); directory != null; directory = directory.Parent)
            {
                string git = Path.Combine(directory.FullName, ".git");
                if (File.Exists(git) || Directory.Exists(git)) return false;
            }
            if (string.IsNullOrEmpty(Input) || string.IsNullOrEmpty(Output)) throw new InvalidDataException();
            return true;
        }

        // Only called after the inherited pipes and packaged identity are valid.
        internal DocumentInbox Listen(Func<Stream> standardInput) => forward ? new DocumentInbox(standardInput) : null;
    }
}
