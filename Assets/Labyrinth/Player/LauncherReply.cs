using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Labyrinth.Player
{
    // JsonUtility fills missing values and ignores extra fields. Check the two
    // small wire shapes first. Only the challenge has a nested build, and
    // strings can contain JSON escapes (notably in a user's home directory).
    internal sealed class LauncherRecord
    {
        const string Quoted = @"""(?:[^""\\\x00-\x1f]|\\(?:[""\\/bfnrt]|u[0-9A-Fa-f]{4}))*""";
        static readonly Regex Member = new Regex(
            @"\G[ \t\r\n]*""([a-z]+)""[ \t\r\n]*:[ \t\r\n]*(" + Quoted + @"|true|false|0|[1-9][0-9]*|\{)",
            RegexOptions.CultureInvariant);
        readonly Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.Ordinal);
        internal int Count => fields.Count;

        internal LauncherRecord(string text)
        {
            text = text.Trim(' ', '\r', '\n', '\t');
            int cursor = 0;
            void ReadObject(string prefix)
            {
                if (cursor == text.Length || text[cursor++] != '{') throw new InvalidDataException();
                while (true)
                {
                    var match = Member.Match(text, cursor);
                    if (!match.Success) throw new InvalidDataException();
                    cursor += match.Length;
                    string key = prefix + match.Groups[1].Value, value = match.Groups[2].Value;
                    if (!fields.TryAdd(key, value) || fields.Count > 12) throw new InvalidDataException();
                    if (value == "{")
                    {
                        if (key != "build") throw new InvalidDataException();
                        --cursor;
                        ReadObject("build.");
                    }
                    while (cursor < text.Length && " \t\r\n".IndexOf(text[cursor]) >= 0) ++cursor;
                    if (cursor == text.Length) throw new InvalidDataException();
                    char end = text[cursor++];
                    if (end == '}') return;
                    if (end != ',') throw new InvalidDataException();
                }
            }
            ReadObject("");
            if (cursor != text.Length) throw new InvalidDataException();
        }

        internal string Field(string key) =>
            fields.TryGetValue(key, out var value) ? value : throw new InvalidDataException();

        internal void CheckChallenge()
        {
            if (Count != 12 || Field("hosted") != "true" && Field("hosted") != "false" ||
                !long.TryParse(Field("build.id"), NumberStyles.None, CultureInfo.InvariantCulture, out _))
                throw new InvalidDataException();
            foreach (string key in new[] { "build.revision", "build.content", "nonce", "profile", "data", "lease" })
                if (Field(key)[0] != '"') throw new InvalidDataException();
            foreach (string key in new[] { "build.protocol", "build.generator", "build.schema" })
                if (!int.TryParse(Field(key), NumberStyles.None, CultureInfo.InvariantCulture, out _))
                    throw new InvalidDataException();
        }
    }

    internal readonly struct LauncherReply
    {
        internal readonly bool Accepted;
        internal readonly string Status;

        LauncherReply(bool accepted, string status = null)
        {
            Accepted = accepted;
            Status = status;
        }

        internal static LauncherReply Read(string text, string command, string nonce)
        {
            var fields = new LauncherRecord(text);
            string Field(string key) => fields.Field(key);
            if (Field("command") != "\"" + command + "\"" || Field("nonce") != "\"" + nonce + "\"")
                throw new InvalidDataException();
            bool accepted = Field("accepted") switch
            {
                "true" => true,
                "false" => false,
                _ => throw new InvalidDataException()
            };
            if (command != "status" || !accepted && fields.Count == 3)
            {
                if (fields.Count != 3) throw new InvalidDataException();
                return new LauncherReply(accepted);
            }

            ulong Count(string key) => ulong.TryParse(Field(key), NumberStyles.None, CultureInfo.InvariantCulture,
                out var count) ? count : throw new InvalidDataException();
            ulong id = Count("id"), downloaded = Count("downloaded"), total = Count("total");
            if (fields.Count != 7 || total > long.MaxValue || downloaded > total) throw new InvalidDataException();
            string build = id == 0 ? "" : " " + id.ToString(CultureInfo.InvariantCulture);
            string status = Field("state") switch
            {
                "\"checking\"" => "Checking for updates…",
                "\"current\"" => "Build" + build + " is up to date.",
                "\"downloading\"" => "Preparing update" + build +
                    (total == 0 ? "…" : " · " + (int)(100m * downloaded / total) + "%"),
                "\"staged\"" => "Update" + build + " is ready for the next launch.",
                "\"blocked\"" => "Update" + build + " needs a retry.",
                "\"offline\"" => "Offline. Solo play is available.",
                "\"failed\"" => "Couldn’t check or download the update.",
                _ => throw new InvalidDataException()
            };
            return new LauncherReply(accepted, status);
        }
    }
}
