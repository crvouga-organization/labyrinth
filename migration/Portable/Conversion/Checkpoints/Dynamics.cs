using System;
using System.Collections.Generic;

namespace Labyrinth.Migration.Checkpoints
{
    internal sealed partial class Reader
    {
        // Handles here are internal to the import. Both the index (low
        // word) and generation (high word) must match on every lookup.
        private Dictionary<ulong, T> Arena<T>(int limit, Func<T> read, bool acrossTerrain = false)
        {
            int capacity = Count(5, limit, acrossTerrain);
            var live = new Dictionary<ulong, T>();
            var free = new Dictionary<uint, uint?>();
            for (uint slot = 0; slot < capacity; slot++)
            {
                if (Variant(1) == 0) free.Add(slot, Bool() ? U32() : null);
                else live.Add(slot | ((ulong)U32() << 32), read());
            }
            uint generation = U32();
            foreach (ulong handle in live.Keys)
                Check((handle >> 32) <= generation, "arena generation");
            uint? head = Bool() ? U32() : null;
            while (head is uint index)
            {
                Check(free.Remove(index, out var next), "arena free list");
                head = next;
            }
            Check(free.Count == 0 && U64() == (ulong)live.Count, "arena occupancy");
            return live;
        }

        private sealed record Rigid(UInt128 Tag, Body Body, ulong[] Children);
        private sealed record Collider(UInt128 Tag, ulong? Parent, Transform Pose, ContactShape Shape);
        private sealed record Joint(UInt128 Tag, ulong Fixed, ulong Moving, JointData Data);
        private sealed record JointData(Transform LocalAnchor, Transform LocalBody, byte LockedAxes,
            byte LimitAxes, byte MotorAxes, byte CoupledAxes, Limit[] Limits, Motor[] Motors,
            bool Contacts, bool Enabled, float[] Impulses);
        private readonly List<Rock> rocks = new();

        private Rigid ReadBody()
        {
            var pose = Pose();
            var target = Pose();
            byte locks = U8();
            var center = Vector();
            float inverseMass = F32();
            Check(inverseMass >= 0 && locks < 64, "body inertia");
            float mass = inverseMass == 0 ? 0 : 1 / inverseMass;
            Check(float.IsFinite(mass), "body mass");
            var inertia = Vector();
            var frame = Rotation();
            if (Bool()) Floats(Variant(1) == 0 ? 11 : 1); // optional additional mass already in total
            Floats(12); // world COM and effective inverse mass/inertia
            var integrated = new Velocity(Vector(), Vector());
            var velocity = new Velocity(Vector(), Vector());
            float linear = F32(), angular = F32();
            Floats(6); // solver force/torque derived at each step
            float gravity = F32();
            var force = Vector();
            var torque = Vector();
            Floats(2); Bool();
            bool continuous = Bool();
            float prediction = F32();
            Take(3 * 8 + 4); // temporary island indices and timestamp
            var children = ReadArray(Count(8, 128), U64);
            Floats(4);
            bool sleeping = Bool();
            U32(); // change flags
            var kind = (MotionKind)Variant(3);
            U8(); // dominance group
            bool enabled = Bool();
            U64(); // solver iterations
            return new Rigid(Tag(), new Body(null, kind, enabled, sleeping, pose, target, velocity, integrated,
                (Axes)locks, mass, center, inertia, frame, linear, angular, gravity, force, torque, continuous, prediction,
                new ContactShape[children.Length]), children);
        }

        private Collider ReadCollider()
        {
            Check(Variant(1) == 0, "unexpected sensor");
            Shape shape = ReadShape();
            uint massMode = Variant(2);
            if (massMode == 2) throw Error("unsupported custom mass properties");
            float mass = F32();
            Check(mass >= 0, "collider mass");
            U32(); // change flags
            ulong? parent = Bool() ? U64() : null;
            Check(!parent.HasValue || shape.Kind is not (ShapeKind.Compound or ShapeKind.Ground or ShapeKind.Rock),
                "terrain attached to a moving body");
            var local = parent.HasValue ? Pose() : null;
            var pose = Pose();
            float friction = F32(), restitution = F32();
            Check(friction >= 0 && restitution >= 0 && Variant(3) == 0 && Variant(3) == 0,
                "contact material");
            U16(); // active collision types
            var contact = new ContactShape(shape.Kind, shape.Parameters, local,
                massMode == 0 ? mass : null, massMode == 1 ? mass : null, friction, restitution,
                U32(), U32(), U32(), U32());
            U32(); U32(); // hooks and events
            Check(Variant(2) <= (parent.HasValue ? 1 : 0), "disabled collider");
            U32(); Floats(2); // proxy, skin, event threshold
            UInt128 tag = Tag();
            if (shape.Kind == ShapeKind.Rock)
            {
                ushort id = (ushort)(tag >> 64);
                int model = id >> 8, scale = id & 255;
                Check(tag >> 96 == 0x524f434b && parent == null && model >= 3 && model < 8 &&
                      scale >= 1 && scale <= 192 && (shape.Mesh == 0 || shape.Mesh == id), "rock owner");
                rocks.Add(new Rock((int)(tag >> 32), (int)tag, (ushort)(tag >> 80), (byte)model, (byte)scale, pose));
            }
            return new Collider(tag, parent, pose, contact);
        }

        private List<Joint> ReadJoints()
        {
            SkipVector(8); // body -> graph index
            var handles = Arena(256, U32);
            var joints = new List<Joint>();
            Graph(380, () =>
            {
                ulong a = U64(), b = U64();
                var frame = Pose();
                var attached = Pose();
                byte locked = U8(), limits = U8(), motors = U8(), coupled = U8();
                Check((locked | limits | motors | coupled) < 64 && (limits & locked) == 0,
                    "constraint axes");
                var stops = ReadArray(6, () => new Limit(F32(), F32(), F32()));
                foreach (Limit stop in stops) Check(stop.Minimum <= stop.Maximum, "joint limits");
                var drives = ReadArray(6, () => new Motor(F32(), F32(), F32(), F32(), F32(), F32(), Variant(1) == 1));
                bool contact = Bool(), enabled = Variant(2) == 0;
                var tag = Tag();
                float[] impulses = ReadArray(6, F32);
                Check(handles.Remove(U64(), out var edge) && edge == joints.Count, "joint handle");
                joints.Add(new Joint(tag, a, b, new JointData(frame, attached, locked,
                    limits, motors, coupled, stops, drives, contact, enabled, impulses)));
                return (a, b);
            });
            Check(handles.Count == 0, "joint count");
            SkipVector(8); // bodies to wake
            // The game never installed a multibody. The empty set still
            // serializes an arena (with its free slots), coarena and graph.
            Arena<int>(256, () => throw Error("unsupported multibody"));
            for (int i = 0; i < 4; ++i) Check(U64() == 0, "multibody graph");
            return joints;
        }

        private Mechanisms ReadPhysics(uint version)
        {
            BroadPhase();
            NarrowPhase();
            var bodies = Arena(256, ReadBody);
            SkipVector(8); // modified bodies
            // Only this collection can span multiple terrain literals.
            // Every slot still needs at least five bytes outside the mesh.
            var colliders = Arena(8192, ReadCollider, acrossTerrain: true);
            SkipVector(8); // modified and removed colliders
            SkipVector(8);
            var joints = ReadJoints();
            ulong plate = U64(), gate = U64();
            ulong[] actors = ReadArray(7, U64);
            return Resolve(version, bodies, colliders, joints, plate, gate, actors);
        }
    }
}
