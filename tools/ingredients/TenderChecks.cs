using System;
using System.IO;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;

namespace Labyrinth.Baking
{
    // Inspect the decoded, mounted pieces, including both directions of
    // the passage. A complete outboard stroke is wider than the hull.
    internal static class TenderChecks
    {
        static void Require(bool ok, string what, float tick = -1)
        {
            if (!ok) throw new InvalidDataException($"Ship's boat {what}, at tick {tick:F1}");
        }

        static V At(Point p, float y) => new V(p.X,y,p.Z);

        internal static void Verify(IngredientFamily family)
        {
            var port = new Harbor(new Point(3.5f,43),Harbor.WorkingBays,davits:true);
            var hull = family.Model(TenderRig.Name(TenderPart.Cutter)).Geometry;
            Require(hull.Group == 1 && hull.Vertices.Length < 65536,"hull budget");
            float fore = hull.Vertices.Max(v => v.Z), aft = hull.Vertices.Min(v => v.Z);
            Require(MathF.Abs(fore-Tender.HalfLength) < .044f && MathF.Abs(aft+Tender.HalfLength) < .044f,"overall length");
            float keel = hull.Vertices.Min(v => v.Y);
            Require(MathF.Abs(keel+Tender.Depth) < .012f,"keel depth");

            // Read the endpoints of the actual plank and the oak leaves.
            var brow = family.Model(TenderRig.Name(TenderPart.Brow));
            Require(MathF.Abs(brow.Min.Z+Tender.BrowLength) < .003f && MathF.Abs(brow.Max.Z) < .003f &&
                MathF.Abs(brow.Min.Y+Tender.Stringer) < .020f,"brow extent");
            foreach (var part in new[] {TenderPart.Shutter,TenderPart.Upper})
            {
                var leaf = family.Model(TenderRig.Name(part));
                Require(leaf.Min.X <= -.5f*Tender.Gate+.01f && leaf.Min.X >= -.5f*Tender.Gate-.02f &&
                    MathF.Abs(leaf.Max.Z-Tender.Gap) < .012f,"washboard size");
            }

            for (int side = -1; side <= 1; side += 2)
            {
                var sweep = family.Model(TenderRig.Name(side < 0 ? TenderPart.PortOar : TenderPart.StarboardOar));
                Require(sweep.Min.Z < -Tender.Inboard && MathF.Abs(sweep.Max.Z-Tender.Outboard) < .001f &&
                    sweep.Max.Y-sweep.Min.Y >= .179f,"blade, button or handle missing");
                var pin = new V(side*Tender.LockX,Tender.LockY,Tender.LockZ);
                Require(hull.Vertices.Count(v => V.DistanceSquared(pin,new V(v.X,v.Y,v.Z)) < .007f) >= 28,
                    "missing rowlock");
                for (int end = -1; end <= 1; end += 2)
                {
                    var eye = TenderRig.Eye(side,end);
                    Require(hull.Vertices.Count(v => V.DistanceSquared(eye,new V(v.X,v.Y,v.Z)) < .0085f) >= 28,
                        "missing lifting eye");
                }
            }

            // A passenger pressing against the fixed breast hook must
            // be able to step aft again after the yoke takes the weight.
            Require(Tender.BowEye-.5f*Tender.YokeDepth > Tender.Head+.045f &&
                Tender.BowEye < Tender.HalfLength-.075f, "front yoke over passenger space");
            // Move only the pier toe. The stowed boat and davit foot go with
            // the anchorage. The physical route, cadence and fixed point on
            // shore are invariant under the longitudinal translation.
            var longer = new Harbor(port.Landing,port.Bays+1,davits:true);
            var shift = new Point(0,-Harbor.Bay);
            Require(longer.Landing.Equals(port.Landing) && longer.Ship.Distance(port.Ship+shift) < .0001f &&
                longer.Crossing == port.Crossing,"pier and anchorage disagree");
            float nearest = float.MaxValue, widest = 0;
            int catches = 0;
            bool aboard = true, down = false;
            for (int i = 0; i <= 4*port.Crossing; i++)
            {
                float tick = i*.5f;
                var boat = port.Passage(tick);
                var moved = longer.Passage(tick);
                Require(moved.Center.Distance(boat.Center+shift) < .0001f &&
                    MathF.Abs(moved.Yaw-boat.Yaw) < .0001f,"berth changed the stroke or heading",tick);
                var lever = TenderRig.Frame(TenderPart.Brake,port,boat,default);
                var brake = boat.Fit(port,Tender.Gear.BrakeBar);
                Require(V.Distance(lever.Position(V.UnitY*Tender.HandleRise),At(brake.At,brake.Y)) < .0005f,
                    "brake missed the handle",tick);
                var fitted = TenderRig.Frame(TenderPart.Brow,port,boat,default);
                var heel = fitted.Position(new V(0,0,brow.Min.Z));
                Require(V.Distance(heel,At(boat.World(new Point(0,boat.Heel)),boat.Sole)) < .004f,
                    "plank rose off its rollers",tick);
                foreach (var part in new[] {TenderPart.Shutter,TenderPart.Upper})
                {
                    var fit = boat.Fit(port,part == TenderPart.Shutter ? Tender.Gear.GateBoard : Tender.Gear.UpperGate);
                    var leaf = TenderRig.Frame(part,port,boat,default);
                    Require(V.Distance(leaf.Position(-V.UnitX*(Tender.Gate*.25f)),At(fit.At,fit.Y)) < .001f,
                        "rail moved through its contact",tick);
                }
                if (boat.Released < 1)
                {
                    Require(boat.Center.Distance(port.Ship+Tender.FallLine) < .0001f,"drift on attached falls",tick);
                    if (boat.Released == 0)
                        Require(MathF.Abs(boat.Sole+Tender.Ring-boat.RingY) < .0001f,"loose fall",tick);
                }
                if (tick == port.Crossing)
                    Require(V.Distance(fitted.At,At(port.Toe-new Point(0,Tender.HalfLength-Tender.Head),
                        Harbor.Deck)) < .002f,"short landing plank");
                for (int side = -1; side <= 1; side += 2)
                {
                    var oar = Tender.Oar(boat,side);
                    var part = side < 0 ? TenderPart.PortOar : TenderPart.StarboardOar;
                    var rig = TenderRig.Frame(part,port,boat,default);
                    var handle = rig.Position(-V.UnitZ*Tender.Inboard);
                    var blade = rig.Position(V.UnitZ*Tender.Outboard);
                    var tip = boat.World(oar.Blade);
                    var stem = boat.Fit(port,side < 0 ? Tender.Gear.PortLoom : Tender.Gear.StarboardLoom);
                    var spoon = boat.Fit(port,side < 0 ? Tender.Gear.PortBlade : Tender.Gear.StarboardBlade);
                    Require(V.Distance(rig.Position(V.UnitZ*(Tender.Outboard-spoon.Half.Z)),At(spoon.At,spoon.Y)) < .001f &&
                        V.Distance(rig.Position(V.UnitZ*(stem.Half.Z-Tender.Inboard-Tender.GripEnd)),At(stem.At,stem.Y)) < .001f,
                        "blade missed its physical support",tick);
                    Require(V.Distance(blade,At(tip,boat.Sole+oar.BladeY)) < .001f &&
                        V.Distance(handle,At(boat.World(oar.Handle),boat.Sole+oar.HandleY)) < .001f,
                        "oak did not follow the stroke",tick);
                    Require(Fairway.Swept(port,tip,0) && Fairway.Swept(port,boat.World(oar.Handle),0),
                        "oar left sounded water",tick);
                    Require(tip.Z < port.Toe.Z-.20f,"blade on pier",tick);
                    var d = tip-port.Ship;
                    if (side > 0 && MathF.Abs(d.Z) < Harbor.ShipHalfLength)
                        nearest = MathF.Min(nearest,-Harbor.Beam(d.Z)-d.X);
                    widest = MathF.Max(widest,MathF.Abs(oar.Blade.X));
                    if (oar.Drive > .75f) Require(blade.Y < Harbor.Sea-.108f && oar.Feather < .01f,
                        "thrust on a dry or feathered blade",tick);
                    if (side < 0)
                    {
                        bool wet = oar.Wet > Scull.Immersion;
                        if (wet && !down) catches++;
                        down = wet;
                    }
                    if (oar.Wet > 0 && boat.Gathered != 1) aboard = false;
                }
            }
            Require(aboard && catches == 2*Tender.Strokes && widest > 2.28f,"stroke count or shackle release");
            Require(nearest > -.004f && nearest < .126f,$"push-off clearance {nearest:F3} m");
        }
    }
}
