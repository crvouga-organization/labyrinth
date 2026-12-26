using System;
using Labyrinth.Contracts;
using static Labyrinth.Contracts.Rules;

namespace Labyrinth.Audio
{
    public enum Cue : byte
    {
        Foot, Wheel, Bell, Call, Bird, Mechanism, Latch, Lift, Discovery, Bank, Thrust,
        // Runs, synthesized. A blow, a throat, a small bell, fire, snapped iron, the maze stirring.
        Hit, Growl, Chime, Burst, Break, Wake,
        // An animal responding to its surroundings. Tone identifies the throat.
        Beast, Sheave, Oar, Rooting, Blade, Wing
    }

    public enum Footing : byte { Earth, Timber, Stone, Grass, Water }

    // Snapshot on the main thread. The DSP thread never queries the chart,
    // camera, actor lists, or transforms.
    public readonly struct AcousticScene
    {
        public readonly Point Listener, Wind;
        public readonly float Y, Yaw, Rain, Cover, Surf, Harbor, Works, Shelter;
        public readonly bool Returning;
        public readonly AreaKind Area;      // the part of the maze around the listener
        public readonly float Surge;        // how near the flood under it is
        public readonly float Song, Dark;   // crickets and birds about, and which of them

        internal readonly float Race, RacePan;
        internal readonly float Wings, WingPan;

        // The eye already resolved distance and the number of airborne
        // workers. Keep the bearing of the strongest individual contributor.
        AcousticScene(in AcousticScene scene, Point source, float height, float pressure)
        {
            this = scene;
            Point path = source - Listener;
            float y = height - Y;
            Wings = Clamp(pressure, 0, 1) * (1 - .9f * Shelter);
            WingPan = path.Dot(Point.Forward(Yaw).Right) / MathF.Sqrt(.05f + path.Squared + y * y);
        }

        public AcousticScene WithWings(Point source, float height, float pressure) =>
            new AcousticScene(this, source, height, pressure);

        // The entry strike is already a timed wheel contact. The continuous
        // wash comes from the opposite crossing, where each paddle drains.
        AcousticScene(in AcousticScene scene, in MillDrive drive)
        {
            this = scene;
            if (drive.Exit <= 0 || drive.Entry <= 0) return;
            float run = Math.Sign(drive.Flow.Z) * drive.Radius * MathF.Sin(drive.Exit);
            Point path = drive.Center + new Point(0, run) - Listener;
            float rise = drive.Axle - drive.Radius * MathF.Cos(drive.Exit) - Y;
            float squared = path.Squared + rise * rise;
            if (squared >= 24 * 24) return;
            // Rim speed (m/s) times wetted width (m) approximates swept
            // area per second. Cross-current does no work on the paddles.
            float swept = MathF.Abs(drive.RadiansPerSecond) * drive.Radius * 2 * drive.HalfSpan;
            Race = MathF.Sqrt(Clamp(swept, 0, 1)) * (1 - Ease(squared / (24 * 24))) /
                   (1 + squared / 36);
            RacePan = path.Dot(Point.Forward(Yaw).Right) / MathF.Sqrt(1 + squared);
        }

        public AcousticScene(Point listener, float y, float yaw, Point wind = default, float rain = 0,
                             float cover = 0, float surf = 0, float harbor = 0, float works = 0,
                             bool returning = false, float shelter = 0, AreaKind area = AreaKind.None, float surge = 0,
                             float song = 0, float dark = 0)
        {
            if (!listener.Finite || !wind.Finite || !Finite(y) || !Finite(yaw) ||
                !Finite(rain) || !Finite(cover) || !Finite(surf) || !Finite(harbor) ||
                !Finite(works) || !Finite(shelter) || !Finite(song) || !Finite(dark)) throw new ArgumentException("Invalid listener");
            Race = RacePan = Wings = WingPan = 0;
            Listener = listener; Y = y; Yaw = yaw; Wind = wind;
            Rain = Clamp(rain, 0, 1); Cover = Clamp(cover, 0, 1); Surf = Clamp(surf, 0, 1);
            Harbor = Clamp(harbor, 0, 1); Works = Clamp(works, 0, 1);
            Returning = returning; Shelter = Clamp(shelter, 0, 1);
            Area = area < AreaKind.Count ? area : AreaKind.None; Surge = Clamp(surge, 0, 1);
            Song = Clamp(song, 0, 1); Dark = Clamp(dark, 0, 1);
        }

        public static AcousticScene Observe(IIsland island, Point at, float y, float yaw,
                                            Point wind, float rain, bool returning, float shelter = 0,
                                            AreaKind area = AreaKind.None, float surge = 0, float song = 0, float dark = 0)
        {
            var site = island.Sample(at);
            var port = island.Port;
            var ship = port.Harbor;
            Point local = at - ship.Ship;
            if (ShipLayout.Inside(local, y) && !ShipLayout.InHatch(local)) shelter = 1;
            if (ShipLayout.InCabin(local) && y >= Contracts.Harbor.Deck)
            {
                var parts = ShipLayout.Pieces;
                for (int i = 0; i < parts.Count; ++i)
                    if (parts[i].Kind == ShipLayout.Part.Roof && y < Contracts.Harbor.Deck + parts[i].Bottom)
                    {
                        shelter = 1;
                        break;
                    }
            }
            for (int i = 0; i < ship.Wharf.Count; i++)
            {
                var room = ship.Wharf.House(ship, i);
                if (room.Roof(at) && y < Contracts.Harbor.Deck + room.Eaves) shelter = 1;
            }
            float shore = MathF.Min(at.Distance(port.Landing), at.Distance(ship.Ship));
            float town = port.Abandoned ? 0 : 1 - Ease((at.Distance(port.Center) - 24) / 62);
            float home = MathF.Max(town, 1 - Ease((shore - 30) / 48));
            float works = 1 - Ease((at.Distance(island.Works.Entrance.Center) - 16) / 74);
            // Keep the open country quiet. The score may suggest looming walls,
            // never track an item or mark the coffer.
            float surf = MathF.Max(1 - Ease(shore / 43), Ease(site.Depth * 3) *
                (1 - Ease(MathF.Abs(y - site.Water) / 12)));
            var scene = new AcousticScene(at, y, yaw, wind, rain, site.Cover, surf,
                                     home * (1 - works), works, returning, shelter, area, surge,
                                     song * Ease(site.Cover * 2.5f), dark);
            return island is ISettlement settlement ? new AcousticScene(scene, settlement.Drive) : scene;
        }
    }

