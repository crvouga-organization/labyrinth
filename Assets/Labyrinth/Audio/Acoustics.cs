using System;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;

namespace Labyrinth.Audio
{
    public enum Cue : byte
    {
        Foot, Wheel, Bell, Call, Bird, Mechanism, Latch, Lift, Discovery, Bank, Thrust
    }

    public enum Footing : byte { Earth, Timber, Stone, Grass, Water }

    // Snapshot on the main thread. The DSP thread never queries the chart,
    // camera, actor lists, or transforms.
    public readonly struct AcousticScene
    {
        public readonly Point Listener, Wind;
        public readonly float Y, Yaw, Rain, Cover, Surf, Harbor, Works, Shelter;
        public readonly bool Returning;

        public AcousticScene(Point listener, float y, float yaw, Point wind = default, float rain = 0,
                             float cover = 0, float surf = 0, float harbor = 0, float works = 0,
                             bool returning = false, float shelter = 0)
        {
            if (!listener.Finite || !wind.Finite || !Finite(y) || !Finite(yaw) ||
                !Finite(rain) || !Finite(cover) || !Finite(surf) || !Finite(harbor) ||
                !Finite(works) || !Finite(shelter)) throw new ArgumentException("Invalid listener");
            Listener = listener; Y = y; Yaw = yaw; Wind = wind;
            Rain = Clamp(rain, 0, 1); Cover = Clamp(cover, 0, 1); Surf = Clamp(surf, 0, 1);
            Harbor = Clamp(harbor, 0, 1); Works = Clamp(works, 0, 1);
            Returning = returning; Shelter = Clamp(shelter, 0, 1);
        }

        public static AcousticScene Observe(IIsland island, Point at, float y, float yaw,
                                            Point wind, float rain, bool returning, float shelter = 0)
        {
            var site = island.Sample(at);
            var port = island.Port;
            var ship = new Contracts.Harbor(port.Landing);
            float shore = MathF.Min(at.Distance(port.Landing), at.Distance(ship.Ship));
            float town = port.Abandoned ? 0 : 1 - Ease((at.Distance(port.Center) - 24) / 62);
            float home = MathF.Max(town, 1 - Ease((shore - 30) / 48));
            float works = 1 - Ease((at.Distance(island.Works.Entrance.Center) - 16) / 74);
            // Keep the open country quiet. The score may suggest looming walls,
            // never track an item or mark the coffer.
            float surf = MathF.Max(1 - Ease(shore / 43), Ease(site.Depth * 3) *
                (1 - Ease(MathF.Abs(y - site.Water) / 12)));
            return new AcousticScene(at, y, yaw, wind, rain, site.Cover, surf,
                                     home * (1 - works), works, returning, shelter);
        }
    }

