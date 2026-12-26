using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Audio
{
    // Resolve once per mounted island. A confirmed strike on a timber
    // floor must not play the wet grass or street below it. The stair can
    // report either the walking slope or the top of a physical tread.
    public sealed class RoomSound
    {
        readonly struct Address
        {
            internal readonly Block Floor, Sill, Rushes, Pallet, Runner, Paving;
            internal readonly InnLoft Loft;

            internal Address(in Interior room)
            {
                Floor = room.Boards;
                Paving = room.Service.Forge.Length > 0 ? room.Service.Paving.On(room.Floor) : default;
                Sill = room.Threshold;
                Rushes = room.Rushes;
                Pallet = room.Furnished ? room.Bedding : default;
                Loft = room.Loft;
                Runner = Loft.Built ? Loft.Runner : default;
            }
        }

        readonly Address[] rooms;
        readonly QuayFitting light;
        readonly GateWatch watch;
        readonly int count;

        public RoomSound(IIsland island)
        {
            light = QuayFitting.Light(island);
            watch = IslandRelief.For(island).Watch;
            rooms = new Address[island.Plots.Count];
            foreach (var plot in island.Plots)
                if (Interior.Shell(island, plot, out var room)) rooms[count++] = new Address(room);
        }

        public bool Step(Point at, float bottom, float pressure, ulong id, out SoundContact sound)
        {
            sound = default;
            if (watch != null && watch.Inside(at) && Abs(bottom - watch.Bearing(at, bottom)) < .15f)
            {
                sound = SoundContact.Step(at, bottom, Footing.Stone, pressure, 0, id);
                return true;
            }
            if (light.Winding && (at - light.Center).Squared <= LightStation.Rim * LightStation.Rim)
            {
                float height = bottom - light.Datum;
                float bearing = LightStation.Bearing(at - light.Center, height);
                if (Abs(height - bearing) > LightStation.Rise + .015f) return false;
                var material = bearing > LightStation.Floor + .001f ? Footing.Timber : Footing.Stone;
                sound = SoundContact.Step(at, bottom, material, pressure, 0, id);
                return true;
            }
            for (int i = 0; i < count; i++)
            {
                ref readonly var room = ref rooms[i];
                if (!room.Floor.Contains(at, Interior.SupportTolerance))
                {
                    if (!room.Sill.Contains(at, Interior.SupportTolerance) || Abs(bottom - room.Sill.Top) > .05f)
                        continue;
                    sound = SoundContact.Step(at, bottom, Footing.Stone, pressure, 0, id);
                    return true;
                }

                // Approximate the softer impact under a shoe on woven
                // rushes, with a further reduction for a padded bed.
                float transfer;
                if (room.Pallet.Contains(at) && Abs(bottom - room.Pallet.Top) < .048f)
                    transfer = .38f;
                else if (Abs(bottom - room.Floor.Top) < .05f)
                {
                    if (room.Paving.Half.X > 0 && room.Paving.Contains(at))
                    {
                        sound = SoundContact.Step(at, bottom, Footing.Stone, pressure, 0, id);
                        return true;
                    }
                    transfer = room.Rushes.Contains(at) ? .61f : 1;
                }
                else if (room.Loft.Built)
                {
                    ref readonly var loft = ref room.Loft;
                    float height = loft.Bearing(at, bottom);
                    if (Abs(bottom - height) > (loft.OnStair(at) ? InnLoft.Riser + .015f : .05f)) continue;
                    transfer = height > loft.Level + .03f ? .38f : room.Runner.Contains(at) ? .61f : 1;
                }
                else continue;
                sound = SoundContact.Step(at, bottom, Footing.Timber, pressure * transfer, 0, id);
                return true;
            }
            return false;
        }
    }
}
