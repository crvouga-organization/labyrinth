using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        // Release can reach the next tread. Settling can only descend.
        // A pile carries its own altitude, so neither case needs a floor
        // identifier in the chart, run state or checkpoint. Release
        // toward the middle of a tread, never straddling its riser.
        internal static float GearSupport(IIsland island, RunPlan plan, int phase,
                                          Point at, float feet, out Point rest, bool setting = false)
        {
            rest = at;
            const float none = float.NegativeInfinity;
            float limit = feet + (setting ? .22f : .001f);
            var harbor = island.Port.Harbor;
            if (harbor.OnShip(at))
            {
                Point q = at - harbor.Ship;
                float level = ShipLayout.Bearing(q, feet);
                // Feet follow the pitch. A loose object sits on a plank.
                // The ship is framed from the head down, the inn from the toe up.
                if (ShipLayout.InHatch(q) && q.Z < ShipLayout.Head && q.Z > ShipLayout.Toe)
                {
                    int tread = (int)((ShipLayout.Head - q.Z) / ShipLayout.Tread);
                    level = Harbor.Deck - (tread + 1) * ShipLayout.Rise;
                    if (setting) rest = harbor.Ship + new Point(q.X, ShipLayout.Head - (tread + .5f) * ShipLayout.Tread);
                }
                return level <= limit ? level : none;
            }
            if (harbor.OnPier(at) && Harbor.Deck <= limit) return Harbor.Deck;
            var boat = harbor.Passage(phase);
            if (boat.Contains(at))
            {
                float deck = boat.Floor(at);
                if (deck <= limit && (setting || feet - deck < .002f)) return deck;
            }
            if (plan.Hut is WoodlandHut hut)
            {
                float board = hut.Under(at);
                if (board <= limit && board > none) return board;
            }
            if (plan.Lookout is TimberLookout watch && watch.Deck <= limit && watch.Over(at)) return watch.Deck;
            if ((island.Port.Beacon - at).Squared <= LightStation.Rim * LightStation.Rim)
            {
                var light = QuayFitting.Light(island);
                if (light.Winding)
                {
                    float h = LightStation.Bearing(at - light.Center, feet - light.Datum);
                    if (h > LightStation.Floor && h < LightStation.Watch)
                    {
                        int step = (int)((h - LightStation.Floor) / LightStation.Rise);
                        h = LightStation.Nosing(step);
                        if (setting && light.Datum + h <= limit)
                            rest = light.Center + LightStation.Radial(step + .5f) * at.Distance(light.Center);
                    }
                    if (light.Datum + h <= limit) return light.Datum + h;
                    float store = light.Datum + LightStation.Floor;
                    return store <= limit ? store : none;
                }
            }
            Block bridge = island.Port.Bridge;
            if (bridge.Top <= limit && bridge.Contains(at)) return bridge.Top;
            if (!(island is ISettlement town)) return none;
            for (int i = 0; i < town.Plots.Count; i++)
            {
                var plot = town.Plots[i];
                if (!plot.Walls.Contains(at, .3f) || !Interior.Shell(island, plot, out var room)) continue;
                float y = HouseSupport(room, at, limit, setting, out rest);
                if (y > none) return y;
            }
            return none;
        }

        static float HouseSupport(in Interior room, Point at, float limit, bool setting, out Point rest)
        {
            rest = at;
            const float margin = Interior.SupportTolerance;
            float y = float.NegativeInfinity;
            if (room.Threshold.Contains(at, margin) && room.Sill <= limit) y = room.Sill;
            if (!room.Boards.Contains(at, margin)) return y;
            if (room.Floor <= limit) y = Max(room.Floor, y);
            if (room.Furnished && room.MatY <= limit && room.Bedding.Contains(at, margin)) y = Max(room.MatY, y);
            var loft = room.Loft;
            if (!loft.Built) return y;
            if (loft.OnStair(at))
            {
                float z = (at - loft.Foot).Dot(loft.Inward);
                int i = (int)Rules.Clamp(z / InnLoft.Tread, 0, InnLoft.Steps - 1);
                float step = loft.Step(i).Top;
                if (step <= limit)
                {
                    y = Max(y, step);
                    if (setting) rest += loft.Inward * ((i + .5f) * InnLoft.Tread - z);
                }
            }
            if (loft.Level <= limit && loft.OnDeck(at))
            {
                float level = loft.Bearing(at, loft.Level);
                y = Max(y, level <= limit ? level : loft.Level);
            }
            return y;
        }

        float GroundBeneath(Point at, float y) =>
            Max(IslandRelief.For(Island).Bed(at, y, Island.Sample(at).Y), Ice(at));

        // Approach the top of the bundle. At the middle of a tread
        // the hull's smooth walking contact is half a riser higher.
        bool GearReach(in Sailor p, Point at, float y) =>
            contacts.Clear(p.Position, p.Y + .9f, at, y + .16f, .06f);

        // If a bench, wall, steep step or open edge cuts off the reach,
        // set the bundle nearer to the boots on this same landing.
        void SetDown(in Sailor p, out Point at, out float y)
        {
            Point facing = Point.Forward(p.Yaw);
            y = GearSupport(Island, plan, Phase, p.Position, p.Y, out at, setting: true);
            bool built = y > float.NegativeInfinity;
            if (!built) y = GroundBeneath(at, p.Y);
            for (int i = 2; i > 0; i--)
            {
                Point q = p.Position + facing * (.4f * i);
                float level = GearSupport(Island, plan, Phase, q, p.Y, out var target, setting: true);
                if (level == float.NegativeInfinity)
                {
                    if (built) continue;
                    level = GroundBeneath(q, p.Y);
                }
                if (Abs(level - p.Y) > .64f || !GearReach(p, target, level)) continue;
                at = target;
                y = level;
                return;
            }
        }

        // The launch can turn, lower and fold its brow during one crossing.
        // Only things already resting on its boards ride with it.
        void CarryPiles(int from)
        {
            var previous = Harbor.Passage(from);
            var next = Harbor.Passage(Phase);
            for (int i = 0; i < run.Piles.Count; ++i)
            {
                Pile pile = run.Piles[i];
                if (!pile.OnLaunch(Harbor, previous)) continue;
                pile.At = next.World(previous.Local(pile.At));
                pile.Y = next.Floor(pile.At);
                run.Piles[i] = pile;
            }
        }
    }
}