    public readonly struct SoundContact
    {
        public readonly Cue Kind;
        public readonly Point At;
        public readonly float Y, Energy, Moisture, Obstruction;
        public readonly Footing Surface;
        public readonly GuardianKind Guardian;
        public readonly ulong Id;

        public SoundContact(Cue kind, Point at, float y, float energy = 1, ulong id = 0,
                            Footing surface = Footing.Earth, float moisture = 0, float obstruction = 0,
                            GuardianKind guardian = GuardianKind.None)
        {
            if (kind > Cue.Thrust || !at.Finite || !Finite(y) || !Finite(energy) || !Finite(moisture) ||
                !Finite(obstruction) || surface > Footing.Water) throw new ArgumentException("Invalid contact");
            if (guardian != GuardianKind.None && (kind != Cue.Call || guardian > GuardianKind.Orro))
                throw new ArgumentException("Invalid guardian call");
            Guardian = guardian;
            Kind = kind; At = at; Y = y; Energy = Clamp(energy, 0, 2); Id = id;
            Surface = surface; Moisture = Clamp(moisture, 0, 1); Obstruction = Clamp(obstruction, 0, 1);
        }

        public static SoundContact Step(Point at, float y, Footing surface, float pressure,
                                        float moisture, ulong id) =>
            new SoundContact(Cue.Foot, at, y, pressure, id, surface, moisture);

        internal float Distance(in AcousticScene scene)
        {
            float rise = Y - scene.Y;
            return MathF.Sqrt((At - scene.Listener).Squared + rise * rise);
        }

        internal float Gain(float distance)
        {
            float radius = Kind switch
            {
                Cue.Bell => 38, Cue.Mechanism => 16, Cue.Bank => 18, Cue.Latch => 15,
                Cue.Bird => 11, Cue.Call => 14, Cue.Wheel => 12, Cue.Foot => 3.4f, _ => 7
            };
            float d = distance / radius;
            return (1 - 0.77f * Obstruction) / (1 + d * d);
        }

        internal float Priority(float distance) => Energy * Gain(distance) * (Kind switch
        {
            Cue.Bank => 6, Cue.Lift or Cue.Thrust or Cue.Discovery => 3, Cue.Call or Cue.Latch => 2, _ => 1
        });

        // Bounded acoustic estimate, never used for collision, hearing AI or reach.
        // A direct authority measurement can be supplied instead via Obstruction.
        public SoundContact Screened(IIsland island, in AcousticScene scene)
        {
            Point path = At - scene.Listener;
            if (path.Squared < 1) return this;
            float blocked = Obstruction;
            Point ear = scene.Listener, tower = island.Port.Beacon;
            const float radius = QuayFitting.FoundationRadius;
            if (tower.X >= MathF.Min(At.X, ear.X) - radius && tower.X <= MathF.Max(At.X, ear.X) + radius &&
                tower.Z >= MathF.Min(At.Z, ear.Z) - radius && tower.Z <= MathF.Max(At.Z, ear.Z) + radius &&
                QuayFitting.Light(island).Blocks(ear, scene.Y, At, Y, 0, 0))
                blocked += (1 - blocked) * .78f;
            if (QuayFitting.Cask(island.Port.Landing).Blocks(ear, scene.Y, At, Y, 0, 0))
                blocked += (1 - blocked) * .43f;
            var rails = new BridgeRails(island.Port.Bridge);
            if (rails.Blocks(island, ear, scene.Y, At, Y, 0, 0))
                blocked += (1 - blocked) * .16f;
            // One narrow timber screen even along a row of posts.
            if (QuayFitting.NearPier(island.Port.Landing, ear, At, 0))
                for (int i = 0; i < QuayFitting.PierParts; ++i)
                {
                    if (!QuayFitting.Timber(island, i).Blocks(ear, scene.Y, At, Y, 0, 0)) continue;
                    blocked += (1 - blocked) * .16f;
                    break;
                }
            // A step radiates from the upper face. Keep the source just
            // outside the wood so it cannot screen its own direct sound.
            float sourceY = Kind == Cue.Foot && Surface == Footing.Timber ? Y + .01f : Y;
            if (IslandRelief.For(island).TimberBlocks(ear, scene.Y, At, sourceY, 0, 0))
                blocked += (1 - blocked) * .16f;
            blocked += (1 - blocked) * ShaftScreen(island, scene);
            var walls = island.FittedWalls();
            for (int i = 0; i < walls.Count && blocked < 0.98f; ++i)
            {
                // The vibrating leaf is itself audible on both sides.
                if ((Kind == Cue.Mechanism || Kind == Cue.Latch) && walls[i].Contains(At)) continue;
                if (Crosses(walls[i], scene.Listener, scene.Y, path, Y))
                    blocked += (1 - blocked) * 0.78f;
            }
            var plots = island.Plots;
            for (int i = 0; i < plots.Count && blocked < 0.98f; ++i)
            {
                var wall = plots[i].Walls;
                if (!Crosses(wall, scene.Listener, scene.Y, path, Y)) continue;
                // The charter gives occupied plots the resident's index.
                // A ray through the entire lot must clear both faces.
                if (Interior.TryGet(island, i, out var room) &&
                    Open(room, wall, scene.Listener, scene.Y, At, Y) &&
                    Open(room, wall, At, Y, scene.Listener, scene.Y)) continue;
                blocked += (1 - blocked) * 0.63f;
            }
            if (blocked < 0.98f && Wellhead.Screens(island, scene.Listener, scene.Y, At, Y))
                blocked += (1 - blocked) * 0.78f;
            int steps = Math.Min(32, (int)(path.Length * 0.5f));
            for (int i = 1; i < steps; ++i)
            {
                float t = (float)i / steps;
                if (island.Sample(scene.Listener + path * t).Y > scene.Y + (Y - scene.Y) * t + 0.18f)
                {
                    blocked += (1 - blocked) * 0.75f;
                    break;
                }
            }
            return new SoundContact(Kind, At, Y, Energy, Id, Surface, Moisture, blocked, Guardian);
        }

        // Check both edges of a reveal. A grazing ray through the
        // centre can still cross a jamb, sill or the underside of a beam.
        static bool Open(in Interior room, Block wall, Point from, float y, Point to, float endY)
        {
            if (wall.Contains(from)) return true;
            bool Through(Point at, Point normal, float half, float front, float rear, float low, float high)
            {
                float distance = (from - at).Dot(normal);
                float run = (from - to).Dot(normal);
                bool Clear(float t)
                {
                    float h = y + (endY - y) * t;
                    return h > low && h < high &&
                        MathF.Abs((from - at + (to - from) * t).Dot(normal.Right)) < half;
                }
                // A footstep can originate exactly on the sill. At
                // survey coordinates float rounding is below .1 mm.
                if (distance < -.0001f) return false;
                if (run <= 0) return distance <= .0001f && Clear(0);
                if (distance > run + .0001f) return false;
                return Clear(MathF.Max(0, (distance - front) / run)) &&
                       Clear(MathF.Min(1, (distance + rear) / run));
            }
            return Through(room.Door, room.Outward, Interior.HalfOpening, Interior.HalfJambDepth,
                           Interior.HalfJambDepth, room.Sill, room.Lintel) ||
                   Through(room.Window, -room.Bench.Face, Interior.WindowWidth * .5f, 0,
                           Interior.WallThickness, room.WindowFoot, room.WindowHead);
        }

        // One partial screen, even at a joint. The open wheel screens
        // like a bearing, and its own paddle is audible from either bank.
        float ShaftScreen(IIsland island, in AcousticScene scene)
        {
            if (Kind == Cue.Wheel || !(island is ISettlement town)) return 0;
            var d = town.Drive;
            Point ear = scene.Listener;
            float left = MathF.Min(ear.Z, At.Z) - d.Center.Z;
            float right = MathF.Max(ear.Z, At.Z) - d.Center.Z;
            if (!(d.Radius > 0) || left > d.Radius || right < -d.Radius) return 0;
            if (MillShaft.Wheel(d).Crosses(ear, scene.Y, At, Y, 0, 0)) return MillShaft.HalfWidth;
            if (left > MillShaft.HalfWidth || right < -MillShaft.HalfWidth) return 0;
            var shaft = MillShaft.For(town);
            if (!shaft.Connected) return 0;
            // Approximate coverage as diameter divided by a two-metre span.
            if (shaft.Bearing && shaft.Pedestal.Crosses(ear, scene.Y, At, Y, 0, 0)) return MillShaft.HalfWidth;
            if (shaft.Sleeve.Crosses(ear, scene.Y, At, Y, 0, 0)) return MillShaft.SleeveRadius;
            return shaft.Timber.Crosses(ear, scene.Y, At, Y, 0, 0) ? MillShaft.Radius : 0;
        }

        static bool Crosses(Block wall, Point from, float y, Point path, float endY)
        {
            if (wall.Top <= MathF.Min(y, endY) || wall.Contains(from) && wall.Contains(from + path)) return false;
            float a = 0, b = 1;
            Point delta = wall.Center - from;
            return Clip(delta.X, wall.Half.X, path.X, ref a, ref b) &&
                   Clip(delta.Z, wall.Half.Z, path.Z, ref a, ref b) &&
                   wall.Top > y + (endY - y) * (endY > y ? a : b);
        }

        static bool Clip(float distance, float half, float along, ref float a, ref float b)
        {
            if (MathF.Abs(along) < 0.0001f) return MathF.Abs(distance) <= half;
            float start = (distance - half) / along, end = (distance + half) / along;
            a = MathF.Max(a, MathF.Min(start, end));
            b = MathF.Min(b, MathF.Max(start, end));
            return a <= b;
        }
    }

