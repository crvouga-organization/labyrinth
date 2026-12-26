using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using Range = Unity.Physics.Math.FloatRange;

namespace Labyrinth.Simulation
{
    internal sealed partial class VoyagePhysicsSystem
    {
        const uint Actor = 1, Masonry = 2, Ground = 4, Door = 8, Deck = 16, Lid = 32, Sight = 64;
        const float GroundFriction = 0.75f;
        readonly (PhysicsCollider Walk, PhysicsCollider Stand)[] boots = new (PhysicsCollider, PhysicsCollider)[Rules.Crew];
        readonly bool[] planted = new bool[Rules.Crew];
        static readonly float3 Up = new float3(0, 1, 0);
        readonly List<BlobAssetReference<Collider>> permanent = new List<BlobAssetReference<Collider>>();
        readonly bool[] active = new bool[(int)BodyId.Count];
        readonly List<Fixture> fittings = new List<Fixture>();
        BoatPose mooring;
        float3 hinge;
        quaternion chestOrientation;

        readonly struct Fixture
        {
            public readonly Entity Entity;
            public readonly float3 Offset;
            public readonly bool Hinged;
            public readonly Tender.Gear Gear;
            public Fixture(Entity entity, float3 offset, bool hinged, Tender.Gear gear)
            {
                Entity = entity; Offset = offset; Hinged = hinged; Gear = gear;
            }
        }

        static float3 At(Point p, float y) => new float3(p.X, y, p.Z);
        static CollisionFilter Filter(uint layer) => new CollisionFilter
        {
            BelongsTo = layer,
            CollidesWith = layer == Actor ? Actor | Masonry | Ground | Door | Deck | Lid : Actor | Sight
        };

        static Material SurfaceMaterial(float friction, bool reactions = false)
        {
            Material mat = Material.Default;
            mat.Friction = friction;
            mat.Restitution = 0;
            mat.CollisionResponse = reactions ? CollisionResponsePolicy.CollideRaiseCollisionEvents
                                              : CollisionResponsePolicy.Collide;
            return mat;
        }

        static BlobAssetReference<Collider> Box(float3 size, uint layer, float bevel = 0, float yaw = 0) =>
            BoxCollider.Create(new BoxGeometry
            {
                Size = size, Orientation = quaternion.RotateY(yaw), BevelRadius = bevel
            }, Filter(layer), SurfaceMaterial(layer == Actor ? 0.36f : 0.75f, layer == Actor));

        static BlobAssetReference<Collider> Cylinder(float radius, float height, uint layer, float bevel = 0) =>
            CylinderCollider.Create(new CylinderGeometry
            {
                Radius = radius, Height = height, SideCount = 24, BevelRadius = bevel,
                Orientation = quaternion.RotateX(-MathF.PI / 2) // cylinder height is along local Z
            }, Filter(layer), SurfaceMaterial(0.76f, layer == Actor));

        static BlobAssetReference<Collider> Capsule(BodyDrive body, float friction = 0)
        {
            float3 end = Up * (body.Height / 2 - body.Radius);
            return CapsuleCollider.Create(new CapsuleGeometry
            {
                Vertex0 = -end, Vertex1 = end, Radius = body.Radius
            }, Filter(Actor), SurfaceMaterial(friction, true));
        }

        Entity Moving(BlobAssetReference<Collider> shape, float kg, bool guided = false)
        {
            permanent.Add(shape);
            Entity entity = EntityManager.CreateEntity(typeof(LocalTransform), typeof(PhysicsWorldIndex),
                typeof(PhysicsCollider), typeof(PhysicsMass), typeof(PhysicsVelocity), typeof(PhysicsGravityFactor));
            var collider = new PhysicsCollider { Value = shape };
            EntityManager.SetComponentData(entity, collider);
            PhysicsMass mass = kg == 0 ? PhysicsMass.CreateKinematic(collider.MassProperties)
                                       : PhysicsMass.CreateDynamic(collider.MassProperties, kg);
            if (!guided)
            {
                mass.InverseInertia = float3.zero;
                mass.Transform = RigidTransform.identity;
            }
            EntityManager.SetComponentData(entity, mass);
            EntityManager.SetComponentData(entity, new PhysicsGravityFactor { Value = guided || kg == 0 ? 0 : 1 });
            return entity;
        }

