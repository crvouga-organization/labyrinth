using System;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static Labyrinth.Checks.Program;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        // One storm arriving at either side of a full house. Test the
        // fitted secondary frame alone so a wall behind a floating joint
        // cannot satisfy the bearing check.
        static void RoofFittings()
        {
            foreach (Trade trade in new[] { Trade.Inn,Trade.Mill })
            {
                var site = new StreetLot(trade,false,full:true);
                var home = site.Homes[0];
                var art = new Workshop(site);
                Require(Interior.TryGet(site,0,out var room),"missing tall room");
                var shaft = MillShaft.For(site);
                bool guest = trade == Trade.Inn;
                Require(guest ? room.Loft.Built : shaft.Grist.Fitted,"missing upper room or first stones");
                var n = new V(home.Outward.X,0,home.Outward.Z);
                var basePoint = new V(home.Door.X,home.Sill,home.Door.Z);
                float w = room.HalfWidth, d = room.Depth*.5f;
                float height = site.House.Walls.Top-home.Sill;
                Chunk Frame(bool rain)
                {
                    site.PrevailingWind = rain ? -home.Outward : home.Outward;
                    var face = new Workshop.Frontage(site,site.House,guest ? MarketRole.Innkeeper : MarketRole.Miller,
                        false,0xeee0bf,0x372e21,.1f,home);
                    float plate = face.Plate(height,MathF.Min(w,d),guest);
                    if (guest)
                        art.GuestEaves(room,basePoint,n,w,d,0,plate,face);
                    else
                        art.MillEaves(shaft,basePoint,n,w,d,plate,face);
                    var trim = art.Take();
                    CheckMesh(trim);
                    Require(trim.Indices.Length <= (guest ? 690 : 1080)*3,
                            $"overbuilt {trade} wall at {trim.Indices.Length/3}");
                    bool Hit(float side, float width, float back, float front, float foot, float head) =>
                        Obstruction(trim,room.Door+room.Outward.Right*side,room.Outward,width,
                                    back,front,room.Sill+foot,room.Sill+head);
                    Require(!Hit(0,2*Interior.HalfOpening,-.18f,1.4f,0,2.18f),"upper trim in passage");
                    if (guest)
                    {
                        foreach (int s in new[] { -1,1 })
                        {
                            float at = s*(w+Interior.HalfOpening)*.5f;
                            float light = room.UpperLight;
                            Require(!Hit(at,.59f,.089f,.35f,light-.50f,light+.50f) &&
                                    Hit(at+.53f,.04f,.102f,.162f,light-.42f,light+.42f) &&
                                    Hit(at,.70f,.366f,.401f,light+.60f,light+.78f) == rain,
                                    "missing jamb, covered guest pane or hood facing away from the rain");
                        }
                    }
                    else
                    {
                        float radius = MathF.Min(.469f,shaft.Grist.Radius);
                        float middle = (plate+2.78f)*.5f;
                        Require(Hit(0,.05f,.07f,.13f,middle-radius,middle+radius) &&
                                !Hit(0,.75f,.24f,1.26f,2.18f,plate-.21f),
                                "missing millwright's pattern or obstructed sack line");
                    }
                    return trim;
                }
                Chunk first = Frame(true), leeward = Frame(false);
                Require(!Same(first,leeward) && Same(first,Frame(true)),"storm left a wrong or unstable frontage");
                if (!guest) DriveWall(site,art);
            }
        }
    }
}
