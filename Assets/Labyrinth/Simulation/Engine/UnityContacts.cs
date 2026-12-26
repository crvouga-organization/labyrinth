using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Physics.Systems;
using EcsWorld = Unity.Entities.World;
using PhysicsSimulation = Unity.Physics.Simulation;

namespace Labyrinth.Simulation
{
    // Construct on the main thread. This world is deliberately absent from the
    // PlayerLoop. Local and dedicated sessions both step it from Expedition.Step.
    public sealed class UnityContacts : IVoyageContacts, IVoyageWorldLifetime
    {
        readonly Func<EcsWorld, IDisposable> attach;
        IDisposable village;
        EcsWorld world;
        VoyagePhysicsSystem solver;

        public UnityContacts() { }

        public UnityContacts(Func<EcsWorld, IDisposable> attach) =>
            this.attach = attach ?? throw new ArgumentNullException(nameof(attach));

        public void Bind(IIsland island, MotionFrame start)
        {
            Dispose();
            world = new EcsWorld("Labyrinth voyage", WorldFlags.Game);
            try
            {
                solver = world.GetOrCreateSystemManaged<VoyagePhysicsSystem>();
                solver.Install(island, start);
                village = attach?.Invoke(world);
                solver.Run(start, null); // rebuild queries at the checkpoint, no tick
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public bool Clear(Point a, float yA, Point b, float yB, float radius = 0) =>
            solver.Clear(new float3(a.X, yA, a.Z), new float3(b.X, yB, b.Z), radius);

        public void Solve(MotionFrame motion, ContactReport report) => solver.Run(motion, report);

        void IVoyageWorldLifetime.Unbind() => Dispose();

        public void Dispose()
        {
            var lease = village;
            var closing = world;
            solver = null;
            village = null;
            world = null;
            try { lease?.Dispose(); }
            finally { if (closing != null && closing.IsCreated) closing.Dispose(); }
        }
    }

    // Compile the same immediate solver as one synchronous call. The context
    // holds the contact streams read below, so keep it by reference throughout.
    [BurstCompile]
    internal static class VoyageStep
    {
        internal static unsafe int Run(ref SimulationStepInput input, ref SimulationContext context)
        {
            // The input contains bool fields that cannot be marshalled. Pin
            // both values only for this call. Nothing is queued or retained.
            fixed (SimulationStepInput* step = &input)
            fixed (SimulationContext* events = &context)
                return Solve(step, events);
        }

        [BurstCompile(FloatMode = FloatMode.Strict, CompileSynchronously = true)]
        static unsafe int Solve(SimulationStepInput* input, SimulationContext* context)
        {
            PhysicsSimulation.StepImmediate(*input, ref *context);
            int compiled = 1;
            Managed(ref compiled);
            return compiled;
        }

        [BurstDiscard]
        static void Managed(ref int compiled) => compiled = 0;
    }

    // A single immediate step on a private ECS world. The fixed schedule owns the
    // step, so no default fixed-step group or second physics pipeline is installed.
    [DisableAutoCreation]
    internal sealed partial class VoyagePhysicsSystem : SystemBase
    {
        PhysicsWorldData data;
        SimulationContext context;
        bool stepped;
        MotionFrame frame;
        ContactReport report;
        IIsland island;
        readonly Dictionary<Entity, BodyId> actors = new Dictionary<Entity, BodyId>();
        readonly Dictionary<Entity, Support> bearings = new Dictionary<Entity, Support>();
        readonly Entity[] bodies = new Entity[(int)BodyId.Count];
        readonly Entity[] shutters = new Entity[(int)DoorId.Count];
        readonly Entity[] guides = new Entity[(int)DoorId.Count];

        protected override void OnCreate()
        {
            data = new PhysicsWorldData(ref CheckedStateRef, PhysicsWorldIndex.Default);
        }

        internal void Run(MotionFrame input, ContactReport output)
        {
            frame = input; report = output;
            try { Update(); }
            finally { frame = null; report = null; }
        }

        protected override void OnUpdate()
        {
            StreamGround();
            SetMotion();
            var gravity = new float3(0, -Mechanics.Gravity, 0);
            PhysicsWorldBuilder.BuildPhysicsWorldImmediate(ref CheckedStateRef, ref data, Rules.Seconds,
                                                          gravity, LastSystemVersion);
            ReleaseRetiredMeshes();
            if (report == null) return;

            var defaults = PhysicsStep.Default;
            var input = new SimulationStepInput
            {
                World = data.PhysicsWorld,
                TimeStep = Rules.Seconds,
                Gravity = gravity,
                NumSubsteps = Mechanics.SolverSubsteps,
                NumSolverIterations = 12,
                MaxDynamicDepenetrationVelocity = defaults.MaxDynamicDepenetrationVelocity,
                MaxStaticDepenetrationVelocity = defaults.MaxStaticDepenetrationVelocity,
                SolverStabilizationHeuristicSettings = defaults.SolverStabilizationHeuristicSettings,
                DirectSolverSettings = defaults.DirectSolverSettings,
                HaveStaticBodiesChanged = data.HaveStaticBodiesChanged.AsReadOnly(),
                SynchronizeCollisionWorld = true
            };
            context.Reset(input);
            stepped = true;
            int compiled = VoyageStep.Run(ref input, ref context);
#if LABYRINTH_VALIDATION && UNITY_SERVER && !UNITY_EDITOR
            if (compiled == 0) throw new InvalidOperationException("Dedicated solver ran without Burst.");
#elif UNITY_EDITOR
            if (compiled == 0 && BurstCompiler.IsEnabled)
                throw new InvalidOperationException("Burst did not compile the voyage solver.");
#endif
            ReadMotion(ref data.PhysicsWorld);
            ReadContacts(ref data.PhysicsWorld);
        }

        internal bool Clear(float3 from, float3 to, float radius)
        {
            var query = new CollisionFilter { BelongsTo = Sight, CollidesWith = Masonry | Ground | Door | Deck };
            float distance = math.distance(from, to);
            if (radius > 0)
            {
                if (data.PhysicsWorld.CheckSphere(to, radius, query)) return false;
                return distance < 0.0001f ||
                    !data.PhysicsWorld.SphereCast(from, radius, (to - from) / distance, distance, query);
            }
            return distance < 0.0001f ||
                !data.PhysicsWorld.CastRay(new RaycastInput { Start = from, End = to, Filter = query });
        }

        void ReadMotion(ref PhysicsWorld world)
        {
            for (int i = 0; i < bodies.Length; i++)
            {
                BodyId id = (BodyId)i;
                BodyDrive drive = frame[id];
                if (!drive.Start.Active || drive.Fixed) continue;
                int index = world.GetRigidBodyIndex(bodies[i]);
                var motion = world.MotionDatas[index];
                float3 p = math.mul(motion.WorldFromMotion, math.inverse(motion.BodyFromMotion)).pos;
                float3 v = world.MotionVelocities[index].LinearVelocity;
                report.Resolve(id, new Point(p.x, p.z), p.y - drive.Height / 2, new Point(v.x, v.z), v.y);
            }
            for (int i = 0; i < shutters.Length; i++)
            {
                var id = (DoorId)i;
                Guide guide = frame[id];
                int index = world.GetRigidBodyIndex(shutters[i]);
                var motion = world.MotionDatas[index];
                float3 p = math.mul(motion.WorldFromMotion, math.inverse(motion.BodyFromMotion)).pos;
                float y = p.y - (guide.Opening.Base + guide.Height / 2);
                report.Resolve(id, y, world.MotionVelocities[index].LinearVelocity.y);
            }
        }

        void ReadContacts(ref PhysicsWorld world)
        {
            foreach (var contact in context.CollisionEvents)
            {
                bool isA = actors.TryGetValue(contact.EntityA, out BodyId a);
                bool isB = actors.TryGetValue(contact.EntityB, out BodyId b);
                if (!(isA || isB)) continue;
                if (isA && isB)
                {
                    if (a == BodyId.Hunter && (int)b < Rules.Crew) report.HunterContact((int)b);
                    if (b == BodyId.Hunter && (int)a < Rules.Crew) report.HunterContact((int)a);
                }
                // Unity normals point from B to A. Reject brushes on the side of a pan,
                // touches with no reaction and contacts on the underside of a deck.
                float normal = contact.Normal.y;
                if (math.abs(normal) <= Foundations.SupportNormal || (normal > 0 ? !isA : !isB)) continue;
                Entity lower = normal > 0 ? contact.EntityB : contact.EntityA;
                if (!bearings.TryGetValue(lower, out Support surface)) surface = Support.Other;
                var details = contact.CalculateDetails(ref world);
                try
                {
                    report.Bear(normal > 0 ? a : b, surface, math.abs(normal), details.EstimatedImpulse);
                }
                finally
                {
                    if (details.EstimatedContactPointPositions.IsCreated)
                        details.EstimatedContactPointPositions.Dispose();
                }
            }
        }

        protected override void OnDestroy()
        {
            // A cancelled load or an empty room may have built only a query world.
            try { if (stepped) context.Dispose(); }
            finally
            {
                try { data.Dispose(); }
                finally { ReleaseGeometry(); }
            }
        }
    }
}
