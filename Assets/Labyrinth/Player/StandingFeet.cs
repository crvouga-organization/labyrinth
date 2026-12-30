using System;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Player
{
    // The launch moves under a stationary sailor. All other supports in
    // this view come from the mounted island. Remember the two tangents
    // per person while their exact position, bearing and level hold.
    internal struct StandingFeet
    {
        IIsland chart;
        Point place;
        float floor, heading;
        FootSupport first, second;

        public void Resolve(IIsland island, in BoatPose boat, in Ride ride, Point at, float bottom, float yaw,
                            out FootSupport left, out FootSupport right)
        {
            if (boat.Contains(at))
            {
                var craft = FootSupport.Boat(boat, ride, at);
                if (MathF.Abs(bottom - craft.Y) < .32f)
                {
                    left = right = craft;
                    return;
                }
            }
            if (chart != island || place.X != at.X || place.Z != at.Z || bottom != floor || yaw != heading)
            {
                Fixed(island, at, bottom, yaw, out first, out second);
                chart = island;
                place = at;
                floor = bottom;
                heading = yaw;
            }
            left = first;
            right = second;
        }

        static void Fixed(IIsland island, Point at, float bottom, float yaw, out FootSupport left, out FootSupport right)
        {
            var harbor = island.Port.Harbor;
            if (harbor.OnShip(at))
            {
                var aboard = FootSupport.Ship(harbor, at, bottom);
                if (MathF.Abs(bottom - aboard.Y) < .32f)
                {
                    left = right = aboard;
                    return;
                }
            }
            if (harbor.OnPier(at) && MathF.Abs(bottom - Harbor.Deck) < .32f)
            {
                left = right = FootSupport.Deck(harbor.Ship, 2);
                return;
            }
            var logs = IslandRelief.For(island).Timber;
            for (int i = 0; i < logs.Count; i++)
            {
                var log = logs[i];
                if (!log.Supports(at, out float y) || y <= island.Sample(at).Y || MathF.Abs(y - bottom) > .08f)
                    continue;
                float x = (at - log.Center).Dot(log.Along);
                float slope = (log.Top(x + .05f) - log.Top(x - .05f)) * 10;
                left = right = new FootSupport(at, y, log.Along * slope);
                return;
            }
            // Other raised supports take precedence over the bank below.
            if (island.Port.Bridge.Contains(at) || MathF.Abs(island.Sample(at).Y - bottom) > 0.18f)
            {
                left = right = new FootSupport(at, bottom);
                return;
            }
            Point across = Point.Forward(yaw).Right * 0.105f;
            left = FootSupport.Ground(island, at - across);
            right = FootSupport.Ground(island, at + across);
        }
    }
}
