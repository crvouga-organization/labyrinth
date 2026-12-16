using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // The jittered lattice can put two neighbouring roots on top of one
        // another. Keep their cores apart while allowing blade tips to meet.
        // Core radii stay below half a metre, so only adjacent bins can touch.
        readonly Dictionary<(int,int),int> occupied = new Dictionary<(int,int),int>();
        readonly List<(Point At,float Radius,int Previous)> patches = new List<(Point,float,int)>();

        bool Claim(Point at, float radius)
        {
            int x = (int)Floor(at.X), z = (int)Floor(at.Z);
            for (int j = z-1; j <= z+1; j++)
            for (int i = x-1; i <= x+1; i++)
            {
                occupied.TryGetValue((i,j),out int link);
                while (link != 0)
                {
                    var other = patches[link-1];
                    float limit = other.Radius+radius;
                    if ((other.At-at).Squared < limit*limit) return false;
                    link = other.Previous;
                }
            }
            occupied.TryGetValue((x,z),out int previous);
            patches.Add((at,radius,previous));
            occupied[(x,z)] = patches.Count;
            return true;
        }

        bool AtDoor(Point at, float reach)
        {
            for (int i = 0; i < island.Plots.Count; i++)
            {
                var plot = island.Plots[i];
                if (plot.Walls.Contains(at,reach) || plot.Door.Distance(at) < .92f+reach) return true;
            }
            return false;
        }

        // Include the entire footprint and wind travel. Transport, doors
        // and the working beds come from the mounted chart.
        bool ClearVerge(Point at, float reach)
        {
            if (WallDistance(at) < reach || WorkDistance(at) < reach+.5f || OnTimber(at,reach)) return false;
            var port = island.Port;
            if (port.Bridge.Contains(at,reach+.25f) || at.Distance(port.Wheel) < 2.26f+reach ||
                at.Distance(port.Well) < 1+reach || at.Distance(port.Market) < 1.58f+reach ||
                at.Distance(port.Beacon) < 2.2f+reach) return false;
            if (Abs(at.X-harbor.Landing.X) <= Harbor.BoatHalfWidth+reach &&
                at.Z <= harbor.Berth.Z+Harbor.BoatHalfLength+reach &&
                at.Z >= harbor.Boat(0).Z-Harbor.BoatHalfLength-reach) return false;
            Point ship = at-harbor.Ship;
            if (Abs(ship.Z) <= Harbor.ShipHalfLength+reach && Abs(ship.X) <= Harbor.Beam(0)+reach) return false;
            return !AtDoor(at,reach);
        }

        void Frond(V foot, V up, V forward, ulong key, Surface soil)
        {
            var at = new Point(foot.X,foot.Z);
            var choices = parts.Fronds;
            var part = choices[(int)Rules.Clamp(soil.Moisture*choices.Length,0,choices.Length-1)];
            float scale = (.72f+.46f*soil.Fertility)*(.83f+.28f*Rules.Unit(key,72))*(1-.5f*soil.Wear);
            float lift = .19f+.28f*Rules.Unit(key,73);
            V reach = (forward + up*lift)*scale;
            float radius = (Max(-part.Min.X,part.Max.X) + part.Max.Y)*scale +
                           reach.Length()*part.Max.Z + .05f;
            if (!ClearVerge(at,radius) || !Claim(at,Max(-part.Min.X,part.Max.X)*scale)) return;
            int first = vertices.Count;
            int leaf = Mix(0x97a444,0x326553,.67f*soil.Moisture+.33f*soil.Cover);
            Place(part,foot,V.Cross(up,forward)*scale,up*scale,reach,leaf,.18f);
            // The basal ring has a four-millimetre radius. Project along the
            // tangent so its entire cross section stays fixed on this face.
            Bend(first,foot+forward*(.005f*scale),forward,part.Max.Z*scale,.34f*scale);
        }

        void Skerry(V foot, V up, ulong key, float size, Surface site)
        {
            float radius = size*1.15f;
            var at = new Point(foot.X,foot.Z);
            if (!ClearVerge(at,radius) || !Claim(at,radius)) return;
            var part = parts.Outcrops[Rules.Stream(key,91) % (ulong)parts.Outcrops.Length];
            // Follow the local contour. A level shoal inherits the current's
            // bearing. The long axis runs across the fall of the bank.
            var fall = new Point(up.X,up.Z);
            if (fall.Squared < .001f) fall = site.Flow;
            float angle = fall.Squared > .001f ? fall.Yaw+.51f*(Rules.Unit(key,92)-.5f) : Tau*Rules.Unit(key,92);
            V forward = Rad(angle);
            float x = Max(-part.Min.X,part.Max.X), z = Max(-part.Min.Z,part.Max.Z);
            float scale = radius/Sqrt(x*x+z*z);
            // The pivot is the undercut at water level. Keep the buried
            // foot in the bank and the crest within the surveyed relief.
            float crest = .69f*size-.047f, water = Max(Harbor.Sea,site.Water)-foot.Y;
            float ratio = -part.Min.Y/(part.Max.Y-part.Min.Y);
            float stage = Rules.Clamp(water,-.047f,crest*ratio-.012f);
            int stone = Mix(0xad9274,0x436263,Rules.Clamp(.4f*site.Flood+.7f*(water+.3f),0,1));
            Place(part,foot+Y*stage,V.Cross(Y,forward)*scale,Y*((crest-stage)/part.Max.Y),
                  forward*scale,stone,.26f);
        }
    }
}
