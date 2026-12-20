using System;
using Labyrinth.Contracts;
using Unity.Entities;
using AuthorityWorld = Unity.Entities.World;

namespace Labyrinth.Life
{
    // Query by species for full state, or by Inhabitant to find all local
    // physical occupants. Id is stable only within (island, species).
    public struct Inhabitant : IComponentData
    {
        public Source Species;
        public int Id;
        public Point Position, Velocity;
        public float Y, Radius;
        public ulong Tick;
    }

    public struct Villager : IComponentData { public Resident State; }
    public struct Livestock : IComponentData { public Sheep State; }
    public struct Martin : IComponentData { public Bird State; }

    public sealed partial class Village
    {
        Population population;

        // Attach on the simulation thread between ticks. The world belongs to
        // Simulation. Dispose the lease on cancellation or before island swap.
        public IDisposable Attach(AuthorityWorld world)
        {
            if (world == null || !world.IsCreated) throw new ArgumentException("No live authority world");
            if (population != null) throw new InvalidOperationException("Village already attached");
            population = new Population(this, world);
            return population;
        }

        partial void PublishPopulation() => population?.Write();

        sealed class Population : IDisposable
        {
            readonly AuthorityWorld world;
            readonly Village v;
            readonly Entity[] entities;
            int count;
            bool disposed;

            public Population(Village village, AuthorityWorld authority)
            {
                world = authority;
                v = village;
                entities = new Entity[v.people.Length + v.sheep.Length + v.Birds.Length];
                try
                {
                    Create<Villager>(v.people.Length);
                    Create<Livestock>(v.sheep.Length);
                    Create<Martin>(v.Birds.Length);
                    Write();
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            void Create<T>(int n) where T : unmanaged, IComponentData
            {
                if (n == 0) return;
                EntityManager manager = world.EntityManager;
                EntityArchetype type = manager.CreateArchetype(ComponentType.ReadWrite<Inhabitant>(),
                                                                ComponentType.ReadWrite<T>());
                for (int i = 0; i < n; i++)
                {
                    Entity e = manager.CreateEntity(type);
                    entities[count++] = e;
                }
            }

            public void Write()
            {
                EntityManager manager = world.EntityManager;
                int index = 0;
                foreach (var r in v.people)
                {
                    Entity e = entities[index++];
                    manager.SetComponentData(e, new Villager { State = r });
                    manager.SetComponentData(e, new Inhabitant
                    {
                        Species = Source.Resident, Id = r.Id, Position = r.Position, Velocity = r.Velocity,
                        Y = r.Y, Radius = Shoulder + (r.LoadKg > 0 ? Basket : 0), Tick = v.Tick
                    });
                }
                foreach (var s in v.sheep)
                {
                    Entity e = entities[index++];
                    manager.SetComponentData(e, new Livestock { State = s });
                    manager.SetComponentData(e, new Inhabitant
                    {
                        Species = Source.Sheep, Id = s.Id, Position = s.Position, Velocity = s.Velocity,
                        Y = s.Y, Radius = Hip, Tick = v.Tick
                    });
                }
                foreach (var b in v.Birds)
                {
                    Entity e = entities[index++];
                    manager.SetComponentData(e, new Martin { State = b });
                    manager.SetComponentData(e, new Inhabitant
                    {
                        Species = Source.Bird, Id = b.Id, Position = b.Position, Velocity = b.Velocity,
                        Y = b.Y, Radius = Feather, Tick = v.Tick
                    });
                }
            }

            public void Dispose()
            {
                if (disposed) return;
                if (world.IsCreated)
                {
                    var manager = world.EntityManager;
                    for (int i = 0; i < count; i++)
                        if (manager.Exists(entities[i])) manager.DestroyEntity(entities[i]);
                }
                v.population = null;
                disposed = true;
            }
        }
    }
}
