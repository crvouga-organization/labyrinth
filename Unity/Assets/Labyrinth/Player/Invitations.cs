using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    public static class Invitations
    {
        public const string Lobby = "https://labyrinth.chrisvouga.dev/";
        const string Scheme = "labyrinth://join/";
        const string Web = Lobby + "#";
        const string LastTicket = "340282366920938463463374607431768211455";

        public static bool IsLink(string value) =>
            value.StartsWith(Scheme, StringComparison.Ordinal) || value.StartsWith(Web, StringComparison.Ordinal);

        // The public field cannot name a file, submit a private seat or choose an endpoint.
        public static PlayRequest Parse(string invitation)
        {
            string room = (invitation ?? "").Trim();
            if (room.StartsWith(Scheme, StringComparison.Ordinal)) room = room.Substring(Scheme.Length);
            else if (room.StartsWith(Web, StringComparison.Ordinal)) room = room.Substring(Web.Length);
            if (!RoomName(room)) throw new FormatException("Paste a Labyrinth invitation or a room code.");
            return PlayRequest.Join(room);
        }

        static bool RoomName(string value)
        {
            if (value.Length < 1 || value.Length > 32) return false;
            foreach (char c in value)
                if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-' || c == '_')) return false;
            return true;
        }

        public static PlayRequest Document(string value) => IsLink(value) ? Parse(value) : ReadTicket(value);

        // The installed document pipe carries only a canonical invitation or a
        // local filename. It never accepts the broader paste and file URI syntax.
        internal static PlayRequest Forwarded(string value)
        {
            if (value.StartsWith(Scheme, StringComparison.Ordinal))
            {
                string room = value.Substring(Scheme.Length);
                if (RoomName(room)) return PlayRequest.Join(room);
                throw new InvalidDataException();
            }
            if (!StartOptions.LocalPath(value) || value.IndexOf('\\') >= 0) throw new InvalidDataException();
            return ReadTicket(value);
        }

        // Only an explicit file selection or an OS file activation reaches here.
        // Read the browser's two string fields, in either order, bounded even if
        // the file changes after it is selected. Never echo the path or contents.
        public static PlayRequest ReadTicket(string value)
        {
            try
            {
                if (value.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                {
                    if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !uri.IsFile ||
                        uri.Host.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
                        throw InvalidTicket();
                    value = uri.LocalPath;
                }
                foreach (char c in value) if (char.IsControl(c)) throw InvalidTicket();
                if (!value.EndsWith(".labyrinth", StringComparison.Ordinal) || !StartOptions.LocalPath(value) ||
                    Path.GetFullPath(value) != value)
                    throw InvalidTicket();

                var selected = new FileInfo(value);
                for (var parent = selected.Directory; parent != null; parent = parent.Parent)
                    if ((parent.Attributes & FileAttributes.ReparsePoint) != 0) throw InvalidTicket();
                // Check length before opening as well. A FIFO has no regular
                // file contents and opening one could wait for another process.
                if ((selected.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint |
                                            FileAttributes.Device)) != 0 ||
                    selected.Length < 1 || selected.Length > 256) throw InvalidTicket();
                using var file = new FileStream(value, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (!file.CanSeek || file.Length < 1 || file.Length > 256) throw InvalidTicket();
                var bytes = new byte[257];
                int length = 0, n;
                while ((n = file.Read(bytes, length, bytes.Length - length)) > 0) length += n;
                if (length > 256) throw InvalidTicket();
                return DecodeTicket(Encoding.UTF8.GetString(bytes, 0, length));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException ||
                                      e is ArgumentException || e is NotSupportedException)
            {
                throw InvalidTicket();
            }
        }

        static FormatException InvalidTicket() =>
            new FormatException("Choose a valid local .labyrinth return ticket.");

        static PlayRequest DecodeTicket(string text)
        {
            // Browser exports are plain ASCII. No JSON numbers, escaped identifiers,
            // unknown fields, duplicate fields or partial matches.
            const string space = @"[ \t\r\n]*";
            const string pair = @"""(room|ticket)""" + space + ":" + space + @"""([a-z0-9_-]{1,39})""";
            var match = Regex.Match(text, @"\A" + space + "{" + space + pair + space + "," +
                space + pair + space + "}" + space + @"\z", RegexOptions.CultureInvariant);
            var fields = match.Groups;
            if (!match.Success || fields[1].Value == fields[3].Value) throw InvalidTicket();
            bool first = fields[1].Value == "room";
            string room = fields[first ? 2 : 4].Value, ticket = fields[first ? 4 : 2].Value;
            if (!RoomName(room) || ticket[0] == '0' ||
                (ticket.Length == LastTicket.Length && string.CompareOrdinal(ticket, LastTicket) > 0))
                throw InvalidTicket();
            foreach (char c in ticket) if (c < '0' || c > '9') throw InvalidTicket();
            return PlayRequest.Join(room, ticket);
        }
    }
}
