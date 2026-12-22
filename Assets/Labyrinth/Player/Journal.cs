using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // What outlives a run: words, never power. It stays in this browser,
    // beside the settings. No rule reads it and nothing is sent anywhere.
    public sealed class Journal
    {
        const string FileName = "journal";
        const int Kept = 12;
        public const int Limit = 4096;
        // Marks that are pieces of the larger mystery.
        static readonly Mark[] lore =
        {
            Mark.Tablet1, Mark.Tablet2, Mark.Tablet3, Mark.SedgeMet, Mark.RedThread, Mark.Poem, Mark.TobinDone,
            Mark.AnselExposed, Mark.WardenDown
        };
        static readonly string[] entries =
        {
            "Tablet: they asked him to hold the gate until the tide turned.",
            "Tablet: the walls keep the sea out. A later hand adds: and him in.",
            "Tablet: whoever lifts the glass lifts the promise.",
            "Mother Sedge knew the man before he was the Warden.",
            "Red thread at the wrist: those who serve the maze.",
            "Marrow Tain's poem compares a hammer to a hammer.",
            "Tobin Lowe got home, and got shouted at for a week.",
            "Brother Ansel can be bought off, once he is found out.",
            "What sat at the heart fell. Somebody has to hold the sea now."
        };

        // Old stones come after the marks. A journal from before there were
        // any still reads.
        const int Stones = 16;
        static bool Friendly(FoeKind kind) => kind == FoeKind.Porter;
        static ulong Bit(FoeKind kind) => kind == FoeKind.Warden ? 1UL : 2UL << (int)kind;
        public bool Knows(FoeKind kind) => (Met & Bit(kind)) != 0;
        public bool Read(int piece) => (Lore & 1UL << Stones + piece) != 0;

        public readonly struct Entry
        {
            public readonly ulong Seed, Key;
            public readonly bool Won;
            public readonly byte Cause, Depth, Curse;
            public readonly int Ticks;
            public Entry(ulong seed, ulong key, bool won, byte cause, byte depth, byte curse, int ticks)
            {
                Seed = seed; Key = key; Won = won; Cause = cause; Depth = depth; Curse = curse; Ticks = ticks;
            }
        }

        readonly List<Entry> runs = new List<Entry>();
        public IReadOnlyList<Entry> Runs => runs;
        public int Played { get; private set; }
        public int Won { get; private set; }
        public int Curses { get; private set; } // a bit for each kind brought home
        public ulong Lore { get; private set; }
        public ulong Met { get; private set; }  // the Drowned Warden, then a bit for each other thing that has come for this hunter
        public int Best { get; private set; }   // ticks, or 0
        public bool Dirty { get; private set; }

        public static Journal Load(string root)
        {
            string path = Path.Combine(root, FileName);
            return File.Exists(path) && new FileInfo(path).Length <= Limit ? Parse(File.ReadAllText(path, Encoding.UTF8)) : new Journal();
        }

        // Anything unreadable is an empty journal. No run depends on it.
        public static Journal Parse(string text)
        {
            var journal = new Journal();
            if (text == null || text.Length > Limit) return journal;
            var lines = text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0) return journal;
            var head = lines[0].Split(' ');
            if (head.Length != 7 || head[0] != "v1") return journal;
            ulong Read(string s) => ulong.Parse(s, NumberStyles.None, CultureInfo.InvariantCulture);
            try
            {
                var read = new Journal
                {
                    Played = checked((int)Read(head[1])), Won = checked((int)Read(head[2])), Curses = checked((int)Read(head[3])),
                    Lore = Read(head[4]), Met = Read(head[5]), Best = checked((int)Read(head[6]))
                };
                for (int i = 1; i < lines.Length && i <= Kept; i++)
                {
                    var f = lines[i].Split(' ');
                    if (f.Length != 7) return journal;
                    read.runs.Add(new Entry(Read(f[0]), Read(f[1]), Read(f[2]) != 0, checked((byte)Read(f[3])),
                        checked((byte)Read(f[4])), checked((byte)Read(f[5])), checked((int)Read(f[6]))));
                }
                return read;
            }
            catch (Exception error) when (error is FormatException || error is OverflowException) { return journal; }
        }

        public string Write()
        {
            var text = new StringBuilder(512);
            text.Append(FormattableString.Invariant($"v1 {Played} {Won} {Curses} {Lore} {Met} {Best}\n"));
            foreach (var e in runs)
                text.Append(FormattableString.Invariant($"{e.Seed} {e.Key} {(e.Won ? 1 : 0)} {e.Cause} {e.Depth} {e.Curse} {e.Ticks}\n"));
            Dirty = false;
            return text.ToString();
        }

        public void Save(string root)
        {
            string text = Write();
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, FileName), temp = path + ".new";
            File.WriteAllText(temp, text, new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }

        // Safe to call on every snapshot. A reloaded ending is not counted twice.
        public void Observe(PlaySnapshot view)
        {
            var run = view.Hunt;
            if (run == null) return;
            ulong seen = Lore;
            for (int i = 0; i < lore.Length; i++) if (run.Knows(lore[i])) seen |= 1UL << i;
            seen |= (ulong)run.Lore << Stones;
            ulong met = Met;
            Point here = view.Crew[view.Seat].Position;
            for (int i = 1; i < run.FoeCount; i++)
            {
                ref readonly Foe f = ref run.Foes[i];
                if (f.State is FoeState.Rest or FoeState.Prowl || Friendly(f.Kind) || (f.At - here).Squared > 24 * 24) continue;
                met |= Bit(f.Kind);
            }
            if (seen != Lore || met != Met) { Lore = seen; Met = met; Dirty = true; }
            if (!view.Won && !view.Wipe) return;
            ulong key = Rules.Stream(view.HuntPlan.Seed ^ (ulong)run.Ticks << 20, view.Run);
            foreach (var e in runs) if (e.Key == key) return;
            runs.Insert(0, new Entry(view.Island.Seed, key, view.Won, run.Killer, run.Deepest, (byte)view.HuntPlan.Curse, run.Ticks));
            if (runs.Count > Kept) runs.RemoveAt(Kept);
            Played++;
            if (view.Won)
            {
                Won++;
                Curses |= 1 << (int)view.HuntPlan.Curse;
                Best = Best == 0 ? run.Ticks : Math.Min(Best, run.Ticks);
            }
            Dirty = true;
        }

        public IEnumerable<string> Pages()
        {
            yield return Played == 0 ? "No runs yet." : Played + (Played == 1 ? " run, " : " runs, ") + Won + " won" +
                (Best > 0 ? ". Fastest " + HuntWords.Time(Best) + "." : ".");
            for (int i = 0; i < (int)Curse.Count; i++)
                if ((Curses & 1 << i) != 0) yield return "Brought home: " + RunStory.Curses[i].Name + ".";
            // What each of them does just before it hurts.
            for (var kind = (FoeKind)0; kind < FoeKind.Count; kind++)
                if (Knows(kind) && !Friendly(kind)) yield return "Met: " + Foes.Card(kind).Name + ". " + Foes.Card(kind).Tell;
            for (int i = 0; i < entries.Length; i++) if ((Lore & 1UL << i) != 0) yield return entries[i];
            const int each = Contracts.Lore.Count / Contracts.Lore.Threads;
            for (int thread = 0; thread < Contracts.Lore.Threads; thread++)
            {
                int found = 0;
                for (int i = 0; i < each; i++) if (Read(thread * each + i)) found++;
                if (found == 0) continue;
                yield return Contracts.Lore.Titles[thread] + ", " + found + " of " + each + " stones";
                for (int i = 0; i < each; i++) if (Read(thread * each + i)) yield return Contracts.Lore.Read(thread * each + i);
            }
        }

        public static string Line(in Entry e) => (e.Won ? "Won with " + RunStory.Curses[Math.Min(e.Curse, (byte)(Curse.Count - 1))].Name :
            HuntWords.Cause(e.Cause) + ", in " + HuntWords.Depth(e.Depth)) + "   /   " + HuntWords.Time(e.Ticks) + "   /   island " + e.Seed;
    }
}
