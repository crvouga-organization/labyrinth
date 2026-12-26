using System;
using System.Linq;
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
            LoadingFaces();
            WorkingFaces();
            CookerFlues();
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

        // Move the bed and its working light across the same gable.
        // The stove has to follow the dresser. Give the room over to
        // grain storage to remove the stove but keep the same door.
        static void CookerFlues()
        {
            foreach (bool mirror in new[] { false,true })
            {
                var family = new StreetLot(Trade.Fish,false,mirror:mirror,full:true);
                var cold = new StreetLot(Trade.Grain,false,mirror:mirror,full:true);
                var room = new Interior(family.Homes[0],family.House.Walls);
                var store = new Interior(cold.Homes[0],cold.House.Walls);
                Require(room.RangeSide != 0 && store.RangeSide == 0 && room.Threshold.Equals(store.Threshold) &&
                        room.Cupboard.Equals(store.Cupboard) && room.Window.Equals(store.Window) &&
                        (room.Flue.X > 0) == mirror,"range disregarded the work or storage wall");
                Chunk House(StreetLot site)
                {
                    var art = new Workshop(site);
                    art.House(site.House,0);
                    var house = art.Take();
                    CheckMesh(house);
                    return house;
                }
                var warm = House(family);
                bool Hit(Chunk house, Point axis, float y) =>
                    Obstruction(house,axis,room.Outward,.156f,-.078f,.078f,y,y+.098f);
                float top = family.House.Walls.Top;
                float eye = room.Floor+1.55f;
                Point other = new Point(-room.Flue.X,room.Flue.Z);
                Require(Hit(warm,room.Flue,eye) && !Hit(warm,other,eye) &&
                        Hit(warm,room.Flue,top+.16f) && !Hit(warm,other,top+.16f) &&
                        !Hit(House(cold),room.Flue,top+.16f),
                        "cooking flue disconnected from the room or in the grain store");
            }
        }

        // Check the work high on the wall alone, clear of other joinery.
        static void WorkingFaces()
        {
            var site = new StreetLot(Trade.Garden,false,full:true);
            var h = site.Homes[0];
            var art = new Workshop(site);
            V door = new V(0,h.Sill,h.Door.Z), n = -V.UnitZ;
            Workshop.Frontage Job(MarketRole role, bool exposed, ushort stores = 1)
            {
                site.PrevailingWind = exposed ? -h.Outward : h.Outward;
                var owner = new Residence(0,h.Approach,h.Door,h.Outward,h.Bed,h.Sill,h.Floor,h.Work,
                    h.Workplace,1,2,9,2,0,stores,5);
                return new Workshop.Frontage(site,site.House,role,false,0xeee0bf,0x356956,.1f,owner);
            }
            Chunk Herbs(ushort stores)
            {
                art.PhysicGarden(door,n,3.95f,0,1,3.67f,Job(MarketRole.Gardener,false,stores));
                var mesh = art.Take();
                CheckMesh(mesh);
                Require(mesh.Indices.Length <= 1350*3 &&
                        !Obstruction(mesh,h.Door,h.Outward,1.24f,-.1f,.4f,h.Sill,h.Sill+2.38f) &&
                        mesh.Vertices.Where(v => v.Material == 1 && v.Y > h.Sill+.44f)
                           .All(v => MathF.Abs(v.X) < 1.2f && h.Door.Z-v.Z < .083f),
                        "garden support fouled passage or shutters");
                return mesh;
            }
            var full = Herbs(1);
            var poor = Herbs(0);
            Require(full.Vertices.Where(v => v.Material == 4).Max(v => v.Y) >
                    poor.Vertices.Where(v => v.Material == 4).Max(v => v.Y)+.045f &&
                    full.Vertices.Where(v => v.Material != 4).SequenceEqual(poor.Vertices.Where(v => v.Material != 4)),
                    "changes in stores moved a planted frame or left the shoot unchanged");

            Chunk Cord(int hand, bool exposed)
            {
                art.MendingRack(door,n,3.15f,hand,3.49f,Job(MarketRole.Fisher,exposed));
                var mesh = art.Take();
                CheckMesh(mesh);
                Require(mesh.Indices.Length <= 650*3 &&
                        mesh.Vertices.All(v => v.Y > h.Sill+2.21f && hand*v.X > .67f),
                        "a mending net caught a carrier or covered the sale board");
                return mesh;
            }
            var outwards = Cord(1,false);
            var windward = Cord(1,true);
            var opposite = Cord(-1,false);
            Require(outwards.Vertices.Min(v => v.Z)+.13f < windward.Vertices.Min(v => v.Z) &&
                    outwards.Vertices.Length == opposite.Vertices.Length &&
                    outwards.Vertices.Min(v => v.Y) == opposite.Vertices.Min(v => v.Y),
                    "mending net ignored the wind or fell on a reversed frontage");

            float Yard(float eave)
            {
                art.StreetWork(door,-V.UnitX,n,4.4f,0,1,eave,Job(MarketRole.Sailor,false),0x885131);
                var mesh = art.Take();
                CheckMesh(mesh);
                Require(!Obstruction(mesh,h.Door,h.Outward,2.6f,0,1.04f,h.Sill,h.Sill+2.20f),
                        "sailmaker blocked the way in");
                return mesh.Vertices.Where(v => v.Material == 3).Max(v => v.X);
            }
            Require(Yard(3.52f) > 2.55f && Yard(3.17f) < 1.1f,
                    "sailmaker lost the full yard or put it across the lamp");
        }

        // Move the wind across the loading face. The amount of wood in
        // the lee bay follows actual stores, independently of shade reach.
        static void LoadingFaces()
        {
            var site = new StreetLot(Trade.Market,false,full:true);
            var art = new Workshop(site);
            var home = site.Homes[0];
            V foot = new V(0,home.Sill,home.Door.Z);
            Workshop.Frontage Shop(bool wet, ushort stores)
            {
                site.PrevailingWind = wet ? -home.Outward : home.Outward;
                var owner = new Residence(0,home.Door+home.Outward,home.Door,home.Outward,home.Bed,
                    home.Sill,home.Floor,Trade.Market,home.Door+home.Outward*3,1,2,9,2,0,stores,5);
                return new Workshop.Frontage(site,site.House,MarketRole.Merchant,false,
                    0xeee0bf,0x372e21,.1f,owner,true);
            }
            Chunk Shade(Workshop.Frontage face)
            {
                Require(art.OutfittersShade(foot,-V.UnitZ,5.05f,0,4.49f,face),"lost hardware loading face");
                Chunk mesh = art.Take();
                CheckMesh(mesh);
                Require(mesh.Vertices.Min(v => v.Y) > home.Sill+2.2f && mesh.Indices.Length <= 820*3 &&
                        !Obstruction(mesh,home.Door,home.Outward,9,-.08f,1.46f,home.Sill+3.61f,home.Sill+4.21f),
                        "canvas blocked the passage or high lights");
                return mesh;
            }
            Chunk Stock(Workshop.Frontage face)
            {
                art.TimberStock(foot,-V.UnitZ,3.38f,2.21f,face);
                var mesh = art.Take();
                CheckMesh(mesh);
                Require(mesh.Vertices.All(v => home.Door.Z-v.Z < .244f && v.Y > home.Sill+.47f) &&
                        mesh.Indices.Length <= 298*3,$"timber crossed the carrying lane or budget ({mesh.Indices.Length/3})");
                return mesh;
            }
            var exposed = Shop(true,1);
            var dry = Shop(false,1);
            var bare = Shop(false,0);
            Chunk longShade = Shade(dry), shortShade = Shade(exposed);
            Require(shortShade.Vertices.Min(v => v.Z) > longShade.Vertices.Min(v => v.Z)+.28f &&
                    Same(Shade(bare),longShade) && Same(Stock(exposed),Stock(dry)) &&
                    Stock(bare).Indices.Length < Stock(dry).Indices.Length &&
                    !art.OutfittersShade(foot,-V.UnitZ,5.05f,0,2.61f,dry) &&
                    !art.OutfittersShade(foot,-V.UnitZ,2.90f,0,4.49f,dry),
                    "wrong wind, stock, or narrow shop fallback");

            var field = new StreetLot(Trade.Grain,false);
            Chunk Crop(ushort stores)
            {
                var h = field.Homes[0];
                var farmer = new Residence(0,h.Door+h.Outward,h.Door,h.Outward,h.Bed,
                    h.Sill,h.Floor,Trade.Grain,h.Door+h.Outward*3,1,2,9,2,0,stores,5);
                var face = new Workshop.Frontage(field,field.House,MarketRole.Farmer,false,
                    0xd9c691,0x995331,.1f,farmer);
                art.GrainVent(new V(0,6,-2),new V(0,6,2),V.UnitX,.55f,face,0x675336);
                var mesh = art.Take();
                CheckMesh(mesh);
                Require(mesh.Indices.Length <= 282*3,"grain ventilator budget");
                return mesh;
            }
            var one = Crop(0);
            var two = Crop(1);
            Require(two.Vertices.Max(v => v.Z) > one.Vertices.Max(v => v.Z)+.34f &&
                    two.Vertices.Max(v => v.Y) == one.Vertices.Max(v => v.Y) &&
                    two.Vertices.Min(v => v.Y) == one.Vertices.Min(v => v.Y),
                    "crop changed the pitch instead of the drying area");
        }
    }
}
