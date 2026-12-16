using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Player;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void DocumentChecks(string root)
        {
            // Keep real launch variables and stdin untouched, including in CI.
            InstalledLaunch Capture(string enabled, string input = "11", string output = "12")
            {
                var handles = new Dictionary<string, string>
                {
                    ["LABYRINTH_BOOTSTRAP_IN"] = input,
                    ["LABYRINTH_BOOTSTRAP_OUT"] = output,
                    ["LABYRINTH_BOOTSTRAP_OPEN"] = enabled
                };
                var launch = InstalledLaunch.Take(key => handles[key], (key, value) =>
                {
                    Require(value == null && handles.Remove(key), "unexpected environment write");
                });
                Require(handles.Count == 0, "inherited launch variables remain");
                return launch;
            }
            string app = Path.Combine(root, "app", "Data");
            Directory.CreateDirectory(app);
            var installed = Capture("1");
            Require(installed.Installed(app, false) && !installed.Installed(app, true) &&
                    !Capture("1", null, null).Installed(app, false), "installed isolation");
            Reject(() => Capture("1", output: null).Installed(app, false), "one inherited pipe");
            string git = Path.Combine(root, "app", ".git");
            File.WriteAllText(git, "worktree");
            Require(!installed.Installed(app, false), "worktree received a launch");
            File.Delete(git);
            Directory.CreateDirectory(git);
            Require(!installed.Installed(app, false), "checkout received a launch");
            Directory.Delete(git);
            foreach (string flag in new[] { null, "", "0", "yes", "01", "1 " })
                Require(Capture(flag).Listen(() => throw new InvalidOperationException()) == null,
                    "optional stdin enabled without explicit flag");

            const string scheme = "labyrinth://join/";
            string room = "a-_" + new string('9', 29);
            Require(Invitations.Forwarded(scheme + room).Room == room, "full-length room");
            var folder = Path.Combine(root, "new seat");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "暮.labyrinth");
            const string ticket = "{\"room\":\"cove\",\"ticket\":\"456\"}";
            File.WriteAllText(path, ticket.PadRight(256));
            var fileLink = Path.Combine(root, "link.labyrinth");
            var folderLink = Path.Combine(root, "alias");
            File.CreateSymbolicLink(fileLink, path);
            Directory.CreateSymbolicLink(folderLink, folder);
            string control = Path.Combine(folder, "tab\t.labyrinth");
            File.WriteAllText(control, ticket);
            string backslash = Path.Combine(folder, "seat\\copy.labyrinth");
            File.WriteAllText(backslash, ticket);
            foreach (string invalid in new[] { "room", scheme, scheme + room + "x", scheme + "Upper", scheme + "a\n",
                scheme + "a ", scheme + "a?ticket=123", scheme + "a/b", Invitations.Lobby + "#cove",
                new Uri(path).AbsoluteUri, "//server/share/doc.labyrinth", "relative.labyrinth", path + ".txt",
                fileLink, Path.Combine(folderLink, Path.GetFileName(path)), control, backslash,
                Path.Combine(folder, ".", Path.GetFileName(path)), Path.Combine(folder, "..", "new seat", Path.GetFileName(path)) })
                Reject(() => Invitations.Forwarded(invalid), "ambiguous forwarded document");

            using var frames = new PartialMessage();
            Activation.Write(frames, path);
            Activation.Write(frames, scheme + room);
            frames.Position = 0;
            int ui = Environment.CurrentManagedThreadId, reader = 0;
            using (var inbox = installed.Listen(() => { reader = Environment.CurrentManagedThreadId; return frames; }))
            {
                Require(inbox.Reading.Wait(5000) && reader != ui && !inbox.Invalid && inbox.Pending &&
                    inbox.Take(false) == null, "cold document consumed too early");
                File.Delete(path);
                var first = inbox.Take(true);
                Require(first?.Mode == PlayMode.Join && first.Room == "cove" && first.Ticket == "456" &&
                    inbox.Take(false) == null && inbox.Take(true)?.Room == room && inbox.Take(true) == null,
                    "deferred document order, private seat or EOF");
            }
            foreach (int size in new[] { 0, 257 })
            {
                File.WriteAllText(path, new string(' ', size));
                Reject(() => Invitations.Forwarded(path), "out-of-range ticket length");
            }

            // A bad frame only ends this input. Do not resynchronize to a later
            // document or lose a valid one that was queued before the error.
            foreach (var bad in new[] { new byte[4], new byte[] { 1, 32, 0, 0 }, new byte[] { 0, 0, 0, 128 },
                new byte[] { 1, 0, 0, 0, 255 }, new byte[] { 2, 0, 0, 0, 0xc0, 0xaf }, new byte[] { 1, 0, 0, 0, 65 } })
            {
                using var broken = new PartialMessage();
                Activation.Write(broken, scheme + "first");
                broken.Write(bad);
                Activation.Write(broken, scheme + "later");
                broken.Position = 0;
                using var inbox = installed.Listen(() => broken);
                Require(inbox.Reading.Wait(5000) && inbox.Invalid && inbox.Take(true)?.Room == "first" &&
                        !inbox.Pending && inbox.Take(true) == null,
                    "stream continued after a malformed document");
            }

            using var burst = new PartialMessage();
            for (int i = 0; i <= DocumentInbox.Capacity; i++) Activation.Write(burst, scheme + i);
            burst.Position = 0;
            using var buffered = installed.Listen(() => burst);
            for (int i = 0; i <= DocumentInbox.Capacity; i++)
            {
                PlayRequest next = null;
                Require(SpinWait.SpinUntil(() => (next = buffered.Take(true)) != null, 5000) && next.Room == i.ToString(),
                    "lost or reordered document under back pressure");
            }
            Require(buffered.Reading.Wait(5000), "optional input outlived EOF");
        }
    }
}
