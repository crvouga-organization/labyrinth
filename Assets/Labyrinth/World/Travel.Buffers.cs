using System;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    internal sealed partial class TownSurvey
    {
        Travel.Workspace routes;
        internal Travel.Workspace Routes
        {
            get => routes ??= new Travel.Workspace();
            set => routes = value;
        }
    }

    internal static partial class Travel
    {
        // One survey tries its banks in order. Only storage is shared
        // between attempts. A bank and the market must each remain
        // readable during shorter trips, and bench fitting needs both
        // directions of the same failed country road.
        internal sealed class Workspace
        {
            internal readonly Buffers Bank = new Buffers(), Market = new Buffers(), Walk = new Buffers();
            internal readonly Buffers Country = new Buffers(), Reverse = new Buffers();
            Frontier frontier;

            internal Frontier Open(int length)
            {
                if (frontier == null || length > frontier.Capacity) frontier = new Frontier(length);
                else frontier.Clear();
                return frontier;
            }
        }

        internal sealed class Buffers
        {
            internal byte[] State;
            internal float[] Height, Effort;
            internal int[] Previous, Cost;
            Point[] grades;

            // Only country freight needs both components of the slope.
            // Every admitted node writes its own value before it is read.
            internal Point[] Grades()
            {
                if (grades == null || grades.Length < State.Length) grades = new Point[State.Length];
                return grades;
            }

            // New wear or grading may have changed even the same node.
            // Never carry a measurement or route from the previous field.
            internal void Prepare(int length)
            {
                if (State == null || length > State.Length)
                {
                    int size = State == null ? length : Math.Max(length, 2 * State.Length);
                    State = new byte[size];
                    Height = new float[size];
                    Effort = new float[size];
                    Previous = new int[size];
                    Cost = new int[size];
                    return;
                }
                Array.Clear(State, 0, length);
                Array.Clear(Height, 0, length);
                Array.Clear(Effort, 0, length);
                Array.Clear(Previous, 0, length);
                Array.Clear(Cost, 0, length);
            }
        }
    }
}
