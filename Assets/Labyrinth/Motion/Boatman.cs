using System;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // The ship's boat keeper stays with the boat, even on a recall.
    // He is part of the fitted crew, with no extra player, inventory,
    // actions or berth in the expedition's account.
    public static class Boatman
    {
        const ulong Face = 0x61736863726577;
        public static Outfit Dress(Figure figure) => Outfit.Resident(figure,BodyShape.Resident(Face,1.832f),
            Wardrobe.For(Face,0x746172,46,.681f,Trade.Fish));

        public static BodyInput Pose(in BoatPose craft, in Ride ride)
        {
            var port = Tender.Oar(craft,-1);
            var starboard = Tender.Oar(craft,1);
            Point feet = craft.World(new Point(0,Tender.Oarsman-.444f));
            var floor = FootSupport.Boat(craft,ride,feet);
            return new BodyInput(feet,floor.Y,craft.Yaw+MathF.PI,default,floor,floor)
            {
                Stint = Stint.Sit,
                Thwart = craft.World(new Point(0,Tender.Oarsman)),
                // He faces the transom. Port is in his right hand.
                PullLeft = Grip(craft,ride,starboard),
                PullRight = Grip(craft,ride,port),
                Lean = Rules.Clamp((Tender.Oarsman-.262f-(port.Grip.Z+starboard.Grip.Z)*.5f)*.336f,-.121f,.155f),
                Gaze = craft.Forward*(-1)
            };
        }

        static Vector3 Grip(in BoatPose boat, in Ride ride, in Scull oar) =>
            BodyMotion.XYZ(boat.World(oar.Grip), boat.Sole+oar.GripY+ride.Lift(oar.Grip));
    }
}
