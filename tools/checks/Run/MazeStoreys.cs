using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Labyrinth.Contracts;

namespace Labyrinth.Checks.Run
{
    // The floors of the Empty Houses: what they bear, what they do not, and
    // where whoever goes through them comes out.
    internal sealed partial class HuntBot
    {
        internal IEnumerable<(string What, bool Good, string Note)> TryFloors(bool two)
        {
            watch = () => game.Calm(); // not the game of this moment, for a reload makes another
            foreach (var b in plan.Built.All.Where(b => b.Kind == BuiltKind.Trap).ToList())
            {
                string where = $"{(b.Firm ? "firm" : "rotten")} boards at {b.At} in the {b.Area}, {b.Top - site.Sample(b.At).Y:F2} m up";
                void On(int seat, float off)
                {
                    Point side = b.Half.X > b.Half.Z ? new Point(off, 0) : new Point(0, off);
                    game.Place(seat, b.At + side, b.Top);
                }
                void Mend() { Run.Boards[b.Key] = 0; Run.BoardRest[b.Key] = 0; Me.Health = Me.Most; }
                // Through the floor, on your feet, hurt a little at most, and out by the door.
                (bool, string) Fallen(int ticks)
                {
                    int left = Me.Health;
                    bool fell = Self.Y < b.Top - 1.2f, well = Self.Life == Condition.Awake && left >= Me.Most - 2;
                    string note = $"{where}: after {ticks} ticks at {Here} y {Self.Y:F2}, {left} of {Me.Most} left";
                    if (!fell || !well) return (false, note);
                    try { Go(plan.Maze.Bays[b.Bay].At, .8f); return (Here.Distance(plan.Maze.Bays[b.Bay].At) < 1.2f, note + $", came to {Here}"); }
                    catch (Exception e) when (e is InvalidDataException or Blocked or RunOver) { return (false, note + $", {e.Message} at {Here}"); }
                }
                int n = 0;
                Mend();
                if (two)
                {
                    On(0, -.35f); On(1, .35f);
                    helpers = true;
                    while (n < 60 && Self.Y > b.Top - 1.2f) { Tick(); n++; }
                    for (int i = 0; i < 20; i++) Tick();
                    helpers = false;
                    var (good, note) = Fallen(n);
                    yield return ("floor under two", good && n >= RunState.BoardGives, note);
                    Mend();
                    continue;
                }
                On(0, 0);
                if (b.Firm)
                {
                    int most = 0;
                    for (; n < 90; n++) { Tick(); most = Math.Max(most, Run.Boards[b.Key]); if (n == 40) Reload(); }
                    bool held = Self.Y > b.Top - .1f && most == 1;
                    game.Place(0, plan.Maze.Bays[b.Bay].At, site.Sample(plan.Maze.Bays[b.Bay].At).Y);
                    for (int i = 0; i < 4; i++) Tick();
                    yield return ("floor bears one", held && Run.Boards[b.Key] == 0, $"{where}: at {Self.Y:F2}, sank to {most}, then {Run.Boards[b.Key]}, wearing {Me.Armour}");
                    Mend();
                    On(0, 0);
                    Me.Armour = Ware.Mail;
                    for (n = 0; n < 60 && Self.Y > b.Top - 1.2f; n++) Tick();
                    Me.Armour = Ware.None;
                    yield return ("floor under mail", n < 60 && n >= RunState.BoardGives, $"{where}: at {Self.Y:F2} after {n} ticks");
                    for (int i = 0; i < 20; i++) Tick();
                    Mend();
                    On(0, 0);
                    n = 0;
                    game.Give(0);
                }
                while (n < 60 && Self.Y > b.Top - 1.2f) { Tick(); if (++n == 9 && !b.Firm) Reload(); }
                for (int i = 0; i < 20; i++) Tick();
                game.Give(-1);
                var (fine, how) = Fallen(n);
                yield return (b.Firm ? "floor under the treasure" : "rotten floor", fine && n >= RunState.BoardGives, how);
                Mend();
            }
            watch = null;
        }
    }
}
