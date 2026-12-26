using System;
using Labyrinth.Contracts;
using Labyrinth.Life;

namespace Labyrinth.Simulation
{
    // The village publishes the same mounted poses for both contact
    // providers. An occupied worker need not be available to talk.
    public interface IVoyagePedestrians
    {
        ReadOnlySpan<Resident> Residents { get; }
        void Approach(int id, BodyId source, Point pressure, float separation);
    }

    public sealed partial class Expedition
    {
        const float PassingSpeed = .16f;

        static Point Pass(IVoyagePedestrians town, int id, BodyId source, Point offset, Point velocity,
                          float radius, bool walking)
        {
            Point slide = GuardianContacts.Slide(offset, velocity, radius, walking);
            // Use the pressure actually checked by contact. A glance or an
            // idle visitor conveys no direction to the resident.
            float checkedSpeed = (velocity - slide).Length;
            if (checkedSpeed > PassingSpeed) town.Approach(id, source, velocity.Unit * checkedSpeed, offset.Length);
            return slide;
        }

        Point AroundResidents(BodyId id, Body body, Point velocity)
        {
            if (velocity.Squared == 0 || !(life is IVoyagePedestrians town)) return velocity;
            bool cargo = id == BodyId.Tideglass;
            bool carrying = !cargo && HeldBy((int)id);
            Body item = carrying ? this[BodyId.Tideglass] : default;
            float height = cargo ? 2 * Harbor.CargoHalfHeight : Mechanics.SailorHeight;
            float width = cargo ? Harbor.CargoRadius : Mechanics.SailorRadius;
            foreach (ref readonly var person in town.Residents)
            {
                Point offset = body.Position - person.Position;
                if (offset.Squared > 16 || cargo && Grip == Grip.Resident && Carrier == person.Id) continue;
                float room = StreetPassage.Radius(person);
                // Check the weight independently even as it catches up to
                // the hands. A turn and a release have their own drives.
                if (carrying && StreetPassage.Overlaps(person, item.Y, item.Y + 2 * Harbor.CargoHalfHeight))
                    velocity = Pass(town, person.Id, BodyId.Tideglass, item.Position - person.Position,
                                    velocity, room + Harbor.CargoRadius, true);
                if (StreetPassage.Overlaps(person, body.Y, body.Y + height))
                    velocity = Pass(town, person.Id, id, offset, velocity, room + width, !cargo);
            }
            return velocity;
        }

        Body CheckResidents(BodyId id, BodyDrive drive, Body result) =>
            life is IVoyagePedestrians town ? CheckResidents(town, id, drive, result,
                id == BodyId.Tideglass && Grip == Grip.Resident ? Carrier : -1) : result;

        internal static Body CheckResidents(IVoyagePedestrians town, BodyId id, BodyDrive drive, Body result, int holder)
        {
            Body start = drive.Start;
            Point step = result.Position - start.Position;
            if (step.Squared == 0) return result;
            float limit = 1, separation = 0;
            int blocked = -1;
            float low = MathF.Min(start.Y, result.Y), high = MathF.Max(start.Y, result.Y) + drive.Height;
            foreach (ref readonly var person in town.Residents)
            {
                Point offset = start.Position - person.Position;
                if (person.Id == holder || !StreetPassage.Overlaps(person, low, high)) continue;
                float radius = StreetPassage.Radius(person) + drive.Radius;
                // Shorten only the chord the provider actually solved.
                // Keep either tangent out of an older overlap despite
                // rounding at chart coordinates.
                float space = MathF.Min(radius, offset.Length) - .00025f;
                if (space <= 0 || !GuardianContacts.Hit(offset, step, space, out float t)) continue;
                if (offset.Squared < radius * radius) t = 0;
                if (t >= limit) continue;
                limit = t;
                separation = offset.Length;
                blocked = person.Id;
            }
            if (blocked < 0) return result;
            // A second shoulder can turn a clear stride back into the
            // first. Only the person who actually stops the solved step
            // feels the lost motion. The village checks sight and retreat.
            Point pressure = step * ((1 - limit) * Rules.Hz);
            if (pressure.Squared > PassingSpeed * PassingSpeed)
                town.Approach(blocked, id, pressure, separation);
            return new Body(start.Position + step * limit, result.Y, result.Yaw, default,
                            result.Vertical, result.Support);
        }
    }
}
