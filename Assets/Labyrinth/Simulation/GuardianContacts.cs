using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // A living refuge can check a step, never support it. The wide planted
    // base sits below the carrying rail. Leave wind, gaze and gesture free.
    internal static class GuardianContacts
    {
        internal static float Root(GuardianHome home) => home.Kind == GuardianKind.Vey ? .49f : .56f;

        // Add five centimetres for the walking rig. Orro's planted
        // spread ends below the carrying rail on a level pass.
        internal static float Radius(GuardianHome home, bool cargo, float bottom)
        {
            if (!cargo) return Root(home) + Mechanics.SailorRadius + .05f;
            float width = home.Kind == GuardianKind.Orro && bottom >= home.Y + .48f ? .46f : Root(home);
            return width + Harbor.CargoRadius;
        }

        // First contact along the chord, including a turn with both ends
        // clear. From an old overlap only motion further in is constrained.
        internal static bool Hit(Point offset, Point step, float radius, out float fraction)
        {
            fraction = 0;
            float inward = -offset.Dot(step);
            if (inward <= 0) return false;
            float gap = offset.Squared - radius * radius;
            if (gap <= 0) return true;
            float square = inward * inward - step.Squared * gap;
            if (square <= 0) return false;
            fraction = gap / (inward + MathF.Sqrt(square));
            return fraction < 1;
        }

        internal static Point Slide(Point offset, Point velocity, float radius, bool walking)
        {
            // A planted boot leads the hips. Ease the last fraction of a
            // stride only when the projected path would enter the body.
            Point step = velocity * (walking ? 4 * Rules.Seconds : Rules.Seconds);
            if (!Hit(offset, step, radius, out float t)) return velocity;
            Point normal = (offset + step * t).Unit;
            return velocity - normal * ((1 - t) * velocity.Dot(normal));
        }
    }

    public sealed partial class Expedition
    {
        Point AroundGuardians(BodyId id, Body body, Point velocity)
        {
            bool cargo = id == BodyId.Tideglass;
            float height = cargo ? 2 * Harbor.CargoHalfHeight : Mechanics.SailorHeight;
            for (int i = 0; i < guardians.Count; i++)
            {
                var h = guardians[i];
                Point offset = body.Position - h.At;
                if (offset.Squared > 9 || body.Y >= h.Y + h.Height || body.Y + height <= h.Y) continue;
                // Leave room for both hands on an approach. The actual
                // load gets its own sweep for turns, lag and release.
                if (!cargo && HeldBy((int)id))
                {
                    Body item = this[BodyId.Tideglass];
                    if (item.Y < h.Y + h.Height && item.Y + 2 * Harbor.CargoHalfHeight > h.Y)
                        velocity = GuardianContacts.Slide(item.Position - h.At, velocity,
                            GuardianContacts.Radius(h, true, item.Y), true);
                }
                velocity = GuardianContacts.Slide(offset, velocity, GuardianContacts.Radius(h, cargo, body.Y), !cargo);
            }
            return AroundResidents(id, body, velocity);
        }

        // The solver can still move us sideways under pressure. Shorten
        // that solved chord only, without steering into untested ground.
        Body CheckGuardians(BodyId id, BodyDrive drive, Body result)
        {
            if (id > BodyId.Tideglass || !result.Active || drive.Fixed) return result;
            Body start = drive.Start;
            for (int i = 0; i < guardians.Count; i++)
            {
                var h = guardians[i];
                Point offset = start.Position - h.At;
                if (offset.Squared > 9 || MathF.Min(start.Y, result.Y) >= h.Y + h.Height ||
                    MathF.Max(start.Y, result.Y) + drive.Height <= h.Y) continue;
                float radius = GuardianContacts.Radius(h, id == BodyId.Tideglass, MathF.Min(start.Y, result.Y));
                Point step = result.Position - start.Position;
                // Reconstruct an overlap from the old pose. Allow the
                // rounding of a tangent at survey-scale coordinates.
                float limit = MathF.Min(radius, offset.Length) - .00025f;
                if (limit <= 0 || !GuardianContacts.Hit(offset, step, limit, out float t)) continue;
                if (offset.Squared < radius * radius) t = 0;
                result = new Body(start.Position + step * t, result.Y, result.Yaw, default,
                                  result.Vertical, result.Support);
            }
            return CheckResidents(id, drive, result);
        }

        // A new placement needs a clear way down. An earlier save
        // can still take back fruit resting inside the planted spread.
        bool AcrossGuardian(Sailor sailor, Point at, float bottom)
        {
            for (int i = 0; i < guardians.Count; i++)
            {
                var h = guardians[i];
                if (MathF.Min(sailor.Y, bottom) >= h.Y + h.Height ||
                    MathF.Max(sailor.Y, bottom) + Mechanics.FruitHeight <= h.Y) continue;
                float radius = GuardianContacts.Root(h) + Mechanics.FruitRadius;
                if (at.Distance(h.At) < radius ||
                    GuardianContacts.Hit(sailor.Position - h.At, at - sailor.Position, radius, out _)) return true;
            }
            return false;
        }
    }
}
