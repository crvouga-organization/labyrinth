using Labyrinth.Contracts;
using static System.MathF;
using Q = System.Numerics.Quaternion;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    // Ordered to double as the small table of ingredient names. A mounting
    // is local to the current observation, never stored in the ingredient.
    public enum TenderPart : byte { None, Cutter, Shutter, Upper, Brow, PortOar, StarboardOar, Brake, Falls, Yokes, Port, Starboard, Drums }

    // All pieces are rigid apart from the vertical runs of hemp. One scale
    // changes all four legs of each purchase, keeping both sheaves in contact.
    public readonly struct TenderRig
    {
        public readonly V At, Scale;
        public readonly Q Turn;
        public TenderRig(V at, Q turn, V scale) { At = at; Turn = turn; Scale = scale; }
        public V Position(V p) => At + V.Transform(p*Scale,Turn);
        public V Normal(V n) => V.Normalize(V.Transform(n/Scale,Turn));
        internal static readonly V Drum = new V(Tender.Foot-.168f,1.137f,0);
        internal const float EyeX = .619f, EyeY = .839f, Hinge = EyeY+.148f, Bottom = .428f;
        internal static V Eye(int side, int end) => new V(side*EyeX,EyeY,Tender.Eye(end));
        public static string Name(TenderPart part) => part.ToString().ToLowerInvariant();

        public static TenderRig Frame(TenderPart part, Harbor harbor, in BoatPose pose, in Ride ride)
        {
            var center = new V(pose.Center.X,pose.Sole+ride.Heave,pose.Center.Z);
            Q turn = Q.CreateFromYawPitchRoll(pose.Yaw,-ride.Pitch,-ride.Roll);
            TenderRig InBoat(V offset, Q local) => new TenderRig(center+V.Transform(offset,turn),turn*local,V.One);
            Point davits = harbor.Ship + Tender.FallLine;
            V cross = new V(davits.X,pose.RingY,davits.Z);
            switch (part)
            {
                case TenderPart.Shutter:
                    return InBoat(new V(Tender.Hinge,Tender.HingeY,0),Q.CreateFromAxisAngle(V.UnitZ,pose.GateAngle));
                case TenderPart.Upper:
                    return InBoat(new V(pose.JointX,pose.JointY,0),Q.CreateFromAxisAngle(V.UnitZ,pose.UpperAngle));
                case TenderPart.Brow:
                    return InBoat(new V(0,pose.HeadY,Tender.Head),Q.CreateFromAxisAngle(V.UnitX,pose.BrowAngle));
                case TenderPart.PortOar:
                case TenderPart.StarboardOar:
                    var oar = Tender.Oar(pose, part == TenderPart.PortOar ? -1 : 1);
                    var at = new V(oar.Pin.X,oar.PinY,oar.Pin.Z);
                    return InBoat(at,Q.CreateFromYawPitchRoll(oar.Yaw,oar.Pitch,oar.Roll));
                case TenderPart.Brake:
                    var foot = harbor.Ship+Tender.Brake;
                    return new TenderRig(new V(foot.X,Harbor.Deck+Tender.BrakePivot,foot.Z),
                        Q.CreateFromAxisAngle(V.UnitZ,pose.BrakeAngle),V.One);
                case TenderPart.Falls:
                    float bottom = pose.RingY+Bottom;
                    return new TenderRig(cross+V.UnitY*Bottom,Q.Identity,new V(1,Harbor.Deck+Tender.Strand-bottom,1));
                case TenderPart.Yokes: return new TenderRig(cross,Q.Identity,V.One);
                case TenderPart.Port:
                case TenderPart.Starboard:
                    int side = part == TenderPart.Port ? -1 : 1;
                    V hinge = new V(side*EyeX,Hinge-Tender.Ring,0);
                    return new TenderRig(cross+hinge,Q.CreateFromAxisAngle(V.UnitZ,side*pose.Released*1.137f),V.One);
                case TenderPart.Drums:
                    V pawl = new V(harbor.Ship.X,Harbor.Deck,davits.Z)+Drum;
                    float paid = Harbor.Deck+Tender.Ring-pose.RingY;
                    return new TenderRig(pawl,Q.CreateFromAxisAngle(V.UnitZ,-Tender.Purchase*paid/Tender.DrumRadius),V.One);
                default: return new TenderRig(center,turn,V.One);
            }
        }
    }
}
