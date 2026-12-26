using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // The old refuge fires in the flood chambers need a dry iron pan.
    // Allow for the fall across the stone foot. The highest wet bank
    // under the installation, in world metres, sets the top course.
    public readonly struct FireSupport
    {
        public readonly float Bottom, Lift;
        public FireSupport(IIsland island, in Spot spot)
        {
            float low = 0, high = 0;
            for (int j = 0; j < 16; ++j)
            {
                float y = island.Sample(spot.At + Point.Forward(j * MathF.PI / 8) * spot.Solid).Y - spot.Y;
                low = MathF.Min(low, y);
                high = MathF.Max(high, y);
            }
            Bottom = low - .12f;
            Lift = high + RunRules.SurgeDeep + .13f;
        }
    }

    public sealed partial class RunPlan
    {
        readonly Dictionary<Point, FireSupport> fireStands = new Dictionary<Point, FireSupport>();

        void SetHearths()
        {
            foreach (int index in Fires)
            {
                var fire = spots[index];
                if (fire.Kind != SpotKind.Hearth || fire.Ring == Ring.None || AreaAt(fire.At) != AreaKind.Flood) continue;
                fireStands.Add(fire.At, new FireSupport(island, fire));
            }
        }

        public FireSupport SupportAt(in Spot fire) => fireStands.TryGetValue(fire.At, out var stand) ? stand : default;
        public float EmberY(in Spot fire) => fire.Y + SupportAt(fire).Lift;
    }
}