    public readonly struct SoundContact
    {
        public readonly Cue Kind;
        public readonly Point At;
        public readonly float Y, Energy, Moisture, Obstruction;
        public readonly Footing Surface;
        public readonly GuardianKind Guardian;
        public readonly HumanCall Speech;
        public readonly ulong Id;
        public readonly byte Tone; // which bell, or how large a throat

        public SoundContact(Cue kind, Point at, float y, float energy = 1, ulong id = 0,
                            Footing surface = Footing.Earth, float moisture = 0, float obstruction = 0,
                            GuardianKind guardian = GuardianKind.None, byte tone = 0, HumanCall speech = default)
        {
            Tone = tone;
            if (kind > Cue.Wing || !at.Finite || !Finite(y) || !Finite(energy) || !Finite(moisture) ||
                !Finite(obstruction) || surface > Footing.Water) throw new ArgumentException("Invalid contact");
            if (guardian != GuardianKind.None && (kind != Cue.Call || guardian > GuardianKind.Orro))
                throw new ArgumentException("Invalid guardian call");
            if (speech.Speaker != 0 && (kind != Cue.Call || guardian != GuardianKind.None))
                throw new ArgumentException("Invalid speaker");
            Speech = speech;
            Guardian = guardian;
            Kind = kind; At = at; Y = y; Energy = Clamp(energy, 0, 2); Id = id;
            Surface = surface; Moisture = Clamp(moisture, 0, 1); Obstruction = Clamp(obstruction, 0, 1);
        }

        public static SoundContact Step(Point at, float y, Footing surface, float pressure,
                                        float moisture, ulong id) =>
            new SoundContact(Cue.Foot, at, y, pressure, id, surface, moisture);

        internal const byte Bristle = 4;
        public static SoundContact Grunt(Point at, float y, ulong id) =>
            new SoundContact(Cue.Beast, at, y, .88f, id, tone: Bristle);

        internal const byte Scratching = 4, Chattering = 5;
        public static SoundContact Rat(Point at, float y, bool coiled, float loudness, ulong id) =>
            new SoundContact(Cue.Growl, at, y, .68f + .65f * loudness, id,
                tone: coiled ? Chattering : Scratching);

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
                Cue.Bird => 11, Cue.Call => 14, Cue.Wheel => 12, Cue.Foot => 3.4f,
                Cue.Growl => 13, Cue.Chime => 24, Cue.Burst => 20, Cue.Wake => 90,
                Cue.Beast => Tone == 3 ? 6 : Tone == Bristle ? 9 : 19,
                Cue.Sheave => 9, Cue.Oar => 8, Cue.Rooting => 3,
                Cue.Blade => 8, Cue.Wing => 2.6f, _ => 7
            };
            float d = distance / radius;
            return (1 - 0.77f * Obstruction) / (1 + d * d);
        }

        internal float Priority(float distance) => Energy * Gain(distance) * (Kind switch
        {
            Cue.Bank or Cue.Wake => 6, Cue.Growl => 5, Cue.Hit or Cue.Burst or Cue.Chime => 4, Cue.Lift or Cue.Thrust or Cue.Discovery => 3, Cue.Call or Cue.Latch => 2, _ => 1
        });

        // Bounded acoustic estimate, never used for collision, hearing AI or reach.
        // A direct authority measurement can be supplied instead via Obstruction.
        public SoundContact Screened(IIsland island, in AcousticScene scene)
        {
            Point path = At - scene.Listener;
            Point ear = scene.Listener, tower = island.Port.Beacon;
            // Test the deck even for a caller directly below the listener.
            // Lift the point of radiation just clear of its supporting board.
            float sourceY = Kind == Cue.Foot && Surface == Footing.Timber ? Y + .01f : Y;
            bool partition = ShipScreen(island.Port.Harbor.Ship, ear, scene.Y, path, sourceY);
            if (path.Squared + (scene.Y - sourceY) * (scene.Y - sourceY) < 1 && !partition) return this;
            float blocked = Obstruction;
            if (partition) blocked += (1 - blocked) * .63f;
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
            if (QuayFitting.NearPier(island.Port.Harbor, ear, At, 0))
                for (int i = 0; i < island.Port.Harbor.PierParts; ++i)
                {
                    if (!QuayFitting.Timber(island, i).Blocks(ear, scene.Y, At, Y, 0, 0)) continue;
                    blocked += (1 - blocked) * .16f;
                    break;
                }
            var harbor = island.Port.Harbor;
            for (int i = 0; i < harbor.Wharf.Count; i++)
            {
                var house = harbor.Wharf.House(harbor, i);
                var slab = house.Floor;
                if (MathF.Max(ear.X, At.X) < slab.Center.X - slab.Half.X ||
                    MathF.Min(ear.X, At.X) > slab.Center.X + slab.Half.X ||
                    MathF.Max(ear.Z, At.Z) < slab.Center.Z - slab.Half.Z - (house.TakingIn ? PierHouse.Overhang : 0) ||
                    MathF.Min(ear.Z, At.Z) > slab.Center.Z + slab.Half.Z) continue;
                for (int j = 0; j < house.Parts; j++)
                {
                    var (box, bottom) = house.Part(j);
                    if (!new MillPart(box, bottom).Crosses(ear, scene.Y, At, sourceY, 0, 0)) continue;
                    blocked += (1 - blocked) * .48f;
                    break;
                }
            }
            if (IslandRelief.For(island).TimberBlocks(ear, scene.Y, At, sourceY, 0, 0) ||
                island.EntranceShelter()?.Crosses(ear, scene.Y, At, sourceY) == true)
                blocked += (1 - blocked) * .16f;
            blocked += (1 - blocked) * ShaftScreen(island, scene);
            var walls = island.FittedWalls();
            for (int i = 0; i < walls.Count && blocked < 0.98f; ++i)
            {
                // The vibrating leaf is itself audible on both sides.
                if ((Kind == Cue.Mechanism || Kind == Cue.Latch) && walls[i].Contains(At)) continue;
                var crown = walls.Profile(i);
                for (int k = 0; k <= crown.Steps; ++k)
                {
                    if (!Crosses(crown.Course(k), scene.Listener, scene.Y, path, Y)) continue;
                    blocked += (1 - blocked) * 0.78f;
                    break;
                }
            }
            var plots = island.Plots;
            for (int i = 0; i < plots.Count && blocked < 0.98f; ++i)
            {
                var wall = plots[i].Walls;
                // A footfall in the sleeping gallery passes through
                // timber to the room below, or clearly over the rail.
                if (plots[i].Use == Trade.Inn && wall.Contains(scene.Listener) && wall.Contains(At) &&
                    Interior.Shell(island, plots[i], out var hall) && hall.Loft.Built &&
                    hall.Loft.Screens(scene.Listener, scene.Y, At, sourceY))
                    blocked += (1 - blocked) * .43f;
                if (!Crosses(wall, scene.Listener, scene.Y, path, Y)) continue;
                // A ray through the entire lot must clear both faces.
                if (Interior.Shell(island, plots[i], out var room) &&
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
            return new SoundContact(Kind, At, Y, Energy, Id, Surface, Moisture, blocked, Guardian, Tone, Speech);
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
                   room.Furnished && Through(room.Window, -room.Bench.Face, Interior.WindowWidth * .5f, 0,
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
            float half = MathF.Max(d.Radius, GristMill.Largest);
            if (!(d.Radius > 0) || left > half || right < -half) return 0;
            if (MillShaft.Wheel(d).Crosses(ear, scene.Y, At, Y, 0, 0)) return MillShaft.HalfWidth;
            if (left > GristMill.Largest || right < -GristMill.Largest) return 0;
            var shaft = MillShaft.For(town);
            if (!shaft.Connected) return 0;
            // Approximate coverage as diameter divided by a two-metre span.
            if (shaft.Grist.Screens(ear, scene.Y, At, Y)) return GristMill.Half;
            if (shaft.Bearing && shaft.Pedestal.Crosses(ear, scene.Y, At, Y, 0, 0)) return MillShaft.HalfWidth;
            if (shaft.Sleeve.Crosses(ear, scene.Y, At, Y, 0, 0)) return MillShaft.SleeveRadius;
            return shaft.Timber.Crosses(ear, scene.Y, At, Y, 0, 0) ? MillShaft.Radius : 0;
        }

        // One timber partition at most. Clip all three axes against the
        // actual panels so the companionway, door and bulkhead stay open.
        static bool ShipScreen(Point ship, Point ear, float y, Point path, float sourceY)
        {
            Point local = ear - ship;
            float start = 0, end = 1;
            if (!Clip(-local.X, ShipLayout.HalfDeck, path.X, ref start, ref end) ||
                !Clip(-local.Z, Harbor.ShipHalfLength, path.Z, ref start, ref end)) return false;
            var pieces = ShipLayout.Pieces;
            for (int i = 0; i < pieces.Count; ++i)
            {
                var piece = pieces[i];
                if (piece.Kind != ShipLayout.Part.Deck && piece.Kind != ShipLayout.Part.Cabin &&
                    piece.Kind != ShipLayout.Part.Roof && piece.Kind != ShipLayout.Part.Bulkhead &&
                    piece.Kind != ShipLayout.Part.Lining) continue;
                float a = start, b = end;
                Point delta = piece.Center - local;
                if (Clip(delta.X, piece.Half.X, path.X, ref a, ref b) &&
                    Clip(delta.Z, piece.Half.Z, path.Z, ref a, ref b) &&
                    Clip(Harbor.Deck + (piece.Top + piece.Bottom) * .5f - y,
                         (piece.Top - piece.Bottom) * .5f, sourceY - y, ref a, ref b)) return true;
            }
            return false;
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

    // The workshop also builds the audio recipes. Pass only the measured
    // inputs here so it need not depend on the player's snapshot types.
    public readonly struct MechanismHit
    {
        public readonly ulong Tick, Sequence;
        public readonly int Source;
        public readonly Point At;
        public readonly float Loudness;

        public MechanismHit(ulong tick, ulong sequence, int source, Point at, float loudness)
        {
            Tick = tick; Sequence = sequence; Source = source; At = at; Loudness = loudness;
        }
    }

    // PlayContact preserves site, seat, tick and sequence, but folds the
    // different stop and motion events into Mechanism. Only a strike at this
    // exact opening counts. There is no "caught" state in PlaySnapshot.
    public struct GateSound
    {
        readonly float travel, tie, depth;
        bool ready, caught, struck;
        ulong previous, lastStrike;
        float height;
        int direction;

        public GateSound(float drumRadius, float lowerTie, float sillDepth)
        {
            this = default;
            travel = MathF.PI * drumRadius;
            tie = lowerTie;
            depth = sillDepth;
        }

        public bool Strike(in MechanismHit cause, Portal gate, float lift, out SoundContact sound)
        {
            sound = default;
            if (cause.Source >= 0 || !cause.At.Equals(gate.Center)) return false;
            // Two contacts on one tick (e.g. catch and stop) excite the
            // iron over the body. Reduce overlapping blows on a running rack.
            bool pair = struck && cause.Tick == lastStrike;
            bool close = struck && cause.Tick > lastStrike && cause.Tick - lastStrike <= Hz / 8;
            struck = true;
            lastStrike = cause.Tick;
            sound = new SoundContact(pair ? Cue.Latch : Cue.Mechanism, cause.At, gate.Base + lift + tie,
                cause.Loudness * (pair ? .89f : close ? .38f : 1), cause.Sequence);
            return true;
        }

        public bool Observe(ulong tick, Portal gate, float lift, bool latched, out SoundContact sound) =>
            Observe(tick, gate, lift, latched, out sound, out _);

        // The two live parts of a line wind one full turn per pi radii
        // of lift. The keyed shaft loads the same bearing once per turn.
        public bool Observe(ulong tick, Portal gate, float lift, bool latched,
                            out SoundContact sound, out SoundContact splash)
        {
            sound = splash = default;
            if (ready && tick == previous) return false;
            bool linked = ready && tick > previous && tick - previous <= Hz / 4;
            if (ready && tick < previous) struck = false;
            // A guest update may include several ticks. An ordered hit
            // inside that interval already accounts for the motion onset.
            bool audible = struck && lastStrike > previous && lastStrike <= tick;
            float change = lift - height;
            float speed = linked ? MathF.Abs(change) * Hz / (tick - previous) : 0;
            int sign = speed > .03f && speed < 9 ? Math.Sign(change) : 0;
            bool latch = latched && !caught;
            bool roll = sign != 0 && (sign != direction || travel > 0 &&
                MathF.Floor(lift / travel) != MathF.Floor(height / travel));
            // One entry or exit of the shoe through the charted surface.
            // Use the timber paddle strike, with less spray on lifting.
            if (sign != 0 && depth > 0 && (height < depth) != (lift < depth))
                splash = new SoundContact(Cue.Wheel, gate.Center, gate.Base + depth,
                    Clamp(speed * (sign > 0 ? .16f : .26f), .12f, .63f), tick);
            direction = sign;
            previous = tick; height = lift; caught = latched; ready = true;
            if (!linked || !(latch || roll) || audible) return false;
            sound = new SoundContact(latch ? Cue.Latch : Cue.Mechanism, gate.Center,
                gate.Base + lift + tie, latch ? 1 : Clamp(.12f + speed * .2f, .16f, .65f), tick);
            return true;
        }
    }

    // The opposed keys come under load at the vertical. Both ends of
    // the line see the same travel. Their sounds take different paths.
    public struct TransferSound
    {
        bool ready;
        ulong previous;
        float length;

        public bool Observe(ulong tick, float payout, float radius, out float strength)
        {
            strength = 0;
            if (ready && tick == previous) return false;
            bool linked = ready && tick > previous && tick - previous <= Hz / 4;
            float speed = linked ? MathF.Abs(payout - length) * Hz / (tick - previous) : 0;
            float pitch = radius * MathF.PI;
            bool crossed = pitch > 0 && MathF.Floor(payout / pitch + .5f) != MathF.Floor(length / pitch + .5f);
            previous = tick; length = payout; ready = true;
            if (!crossed || speed < .03f || speed > 9) return false;
            strength = Clamp(.24f + speed * .23f, .26f, .85f);
            return true;
        }
    }

    // The plates stay level. A change of support strikes the timber there,
    // while a sliding sole loads the cross ties along the actual runner.
    public struct BearingSound
    {
        readonly Works works;
        readonly Point axis;
        readonly float panY, plateY, pivotY, length, pitch;
        bool ready;
        ulong previous;
        float position;
        int direction;

        public BearingSound(in Works site, float plateBed, float pivot, int sleepers)
        {
            this = default;
            works = site;
            panY = site.Lock.Base + Foundations.Lip;
            plateY = plateBed + Foundations.Lip;
            pivotY = pivot;
            Point rail = site.Pan - site.Ballast;
            axis = rail.Unit;
            length = Foundations.RunnerLength(rail.Length);
            pitch = length > 0 && sleepers > 0 ? length / sleepers : 0;
        }

        static bool On(Point p, float half) => MathF.Abs(p.X) <= half && MathF.Abs(p.Z) <= half;

        public bool Timber(Point at, float y)
        {
            if (MathF.Abs(y - plateY) < .03f && On(at - works.Plate, Foundations.PlateHalf)) return true;
            if (MathF.Abs(y - panY) >= .03f) return false;
            Point span = works.Pan - at;
            float along = span.Dot(axis) - Foundations.PanHalf;
            return On(span, Foundations.PanHalf) ||
                along >= 0 && along <= length && MathF.Abs(span.Dot(axis.Right)) <= Foundations.RunnerHalf;
        }

        public bool Strike(in MechanismHit cause, out SoundContact sound)
        {
            sound = default;
            bool pivot = cause.Source >= 0 && cause.At.Equals(works.Latch);
            bool pan = cause.Source < 0 && cause.At.Equals(works.Pan);
            if (!pivot && !pan && !(cause.Source < 0 && cause.At.Equals(works.Plate))) return false;
            // Thrust is the short wood-and-load transient in ContactTimbres.
            sound = new SoundContact(pivot ? Cue.Latch : Cue.Thrust, cause.At,
                pivot ? pivotY : pan ? panY : plateY, cause.Loudness, cause.Sequence);
            return true;
        }

        public bool Slide(ulong tick, Point center, float bottom, bool visible, out SoundContact sound)
        {
            sound = default;
            if (ready && tick == previous) return false;
            Point to = works.Pan - center;
            bool seated = visible && MathF.Abs(bottom - panY) < .018f &&
                MathF.Abs(to.Dot(axis.Right)) <= Foundations.RunnerHalf - Foundations.BallastHalf;
            float along = length + Foundations.PanHalf - to.Dot(axis);
            bool linked = ready && seated && tick > previous && tick - previous <= Hz / 4;
            float speed = linked ? (along - position) * Hz / (tick - previous) : 0;
            int sign = MathF.Abs(speed) > .05f && MathF.Abs(speed) < 9 ? Math.Sign(speed) : 0;
            // A sleeper is unloaded when the trailing end passes its centre.
            // The pan carries the whole load after the last tie clears.
            float edge = sign * Foundations.BallastHalf;
            float index = pitch > 0 ? MathF.Floor((along - edge) / pitch + .5f) : 0;
            bool crossed = pitch > 0 && index != MathF.Floor((position - edge) / pitch + .5f);
            float tie = (index - sign * .5f) * pitch;
            bool onRail = along >= 0 && along - Foundations.BallastHalf < length;
            bool start = onRail && sign != direction;
            previous = tick; ready = seated; position = along; direction = sign;
            if (sign == 0 || pitch <= 0 || !start && (!crossed || tie < 0 || tie > length)) return false;
            float distance = start ? MathF.Min(along, length) : tie;
            Point at = works.Pan - axis * (Foundations.PanHalf + length - distance);
            sound = new SoundContact(Cue.Mechanism, at, panY, Clamp(MathF.Abs(speed)*.1f, .13f, .43f), tick);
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
