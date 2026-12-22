using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // A part of a ring with a rule of its own. The first four belong to the
    // outer ring and the next five to the inner one. A run picks from each.
    public enum AreaKind : byte { None, Hedges, Garden, Ruins, Alleys, Halls, Flood, Library, Crypt, Clock, Heart, Count }

    public readonly struct AreaCard
    {
        public readonly string Name, Rule;
        public readonly Ring Ring;
        public readonly float Lane;     // half the width left free to walk, in metres
        public AreaCard(string name, string rule, Ring ring, float lane) { Name = name; Rule = rule; Ring = ring; Lane = lane; }
    }

    // Adding an area means adding a row here, its filling in RunPlan.MazeFill
    // and its look in HuntMaze.
    public static class MazeAreas
    {
        static readonly AreaCard[] cards =
        {
            new AreaCard("", "", Ring.None, 5.3f),
            new AreaCard("The Hedges", "The roots feel who runs. Walk over them.", Ring.Hedge, 2.35f),
            new AreaCard("The Walled Garden", "The bells breathe out together. Hold back until they close.", Ring.Hedge, 2.3f),
            new AreaCard("The Empty Houses", "The boards are rotten. Keep moving, and do not look down.", Ring.Hedge, 2.4f),
            new AreaCard("The Alleys", "Something still lives upstairs. Mind the windows.", Ring.Hedge, 2.15f),
            new AreaCard("The Long Halls", "The axes never stop. Neither should you.", Ring.Stone, 2.6f),
            new AreaCard("The Undercroft", "When it roars, get up off the floor.", Ring.Stone, 2.1f),
            new AreaCard("The Library", "Quiet, please. If the books rise, stand still.", Ring.Stone, 2.15f),
            new AreaCard("The Crypt", "Do not stop beside the dead. They will think you mean to stay.", Ring.Stone, 2.2f),
            new AreaCard("The Clock", "The hand comes round. Go round with it.", Ring.Stone, 2.5f),
            new AreaCard("The Drowned Court", "He is still holding the gate.", Ring.Heart, 5.3f),
        };

        public static AreaCard Card(AreaKind kind) => cards[(int)kind];

        static MazeAreas()
        {
            if (cards.Length != (int)AreaKind.Count) throw new InvalidOperationException("Missing area card");
        }
    }

    public sealed class Area
    {
        public readonly AreaKind Kind;
        public readonly Ring Ring;
        public readonly IReadOnlyList<int> Bays;
        public readonly int Landmark;   // the bay with the thing to remember it by
        internal Area(AreaKind kind, Ring ring, List<int> bays, int landmark)
        {
            Kind = kind; Ring = ring; Bays = bays.AsReadOnly(); Landmark = landmark;
        }
    }
}
