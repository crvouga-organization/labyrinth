using System;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    public sealed partial class Village
    {
        // The port flock follows grain handlers. Their seven checkpoint
        // slots predate surveys and stay in their original order. Only
        // birds supported by this occupied district enter the simulation.
        const float WingRadius = .29f;
        int martinCount = Martins;
        Point[] martinHomes;
        TradeStand stand;
        float standTop;

        bool SurveyMartins()
        {
            var atlas = (island as ILayeredIsland)?.Atlas;
            if (atlas == null) return false;
            martinHomes = new Point[Martins];
            martinCount = 0;
            if (Farmer < 0 || island.Port.Abandoned) return true;
            SiteRecord field = default, granary = default, loading = default;
            int stock = 0;
            foreach (var s in atlas.Town.Sites)
            {
                switch (s.Kind)
                {
                    case Feature.Field:
                        if (s.Why == Cause.Soil) field = s;
                        break;
                    case Feature.Workshop:
                        if (s.Why == Cause.Shelter) granary = s;
                        break;
                    case Feature.Mill:
                        if (s.Why == Cause.Power) loading = s;
                        break;
                    case Feature.Stock:
                        if (s.Why == Cause.Trade) stock = s.Subtype;
                        break;
                }
            }
            if (field.Kind != Feature.Field || granary.Kind != Feature.Workshop) return true;
            // One dry foraging patch per cultivated four-metre section of
            // row. A working mill and trader support a second small group
            // where grain changes hands, up to the number of supply sacks.
            float row = field.Radius * 2 * (atlas.Town[field.Cell].Cultivation / 255f);
            int patches = Math.Min(Martins, (int)MathF.Ceiling(row / SurveyGrid.Step));
            if (patches == 0) return true;
            stand = new TradeStand(island.Port);
            standTop = ground.Height(stand.Center) + TradeStand.Ridge;
            var gate = island.Frame.ToWorld(granary.At);
            for (int i = 0; i < patches; ++i) martinHomes[martinCount++] = gate;
            if (loading.Kind != Feature.Mill || stock == 0) return true;
            for (int i = 0; i < people.Length; ++i)
            {
                if (people[i].Occupation != Trade.Mill) continue;
                var loadingDoor = island.Plots[people[i].Home.Plot].Door;
                for (int j = 0; j < Math.Min(2, stock) && martinCount < Martins; ++j)
                    martinHomes[martinCount++] = loadingDoor;
                break;
            }
            return true;
        }

        // Sweep both wing tips past a vertical human capsule. Someone
        // approaching a grounded bird may have entered its buffer in this
        // tick. Always allow a step away from an existing overlap.
        bool MartinBlocked(Point a, Point b, float y, bool air)
        {
            float pad = air ? WingRadius : Feather;
            if (y <= standTop + pad && stand.Crosses(a, b, pad)) return true;
            if (ground.Fold.UnderCover(a, b, y, pad)) return true;
            Point d = b - a;
            float reach = pad + .35f;
            float square = MathF.Max(.000001f, d.Squared);
            for (int i = 0; i < visitors.Length + people.Length; ++i)
            {
                bool sailor = i < visitors.Length;
                if (sailor && !visitors[i].Active) continue;
                int id = i - visitors.Length;
                float low = sailor ? visitors[i].Y : people[id].Y;
                float high = low + (sailor ? 1.98f : people[id].Identity.Height + .17f);
                if (y - pad > high || y + pad < low) continue;
                Point center = sailor ? visitors[i].Position : people[id].Position;
                Point delta = center - a;
                float t = Rules.Clamp(delta.Dot(d) / square, 0, 1);
                if (d.Squared > 0 && t == 0) continue;
                if ((delta - d * t).Squared < reach * reach) return true;
            }
            return false;
        }

        bool MartinPath(Point a, Point b, float y, bool air)
        {
            bool surveyed = martinHomes != null;
            float pad = surveyed && air ? WingRadius : Feather;
            return ground.Blocked(a, b, pad, y) || surveyed && MartinBlocked(a, b, y, air);
        }
    }
}
