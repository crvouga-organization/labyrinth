using static System.MathF;

namespace Labyrinth.Contracts
{
    // Clearance in world metres for the full sweep of a plant. The
    // contact used by wildlife and the visible stem both need a free
    // working bed. Callers also test the road and fitted wall footprints
    // via their own indexes.
    public static partial class PlantSupport
    {
        public const float ApronDepth = .38f;

        // Include the fitted end boards and each object's full footprint when
        // scattering loose stones and growth near the landing.
        public static bool OnTimber(in Harbor harbor, Point at, float margin)
        {
            Point local = at-harbor.Landing;
            return harbor.OnPier(at, margin) || Abs(local.X) <= Harbor.PierHalfWidth + margin &&
                   local.Z >= 0 && local.Z <= ApronDepth + margin;
        }

        // Include the outside of the launch's turn, the schooner's
        // widest station and the short gangway between the two hulls.
        public static bool BlocksBerth(in Harbor harbor, Point at, float margin)
        {
            Point ship = at - harbor.Ship;
            if (Abs(ship.Z) <= Harbor.ShipHalfLength + margin && Abs(ship.X) <= Harbor.Beam(0) + margin)
                return true;
            if (harbor.Davits && ship.X <= margin && ship.X >= Tender.Offset + Tender.HalfBeam - margin &&
                Abs(ship.Z - Tender.Station) <= Tender.Gap + margin) return true;
            return Fairway.Swept(harbor, at, margin);
        }

        // Clear the .8 metre leaf and .35 metres for the shoes and their bed.
        public const float ShutterBed = GateSize.OuterDepth + .35f;

        public static float GateDistance(IIsland island, Point p)
        {
            static float Threshold(Point at, Portal gate)
            {
                if (gate.HalfWidth <= 0) return 10;
                Point q = at-gate.Center;
                return Max(Abs(q.Dot(gate.Outward))-ShutterBed, Abs(q.Dot(gate.Outward.Right))-gate.HalfWidth);
            }
            var w = island.Works;
            return Min(Min(Threshold(p,w.Entrance),Threshold(p,w.Shortcut)),
                       Min(Threshold(p,w.Lock),Threshold(p,w.Sluice)));
        }

        public static float WorkDistance(IIsland island, Point p)
        {
            var w = island.Works;
            float swept = GateDistance(island,p);
            if (w.Lock.HalfWidth > 0)
            {
                Point rail = w.Pan-w.Ballast, offset = p-w.Ballast;
                float along = Rules.Clamp(offset.Dot(rail)/Max(rail.Squared,.001f),0,1);
                swept = Min(swept,Min(p.Distance(w.Pan)-Foundations.PanHalf-.21f,
                                      (offset-rail*along).Length-Foundations.RunnerHalf-.38f));
            }
            if (w.Sluice.HalfWidth > 0)
            {
                swept = Min(swept,Min(p.Distance(w.Plate)-Foundations.PlateHalf-.35f,p.Distance(w.Barrel)-.96f));
                swept = Min(swept,p.Distance(w.Chest)-Chest.Half.Length);
            }
            return swept;
        }

        // Include the entire footprint and wind travel. Transport, doors
        // and the working beds come from the mounted chart.
        public static bool Open(IIsland island, in Harbor harbor, Point at, float reach, float wear)
        {
            if (WorkDistance(island,at) < reach+.5f || OnTimber(harbor,at,reach)) return false;
            // A fallen stem takes the space where a new shoot would open.
            var timber = IslandRelief.For(island).Timber;
            for (int i = 0; i < timber.Count; i++)
                if (timber[i].Covers(at, reach)) return false;
            // On the edge of a worn patch, test where the live tips can
            // reach. The stem alone can be clear while its leaves cross a lane.
            var port = island.Port;
            if (wear > 0 || reach > .4f && at.Distance(port.Center) < 96)
            {
                if (wear > .32f) return false;
                float diagonal = reach*.707107f;
                for (int side = -1; side <= 1; side += 2)
                    if (island.Sample(new Point(at.X+reach*side,at.Z)).Wear > .32f ||
                        island.Sample(new Point(at.X,at.Z+reach*side)).Wear > .32f ||
                        island.Sample(new Point(at.X+diagonal*side,at.Z+diagonal)).Wear > .32f ||
                        island.Sample(new Point(at.X+diagonal*side,at.Z-diagonal)).Wear > .32f) return false;
            }
            var works = island.Works;
            if (works.Sluice.HalfWidth > 0 &&
                (at.Distance(works.Latch) < reach+.7f || at.Distance(works.Fruit) < reach+.7f)) return false;
            var farm = island.Farm;
            if (farm.Outward.Squared > 0)
            {
                if (Farmstead.Cultivated(island,at,reach)) return false;
                var row = farm.Far-farm.Gate;
                var d = at-farm.Gate;
                float along = Rules.Clamp(d.Dot(row)/Max(.001f,row.Squared),0,1);
                if ((d-row*along).Length < 1.25f+reach || at.Distance(farm.Drink) < .7f+reach)
                    return false;
            }
            if (island is ISettlement town)
            {
                var wheel = town.Drive;
                float cross = Abs(at.Z-wheel.Center.Z)-reach;
                if (wheel.Radius > 0 && cross < wheel.Radius &&
                    (MillShaft.Wheel(wheel).Box.Contains(at,reach) ||
                     cross < MillShaft.SleeveRadius && MillShaft.Find(wheel,town.Plots).Obstructs(at,at,reach)))
                    return false;
            }
            if (port.Bridge.Contains(at,reach+.25f) || at.Distance(port.Wheel) < 2.26f+reach ||
                at.Distance(port.Well) < Wellhead.Apron+reach || at.Distance(port.Market) < 1.58f+reach ||
                at.Distance(port.Counter) < .65f+reach || at.Distance(port.Seller) < .65f+reach ||
                at.Distance(port.Beacon) < 2.2f+reach) return false;
            if (BlocksBerth(harbor, at, reach)) return false;
            return !AtDoor(island,at,reach);
        }
    }
}
