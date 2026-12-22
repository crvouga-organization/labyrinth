using System;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void PresentationChecks(string[] args)
        {
            if (GuardianStudy(args)) return;
            // The growth on the walls alone takes a second.
            if (Array.IndexOf(args, "--growth") >= 0) { CheckMantle(); return; }
            CheckBodyMotion();
            CheckHandWork();
            CheckSleep();
            CheckHands();
            CheckFittings();
            CheckLevels();
            CheckApple();
            CheckAudio(args);
            GuardianChecks();
            CheckGuardianSound();
            Console.WriteLine("Presentation checks passed (portable observations only)");
        }

        static void CheckApple()
        {
            var apple = Fittings.Apple();
            float low = float.MaxValue, high = 0, radius = 0;
            int resting = 0;
            bool stem = false, leaf = false;
            foreach (var v in apple.Vertices)
            {
                var p = v.Position;
                Require(p.Y <= Mechanics.FruitHeight && new Point(p.X, p.Z).Length <= Mechanics.FruitRadius,
                    "apple extends outside drop clearance");
                low = MathF.Min(low, p.Y);
                high = MathF.Max(high, p.Y);
                if (p.Y == 0 && new Point(p.X, p.Z).Length > 0.015f) resting++;
                if (p.Y < 0.145f) radius = MathF.Max(radius, new Point(p.X, p.Z).Length);
                else if (v.Material == 1) stem = true;
                else if (v.Normal.Y > 0 && p.X > 0.05f) leaf = true;
            }
            Require(low == 0 && resting >= 12 && radius > 0.07f && radius < 0.08f &&
                    high < 0.19f && stem && leaf && apple.Indices.Count <= 3 * 256, "apple fit or budget");
            Console.WriteLine($"Apple {apple.Indices.Count / 3} triangles, r={radius:F3} m, base {low:F3} m, tip {high:F3} m");
        }
    }
}
