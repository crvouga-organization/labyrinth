using System;
using System.Collections.Generic;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // Persistent logical identities. Entity indices and solver contact IDs never escape a world.
    public enum BodyId : byte { Seat0, Seat1, Seat2, Seat3, Tideglass, Barrel, Ballast, Grazer, Hunter, Count }
    public enum DoorId : byte { Entrance, Lock, Shortcut, Sluice, Count }

    [Flags]
    public enum Support : ushort
    {
        None = 0, Ground = 1, Ship = 2, Boat = 4, Pier = 8, Bridge = 16, Cradle = 32,
        Pan = 64, Plate = 128, Chest = 256, Other = 512
    }

    // The reference point of every upright body is the centre of its footprint.
    public readonly struct Body
    {
        public readonly Point Position, Velocity;
        public readonly float Y, Vertical, Yaw;
        public readonly Support Support;
        public readonly bool Active;

        public Body(Point position, float y, float yaw = 0, Point velocity = default,
                    float vertical = 0, Support support = Support.None, bool active = true)
        {
            Position = position; Y = y; Yaw = yaw; Velocity = velocity; Vertical = vertical;
            Support = support; Active = active;
        }

        public bool On(Support surface) => (Support & surface) != 0;
        public bool Moving => Velocity.Squared > 0.14f * 0.14f;
        internal bool Finite => Position.Finite && Velocity.Finite && Rules.Finite(Y) &&
            Rules.Finite(Vertical) && Rules.Finite(Yaw);
    }

    public readonly struct BodyDrive
    {
        public readonly Body Start;
        public readonly float Kg, Radius, Height;
        public readonly Point Velocity;
        public readonly float Vertical;
        public readonly bool Fixed;

        internal BodyDrive(Body start, float kg, float radius, float height,
                           Point velocity, float vertical, bool fixedBody = false)
        {
            Start = start; Kg = kg; Radius = radius; Height = height;
            Velocity = velocity; Vertical = vertical; Fixed = fixedBody;
        }
    }

    public readonly struct Shutter
    {
        // Bottom clearance, vertical speed, hard stop and last measured support in m, m/s, m and kg.
        public readonly float Lift, Speed, Stop, Load;
        public Shutter(float lift, float speed = 0, float stop = 0, float load = 0)
        {
            Lift = lift; Speed = speed; Stop = stop; Load = load;
        }
    }

    public readonly struct Guide
    {
        public readonly Portal Opening;
        public readonly float Lift, Minimum, Maximum, Height, Depth, InertiaKg, Velocity;
        internal Guide(Portal opening, Shutter from, float maximum, GateSize size,
                       float inertiaKg, float velocity)
        {
            Opening = opening; Lift = from.Lift; Minimum = from.Stop; Maximum = maximum;
            Height = size.Height; Depth = 2 * size.HalfDepth; InertiaKg = inertiaKg; Velocity = velocity;
        }
    }

    // Inputs to a *single* fixed solve. The buffers are borrowed for this call only.
    public sealed class MotionFrame
    {
        internal readonly BodyDrive[] Bodies = new BodyDrive[(int)BodyId.Count];
        internal readonly Guide[] Guides = new Guide[(int)DoorId.Count];
        public BodyDrive this[BodyId id] => Bodies[(int)id];
        public Guide this[DoorId id] => Guides[(int)id];
        // The trees of this run, or null where only the surveyed stems block.
        public Woods Woods { get; internal set; }
        public BoatPose Launch { get; internal set; } = new BoatPose(default, Harbor.Deck);
        public BoatPose LaunchTo { get; internal set; } = new BoatPose(default, Harbor.Deck);
        public Point Boat
        {
            get => Launch.Center;
            internal set => Launch = new BoatPose(value, Harbor.Deck);
        }
        public Point BoatTo
        {
            get => LaunchTo.Center;
            internal set => LaunchTo = new BoatPose(value, Harbor.Deck);
        }
        public float Lid { get; internal set; }
        public float LidTo { get; internal set; }

        // New shore fittings must clear the saved bodies where they really
        // are, including a free load or one still catching up to the hands.
        // Bounds are absolute metres. A nonzero forward is the local Z axis.
        // The portable solver sweeps a cylinder with flat ends on
        // circular fixtures. Even a shallow overlap at a boot matters.
        public bool Occupied(Point center, float radius, float bottom, float top, bool flatEnds = false) =>
            Overlap(center, default, radius, bottom, top, default, false, flatEnds);

        // The portable solver sweeps a square pad around a surveyed block.
        // Use that same pad there, including the corners, until fully clear.
        public bool Occupied(Point center, Point half, float bottom, float top, Point forward = default,
                             bool squarePad = false) =>
            Overlap(center, half, 0, bottom, top, forward.Unit, squarePad, false);

        bool Overlap(Point center, Point half, float radius, float bottom, float top, Point forward,
                     bool squarePad, bool flatEnds)
        {
            for (int i = 0; i <= (int)BodyId.Tideglass; ++i)
            {
                var drive = Bodies[i];
                Body body = drive.Start;
                float head = body.Y + drive.Height;
                if (!body.Active || top <= body.Y || bottom >= head) continue;
                Point d = body.Position - center;
                if (forward.Squared > 0) d = new Point(d.Dot(forward.Right), d.Dot(forward));
                float x = MathF.Max(0, MathF.Abs(d.X) - half.X);
                float z = MathF.Max(0, MathF.Abs(d.Z) - half.Z);
                // The Tideglass is a straight cylinder. Round only the
                // ends of the crew capsules at a low sill or high beam.
                float r = drive.Radius;
                if (squarePad)
                {
                    if (x < r && z < r) return true;
                    continue;
                }
                if (i < Rules.Crew && !flatEnds)
                {
                    float cap = MathF.Max(body.Y + r - top, bottom - (head - r));
                    if (cap > 0) r = MathF.Sqrt(MathF.Max(0, r * r - cap * cap));
                }
                float reach = radius + r;
                if (x * x + z * z < reach * reach) return true;
            }
            return false;
        }
    }

    // Provider-local state. A bind reconstructs the wait from current bodies,
    // retaining neither a borrowed frame nor an extra bit in the checkpoint.
    public sealed class DeferredSolids
    {
        readonly List<(Func<MotionFrame, bool> Occupied, Action Install)> waiting = new List<(Func<MotionFrame, bool>, Action)>();

        public void InstallWhenClear(MotionFrame start, Func<MotionFrame, bool> occupied, Action install)
        {
            if (occupied(start)) waiting.Add((occupied, install));
            else install();
        }

        public void Retry(MotionFrame frame)
        {
            for (int i = 0; i < waiting.Count;)
            {
                var job = waiting[i];
                if (job.Occupied(frame)) { ++i; continue; }
                job.Install();
                waiting.RemoveAt(i);
            }
        }

        public void Clear() => waiting.Clear();
    }

    // A world reports actual poses and contact reactions, never 'solved', 'open' or 'won'.
    public sealed class ContactReport
    {
        readonly Body[] solved = new Body[(int)BodyId.Count];
        readonly Support[] support = new Support[(int)BodyId.Count];
        readonly float[] impulse = new float[(int)BodyId.Count];
        readonly Shutter[] doors = new Shutter[(int)DoorId.Count];
        int bodiesSet, doorsSet, touched;

        internal void Begin()
        {
            bodiesSet = doorsSet = touched = 0;
            Array.Clear(support, 0, support.Length);
            Array.Clear(impulse, 0, impulse.Length);
        }

        public void Resolve(BodyId id, Point position, float y, Point velocity, float vertical)
        {
            var body = new Body(position, y, 0, velocity, vertical);
            if (id >= BodyId.Count || !body.Finite || (bodiesSet & (1 << (int)id)) != 0)
                throw new InvalidOperationException("Invalid or duplicate body result");
            solved[(int)id] = body;
            bodiesSet |= 1 << (int)id;
        }

        public void Resolve(DoorId id, float height, float speed)
        {
            if (id >= DoorId.Count || !Rules.Finite(height) || !Rules.Finite(speed) ||
                (doorsSet & (1 << (int)id)) != 0)
                throw new InvalidOperationException("Invalid or duplicate guide result");
            doors[(int)id] = new Shutter(height, speed);
            doorsSet |= 1 << (int)id;
        }

        // A resting weight may have several contact patches. Count it once per upper face.
        public void Bear(BodyId id, Support surface, float upwardNormal, float impulseNs)
        {
            if (id >= BodyId.Count || !Rules.Finite(upwardNormal) || !Rules.Finite(impulseNs) ||
                (int)surface >= 1024 || ((int)surface & ((int)surface - 1)) != 0)
                throw new InvalidOperationException("Invalid supporting contact");
            if (upwardNormal > Foundations.SupportNormal && impulseNs > 0)
            {
                support[(int)id] |= surface;
                impulse[(int)id] = MathF.Max(impulse[(int)id], impulseNs);
            }
        }

        public void HunterContact(int seat)
        {
            if ((uint)seat >= Rules.Crew) throw new ArgumentOutOfRangeException(nameof(seat));
            touched |= 1 << seat;
        }

        internal bool Touched(int seat) => (touched & (1 << seat)) != 0;
        internal float Impact(BodyId id) => impulse[(int)id];

        internal Body Read(BodyId id, BodyDrive drive)
        {
            if (!drive.Start.Active || drive.Fixed) return drive.Start;
            if ((bodiesSet & (1 << (int)id)) == 0) throw new InvalidOperationException("Missing body contact");
            var b = solved[(int)id];
            return new Body(b.Position, b.Y, drive.Start.Yaw, b.Velocity, b.Vertical, support[(int)id]);
        }

        internal Shutter Read(DoorId id, Guide guide)
        {
            if ((doorsSet & (1 << (int)id)) == 0) throw new InvalidOperationException("Missing guide result");
            Shutter door = doors[(int)id];
            // Stop tolerances are for solver slop only. Never advance by the requested velocity.
            float lift = Rules.Clamp(door.Lift, guide.Minimum, guide.Maximum);
            float speed = (lift == guide.Minimum && door.Speed < 0) ||
                          (lift == guide.Maximum && door.Speed > 0) ? 0 : door.Speed;
            return new Shutter(lift, speed, guide.Minimum);
        }
    }

    public interface IVoyageContacts : IDisposable
    {
        // Bind rebuilds collision and queries from logical state, without advancing time.
        void Bind(IIsland island, MotionFrame start);
        bool Clear(Point a, float yA, Point b, float yB, float radius = 0);
        void Solve(MotionFrame motion, ContactReport report);
    }

    internal interface IVoyageWorldLifetime
    {
        void Unbind();
    }
}
