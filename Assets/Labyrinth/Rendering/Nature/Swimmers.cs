using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // Take the sea under the shoulders, hips and sides of the shell.
    // A small swimmer spans several of the short wind ripples.
    // The authority still navigates on the chart's standing water.
    public static class Swimmers
    {
        static readonly WildSurface.Footprint sheet = Support;
        public static WildSurface On(IIsland island, Point wind, float rain) =>
            new WildSurface(island, wind, rain, sheet);

        // The wind sea texture blends two neighbours along both axes and
        // two instants in its loop. Query the same eight texel centres
        // without retaining a CPU copy of the volume.
        internal static float WindSea(Point p, Swell.Place at, Point wind, float seconds)
        {
            const float cell = WaterTiles.Tile / WaterTiles.Side;
            float tick = 4 * Sqrt(.6405f * WaterTiles.Tile) / WaterTiles.Frames;
            Point d = (wind + new Point(.001f, .001f)).Unit;
            Point across = new Point(-d.Z, d.X);
            float x = p.Dot(d) / cell - .5f, z = p.Dot(across) / cell - .5f, t = seconds / tick - .5f;
            int a = (int)Floor(x), b = (int)Floor(z), c = (int)Floor(t);
            float u = x - a, v = z - b, f = t - c;
            float Corner(int i, int j, int k)
            {
                float east = ((i & (WaterTiles.Side - 1)) + .5f) * cell;
                float north = ((j & (WaterTiles.Side - 1)) + .5f) * cell;
                float time = ((k & (WaterTiles.Frames - 1)) + .5f) * tick;
                return WaterTiles.Chop(d * east + across * north, at, wind, time);
            }
            float Row(int j, int k) => Corner(a, j, k) * (1 - u) + Corner(a + 1, j, k) * u;
            float Slice(int k) => Row(b, k) * (1 - v) + Row(b + 1, k) * v;
            return Slice(c) * (1 - f) + Slice(c + 1) * f;
        }

        static Ride Support(Waters sea, in WildPose pose, float length, float seconds,
                            Point wind, float rain, in Water center)
        {
            float size = Waters.Size(rain), bed = center.Bed - Harbor.Sea;
            var swell = sea.Swell;
            Point crestway = swell.Way(pose.At);
            float Read(Point p)
            {
                var at = swell.At(p);
                var w = Swell.SwellWave(p.X, p.Z, seconds, at.Arrival, at.Depth, at.Open, size);
                // Solve backwards along the local wave direction to
                // the shoulder now under the shell. Six bisections
                // resolve a metre of drift to under a centimetre.
                // See LabyrinthSea.Crested.
                if (w.lean > 0 && w.wash < 1 && Abs(w.part) < .18f)
                {
                    float height = w.high * (1 - w.wash);
                    float upper = height * .30f * w.lean;
                    Point source = p - crestway * upper;
                    var incoming = swell.At(source);
                    float step = (at.Arrival - incoming.Arrival) / Swell.Period +
                                 Swell.SwellWander(source.X, source.Z, seconds) - Swell.SwellWander(p.X, p.Z, seconds);
                    float lo = w.part < 0 && w.part + step >= 0 ? -w.part / step : 0, hi = 1;
                    for (int i = 0; i < 6; ++i)
                    {
                        float u = .5f * (lo + hi);
                        float crest = Swell.SwellCrest(w.part + step * u, w.sharp, w.lean);
                        if (crest > u) lo = u;
                        else hi = u;
                    }
                    p -= crestway * (upper * .5f * (lo + hi));
                    at = swell.At(p);
                    w = Swell.SwellWave(p.X, p.Z, seconds, at.Arrival, at.Depth, at.Open, size);
                }
                float y = Swell.SwellLevel(w, w.part, at.Depth, at.Open, size, bed, Swell.Sheet);
                if (w.broken > 0 && w.part > -.09f && w.wash < 1)
                {
                    Point q = p - swell.Heading * (seconds * 1.6f);
                    float lump = Sin(q.X * 2.1f + 1.7f * Sin(q.Z * 1.3f)) * Sin(q.Z * 2.7f + 1.3f * Sin(q.X * 1.7f + seconds * 2.3f));
                    float tumble = w.broken * Rules.Ease((w.part + .09f) / .08f) * Exp(-9 * Max(0, w.part)) * (1 - w.wash);
                    y += lump * .24f * w.high * tumble;
                }
                return y + WindSea(p, at, wind, seconds);
            }

            // Near a steep wave the supporting slope spans a whole
            // animal. A short tangent to the crown misses the trough
            // immediately below its jaw and extended foreflippers.
            var here = swell.At(pose.At);
            var front = Swell.SwellWave(pose.At.X, pose.At.Z, seconds, here.Arrival, here.Depth, here.Open, size);
            float curl = front.lean * Rules.Ease((.14f - Abs(front.part)) / .085f);
            float along = (.26f + .19f * curl) * length;
            float across = (.22f + .34f * curl) * length;
            Point nose = pose.Forward * along, flank = pose.Forward.Right * across;
            float fore = Read(pose.At + nose), aft = Read(pose.At - nose);
            float right = Read(pose.At + flank), left = Read(pose.At - flank);
            float mid = Read(pose.At);
            float pitch = Atan((fore - aft) / (2 * along));
            float roll = Atan((left - right) / (2 * across));
            float spread = .25f * (fore + aft + right + left);
            float level = .72f * mid + .28f * spread;
            // The thrown lip can pass over the forward shoulder.
            // Follow the lower, load-bearing face when it breaks.
            float drop = Max(Abs(fore - aft), Abs(right - left));
            level -= curl * front.pitch * Max(.34f * (mid - spread), .15f * drop);
            return new Ride(level, Rules.Clamp(.78f * pitch, -.29f, .29f), Rules.Clamp(.78f * roll, -.24f, .24f));
        }
    }
}
