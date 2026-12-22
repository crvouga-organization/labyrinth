using System.Text;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // What is cut on the slabs, and what the hand would do. A slab says how a
    // thing works or tells the story that holds the answer. It never says
    // which piece to touch.
    public static class PuzzleWords
    {
        static readonly string[] numbers = { "no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve" };
        static readonly string[] bells = { "twelfth", "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth", "eleventh" };
        static readonly string[] moons = { "a dark moon", "a young moon", "a half moon", "a full moon" };
        static readonly string[] heads = { "the crown", "the beard", "the veil" };
        static readonly string[] measures = { "the largest measure of oil", "a large measure of oil", "a small measure of oil", "the smallest measure of oil" };
        static readonly string[] points = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };

        // How the bars and the coffers name the thing that opens them.
        static readonly string[] names =
        {
            "four bowls of fire", "a pair of scales", "a cistern", "a floor of sixteen stones", "a lamp and its shadow", "four kings",
            "a floor laid out like the maze", "a drum", "a ray of light", "a water channel", "a row of pipes", "nine stars",
            "a clock", "three heads", "a stone ear", "three watchers"
        };
        static readonly string[] titles =
        {
            "The four bowls", "The king's weight", "The cistern", "The dark floor", "The painter's lamp", "The four kings",
            "The small maze", "The dance", "The travelling light", "The dry channel", "The old song", "The fallen stars",
            "The stopped clock", "Three heads", "The stone ear", "The watchers"
        };

        public static string Name(Puzzle p) => names[(int)p.Kind];
        public static string Title(Puzzle p) => titles[(int)p.Kind];
        public static string Number(int n) => n >= 0 && n < numbers.Length ? numbers[n] : n.ToString();

        // Cut on the slab in the court itself.
        public static string Slab(Puzzle p)
        {
            switch (p.Kind)
            {
                case PuzzleKind.Lamps: return "Four bowls, and never the same measure of oil in two of them. The least of them starves first. What is shut here opens when all four burn together.";
                case PuzzleKind.Scales: return $"The king in the far pan weighs {Number(p.Fact(Puzzles.ScaleStones))}{(p.Fact(Puzzles.ScaleStones) > 12 ? "" : " stones")}. Lay his weight against him, no more and no less. Each stone is notched with its own weight. Too many, and he throws them all back.";
                case PuzzleKind.Basin: return "Bring the water to the bronze mark. Each wheel has notches for the hands of water it moves, and an arrow for which way. A cistern that runs over empties itself.";
                case PuzzleKind.Path: return "Pull the lever and watch the light cross the floor. Then walk where it walked, stone by stone, from the near side to the far. The other stones wake things.";
                case PuzzleKind.Shadow: return "The painter drew them as the lamp threw them, on the last night. Move the lamp and turn what stands before it until the shadow lies on the paint.";
                case PuzzleKind.Kings: return "Four kings kept one road. Turn them until every one looks the way you came in. A thread of bronze runs from each king to the one he drags round with him.";
                case PuzzleKind.Model: return "This floor is the maze around you, one stone for each court. You stand in the middle. Go to the red stone the way your feet would have to go. Where a wall is out there, a wall is here.";
                case PuzzleKind.Drum: return $"Strike the drum, and be on the shining stone each time it beats. {Capital(Number(Puzzles.DrumNeed(p)))} beats in a row, and it is satisfied. Three times it forgives.";
                case PuzzleKind.Mirrors: return "Turn the mirrors and carry the light to the golden eye. The black eye sleeps. Do not wake it.";
                case PuzzleKind.Channels: return "The water comes in at the lion and is wanted at the bowl. Turn the slabs until it finds a way across.";
                case PuzzleKind.Organ: return "Strike the fork and it hums the old song, four notes long. Set the pipes to it, from the left, then lean on the bellows.";
                case PuzzleKind.Stars: return "Nine stars fell here. Five of them were a figure once, and only those will burn. The figure is cut on a slab by the way in" + Again(p);
                case PuzzleKind.Clock: return "Set the bell and the moon to the hour the sea came over the wall, then strike. Those who were there wrote the hour down on a slab by the way in" + Again(p);
                case PuzzleKind.Heads: return $"One chain opens the way. The other two only make a noise. Ask the heads which. {(Puzzles.Honest(p) == 1 ? "One of the three tells the truth, and two lie." : "Two of the three tell the truth, and one lies.")}";
                case PuzzleKind.Echo: return "It hears a knock, or a shout. It opens to the right number of them and a silence after. The number is on a gravestone by the way in" + Again(p);
                default: return "They turn, and what they see they shout about. Put your hand on the altar while all three look elsewhere.";
            }
        }

        static string Again(Puzzle p) => p.Told >= 0 ? ", and on another by the harbour road." : ".";

        // Cut somewhere else, for the three that ask to be told.
        public static string Tale(Puzzle p)
        {
            switch (p.Kind)
            {
                case PuzzleKind.Clock: return $"The sea came over the wall at the {bells[p.Answer(0)]} bell, under {moons[p.Answer(1)]}. We stopped the clock, and there it stands.";
                case PuzzleKind.Echo: return $"Here lie {Number(p.Answer(0))} masons, let in by the stone ear on the same night. Each of them knocked once.";
                case PuzzleKind.Stars: return "The figure of the fallen stars, as you see it on coming in, the far side uppermost.\n\n" + Figure(p);
                default: return Slab(p);
            }
        }

        // Rows from the far side, columns from the left of whoever comes in.
        public static string Figure(Puzzle p)
        {
            var text = new StringBuilder(40);
            for (int row = 0; row < 3; row++)
            {
                for (int x = 2; x >= 0; x--) text.Append((Puzzles.Constellation(p) & 1 << row * 3 + x) != 0 ? 'O' : '-').Append(x > 0 ? "   " : "");
                if (row < 2) text.Append('\n');
            }
            return text.ToString();
        }

        public static string TaleTitle(Puzzle p) => p.Kind == PuzzleKind.Echo ? "A gravestone" : p.Kind == PuzzleKind.Stars ? "A figure of stars" : "The last entry";

        public static string Says(Puzzle p, int head)
        {
            var (says, about) = Puzzles.Speech(p, head);
            string who = about == head ? "me" : heads[about];
            return says == 0 ? $"The way lies under {who}." : says == 1 ? $"The way does not lie under {who}." : $"Never listen to {heads[about]}. It lies.";
        }

        public static string Speaker(RunPlan plan, in Spot s) =>
            s.Arg >= 2 ? Capital(heads[s.Arg - 2]) : s.Arg == 1 ? TaleTitle(plan.Puzzles[s.Link]) : Title(plan.Puzzles[s.Link]);
        public static string Speech(RunPlan plan, in Spot s) =>
            s.Arg >= 2 ? Says(plan.Puzzles[s.Link], s.Arg - 2) : s.Arg == 1 ? Tale(plan.Puzzles[s.Link]) : Slab(plan.Puzzles[s.Link]);
        public static string Slab(in Spot s) => s.Arg >= 2 ? "Listen to " + heads[s.Arg - 2] : "Read the slab";

        // What a hand on this piece would do.
        public static string Work(Puzzle p, PuzzleLive live, int part)
        {
            switch (p.Kind)
            {
                case PuzzleKind.Lamps: return (live.Cells[part] > 0 ? "Feed the bowl again" : "Light the bowl") + "   /   It holds " + measures[p.Fact(part)];
                case PuzzleKind.Scales: return ((live.Mask & 1 << part) != 0 ? "Take back the stone" : "Lay down the stone") + "   /   It has " + Number(p.Fact(part)) + (p.Fact(part) == 1 ? " notch" : " notches");
                case PuzzleKind.Basin:
                {
                    int pour = Puzzles.Pour(p, part);
                    return pour > 0 ? $"Turn the wheel   /   {Capital(Number(pour))} hands of water in" : $"Turn the wheel   /   {Capital(Number(-pour))} hands of water out";
                }
                case PuzzleKind.Path: return live.Mood == 0 ? "Pull the lever" : "Pull the lever and watch again";
                case PuzzleKind.Shadow: return part == 0 ? "Slide the lamp along" : "Turn the figure";
                case PuzzleKind.Kings: return "Turn the king";
                case PuzzleKind.Drum: return "Strike the drum";
                case PuzzleKind.Mirrors: return "Turn the mirror";
                case PuzzleKind.Channels: return "Turn the slab";
                case PuzzleKind.Organ: return part == Puzzles.Fork ? "Strike the fork and listen" : part == Puzzles.Bellows ? "Lean on the bellows" : $"Tune the pipe   /   Collar {live.Cells[part] + 1} of {Puzzles.Notes}";
                case PuzzleKind.Stars: return "Touch the star";
                case PuzzleKind.Clock: return part == 0 ? $"Turn the bell wheel   /   The {bells[live.Cells[0]]} bell" : part == 1 ? $"Turn the moon wheel   /   {Capital(moons[live.Cells[1]])}" : "Strike the clock";
                case PuzzleKind.Heads: return "Pull the chain under " + heads[part];
                case PuzzleKind.Echo: return live.Step == 0 ? "Knock on the ear" : "Knock again   /   Or be silent";
                default: return "Put your hand on the altar";
            }
        }

        // Cut into the stone beside the bars, with an arrow, so that nobody
        // has to search the whole ring for what opens them.
        public static string Bars(RunPlan plan, int bar)
        {
            var wall = plan.Bars[bar].Wall;
            var p = plan.Puzzles[plan.Bars[bar].Puzzle];
            int way = (int)System.MathF.Round((p.At - wall.At).Yaw / (System.MathF.PI / 4));
            return $"Barred   /   Beside the bars somebody cut {Name(p)}, and an arrow to the {points[(way + 8) % 8]}";
        }

        public static string Sealed(Puzzle p) => $"Sealed   /   It answers to {Name(p)}";

        // One line for the page of notes, or nothing.
        public static string Note(Puzzle p, PuzzleLive live) => live.Solved || !live.Read ? null : p.Kind switch
        {
            PuzzleKind.Clock => $"The clock: the {bells[p.Answer(0)]} bell, {moons[p.Answer(1)]}.",
            PuzzleKind.Echo => $"The stone ear: {Number(p.Answer(0))} masons, one knock each.",
            PuzzleKind.Stars => "The fallen stars, from the way in:\n" + Figure(p),
            _ => null
        };

        static string Capital(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
