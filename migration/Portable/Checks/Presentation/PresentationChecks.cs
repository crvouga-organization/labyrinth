using System;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void PresentationChecks(string[] args)
        {
            CheckBodyMotion();
            CheckHands();
            CheckFittings();
            CheckAudio(args);
            Console.WriteLine("Presentation checks passed (portable observations only)");
        }
    }
}
