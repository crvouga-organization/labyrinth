using System;
using System.Collections.Generic;

namespace Labyrinth.Migration.Checkpoints
{
    internal sealed partial class Reader
    {
        // The former engine serialized its broad phase, transient islands
        // and solver workspace ahead of the bodies. They have no role in
        // the transfer but each vector/union still has to parse completely.
        private void BroadPhase()
        {
            SkipVector(8); // active dynamic and kinematic handles
            SkipVector(8);
            SkipVector(8); // island boundaries and extra solver iterations
            SkipVector(8);
            U32(); // active set timestamp

            int proxies = Count(35);
            for (int i = 0; i < proxies; i++)
            {
                if (Variant(1) == 0) U64(); // collider
                else if (Bool())
                {
                    for (int axis = 0; axis < 3; axis++)
                    {
                        Floats(2);
                        int endpoints = Count(8);
                        for (int j = 0; j < endpoints; j++) { F32(); U32(); }
                    }
                    int words = Count(4);
                    Take(words * 4);
                    ulong bits = U64();
                    Check(bits <= (ulong)words * 32, "region bit set");
                    SkipVector(4); // subregions
                    U32(); U8(); Bool(); U64();
                }
                Floats(6); // AABB
                U32(); U8(); U8();
            }
            U32(); // first free
            int layers = Count(16, 256);
            for (int i = 0; i < layers; i++)
            {
                U8(); U8();
                if (Bool()) U8();
                if (Bool()) U8();
                F32();
                SkipVector(16); // region coordinate + proxy
            }
            U8(); U8();
            SkipVector(12); // handle -> proxy
            U64(); // workspace capacity, never allocate
        }

        private readonly List<(ulong A, ulong B, Xyz Normal, float Impulse)> contacts = new();

        private void Tangent()
        {
            // The archive contains 0xffffffff in a discarded friction
            // workspace. This is not a transferable velocity or normal.
            uint bits = U32();
            Check(bits == uint.MaxValue || float.IsFinite(BitConverter.UInt32BitsToSingle(bits)),
                "tangential impulse");
        }

        private void NarrowPhase()
        {
            Graph(36, () =>
            {
                ulong a = U64(), b = U64();
                int start = contacts.Count;
                int manifolds = Count(70);
                for (int j = 0; j < manifolds; ++j)
                {
                    float impulse = 0;
                    int points = Count(60);
                    for (int k = 0; k < points; ++k)
                    {
                        Floats(7); // local points, distance
                        U32(); U32(); // feature IDs
                        impulse += F32();
                        Tangent(); Tangent(); Floats(3);
                    }
                    Floats(6); U32(); U32();
                    if (Bool()) Pose();
                    if (Bool()) Pose();
                    if (Bool()) U64();
                    if (Bool()) U64();
                    U32();
                    var normal = Vector();
                    if (impulse > 0)
                    {
                        Check(float.IsFinite(impulse) && contacts.Count < 8192, "contact budget");
                        contacts.Add((a, b, normal, impulse));
                    }
                    int solverContacts = Count(50);
                    for (int k = 0; k < solverContacts; ++k)
                    {
                        U8(); Floats(9); Bool(); Floats(3);
                    }
                    U16(); U32();
                }
                if (!Bool()) contacts.RemoveRange(start, contacts.Count - start);
                Bool(); // event emitted
                if (Bool()) ReadWorkspace();
                return (a, b);
            });
            Graph(18, () => { Bool(); Bool(); return null; }); // sensors
            SkipVector(12); // collider -> contact and intersection node IDs
        }

        private void ReadWorkspace()
        {
            uint kind = Variant(4);
            if (kind == 0)
            {
                SkipVector(4);
                Floats(6);
                SkipVector(4);
                return;
            }
            Bool();
            int keys = kind is 2 or 3 ? 8 : 4;
            int detectors = Count(keys + 9);
            for (int i = 0; i < detectors; i++) { Take(keys); U64(); Bool(); }
        }

        private void Graph(int edgeWidth, Func<(ulong A, ulong B)?> read)
        {
            int n = Count(16);
            ulong[] nodes = new ulong[n];
            for (int i = 0; i < n; i++) { nodes[i] = U64(); U32(); U32(); }
            int edges = Count(edgeWidth);
            for (int i = 0; i < edges; i++)
            {
                var pair = read();
                U32(); U32(); // next edge in each adjacency list
                uint u = U32(), v = U32();
                Check(u < n && v < n && u != v, "graph endpoints");
                if (pair is { } p)
                    Check((nodes[u] == p.A && nodes[v] == p.B) || (nodes[u] == p.B && nodes[v] == p.A),
                          "contact or joint identity");
            }
        }
    }
}
