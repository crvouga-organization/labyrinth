using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Run
{
    internal sealed partial class HuntBot
    {
        // Somebody lies on the stakes under a loft and a mate reaches over the
        // edge. Helped up, they stand beside that mate, stay on their feet and
        // can walk out of the court.
        internal IEnumerable<(string What, bool Good, string Note)> TryStakes()
        {
            watch = () => game.Calm(); // not the game of this moment, for a reload makes another
            helpers = true;
            foreach (var s in plan.Stakes.ToList())
            {
                Point mid = plan.Maze.Bays[plan.Maze.Find(s.At)].At, ahead = (mid - s.At).Unit, side = ahead.Right;
                string where = $"stakes at {s.At} in the {plan.AreaAt(s.At)}";
                bool tried = false;
                foreach (var (way, off) in new[] { (ahead, 0f), (ahead, 1.2f), (ahead, -1.2f), (side, 0f), (-side, 0f) })
                {
                    Point edge = s.At + way * MathF.Abs(s.Half.Dot(way)) + side * off, hurt = edge - way * .45f, stand = edge + way * .62f;
                    if (!game.Stands(0, stand, site.Sample(stand).Y, hurt)) continue;
                    game.Place(1, hurt, site.Sample(hurt).Y);
                    for (int i = 0; i < 12; i++) Tick(look: hurt - Here);
                    if (game[1].Life != Condition.Down || game.Hint(0).Action != UseAction.Rescue) continue;
                    tried = true;
                    Tick(look: hurt - Here, verb: Verb.Use);
                    bool up = game[1].Life == Condition.Awake;
                    for (int i = 0; i < 90; i++) { if (i == 30) Reload(); Tick(look: hurt - Here); }
                    Point at = game[1].Position;
                    bool stays = game[1].Life == Condition.Awake, near = at.Distance(Here) < 1.5f;
                    string lost = "";
                    if (stays)
                        try { Map(.42f).Route(game, mid, 1, Open, null); }
                        catch (InvalidDataException e) { lost = ", " + e.Message; }
                    yield return ("up from the stakes", up && stays && near && lost == "",
                        $"{where}: from {hurt}, helped from {Here}: {(up ? "got up" : "lay there")}, then {game[1].Life} at {at} y {game[1].Y:F2} with {Run.Crew[1].Health} health, last hurt by {Cause(Run.Crew[1].Felled)}{lost}");
                    if (!stays) { watch = null; helpers = false; yield break; } // nobody left to help up
                }
                if (!tried) yield return ("up from the stakes", false, $"{where}: nobody can reach whoever lies there, {game[1].Life} at {game[1].Position}, offered {game.Hint(0).Action} at {Here}");
            }
            watch = null;
            helpers = false;
        }
    }
}