    // Each value is kept per source. Observe only new published snapshots.
    // A join, reload, correction, duplicate or long gap cannot replay old work.
    public struct GateSound
    {
        bool ready, caught;
        ulong previous;
        float height;
        int direction;

        public bool Observe(ulong tick, Portal gate, float lift, bool latched, out SoundContact sound)
        {
            sound = default;
            if (ready && tick == previous) return false;
            bool linked = ready && tick > previous && tick - previous <= Hz / 4;
            bool latch = latched && !caught;
            float change = lift - height;
            bool tooth = MathF.Floor(lift * 4) != MathF.Floor(height * 4);
            float speed = linked ? MathF.Abs(change) * Hz / (tick - previous) : 0;
            int sign = speed > 0.03f ? Math.Sign(change) : 0;
            bool started = sign != 0 && sign != direction;
            direction = sign;
            previous = tick; height = lift; caught = latched; ready = true;
            if (!linked || !(latch || started || (tooth && speed > 0.015f))) return false;
            sound = new SoundContact(latch ? Cue.Latch : Cue.Mechanism, gate.Center,
                gate.Base + lift + 0.27f, latch ? 1 : Clamp(speed * 0.45f, 0.18f, 1), tick);
            return true;
        }
    }

    public struct WheelSound
    {
        bool ready;
        ulong previous;
        double angle;

