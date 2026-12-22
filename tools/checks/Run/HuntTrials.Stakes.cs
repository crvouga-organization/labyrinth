using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Run
{
    internal sealed partial class HuntBot
    {
        // Somebody lies on the stakes under a loft, off either end of the floor
        // or behind the parapet, and a mate comes on foot and reaches over.
        // Helped up, they stand beside that mate, stay on their feet and are
        // where people can walk.
        internal IEnumerable<(string What, bool Good, string Note)> TryStakes()
        {
            watch = () => game.Calm(); // not the game of this moment, for a reload makes another
            helpers = true;
            foreach (var s in plan.Stakes.ToList())
            {
                int bay = plan.Maze.Find(s.At);
                Point mid = plan.Maze.Bays[bay].At, ahead = (mid - s.At).Unit, side = ahead.Right;
                float deep = MathF.Abs(s.Half.Dot(ahead)), wide = MathF.Abs(s.Half.Dot(side));
                string where = $"stakes at {s.At} in the {plan.AreaAt(s.At)}";
                var open = game.Walk(bay).Select(k => mid + new Point(k.X, k.Z) * .25f).ToList();
                bool Afoot(Point p) => open.Any(o => o.Distance(p) < .3f);
                foreach (var (what, hurt) in new[]
                {
                    ("off one end onto the stakes", s.At - side * (wide - .45f)), ("off the other end onto the stakes", s.At + side * (wide - .45f)),
                    ("behind the parapet", s.At + ahead * (deep - .45f)), ("behind the parapet", s.At + ahead * (deep - .45f) + side * 1.2f)
                })
                {
                    game.Place(1, hurt, site.Sample(hurt).Y);
                    for (int i = 0; i < 3; i++) Tick();
                    bool offered = false;
                    string nearest = "";
                    foreach (Point stand in open.Where(o => o.Distance(hurt) < 2.3f).OrderBy(o => o.Distance(hurt)).Take(120))
                    {
                        if (!game.Stands(0, stand, site.Sample(stand).Y, hurt)) continue;
                        Tick(look: hurt - Here);
                        if (nearest == "") nearest = game.Over(0, 1);
                        if (offered = game[1].Life == Condition.Down && game.Hint(0).Action == UseAction.Rescue) break;
                    }
                    if (!offered)
                    {
                        yield return (what, false, $"{where}: from {hurt} nobody can be helped, {game[1].Life}; nearest {(nearest == "" ? "nobody can come" : nearest)}");
                        continue;
                    }
                    Tick(look: hurt - Here, verb: Verb.Use);
                    bool up = game[1].Life == Condition.Awake;
                    for (int i = 0; i < 90; i++) { if (i == 30) Reload(); Tick(look: hurt - Here); }
                    Point at = game[1].Position;
                    bool stays = game[1].Life == Condition.Awake, near = at.Distance(Here) < 1.5f, afoot = Afoot(at);
                    yield return (what, up && stays && near && afoot,
                        $"{where}: from {hurt}, helped from {Here}: {(up ? "got up" : "lay there")}, then {game[1].Life} at {at} y {game[1].Y:F2} with {Run.Crew[1].Health} health, last hurt by {Cause(Run.Crew[1].Felled)}{(afoot ? "" : ", where nobody can walk")}");
                    if (!stays) { watch = null; helpers = false; yield break; } // nobody left to help up
                }
            }
            watch = null;
            helpers = false;
        }
    }
}

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        // What is between two people, for a trial that finds something there.
        internal string Over(int seat, int other)
        {
            Sailor p = crew[seat], q = crew[other];
            float rail = float.NegativeInfinity;
            foreach (var b in plan.Built.All) if (b.Kind == BuiltKind.Rail && b.Gap(q.Position) < 3) rail = MathF.Max(rail, b.Top);
            return $"at {p.Position}, {p.Position.Distance(q.Position):F2} m off and {q.Y - p.Y:F2} up, the parapet {rail - p.Y:F2} m above their feet, " +
                $"{(contacts.Clear(p.Position, p.Y + 1.35f, q.Position, q.Y + 1.15f) ? "in" : "out of")} sight, arms {(contacts.Clear(p.Position, p.Y + Raised, q.Position, p.Y + Raised) ? "reach over" : "do not reach over")}";
        }
    }
}
