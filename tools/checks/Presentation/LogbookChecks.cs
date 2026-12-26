using System;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckLogbook(Action<Fittings> mesh)
        {
            var desk = new PilotSheet(new Harbor(new Point(2, 73), davits: true));
            var book = Fittings.Logbook();
            mesh(book);
            float low = 9, high = -9;
            foreach (var v in book.Vertices)
            {
                var p = v.Position;
                var at = desk.Journal - desk.At + new Point(p.X, p.Z);
                // Independently measured from the shipwright's roll,
                // outer brass lamp rim and front lip of the desk.
                Require(at.X < -.545f && at.X > -.904f + .18f * .77f && MathF.Abs(at.Z) < .36f,
                    "log over the chart, lamp or edge of the desk");
                low = MathF.Min(low,p.Y);
                high = MathF.Max(high,p.Y);
            }
            Require(MathF.Abs(low) < .00001f && high < .04f, "unsupported ledger");
            mesh(Fittings.Socket());
            int impressions = 0;
            for (int mark = 0; mark < Fittings.Marks; ++mark)
            foreach (bool chalk in new[] { false, true })
            {
                var stamp = Fittings.Impression(mark, chalk);
                mesh(stamp);
                impressions += stamp.Indices.Count / 3;
                int points = 0;
                foreach (var v in stamp.Vertices)
                {
                    var p = v.Position;
                    Require(MathF.Abs(p.X) < .077f && MathF.Abs(p.Z) < .023f &&
                        p.Y > 0 && p.Y < .002f && v.Normal.Y > .999f, "mark outside its row or facing into the leaf");
                    if (p.X > .022f && new Point(p.X-.044f,p.Z).Length > .018f) points++;
                }
                Require(points == 3 + mark, "written seal lost its maker's rays");
            }
            // Same instant on a full checkpoint and a guest projection.
            // In particular, zero and two identical consecutive voyages
            // are all real entries. Only a change of page moves the mark.
            ulong[] kept = { 0, ulong.MaxValue, 7, 8, 8 };
            for (int n = 0; n <= kept.Length; n++)
            {
                var ordered = kept[..n];
                var old = new Fittings.LogPage(ordered, false);
                if (n == 0) Require(!old.Mounted(0).HasValue && !old.Line(0).HasValue, "mark before the first sail");
                else
                {
                    var won = new Fittings.LogPage(ordered,true);
                    var guest = new Fittings.LogPage(kept[..(n-1)],false);
                    for (int i = 0; i < 5; i++)
                    {
                        ulong? prior = i+1 < n ? kept[i] : (ulong?)null;
                        ulong? after = i < n ? kept[i] : (ulong?)null;
                        Require(won.Line(i) == prior && guest.Line(i) == prior && old.Line(i) == after,
                            "a stow was lost, repeated or settled early");
                        if (i >= 4) continue;
                        Require(won.Mounted(i) == prior && guest.Mounted(i) == prior &&
                            old.Mounted(i) == (n == 5 ? kept[i+1] : after), "receipt and shelf disagree");
                    }
                }
            }
            Console.WriteLine($"Ship's book {book.Indices.Count/3} triangles plus {impressions} across all ink and chalk impressions");
        }
    }
}
