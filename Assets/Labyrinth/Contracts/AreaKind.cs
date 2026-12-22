namespace Labyrinth.Contracts
{
    // A part of a ring with a rule of its own. The first four belong to the
    // outer ring and the next five to the inner one. A run picks from each.
    // It stands alone because the workshop compiles the voices that listen to it.
    public enum AreaKind : byte { None, Hedges, Garden, Ruins, Alleys, Halls, Flood, Library, Crypt, Clock, Heart, Count }
}