        void FixtureBody(BlobAssetReference<Collider> shape, float3 offset, bool hinged, Support support = Support.Other,
                         Tender.Gear gear = Tender.Gear.Fixed)
        {
            Entity e = Moving(shape, 0);
            fittings.Add(new Fixture(e, offset, hinged, gear));
            bearings.Add(e, support);
        }

        Entity Joint(Entity moving, PhysicsJoint joint)
        {
            Entity e = EntityManager.CreateEntity(typeof(PhysicsWorldIndex), typeof(PhysicsJoint),
                                                  typeof(PhysicsConstrainedBodyPair));
            EntityManager.SetComponentData(e, new PhysicsConstrainedBodyPair(moving, Entity.Null, false));
            EntityManager.SetComponentData(e, joint);
            return e;
        }

        static PhysicsJoint GuideJoint(Guide guide)
        {
            var slab = new BodyFrame { Axis = Up, PerpendicularAxis = new float3(1, 0, 0) };
            var world = slab;
            world.Position = At(guide.Opening.Center, guide.Opening.Base + guide.Height / 2);
            return PhysicsJoint.CreatePrismatic(slab, world, new Range(guide.Minimum, guide.Maximum));
        }

        void InstallRail()
        {
            Works w = island.Works;
            Point axis = (w.Pan - w.Ballast).Unit;
            float run = w.Ballast.Distance(w.Pan);
            if (run <= Mechanics.PanHalf) throw new ArgumentException("No usable ballast rail");
            // Two planar constraints leave vertical play. Only a contact on the pan
            // or the runner can support this stone. A horizontal prismatic joint cannot.
            var carriage = new BodyFrame { Axis = At(axis, 0), PerpendicularAxis = At(axis.Right, 0) };
            var anchor = carriage;
            anchor.Position = At(w.Pan, w.Lock.Base + Mechanics.PanLip + Mechanics.BallastHalf);
            var rail = new PhysicsJoint { BodyAFromJoint = carriage, BodyBFromJoint = anchor };
            var constraints = new FixedList512Bytes<Constraint>();
            constraints.Add(Constraint.Planar(0, new Range(-run, Mechanics.RailStop)));
            constraints.Add(Constraint.Planar(1, new Range(0, 0)));
            rail.SetConstraints(constraints);
            Joint(bodies[(int)BodyId.Ballast], rail);
            float length = Foundations.RunnerLength(run);
            Point center = w.Pan - axis * (Mechanics.PanHalf + length / 2);
            Static(Box(new float3(2 * Foundations.RunnerHalf, 0.16f, length), Masonry, yaw: axis.Yaw),
                At(center, w.Lock.Base + Mechanics.PanLip - 0.08f), Support.Other);
        }

        internal void Install(IIsland site, MotionFrame start)
        {
            island = site;
            mooring = default;
            deferred.Clear();
            InstallShore(start);
            InstallHarbor(site.Port.Harbor);
            InstallShip(site.Port.Harbor, start);
            InstallCoffer();
            for (int i = 0; i < bodies.Length; i++)
            {
                BodyId id = (BodyId)i;
                BodyDrive d = start[id];
                var shape = id switch
                {
                    BodyId.Tideglass => Cylinder(d.Radius, d.Height, Actor, Harbor.CargoBevel),
                    BodyId.Barrel => Cylinder(d.Radius, d.Height, Actor, 0.05f),
                    BodyId.Ballast => Box(new float3(2 * d.Radius, d.Height, 2 * d.Radius), Actor, 0.04f),
                    _ => Capsule(d)
                };
                bodies[i] = Moving(shape, d.Fixed ? 0 : math.max(0.1f, d.Kg));
                if (i < Rules.Crew)
                {
                    var sole = Capsule(d, GroundFriction);
                    permanent.Add(sole);
                    boots[i] = (new PhysicsCollider { Value = shape }, new PhysicsCollider { Value = sole });
                }
                active[i] = true;
                actors.Add(bodies[i], id);
            }
            InstallRail();
            for (int i = 0; i < shutters.Length; i++)
            {
                Guide g = start[(DoorId)i];
                var size = new float3((g.Opening.HalfWidth - Mechanics.Jamb) * 2, g.Height, g.Depth);
                var shape = Box(size, Door, yaw: g.Opening.Outward.Yaw);
                shutters[i] = Moving(shape, g.InertiaKg, true);
                guides[i] = Joint(shutters[i], GuideJoint(g));
            }
        }

