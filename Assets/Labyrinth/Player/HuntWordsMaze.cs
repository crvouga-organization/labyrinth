using System;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // What the maze says about itself. Each part gives its name and its rule
    // once, at the threshold, and after that only warns.
    public static partial class HuntWords
    {
        public static AreaKind Around(PlaySnapshot view, Point at) => view.HuntPlan == null ? AreaKind.None : view.HuntPlan.AreaAt(at);

        // How loud the water under the maze is, from its first roar on.
        public static float Surge(PlaySnapshot view)
        {
            if (view.Hunt == null || view.HuntPlan.Edition < 2) return 0;
            int s = view.Hunt.Surge;
            return s == 0 ? 0 : s < 0 ? .35f * (1 + s / (float)RunRules.SurgeRoar) : .4f + .6f * view.Hunt.Flood / RunRules.SurgeDeep;
        }

        static string MazeUse(PlaySnapshot view, in Spot spot, int i) => view.Hunt.Crew[view.Seat].Hint switch
        {
            RunHint.LetDown => "E   Let the ladder down   /   It stays down",
            RunHint.DrawnUp => "The ladder is drawn up   /   Somebody has to let it down from the other side",
            RunHint.SwingOver => "E   Swing across",
            RunHint.NeedTurn => "A painted door   /   It has been painted standing a little open",
            RunHint.Pry when Array.IndexOf(view.Hunt.Prying, (sbyte)spot.Arg) >= 0 => "E   Lend a hand with the lid",
            RunHint.Pry => "E   Lift the lid   /   " + Lid(view.HuntPlan.Graves[spot.Arg].Sign),
            _ => ""
        };

        // What can be seen of a tomb from outside. What it means is for
        // whoever opens them to find out.
        static string Lid(GraveSign sign) => sign switch
        {
            GraveSign.Sealed => "The wax round it has never been broken", GraveSign.Flowers => "Somebody laid flowers here, and nothing has moved them",
            GraveSign.Name => "A name and two dates, worn almost away", GraveSign.Flies => "Flies go in and out under the edge",
            GraveSign.Draught => "Warm air comes out of the crack", _ => "Scratches along the rim, on the inside"
        };

        static string MazeCause(byte killer) => (Harm)killer switch
        {
            Harm.Fall => "Fell", Harm.Stakes => "Fell among the stakes", Harm.Roots => "Held down by the roots",
            Harm.Flood => "Drowned under the maze", Harm.Blade => "Cut down by a swinging axe", Harm.Crash => "Struck by something from above",
            Harm.Pages => "Cut to ribbons in the library", _ => "Lost on the island"
        };

        static string MazeLesson(byte killer) => (Harm)killer switch
        {
            Harm.Fall => "Three metres is a jolt. More than that costs you.", Harm.Stakes => "There is a rope, and there is a ladder.",
            Harm.Roots => "Roots feel running feet. Walk.", Harm.Flood => "It roars before it comes. Climb onto something.",
            Harm.Blade => "Count the beat, then go.", Harm.Crash => "Watch for a shadow on the stones.",
            Harm.Pages => "The books cannot see you if you stand still.", _ => ""
        };

        // What is about to happen to whoever is reading this.
        static string MazeStatus(PlaySnapshot view)
        {
            var run = view.Hunt;
            var plan = view.HuntPlan;
            if (plan.Edition < 2) return "";
            int seat = view.Seat;
            var p = view.Crew[seat];
            var area = plan.AreaAt(p.Position);
            if (run.Snared(seat)) return "The roots have you";
            if (run.Prying[seat] >= 0) return run.Stirring(run.Prying[seat]) ? "Something moves under the lid   /   Step away and it stays shut" : "The lid gives, a little at a time   /   They can hear this a long way off";
            if (run.Doze[seat] > (run.Awake ? RunRules.DozeAwake : RunRules.Doze) * 2 / 5) return "Dust is falling on you   /   Do not stay here";
            if (area == AreaKind.Flood && run.Surge != 0 && p.Y < plan.Maze.Bays[plan.Maze.Find(p.Position)].Y + .8f)
                return run.Surge < 0 ? "Water is coming   /   Get up off the floor" : "Hold on to something";
            if (area == AreaKind.Library)
            {
                bool flying = run.Flying(out bool warn);
                if (flying) return "Stand still";
                if (warn) return "The shelves are rustling   /   Stand still when they rise";
                if (run.Hush > RunRules.HushMost / 2) return "Quieter   /   The books are listening";
            }
            return run.Mending(seat, p.Position, p.Moving, p.Y) ? "You get your breath back by the fire" : "";
        }
    }

    // Says where somebody has come to, and says the rule of it only once.
    public sealed class MazeSigns
    {
        const int Long = 8 * Rules.Hz, Brief = 3 * Rules.Hz;
        uint run;
        int known;
        AreaKind last;
        int since;
        bool first;

        public string Read(PlaySnapshot view)
        {
            if (view.HuntPlan == null || view.HuntPlan.Edition < 2) return "";
            if (view.Run != run) { run = view.Run; known = 0; last = AreaKind.None; }
            var here = HuntWords.Around(view, view.Crew[view.Seat].Position);
            int now = view.Hunt.Ticks;
            if (here != last)
            {
                last = here; since = now;
                first = (known & 1 << (int)here) == 0;
                known |= 1 << (int)here;
            }
            if (here == AreaKind.None || now < since || now - since > (first ? Long : Brief)) return "";
            var card = MazeAreas.Card(here);
            return first ? card.Name + "   /   " + card.Rule : card.Name;
        }
    }
}
