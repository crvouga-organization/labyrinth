using System;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // How high the water reached on somebody's clothes, and how much of it
    // has dried since.
    public struct Drench
    {
        const float Soaks = 6, Dries = 1f / 75;     // per second
        float height;

        // Height of the tide mark in the world, and how wet it still is.
        public float Line { get; private set; }
        public float Amount { get; private set; }

        public void Observe(IIsland island, Point at, float bottom, float dt, BoatPose launch = default)
        {
            bool dry = ShipLayout.Inside(at - island.Port.Harbor.Ship, bottom) || launch.Dry(at,bottom);
            Observe(dry ? bottom : island.Sample(at).Water, bottom, dt);
        }

        // The level of the water here and of the feet, in the world.
        public void Observe(float water, float bottom, float dt)
        {
            float deep = water - bottom;
            // A boat or a bridge keeps the feet above it.
            if (deep > .02f && deep < 3)
            {
                height = Math.Max(height, deep + .05f);
                Amount = Math.Min(1, Amount + Soaks * dt);
            }
            else if (Amount > 0)
            {
                Amount = Math.Max(0, Amount - Dries * dt);
                if (Amount == 0) height = 0;
            }
            Line = Amount > 0 ? bottom + height : -1000;
        }
    }
}
