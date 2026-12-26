using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;
using W = System.Numerics.Vector4;

namespace Labyrinth.Art
{
    // The four animated pads share the same short patch of supporting ground.
    // Each fourth coordinate is the pressure remaining as the foot rises.
    public struct WildStance
    {
        public W LeftFore, RightFore, LeftHind, RightHind;
        public Point Slope, Forward;
        public float Width, Front, Rear;
        public W Load, Snout;
        internal float Distance;
    }

    // Hold just the nearest visible walkers for the local contact map.
    // A suppressed mesh cannot cast a detached shadow in a crowd.
    public sealed class WildFeet
    {
        readonly float reach;
        readonly WildStance[] marks;
        public int Count { get; internal set; }
        public ref readonly WildStance this[int i] => ref marks[i];

        public WildFeet(int limit, float reach)
        {
            this.reach = reach;
            marks = new WildStance[limit];
        }

        internal void Record(WildBody body, in WildPose pose, Point eye, float height)
        {
            if (marks.Length == 0 || !body.Mammal || pose.Support != WildSupport.Ground) return;
            float y = pose.Y-height;
            float d = (pose.At-eye).Squared + y*y;
            if (d >= reach*reach || Count == marks.Length && d >= marks[Count-1].Distance) return;
            if (!body.Standing(pose,out var mark)) return;
            int i = Count;
            if (Count < marks.Length) Count++;
            while (i > 0 && marks[i-1].Distance > d)
            {
                if (i < marks.Length) marks[i] = marks[i-1];
                --i;
            }
            mark.Distance = d;
            marks[i] = mark;
        }
    }

    public sealed partial class WildBody
    {
        // Immediately after Pose, read the very joints used to skin the
        // hooves and paws. A bound can leave no foot on the ground.
        internal bool Standing(in WildPose pose, out WildStance mark)
        {
            mark = default;
            float scale = Species.Length;
            float width = cut.Flank * scale;
            Point ahead = pose.Forward;
            float pitch = pose.Pitch;
            Point slope = ahead * -Tan(pitch) + ahead.Right * (pose.CrossSlope / Cos(pitch));
            var root = new V(pose.At.X,pose.Y,pose.At.Z);
            float front = Toe(true) * scale, rear = Toe(false) * scale;
            V center = default;
            float total = 0, peak = 0;
            W Press(int i, float toe)
            {
                ref readonly var joint = ref bones[Leg+4*i+3];
                V pad = legs[i].Ankle;
                pad.Y = 0;
                V heel = V.Transform(pad,joint) * scale;
                float rise = heel.Y-slope.Dot(new Point(heel.X,heel.Z));
                // The last pad ring measures how far the sole can lift
                // while it still bears weight. Keep that softness at distance.
                float pressure = 1-Rules.Ease(rise / (PadRise * width));
                if (pressure <= 0) return default;
                V at = root + heel + V.TransformNormal(Z,joint) * (.35f * toe);
                center += pressure * at;
                total += pressure;
                peak = Max(peak,pressure);
                return new W(at,pressure);
            }
            mark.LeftFore = Press(0,front);
            mark.RightFore = Press(1,front);
            mark.LeftHind = Press(2,rear);
            mark.RightHind = Press(3,rear);
            if (total <= 0) return false;
            // The moving lip parts short stems beyond the forefeet.
            // Ease off over its own radius as the animal lifts its head.
            if (form == Creature.Boar && pose.Action == WildAction.Feed && pose.Speed == 0)
            {
                V nose = Snout(root);
                V d = nose - root;
                float rise = d.Y - slope.Dot(new Point(d.X,d.Z));
                float radius = BoarSnout * cut.Cheek * scale;
                float press = pose.Effort * (1 - Rules.Ease(rise / radius));
                if (press > 0) mark.Snout = new W(nose, radius * press);
            }
            mark.Width = width;
            mark.Front = front;
            mark.Rear = rear;
            mark.Forward = ahead;
            mark.Slope = slope;
            mark.Load = new W(center / total,peak * (cut.Wide * scale + width));
            return true;
        }
    }
}