        // For a horizontal waterline the entry angle follows from the dip.
        public bool Observe(ulong tick, Point center, float axle, Point axis, float radius,
                            float immersion, int paddles, double radians, out SoundContact sound) =>
            Observe(tick, center, axle, axis, radius, immersion, paddles, radians,
                    MathF.Acos(Clamp(1 - immersion / radius, -1, 1)), out sound);

        // Use the same signed, unwrapped angle as the wheel. At zero one
        // blade points down. A sloping millrace supplies its own entry angle.
        public bool Observe(ulong tick, Point center, float axle, Point axis, float radius,
                            float immersion, int paddles, double radians, float entry, out SoundContact sound)
        {
            sound = default;
            if (!(radius > 0 && paddles > 0 && MathF.Abs(axis.Length - 1) < 0.001f) ||
                !Finite(entry) || !Finite(immersion) || double.IsNaN(radians) || double.IsInfinity(radians))
                throw new ArgumentException("Invalid paddle geometry");
            if (ready && tick == previous) return false;
            double before = angle, delta = radians - before;
            bool linked = ready && tick > previous && tick - previous <= Hz / 4;
            float speed = linked ? (float)Math.Abs(delta) * radius * Hz / (tick - previous) : 0;
            angle = radians; previous = tick; ready = true;
            if (!linked || speed < 0.01f || entry <= 0 || entry >= MathF.PI) return false;
            double pitch = 2 * MathF.PI / paddles;
            int sign = Math.Sign(delta);
            if (Math.Floor((sign * before + entry) / pitch) ==
                Math.Floor((sign * radians + entry) / pitch)) return false;
            Point at = center - axis.Right * ((float)Math.Sin(entry) * sign * radius);
            sound = new SoundContact(Cue.Wheel, at, axle - radius * MathF.Cos(entry),
                Clamp(speed * MathF.Sqrt(MathF.Max(0, immersion) / radius), 0.1f, 1.5f), tick, Footing.Water, 1);
            return true;
        }
    }
}
