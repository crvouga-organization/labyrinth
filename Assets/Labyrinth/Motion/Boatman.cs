using System;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // The ship's boat keeper stays with the boat, even on a recall.
    // He is part of the fitted crew, with no extra player, inventory,
    // actions or berth in the expedition's account.
    public static class Boatman
    {
        const ulong Face = 0x61736863726577;
        public static Outfit Dress(Figure figure) => Outfit.BoatKeeper(figure,BodyShape.Resident(Face,1.832f));

        // A free hand starts on the seated thigh, clears the gunwale
        // and closes on the loom before it can take any weight.
        internal readonly struct Hold
        {
            public readonly Vector3 At;
            public readonly float Amount;
            public Hold(Vector3 at, float amount) { At = at; Amount = amount; }
            public Vector3 From(Vector3 rest) => Vector3.Lerp(rest, At, Amount) +
                Vector3.UnitY * (.464f*Amount*(1-Amount));
        }

        // Tender.Oar leaves the last eight ticks beside the pier free
        // after the blade has trailed. Accelerate and brake for one
        // tick each to keep the short reach out from the knee even.
        static float Alongside(float t)
        {
            t = Rules.Clamp(t,0,8);
            if (t < 1) return t*t/14;
            if (t > 7) return 1-(8-t)*(8-t)/14;
            return (t-.5f)/7;
        }

        public static BodyInput Pose(in BoatPose craft, in Ride ride)
        {
            var port = Tender.Oar(craft,-1);
            var starboard = Tender.Oar(craft,1);
            // Starboard is needed first to push away from the ship.
            // Both hands are free when the blades trail in their locks.
            float time = MathF.Min(craft.Tick, 2*Tender.Passage-craft.Tick);
            float berth = Alongside(Tender.Passage-time);
            float left = Rules.Ease((time-Tender.Released)/(.7f*Rules.Hz))*berth;
            float right = Rules.Ease((time-Tender.Clear)/(1.3f*Rules.Hz))*berth;
            float reach = MathF.Max(left,right);
            float look = -.98f*(1-left) + .86f*(left-right) - .18f*(starboard.Working-port.Working);
            float lean = Rules.Clamp((Tender.Oarsman-.262f-(port.Grip.Z+starboard.Grip.Z)*.5f)*.336f,-.121f,.155f);
            Point feet = craft.World(new Point(0,Tender.Oarsman-.444f));
            var floor = FootSupport.Boat(craft,ride,feet);
            // Include the horizontal displacement of each raised grip
            // under roll and pitch, as for the mesh at the oarlock.
            var mount = TenderRig.Frame(TenderPart.Cutter,default,craft,ride);
            return new BodyInput(feet,floor.Y,craft.Yaw+MathF.PI,default,floor,floor)
            {
                Stint = Stint.Sit,
                Thwart = craft.World(new Point(0,Tender.Oarsman)),
                // He faces the transom. Port is in his right hand.
                PullLeft = new Hold(Grip(mount,starboard),left),
                PullRight = new Hold(Grip(mount,port),right),
                Lean = .041f+(lean-.041f)*reach,
                Gaze = Point.Forward(craft.Yaw+MathF.PI+look),
                Pitch = -.23f*(1-MathF.Min(left,right))-.073f*port.Drive
            };
        }

        static Vector3 Grip(in TenderRig mount, in Scull oar) =>
            mount.Position(BodyMotion.XYZ(oar.Grip,oar.GripY));
    }
}
