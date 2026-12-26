using System;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // The sun map sees the whole scene. A boot can be narrower than one of
    // its texels. Fit a small second field to the actual supporting planes
    // near the eye, to estimate the skylight lost immediately under a load.
    public sealed class ContactShade
    {
        internal const int Size = 128;
        internal const float Span = 8, Cell = Span / Size;
        internal readonly byte[] Rgba = new byte[4 * Size * Size];
        internal Vector3 Origin { get; private set; }
        internal bool Occupied { get; private set; }
        // Whoever stands on the ground now, for the grass to give way to:
        // place and reach.
        internal const int Most = 8;
        internal readonly Vector4[] Loads = new Vector4[Most];
        internal int Weights { get; private set; }

        internal void Begin(Vector3 eye)
        {
            // Both axes slide by whole cells so a planted foot cannot swim
            // over the same board as the camera moves.
            Origin = new Vector3(Round(eye.X / Cell) * Cell - Span / 2, Floor(eye.Y) - 4,
                                 Round(eye.Z / Cell) * Cell - Span / 2);
            if (Occupied) Array.Clear(Rgba, 0, Rgba.Length);
            Occupied = false;
            Weights = 0;
        }

        // Keep the grass and soft shade with their contact map. The
        // footprint still reaches over the rim as its centre leaves. A
        // distant walker must not stretch the light query across the island.
        float LocalReach(Vector3 p, float reach)
        {
            Vector3 d = Vector3.Abs(p - Origin - new Vector3(Span / 2));
            float edge = Max(d.X, Max(d.Y, d.Z)) - Span / 2;
            return edge <= 0 ? reach : reach * Rules.Ease(1 - edge / reach);
        }

        void Weigh(Vector3 p, float reach)
        {
            reach = LocalReach(p, reach);
            if (reach <= 0) return;
            for (int i = 0; i < Weights; i++)
                if (Vector3.DistanceSquared(new Vector3(Loads[i].X, Loads[i].Y, Loads[i].Z), p) < .36f)
                {
                    // Two feet carry one body, between them.
                    Loads[i] = new Vector4((Loads[i].X + p.X) / 2, MathF.Min(Loads[i].Y, p.Y), (Loads[i].Z + p.Z) / 2, MathF.Max(Loads[i].W, reach));
                    return;
                }
            if (Weights < Most) { Loads[Weights++] = new Vector4(p, reach); return; }
            // In a crowd the nearest count.
            float Away(Vector3 q) => (q.X - Origin.X - Span / 2) * (q.X - Origin.X - Span / 2) + (q.Z - Origin.Z - Span / 2) * (q.Z - Origin.Z - Span / 2);
            int last = 0;
            for (int i = 1; i < Most; i++)
                if (Away(new Vector3(Loads[i].X, 0, Loads[i].Z)) > Away(new Vector3(Loads[last].X, 0, Loads[last].Z))) last = i;
            if (Away(p) < Away(new Vector3(Loads[last].X, 0, Loads[last].Z))) Loads[last] = new Vector4(p, reach);
        }

        public void Foot(Vector3 sole, Vector3 forward, Vector3 normal, float pressure)
        {
            // The ankle is above the heel. Follow the rolling sole, including
            // the lightening of a foot before it leaves the ground.
            if (normal.Y < .4f) return;
            Weigh(sole, .52f);
            var face = new Point(forward.X, forward.Z).Unit;
            var center = sole + forward * .054f;
            var slope = new Point(-normal.X / normal.Y, -normal.Z / normal.Y);
            // One stationary boot carries half the weight. Keep the
            // shade full directly under the leather, then soften beyond
            // the heel and toe. A departing heel unloads before it rises.
            // Allow half a cell for the bilinear sample across an edge.
            Stamp(center, face, slope, .054f + Cell * .5f, .128f + Cell * .5f,
                  .139f, .49f + .50f * Rules.Clamp(2 * pressure, 0, 1), box: true);
        }

        public void Animal(ActorKind kind, in PropPose body, float slope)
        {
            if (kind != ActorKind.Hunter) return;
            Animal(new Vector3(body.At.X, body.Bottom, body.At.Z), body.Yaw, slope, .15f, .52f);
        }

        public void Animal(Vector3 floor, float yaw, float slope, float halfWidth, float halfLength)
        {
            var face = Point.Forward(yaw);
            Weigh(floor, .60f);
            Stamp(floor, face, face * slope, halfWidth, halfLength, .35f, .38f);
        }

        // Something with feet of its own shape: only where it stands.
        // A low one stands on its fore and its hind feet.
        public void Body(Vector3 floor, Vector3 ahead, float radius, float height)
        {
            if (height > 3.1f * radius) { Weigh(floor, MathF.Max(.4f, 1.4f * radius)); return; }
            ahead *= 1.1f * radius;
            Weigh(floor + ahead, MathF.Max(.3f, 1.15f * radius));
            Weigh(floor - ahead, MathF.Max(.3f, 1.15f * radius));
        }

        public static WildFeet NearFeet() => new WildFeet(Most, Span * .7f);

        // Finish after the crew, residents and working animals. Only
        // free grass slots can be offered to the approaching wildlife.
        public void Walkers(WildFeet feet)
        {
            bool Press(Vector4 load)
            {
                load.W = LocalReach(new Vector3(load.X,load.Y,load.Z),load.W);
                if (load.W <= 0) return false;
                Loads[Weights++] = load;
                return true;
            }

            int first = feet.Count;
            for (int i = 0; i < feet.Count && Weights < Most; ++i)
            {
                ref readonly var mark = ref feet[i];
                if (!Press(mark.Load)) continue;
                if (mark.Snout.W > 0 && i < first) first = i;
                Pad(mark.LeftFore,mark,mark.Front);
                Pad(mark.RightFore,mark,mark.Front);
                Pad(mark.LeftHind,mark,mark.Rear);
                Pad(mark.RightHind,mark,mark.Rear);
            }
            // All weight-bearing contacts take precedence. A feeding
            // snout may part the grass but cannot leave a hoof print.
            for (int i = first; i < feet.Count && Weights < Most; ++i)
                if (feet[i].Snout.W > 0) Press(feet[i].Snout);
        }

        void Pad(Vector4 foot, in WildStance mark, float toe)
        {
            if (foot.W <= 0) return;
            // A pad narrower than one texel still covers part of it.
            float share = Min(1,2 * mark.Width / Cell);
            Stamp(new Vector3(foot.X,foot.Y,foot.Z), mark.Forward, mark.Slope,
                  mark.Width + Cell * .5f, toe * .5f + Cell * .5f, Cell * 1.45f,
                  .82f * share * foot.W);
        }

        // Direct light follows the moving caster. A falling crock also
        // cuts out a patch of sky. Its upright radius is 21 cm and the
        // centre of the bowl moves forward as the foot tips off the ledge.
        // Never use one of the slots reserved for feet pressing the grass.
        internal void Crockery(in Matrix4x4 pose, float paving)
        {
            var centre = Vector3.Transform(Vector3.UnitY * .17f, pose);
            float gap = Max(0, centre.Y - paving - .21f);
            float spread = .075f + .15f * gap;
            float shade = .91f / (1 + 1.42f * gap * gap);
            centre.Y = paving;
            Stamp(centre, Point.Forward(0), default, .21f, .21f, spread, shade);
        }

        public void Root(Point at, float bottom, float radius)
        {
            var p = new Vector3(at.X, bottom, at.Z);
            Stamp(p, Point.Forward(0), default, radius, radius, .28f, .70f);
        }

        internal void Load(Point at, float bottom, float yaw, float width, float length, bool box)
        {
            var basePoint = new Vector3(at.X, bottom, at.Z);
            Stamp(basePoint, Point.Forward(yaw), default, width, length, .21f, .87f, box);
        }

        void Stamp(Vector3 p, Point forward, Point slope, float halfWidth, float halfLength,
                   float soft, float strength, bool box = false)
        {
            float px = (p.X - Origin.X) / Cell - .5f, pz = (p.Z - Origin.Z) / Cell - .5f;
            float y = p.Y - Origin.Y;
            float radius = (Sqrt(halfWidth * halfWidth + halfLength * halfLength) + soft) / Cell;
            if (px < -radius || pz < -radius || px > Size + radius || pz > Size + radius || y < 0 || y > Span) return;
            int left = Math.Max(1, (int)Ceiling(px - radius)), right = Math.Min(Size - 2, (int)(px + radius));
            int start = Math.Max(1, (int)Ceiling(pz - radius)), end = Math.Min(Size - 2, (int)(pz + radius));
            float invW = 1 / (halfWidth + soft), invL = 1 / (halfLength + soft);
            for (int z = start; z <= end; ++z)
                for (int x = left; x <= right; ++x)
                {
                    float dx = (x - px) * Cell, dz = (z - pz) * Cell;
                    float u = Abs(dx * forward.Z - dz * forward.X);
                    float v = Abs(dx * forward.X + dz * forward.Z);
                    float q = box ? Max((u - halfWidth) / soft, (v - halfLength) / soft) :
                        (u * invW) * (u * invW) + (v * invL) * (v * invL);
                    if (q >= 1) continue;
                    float t = 1 - Max(0, q);
                    float amount = strength * t * t;
                    int edge = Math.Min(Math.Min(x, z), Size - 1 - Math.Max(x, z));
                    if (edge < 14) amount *= (edge - 1) / 13f;
                    int alpha = (int)(amount * 255 + .5f);
                    int k = 4 * (z * Size + x);
                    // Keep the strongest nearby obstruction. A sixteen-bit
                    // premultiplied height filters correctly into empty cells.
                    if (alpha <= Rgba[k + 3]) continue;
                    float height = y + dx * slope.X + dz * slope.Z;
                    int code = (int)(Rules.Clamp(height / Span, 0, 1) * alpha * 256 + .5f);
                    Rgba[k] = (byte)(code >> 8);
                    Rgba[k + 1] = (byte)(code & 255);
                    Rgba[k + 2] = (byte)(alpha * amount);
                    Rgba[k + 3] = (byte)alpha;
                    Occupied = true;
                }
        }
    }
}
