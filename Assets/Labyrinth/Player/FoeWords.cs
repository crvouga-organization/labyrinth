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
            FoeKind.FalseCoffer => "Eaten by a coffer", FoeKind.Rootmother => "Taken into the Rootmother's garden",
            FoeKind.Weaver => "Wrapped up by the Weaver", FoeKind.PaleMother => "Dissolved by the Pale Mother",
            FoeKind.Carillon => "Tolled for by the Carillon", FoeKind.BlindKing => "Heard by the Blind King", _ => "Killed in the maze"
        };

        public static string Lesson(FoeKind kind) => Foes.Card(kind).Tell;

        // The keeper of a court that somebody is fighting in, or -1. The one
        // at the heart comes first.
        public static int Keeper(RunState run, Point at)
        {
            for (int i = 1; i < run.FoeCount; i++)
            {
                ref Foe f = ref run.Foes[i];
                if (Foes.Boss(f.Kind) && f.Alive && f.State != FoeState.Rest && f.State != FoeState.Prowl &&
                    (f.At - at).Squared < (i == 1 ? 34 * 34 : 16 * 16)) return i;
            }
            return -1;
        }
    }
}
