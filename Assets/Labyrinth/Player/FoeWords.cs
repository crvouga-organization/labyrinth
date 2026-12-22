using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // How a death by each of the newer foes is told, and what it teaches.
    // The words for the older ones are with the rest of the run's.
    public static class FoeWords
    {
        public static string Cause(FoeKind kind) => kind switch
        {
            FoeKind.Pilferer => "Bled dry by a pilferer", FoeKind.Tethered => "Dragged down between the tethered",
            FoeKind.Listener => "Heard by a listener", FoeKind.Lurker => "Pulled under by a sump eel",
            FoeKind.Crawler => "Dropped on by a wall crawler", FoeKind.Crier => "Found by what a crier called",
            FoeKind.Doorward => "Cut down at a doorward's door", FoeKind.FeverSac => "Caught in a burst of fever",
            FoeKind.FalseCoffer => "Eaten by a coffer", _ => "Killed in the maze"
        };

        public static string Lesson(FoeKind kind) => Foes.Card(kind).Tell;
    }
}
