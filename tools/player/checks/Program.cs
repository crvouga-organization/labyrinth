using System;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Player.Review;

static class Program
{
    static void Check(bool ok)
    {
        if (!ok) throw new InvalidDataException("Review input check failed.");
    }

    static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidDataException("Unexpectedly accepted malformed input.");
    }

    static void Main(string[] args)
    {
        var live = new Command(91, new Point(1, 0), 0.5f, 0.1f, Verb.Use);
        var crew = new Sailor { Yaw = 1.2f, Pitch = -0.2f, Selected = 1 };
        Check(new ReviewInput(null, "", "0", 4, 0).Next(crew, live).Equals(live));
        var neutral = new ReviewInput(null, "", "0", 4, 1).Next(crew, live);
        Check(neutral.Sequence == live.Sequence && neutral.Action == Verb.None && neutral.Walk.Squared == 0 &&
              neutral.Slot == crew.Selected && neutral.Yaw == crew.Yaw);
        string path = Path.GetTempFileName();
        try
        {
            const string Header = "Labyrinth,1,0,2\ntick,seat,x,z,yaw,pitch,verb,slot,loud\n";
            const string Row = "0,1,0.6,-0.8,1,-0.5,Call,2,20\n";
            string Write(string body)
            {
                File.WriteAllText(path, Header + body);
                return ReviewInput.Digest(File.ReadAllBytes(path));
            }
            string hash = Write(Row);
            var input = new ReviewInput(path, hash, "0", 2, 1);
            var first = input.Next(crew, live);
            Check(first.Valid && first.Sequence == live.Sequence && first.Action == Verb.Call &&
                  first.Slot == 2 && first.Loud == 20 && first.Walk.Equals(new Point(0.6f, -0.8f)));
            var gap = input.Next(crew, live);
            Check(gap.Walk.Squared == 0 && gap.Action == Verb.None && gap.Slot == first.Slot &&
                  gap.Yaw == first.Yaw && gap.Pitch == first.Pitch && gap.Loud == 0);
            Reject(() => new ReviewInput(path, hash, "1", 2, 1));
            Reject(() => new ReviewInput(path, hash, "0", 4, 1));
            Reject(() => new ReviewInput(path, "", "0", 2, 2));
            foreach (string bad in new[] { "", Row + Row, Row.Replace("0.6", "NaN"),
                                           Row.Replace("0.6", "0.9"), Row.Replace("Call", "9"),
                                           Row.Replace("0,1,", "108000,1,") })
                Reject(() => new ReviewInput(path, Write(bad), "0", 2, 0));
            Reject(() => new ReviewInput(path, hash, "0", 2, 1));
        }
        finally { File.Delete(path); }
        Console.WriteLine("Legal command, neutral gap, seat order, bounds and digest checks passed.");

        if (args.Length == 0) return;
        if (args.Length != 3) throw new ArgumentException("Expected optional FILE SEED CREW.");
        string digest = ReviewInput.Digest(File.ReadAllBytes(args[0]));
        int size = int.Parse(args[2]);
        Check(size >= 1 && size <= Rules.Crew);
        for (int seat = 0; seat < size; ++seat)
        {
            var source = new ReviewInput(args[0], digest, args[1], size, seat);
            for (int tick = 0; tick <= source.LastTick; ++tick)
            {
                ulong sequence = (ulong)tick + 1;
                var command = source.Next(crew, new Command(sequence, default, 0));
                Check(command.Valid && command.Sequence == sequence);
            }
            Console.WriteLine($"Seat {seat} read {source.Count} input opportunities including gaps.");
        }
    }
}
