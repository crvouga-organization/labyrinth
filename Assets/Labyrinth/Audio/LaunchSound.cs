using System;
using Labyrinth.Contracts;

namespace Labyrinth.Audio
{
    // Observations can arrive several simulation steps apart. Reconstruct
    // actual crossings of the ratchet, hooks and waterline in that interval.
    // Joining, rewinding or coming back from a suspended page is silent.
    public struct LaunchSound
    {
        const int Steps = 8;
        public const int Capacity = 3 * Steps;
        ulong tick;
        int phase;
        bool known;

        public int Observe(in Harbor harbor, ulong now, int position, Span<SoundContact> output)
        {
            if (!harbor.Davits) { known = false; return 0; }
            int period = 2 * harbor.Crossing;
            int steps = (position - phase + period) % period;
            bool play = known && now > tick && now - tick <= Steps && steps > 0 && (ulong)steps <= now - tick;
            int start = phase;
            phase = position;
            tick = now;
            known = true;
            if (!play) return 0;
            if (output.Length < Capacity) throw new ArgumentException("Short launch contact buffer");
            int count = 0;
            var last = harbor.Passage(start);
            for (int i = 1; i <= steps; i++)
            {
                var boat = harbor.Passage((start + i) % period);
                ulong id = unchecked((now - (ulong)(steps - i)) * 16);
                int drum = Teeth(boat);
                if (drum != Teeth(last))
                {
                    // Two opposed stops on the winding drum. Light tackle
                    // runs faster and more quietly once the hooks are free.
                    int side = (drum & 1) == 0 ? -1 : 1;
                    float strain = boat.Released < .5f ? .55f : .26f;
                    output[count++] = new SoundContact(Cue.Sheave, harbor.Ship + Tender.Block(side),
                        boat.RingY, strain, id, Footing.Timber);
                }
                if ((boat.Released >= .5f) != (last.Released >= .5f))
                    for (int end = -1; end <= 1; end += 2)
                        output[count++] = new SoundContact(Cue.Latch, harbor.Ship + Tender.Block(end),
                            boat.RingY, .53f, id + (end < 0 ? 1UL : 2UL));
                if ((boat.Shut >= .97f) != (last.Shut >= .97f))
                    output[count++] = new SoundContact(Cue.Latch, boat.World(new Point(Tender.Hinge, 0)),
                        boat.Sole + Tender.Gate, .36f, id + 3);
                if ((boat.Sole - Tender.Depth <= Harbor.Sea) != (last.Sole - Tender.Depth <= Harbor.Sea))
                    output[count++] = new SoundContact(Cue.Wheel, boat.Center, Harbor.Sea, .74f, id + 4, Footing.Water, 1);
                if ((boat.HeadY >= Tender.Drop * .98f) != (last.HeadY >= Tender.Drop * .98f))
                    output[count++] = new SoundContact(Cue.Thrust, boat.World(new Point(0, Tender.Head)),
                        boat.Sole + boat.HeadY, .73f, id + 5, Footing.Timber);
                for (int side = -1; side <= 1; side += 2)
                {
                    var old = Tender.Oar(last, side);
                    var oar = Tender.Oar(boat, side);
                    bool wet = oar.Wet > Scull.Immersion;
                    if (wet == (old.Wet > Scull.Immersion)) continue;
                    Point at = wet ? boat.World(oar.WaterContact) : last.World(old.WaterContact);
                    float speed = MathF.Abs(oar.BladeY - old.BladeY) * Rules.Hz;
                    float effort = Rules.Clamp(.28f + .105f * speed, .28f, .86f);
                    output[count++] = new SoundContact(Cue.Oar, at, Harbor.Sea, wet ? effort : effort * .57f,
                        id + (side < 0 ? 6UL : 7UL), Footing.Water, 1, tone: wet ? (byte)0 : (byte)1);
                }
                last = boat;
            }
            return count;
        }

        static int Teeth(in BoatPose boat)
        {
            float paid = (Harbor.Deck + Tender.Ring - boat.RingY) * Tender.Purchase;
            return (int)MathF.Floor(.5f + paid / (MathF.PI * Tender.DrumRadius));
        }
    }
}