        void SetMotion()
        {
            deferred.Retry(frame);
            for (int i = 0; i < bodies.Length; i++)
            {
                BodyDrive d = frame[(BodyId)i];
                Entity e = bodies[i];
                if (active[i] != d.Start.Active)
                {
                    active[i] = d.Start.Active;
                    EntityManager.SetEnabled(e, active[i]);
                }
                if (!active[i]) continue;
                float3 velocity = At(d.Velocity, d.Vertical);
                if (i < Rules.Crew)
                {
                    // A walking capsule can slide past a jamb. When standing on a slope,
                    // give the solver traction against gravity without locking the body.
                    bool stand = d.Velocity.Squared == 0 && (d.Start.On(Support.Ground | Support.Ship) ||
                        d.Start.On(Support.Boat) && frame.Launch.Slope > 0);
                    if (planted[i] != stand)
                    {
                        EntityManager.SetComponentData(e, stand ? boots[i].Stand : boots[i].Walk);
                        planted[i] = stand;
                    }
                    var brace = TenderStep.Brace(frame.Launch, frame.LaunchTo, d);
                    velocity += At(brace.push, brace.lift);
                }
                if (d.Fixed && EntityManager.GetComponentData<PhysicsMass>(e).InverseMass > 0)
                {
                    var shape = EntityManager.GetComponentData<PhysicsCollider>(e);
                    EntityManager.SetComponentData(e, PhysicsMass.CreateKinematic(shape.MassProperties));
                    EntityManager.SetComponentData(e, new PhysicsGravityFactor { Value = 0 });
                }
                var center = At(d.Start.Position, d.Start.Y + d.Height / 2);
                EntityManager.SetComponentData(e, LocalTransform.FromPosition(center));
                EntityManager.SetComponentData(e, new PhysicsVelocity { Linear = velocity });
            }
            for (int i = 0; i < guides.Length; i++)
            {
                Guide g = frame[(DoorId)i];
                var center = At(g.Opening.Center, g.Opening.Base + g.Height / 2 + g.Lift);
                EntityManager.SetComponentData(shutters[i], LocalTransform.FromPosition(center));
                EntityManager.SetComponentData(shutters[i], new PhysicsVelocity { Linear = Up * g.Velocity });
                EntityManager.SetComponentData(guides[i], GuideJoint(g));
            }
            RigidTransform Pose(in Fixture part, in BoatPose launch, float angle)
            {
                if (part.Gear != Tender.Gear.Fixed)
                {
                    var fit = launch.Fit(island.Port.Harbor, part.Gear);
                    var rotation = math.mul(quaternion.RotateY(fit.Yaw),
                        math.mul(quaternion.RotateX(fit.Pitch), quaternion.RotateZ(fit.Roll)));
                    return new RigidTransform(rotation, At(fit.At,fit.Y));
                }
                quaternion r = part.Hinged ? math.mul(chestOrientation, quaternion.RotateX(angle)) : quaternion.RotateY(launch.Yaw);
                return new RigidTransform(r, (part.Hinged ? hinge : At(launch.Center, launch.Sole)) + math.rotate(r, part.Offset));
            }
            // The solver reads the component store into its own world.
            // It never exports body motion back. Keep a settled tender's
            // kinematic commands there until it moves. The first stationary
            // tick after travel still has to clear the previous velocity.
            bool stopped = TenderStep.SameMooring(frame.Launch, frame.LaunchTo);
            bool keep = stopped && TenderStep.SameMooring(mooring, frame.Launch);
            foreach (Fixture part in fittings)
            {
                if (keep && !part.Hinged) continue;
                var start = Pose(part,frame.Launch,frame.Lid);
                var target = Pose(part,frame.LaunchTo,frame.LidTo);
                var mass = EntityManager.GetComponentData<PhysicsMass>(part.Entity);
                EntityManager.SetComponentData(part.Entity, LocalTransform.FromPositionRotation(start.pos, start.rot));
                EntityManager.SetComponentData(part.Entity, PhysicsVelocity.CalculateVelocityToTarget(
                    mass, start.pos, start.rot, target, Rules.Hz));
            }
            mooring = stopped ? frame.Launch : default;
        }
    }
}
