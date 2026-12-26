using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using static Labyrinth.Checks.Program;
using V = System.Numerics.Vector3;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        // A late address on a fixed bank. Put the bed against the back
        // or the side and let the room choose the working light.
        // Hard rock puts stone in the walls, soft rock leaves them framed.
        sealed class StreetLot : Yard, ISettlement, IRockSurvey
        {
            readonly float rock;
            public Point PrevailingWind { get; set; }
            public Bedrock RockAt(Point p) => new Bedrock(rock,.37f,0);
            public readonly Plot House;
            IReadOnlyList<Plot> IIsland.Plots => new[] { House };
            public IReadOnlyList<Residence> Homes { get; }
            public MillDrive Drive { get; }
            public int Attendant => -1;
            public IReadOnlyList<Point> ToCounter => Array.Empty<Point>();
            public IReadOnlyList<Point> Grazing => Array.Empty<Point>();
            public Point FarmTrailhead => default;

            public StreetLot(Trade use, bool rear, float offset = 0, bool mirror = false, float rock = .5f,
                             bool full = false)
            {
                this.rock = rock;
                bool mill = use == Trade.Mill;
                var half = mill ? new Point(3.3f,3.2f) :
                    use == Trade.Inn ? new Point(3.35f,3.25f) : new Point(2.95f,2.65f);
                if (full) half = mill ? new Point(4.05f,4.60f) : new Point(5.60f,4.65f);
                var door = new Point(offset,-half.Z);
                var n = new Point(0,-1);
                House = new Plot(new Block(default,half,full ? 7.645f : mill ? 6.36f :
                    use == Trade.Inn || use == Trade.Market ? 5.58f : 4.34f),door+n,use);
                Drive = new MillDrive(new Point(6,.43f),1.34f,.82f,.64f,new Point(0,.6f),.3f,.28f,.26f,.25f,16);
                Point bed = rear ? new Point(half.X-.77f,half.Z-1.49f) : new Point(half.X-1.5f,half.Z-.79f);
                if (mirror) bed = new Point(-bed.X,bed.Z);
                Homes = new[] { new Residence(0,door+n,door,n,bed,.065f,.093f,use,door+n*3,1,2,9,2,0,1,5) };
            }
        }

        // A triangle can cross a door with every corner outside. Reject
        // separated projections on box axes, the face normal and all
        // nine edge pairs. Leave 0.4 mm for the joins at the jambs.
        static bool Obstruction(Chunk mesh, Point at, Point n, float width, float back, float front,
                                float foot, float head)
        {
            float depth = front-back;
            at += n*((back+front)*.5f);
            var middle = new V(at.X,(foot+head)*.5f,at.Z);
            var half = new V(MathF.Abs(n.X)*depth+MathF.Abs(n.Z)*width,head-foot,
                             MathF.Abs(n.Z)*depth+MathF.Abs(n.X)*width)*.5f-new V(.0004f);
            V Corner(int k) => At(mesh.Vertices[mesh.Indices[k]])-middle;
            for (int i = 0; i < mesh.Indices.Length; i += 3)
            {
                V a = Corner(i), b = Corner(i+1), c = Corner(i+2);
                V low = V.Min(a,V.Min(b,c)), high = V.Max(a,V.Max(b,c));
                if (low.X >= half.X || high.X <= -half.X || low.Y >= half.Y || high.Y <= -half.Y ||
                    low.Z >= half.Z || high.Z <= -half.Z) continue;
                bool Apart(V axis)
                {
                    float reach = V.Dot(half,V.Abs(axis));
                    float x = V.Dot(a,axis), y = V.Dot(b,axis), z = V.Dot(c,axis);
                    return x > reach && y > reach && z > reach || x < -reach && y < -reach && z < -reach;
                }
                bool Clear(V edge) => Apart(V.Cross(edge,V.UnitX)) || Apart(V.Cross(edge,V.UnitY)) ||
                                      Apart(V.Cross(edge,V.UnitZ));
                if (!Apart(V.Cross(b-a,c-a)) && !Clear(b-a) && !Clear(c-b) && !Clear(a-c)) return true;
            }
            return false;
        }

        // These two lots have a centred door facing -Z. Check the
        // space a person actually passes on the way round a corner.
        static void CarryingLane(StreetLot lot, Chunk mesh)
        {
            bool mill = lot.House.Use == Trade.Mill;
            if (!mill && lot.House.Use != Trade.Garden) return;
            float sill = lot.Homes[0].Sill;
            var half = lot.House.Walls.Half;
            var panes = mesh.Vertices.Where(v => MathF.Abs(v.X) > 1.08f &&
                MathF.Abs(v.X) < half.X-.32f && v.Z < -half.Z && v.Material != 4 &&
                v.Y > sill+.43f && v.Y < sill+1.95f).ToArray();
            if (mill)
            {
                Require(panes.Count(v => v.Material == 0) >= 64 && panes.All(v => -v.Z-half.Z < .08f),
                        "mill casements protrude into the sack run");
                var collars = mesh.Vertices.Where(v => v.Material == 2 && v.Y > sill+.41f && v.Y < sill+1.91f &&
                    MathF.Abs(v.X) > half.X && MathF.Abs(v.Z) > half.Z-.31f).ToArray();
                Require(collars.Length > 0 && collars.All(v => MathF.Abs(v.X)-half.X < .009f),
                        "pipe collar caught a passing shoulder");
                // What fills the wall must end behind what turns its corner.
                bool Corner(Vertex v, float reach) => MathF.Abs(v.X) > half.X-reach &&
                    MathF.Abs(v.Z) > half.Z-reach && v.Y < sill+1.2f;
                if (mesh.Vertices.Any(v => v.Material == Finishes.RubbleClad && Corner(v,.3f)))
                {
                    // Dressed quoins stand proud on both faces and the field
                    // stone stops against them.
                    var quoins = mesh.Vertices.Where(v => v.Material == 0 && Corner(v,0)).ToArray();
                    float proud = quoins.Length == 0 ? 0 :
                        quoins.Min(v => MathF.Min(MathF.Abs(v.X)-half.X,MathF.Abs(v.Z)-half.Z));
                    Require(quoins.Length >= 8 && mesh.Vertices.All(v => v.Material != Finishes.RubbleClad || !Corner(v,.3f) ||
                        MathF.Abs(v.X)-half.X < proud && MathF.Abs(v.Z)-half.Z < proud),
                        "field stone broke through the dressed corner");
                    return;
                }
                // A deeper chase at a mill needs a smaller arris.
                // Both 21 mm lime returns must be behind the bevel.
                var cuts = mesh.Vertices.Where(v => v.Material == 1 && MathF.Abs(v.NX) > .69f &&
                    MathF.Abs(v.NZ) > .69f && Corner(v,.06f)).ToArray();
                Require(cuts.Length >= 8 && cuts.All(v =>
                    half.X-MathF.Abs(v.X)+half.Z-MathF.Abs(v.Z) < .042f),
                    "limewash broke through the corner post");
            }
            else
            {
                // Soil in front of the sloping sill, beneath the
                // shutter tips. The straps stay behind the lip.
                bool Soil(Vertex v) => MathF.Abs(v.Y-sill-.858f) < .0002f && MathF.Abs(v.Z+half.Z+.156f) < .0002f;
                Require(panes.Any(Soil) && panes.All(v => -v.Z-half.Z < (v.Y > sill+.859f ? .083f : .176f)),
                        "case, sill or shutter fouled the roots or street");
                // A hand below the rim can turn past either end.
                // Keep the narrower bottom under both iron straps.
                foreach (int side in new[] { -1,1 })
                {
                    var top = panes.Where(v => Soil(v) && v.X*side > 0).ToArray();
                    if (top.Length == 0) continue;
                    float axis = (top.Min(v => v.X)+top.Max(v => v.X))*.5f;
                    foreach (int end in new[] { -1,1 })
                    {
                        // Sample just outside the strap edge at 421 mm.
                        bool Wood(float x, float height) => Obstruction(mesh,new Point(axis+end*x,-half.Z),
                            new Point(0,-1),.008f,.063f,.202f,sill+.58f,sill+height);
                        Require(Wood(.428f,.609f) && !Wood(.516f,.705f),"unsupported strap or square trough end");
                    }
                }
            }
        }

        // Probe all six lights between the glazing bars. A shallow
        // planter fit reduces a 50 mm rebate to 12 mm. Keep the glass
        // and its dark backing on opposite sides of that clear depth.
        static void Rebate(IngredientModel frame)
        {
            var mesh = frame.Geometry;
            var panes = mesh.Vertices.Where(v => v.Material == 0 && v.B > v.R).ToArray();
            float glass = panes.Min(v => v.Z), edge = panes.Max(v => v.X);
            // At .24 depth the furthest plaster face lies 135.4 mm
            // behind the pivot in case space. At full depth keep even
            // the corbel heels behind the interior lining.
            bool Bedded(float x, float y) =>
                Obstruction(mesh,new Point(x,0),new Point(0,1),.076f,-.153f,-.136f,y-.062f,y+.062f);
            Require(frame.Min.Z > -.155f && Bedded(0,-.57f),"detached or overdeep case");
            foreach (int s in new[] { -1,1 })
                Require(Bedded(s*(edge+.065f),0) && Bedded(s*(edge-.041f),-.816f),
                        "unseated jamb or sill bracket");
            foreach (int side in new[] { -1,1 })
            for (int row = -1; row <= 1; ++row)
            {
                Point at = new Point(side*.15f,glass), n = new Point(0,1);
                float y = row*.334f;
                bool Hit(float back, float front) =>
                    Obstruction(mesh,at,n,.173f,back,front,y-.112f,y+.112f);
                Require(!Hit(-.050f,0) && Hit(-.11f,0) && Hit(-.003f,.003f),
                        "missing pane or timber through the glass");
            }
        }

        static void Frontages(Yard site, IngredientLibrary stock)
        {
            RoofFittings();
            var parts = new DistrictParts(stock);
            Rebate(parts.Casement);
            Rebate(parts.Loft);
            // Both faces carry shallow relief. A floating flat motif
            // disappears into the board at a short distance.
            foreach (var sign in new[] { parts.Fishmonger,parts.Inn })
            foreach (int side in new[] { -1,1 })
            {
                var gold = sign.Geometry.Vertices.Where(v => v.Material == 1 && side*v.X > 0 &&
                    v.R > .7f && v.G > .5f && v.B < .4f).Select(v => side*v.X).ToArray();
                Require(MathF.Abs(gold.Min()-.057f) < .0001f && gold.Max() >= .07f,
                        "gilding missed its seat or failed to stand proud");
            }
            int stone = 0, framed = 0;
            foreach (var lot in new[] { new StreetLot(Trade.Fish,true), new StreetLot(Trade.Fish,false),
                                         new StreetLot(Trade.Fish,true,.51f), new StreetLot(Trade.Mill,true),
                                         new StreetLot(Trade.Mill,true,rock:0), new StreetLot(Trade.Inn,false,rock:0),
                                         new StreetLot(Trade.Garden,true,rock:1),
                                         new StreetLot(Trade.Garden,true), new StreetLot(Trade.Inn,false),
                                         new StreetLot(Trade.Grain,true), new StreetLot(Trade.Market,false),
                                         new StreetLot(Trade.Market,false,.43f), new StreetLot(Trade.Market,false,-.43f) })
            {
                Require(Interior.TryGet(lot,0,out var room),"missing working light");
                foreach (var shop in new[] { new Workshop(lot,parts), new Workshop(lot) })
                {
                    if (lot.House.Use == Trade.Mill)
                    {
                        Require(MillShaft.For(lot).Bearing,"missing through shaft");
                        DriveWall(lot,shop);
                    }
                    shop.House(lot.House,0);
                    var mesh = shop.Take();
                    CheckMesh(mesh);
                    CarryingLane(lot,mesh);
                    if (lot.House.Use == Trade.Mill)
                        if (mesh.Vertices.Any(v => v.Material == Finishes.RubbleClad)) stone++; else framed++;
                    var lamp = Lamps(new[] { mesh }).Single(v => v.Z < room.Door.Z);
                    Require(MathF.Abs(lamp.W-.22553f) < .0005f &&
                            lamp.Y-room.Sill >= 2.04f && (MathF.Abs(lamp.X-room.Door.X) > .79f ||
                            lamp.Y-room.Sill > 2.37f),"low or resized street lantern");
                    bool Door(float extra) => Obstruction(mesh,room.Door,room.Outward,2*Interior.HalfOpening+extra,
                                                         -.1745f,1.45f,room.Floor,room.Lintel);
                    bool Light(float extra) => Obstruction(mesh,room.Window,-room.Bench.Face,Interior.WindowWidth+extra,
                                                           -Interior.WallThickness,.61f,room.WindowFoot,room.WindowHead);
                    Require(!Door(0) && Door(.012f),"door, jamb or approach clearance");
                    Require(!Light(0) && Light(.012f),"blocked working light or missing reveal");
                    // Look into both exposed ends of the inn ledge
                    // between the drip, the face and the last joist.
                    if (lot.House.Use == Trade.Inn)
                        foreach (int side in new[] { -1,1 })
                        {
                            var end = new Point(side*(lot.House.Walls.Half.X-.305f),room.Door.Z);
                            Require(Obstruction(mesh,end,room.Outward,.016f,.138f,.181f,
                                                room.Sill+2.31f,room.Sill+2.38f),"open ledge end");
                        }
                    if (lot.House.Use == Trade.Market)
                    {
                        var panels = DistrictPanels.Fit(mesh);
                        int high = 0;
                        for (int i = 0; i < panels.Length; i++)
                            if (mesh.Vertices[i].Y > 3.2f && (panels[i]&60) == DistrictPanels.Pane) high++;
                        Require(high >= 12,"glass over the shade lost its finish");
                    }
                }
            }

            Require(stone > 0 && framed > 0,"the rock under the town left every mill with the same corner");

            // Move the mat across the room. The screen moves with it
            // and the working opening stays on the back.
            foreach (bool mirror in new[] { false,true })
            {
                var lot = new StreetLot(Trade.Fish,true,mirror:mirror);
                var shop = new Workshop(lot,parts);
                shop.House(lot.House,0);
                var house = shop.Take();
                bool Screen(int side) => house.Vertices.Any(v => v.Material == 3 && v.Z > .81f && v.Z < 1.85f &&
                    v.X*side > lot.House.Walls.Half.X+.022f && v.X*side < lot.House.Walls.Half.X+.036f);
                Require(Screen(1) != mirror && Screen(-1) == mirror,"linen stayed opposite the bed");
            }

            // The plot and finish stay fixed. A change of worker should
            // replace the gear under the very same eave.
            var fish = site.Plots.Single(p => p.Use == Trade.Fish);
            var n = new Point(0,1);
            var door = new Point(10,6);
            Workshop.Frontage Owner(MarketRole job, bool vacant = false, float landingSide = 3, ushort stores = 1)
            {
                var owner = new Residence(0,door+n,door,n,door-n,.065f,.093f,Trade.Fish,
                                          door+n*3+n.Right*landingSide,1,2,9,2,0,stores,5);
                return new Workshop.Frontage(site,fish,job,vacant,0xdfcc9b,0x456465,.3f,owner);
            }
            Chunk Fit(MarketRole job, bool vacant = false, float landingSide = 3)
            {
                var shop = new Workshop(site,parts);
                var face = Owner(job,vacant,landingSide);
                float plate = face.Plate(4.53f,2.5f,false);
                var front = new V(door.X,.065f,door.Z);
                shop.StreetWork(front,V.UnitX,V.UnitZ,3,0,face.WorkingSide(V.UnitX,0),plate,face,0xa85d3b);
                var work = shop.Take();
                CheckMesh(work);
                Require(!Obstruction(work,door,n,2*Interior.HalfOpening,
                                     0,1.45f,front.Y,front.Y+2.18f),"gear crossed the entrance");
                return work;
            }
            Chunk landing = Fit(MarketRole.Fisher), berth = Fit(MarketRole.Sailor), empty = Fit(MarketRole.Fisher,true);
            bool Board(Chunk c) => c.Vertices.Any(v => v.Y < 1 && v.Z > 6.18f && v.Material == 1);
            bool Catch(Chunk c) => c.Vertices.Any(v => v.Y < 1.1f && v.Material == 4);
            Require(Same(landing,Fit(MarketRole.Fisher)) && Board(landing) && Board(empty) && !Board(berth) &&
                    Catch(landing) && !Catch(empty) && !Catch(berth) &&
                    landing.Vertices.All(v => v.Y > 1.1f || v.Z < 6.24f) &&
                    Find(landing,parts.Awning,out _,out _) && !Find(berth,parts.Awning,out _,out _) &&
                    !Find(berth,parts.Fishmonger,out _,out _) &&
                    !Find(empty,parts.Fishmonger,out _,out _) && empty.Indices.Length < landing.Indices.Length,
                    "a sailor or a vacant shop sold the catch");

            // With the same shell and job, move only the nets' landing.
            // Keep the hanging board on the same side as the draining board.
            Chunk opposite = Fit(MarketRole.Fisher,landingSide:-3);
            bool OnSide(Chunk c, int side) =>
                Find(c,parts.Fishmonger,out var pin,out _) && (pin.Translation.X-10)*side > 2 &&
                c.Vertices.Where(v => v.Y < 1 && v.Z > 6.18f).All(v => (v.X-10)*side > 1);
            Require(Board(opposite) && OnSide(landing,1) && OnSide(opposite,-1),
                    "moving the workplace left the draining board across the doorway");

            // Fit every tool at the narrowest allowed rail. Leave the
            // casement head, pipe straps and existing sill envelope clear.
            var rig = new Workshop(site,parts);
            foreach (var worker in new[] { Owner(MarketRole.Sailor), Owner(MarketRole.Fisher),
                                            Owner(MarketRole.Hunter), Owner(MarketRole.Forester),
                                            Owner(MarketRole.Merchant), Owner(MarketRole.Farmer),
                                            Owner(MarketRole.Farmer,stores:0) })
            {
                foreach (int side in new[] { -1,1 })
                foreach (float width in new[] { Workshop.RailWidth,2.37f,2.76f })
                {
                    float inset = Workshop.Inset(width);
                    rig.PegRail(default,V.UnitZ,width,side,worker);
                    var rack = rig.Take();
                    CheckMesh(rack);
                    Require(rack.Vertices.All(v => v.X*side+inset > .406f && v.X*side < width*.5f-.30f &&
                            v.Z < .238f && v.Y > .4f && v.Y < 2.20f),$"rail fouled the bay for {worker.Job}");
                }
                rig.EndBays(default,V.UnitZ,2.33f,2.64f,worker,0);
                var back = rig.Take();
                CheckMesh(back);
                Require(!Obstruction(back,default,n,Interior.WindowWidth,0,.61f,.953f,1.955f),
                        $"curing rack fouled the light for {worker.Job}");
            }
        }
    }
}
