using System;
using System.Globalization;
using System.IO;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    public sealed class StartOptions
    {
        public string DataRoot { get; private set; }
        public string Profiles => Path.Combine(DataRoot, "profiles");
        public string ReviewOutput { get; private set; }
        public bool CustomRoot { get; private set; }
        public bool Offscreen { get; private set; }
        public bool Silent { get; private set; }
        public PlayRequest Request { get; private set; }

        // A private return document is needed only by admission. Do not keep it
        // attached to the long-lived settings for the rest of the voyage.
        internal PlayRequest TakeRequest()
        {
            var request = Request;
            Request = null;
            return request;
        }

        public static string Digits(ulong seed) => seed.ToString(CultureInfo.InvariantCulture);

        // A blank field asks for an island nobody has surveyed yet. Leaving
        // the seed out would draw one of the bundled harbors, whose issued
        // charts predate the davits and still send the boat off the bow.
        internal static string Island(string text) =>
            Digits(string.IsNullOrWhiteSpace(text) ? Rules.DrawSeed() : Rules.ParseSeed(text.Trim()));

        public static PlayRequest Create(string text)
        {
            ulong seed = Rules.ParseSeed(text);
            if (text != Digits(seed)) throw new FormatException("Enter the seed without leading zeros.");
            return PlayRequest.Create(seed);
        }

        internal static bool LocalPath(string value) => Path.IsPathFullyQualified(value) &&
            !value.StartsWith("//", StringComparison.Ordinal) && !value.StartsWith("\\", StringComparison.Ordinal);

        static string DirectoryName(string value)
        {
            if (!LocalPath(value)) throw new FormatException("Choose an absolute local folder.");
            return Path.GetFullPath(value);
        }

        // Only the validation player's explicit review command line may use
        // this transport. Public links, pasted text and file imports never do.
        internal static bool Loopback(string value)
        {
            const string prefix = "ws://127.0.0.1:", suffix = "/room";
            if (!value.StartsWith(prefix, StringComparison.Ordinal) || !value.EndsWith(suffix, StringComparison.Ordinal))
                return false;
            string port = value.Substring(prefix.Length, value.Length - prefix.Length - suffix.Length);
            return ushort.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out var number) &&
                number != 0 && number.ToString(CultureInfo.InvariantCulture) == port;
        }

        // Pass Environment.GetCommandLineArgs(), including argv[0]. Leave Unity's
        // own -batchmode, -logFile, -screen-width, etc. to the engine.
        public static StartOptions Parse(string[] args, string defaultRoot)
        {
            var result = new StartOptions();
            void Select(PlayRequest request)
            {
                if (result.Request != null) throw new FormatException("Choose just one expedition.");
                result.Request = request;
            }

            for (int i = 1; i < args.Length; i++)
            {
                string arg = args[i];
                string Value()
                {
                    if (++i >= args.Length || string.IsNullOrEmpty(args[i]) ||
                        args[i].StartsWith("--", StringComparison.Ordinal))
                        throw new FormatException("A launch option is missing its value.");
                    return args[i];
                }

                switch (arg)
                {
                    case "--offscreen": result.Offscreen = true; break;
                    case "--silent": result.Silent = true; break;
                    case "--data-root" when result.DataRoot == null: result.DataRoot = DirectoryName(Value()); break;
                    case "--review-output" when result.ReviewOutput == null: result.ReviewOutput = DirectoryName(Value()); break;
                    case "--seed": Select(Create(Value())); break;
                    case "--profile": Select(PlayRequest.Continue(Value())); break;
                    case "--join":
                        string address = Value();
#if LABYRINTH_VALIDATION
                        if (Loopback(address)) { Select(PlayRequest.Join(address)); break; }
#endif
                        Select(Invitations.Parse(address));
                        break;
                    case "--ticket-file": Select(Invitations.ReadTicket(Value())); break;
                    default:
                        if (arg.StartsWith("--", StringComparison.Ordinal))
                            throw new FormatException("Unknown or repeated launch option.");
                        if (arg.StartsWith("labyrinth:", StringComparison.OrdinalIgnoreCase) ||
                            arg.StartsWith("https:", StringComparison.OrdinalIgnoreCase) ||
                            arg.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ||
                            arg.EndsWith(".labyrinth", StringComparison.Ordinal))
                            Select(Invitations.Document(arg));
                        break;
                }
            }
            result.CustomRoot = result.DataRoot != null;
#if LABYRINTH_VALIDATION
            if (result.Request?.Mode == PlayMode.Join && Loopback(result.Request.Room) &&
                (!result.CustomRoot || result.ReviewOutput == null))
                throw new FormatException("A local review needs isolated data and review folders.");
#endif
            result.DataRoot ??= DirectoryName(defaultRoot);
            return result;
        }
    }
}
