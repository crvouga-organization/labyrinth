namespace Labyrinth.Contracts
{
    public static partial class RunStory
    {
        // Stones found inside the maze follow the ones of the island. Any
        // number from here up is read from this list.
        public const int MazeStones = 200;

        static readonly (string Title, string Text, Mark Set)[] mazeStones =
        {
            ("A stone by the great pillar", "Go round me as the shadow never goes, against the sun, and go round twice. I painted a door for you.", Mark.None),
            ("A stone by the great pillar", "Go round me as the shadow never goes, against the sun, and go round three times. I painted a door for you.", Mark.None),
            ("A stone by the great pillar", "Go round me with the sun, the way a clock was taught to go, and go round twice. I painted a door for you.", Mark.None),
            ("A stone by the great pillar", "Go round me with the sun, the way a clock was taught to go, and go round three times. I painted a door for you.", Mark.None),
        };

        public static (string Title, string Text, Mark Set) Stone(int arg) => arg >= MazeStones ? mazeStones[arg - MazeStones] : Stones[arg];
    }
}
