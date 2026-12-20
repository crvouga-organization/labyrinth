using System;

namespace Labyrinth.World
{
    internal sealed partial class TownSurvey
    {
        internal readonly Travel.Workspace Routes = new Travel.Workspace();
    }

    internal static partial class Travel
    {
        // Fields may still be read after another search, but only one
        // frontier is active at a time within this landing attempt.
        internal sealed class Workspace
        {
            Frontier frontier;
            Buffers walk;

            internal Frontier Open(int length)
            {
                if (frontier == null || length > frontier.Capacity) frontier = new Frontier(length);
                else frontier.Clear();
                return frontier;
            }

            // Founding walks, station trips and the cart lane are consumed
            // before the next one begins. New wear or grading can change
            // even the same node, so retain only the storage between walks.
            internal Buffers Walk(int length)
            {
                if (walk == null) walk = new Buffers(length);
                else if (walk.State.Length < length)
                    walk = new Buffers(Math.Max(length, 2 * walk.State.Length));
                else walk.Clear(length);
                return walk;
            }
        }

        internal sealed class Buffers
        {
            internal readonly byte[] State;
            internal readonly float[] Height, Effort;
            internal readonly int[] Previous, Cost;

            internal Buffers(int length)
            {
                State = new byte[length];
                Height = new float[length];
                Effort = new float[length];
                Previous = new int[length];
                Cost = new int[length];
            }

            internal void Clear(int length)
            {
                Array.Clear(State, 0, length);
                Array.Clear(Height, 0, length);
                Array.Clear(Effort, 0, length);
                Array.Clear(Previous, 0, length);
                Array.Clear(Cost, 0, length);
            }
        }
    }
}
