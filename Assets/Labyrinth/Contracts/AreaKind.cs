namespace Labyrinth.Contracts
{
    // A part of a ring with a rule of its own. The first four belong to the
    // outer ring and the next five to the inner one. A run picks from each.
    // The offline art baker compiles the sounds, so this stands apart from the run.
    public enum AreaKind : byte { None, Hedges, Garden, Ruins, Alleys, Halls, Flood, Library, Crypt, Clock, Heart, Count }
}
