using System;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // The eight support directions and two shoulders define both the walk
    // obstruction and the roof facets. Distances and heights in world metres.
    // Transport rounds off a fall block. Exposed beds retain a wider crown.
    public readonly struct RockProfile
    {
        public readonly Point Center, Axis;
        public readonly float Radius, Width, Height, Base, Crown, Shoulder;
        public float Top => Base + Height;
        readonly float chamfer, rim, slopeX, slopeZ;

        public RockProfile(SiteRecord site, Geography frame, Lithology rock)
        {
            if ((site.Kind != Feature.Boulder && site.Kind != Feature.Outcrop) ||
                !site.At.Finite || !site.Direction.Finite || !Rules.Finite(site.Y) ||
                !Rules.Finite(site.Radius) || !Rules.Finite(site.Height) ||
                site.Radius <= 0 || site.Height <= 0 || (uint)site.Source >= SurveyGrid.Count)
                throw new ArgumentException("Invalid supported rock.", nameof(site));
            Center = frame.ToWorld(site.At);
            var direction = site.Direction;
            if (direction.Squared < .0001f) direction = site.At-SurveyGrid.At(site.Source);
            Axis = direction.Squared < .0001f ? frame.North :
                   (frame.North.Right * direction.X + frame.North * direction.Z).Unit;
            bool bed = site.Kind == Feature.Outcrop;
            bool rounded = !bed && site.Why == Cause.Deposition;
            bool layered = rock == Lithology.Shale || rock == Lithology.Sandstone || rock == Lithology.Tuff;
            Radius = site.Radius;
            Width = Radius * (rounded ? .86f : layered ? .59f : bed ? .72f : .78f);
            Base = site.Y;
            Height = site.Height;
            Crown = bed ? .63f : rounded ? .31f : .46f;
            Shoulder = bed ? .88f : rounded ? .72f : .82f;
            chamfer = rounded ? .415f : rock == Lithology.Basalt ? .48f : layered ? .26f : .34f;
            rim = bed ? .59f : rounded ? .24f : .41f;
            slopeX = Sqrt(Width * Width + chamfer * chamfer * Radius * Radius);
            slopeZ = Sqrt(Radius * Radius + chamfer * chamfer * Width * Width);
        }

        // The two inequalities are the support planes in each quadrant.
        // Extend their normals by the passing body's horizontal radius.
        public bool Contains(Point p, float pad = 0)
        {
            Point d = p - Center;
            float x = Abs(d.Dot(Axis)) * Width, z = Abs(d.Dot(Axis.Right)) * Radius;
            return x + z * chamfer <= Radius * Width + pad * slopeX &&
                   z + x * chamfer <= Radius * Width + pad * slopeZ;
        }

        public Point Edge(int corner, float reach = 1)
        {
            float k = 1 / (1 + chamfer);
            float x = (corner & 3) switch { 0 => 1, 2 => 0, _ => k };
            float z = (corner & 3) switch { 0 => 0, 2 => 1, _ => k };
            if ((corner & 7) > 2 && (corner & 7) < 6) x = -x;
            if ((corner & 7) > 4) z = -z;
            return Center + (Axis * (x * Radius) + Axis.Right * (z * Width)) * reach;
        }

        // Use Contains first. Within each band these heights interpolate
        // linearly between the rings. A tipped crown retains its full height.
        public float Roof(Point p)
        {
            Point d = p - Center;
            float x = d.Dot(Axis) / Radius, z = d.Dot(Axis.Right) / Width;
            float scale = Min(1, Max(Abs(x), Abs(z)) + chamfer * Min(Abs(x), Abs(z)));
            float crown = scale < Crown ? 1 - .088f * (scale / Crown) :
                          scale < Shoulder ? .912f - .238f * ((scale - Crown) / (Shoulder - Crown)) :
                          .674f - (.674f - rim) * ((scale - Shoulder) / (1 - Shoulder));
            return Base + Height * (crown - .082f * x + .047f * z);
        }
    }
}
