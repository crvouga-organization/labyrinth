using System;
using Labyrinth.Contracts;
using M = System.Numerics.Matrix4x4;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Art
{
    public static partial class Wildlife
    {
        public static AnimalSkin Sheep(ulong identity, float size = 1f) => AnimalSkin.Sheep(identity, size);
        public static AnimalSkin Martin(ulong identity) => AnimalSkin.Martin(identity);
    }

    // Keep one per animal. Posing overwrites world vertices in place. Indices,
    // bind coordinates, colours and joint influences are fixed for its lifetime.
    public sealed partial class AnimalSkin
    {
        public readonly Chunk Mesh;

        const int Hide = 0, Metal = 2, Fibre = 3;
        const float Tau = 2 * PI;
        static readonly V X = V.UnitX, Y = V.UnitY, Z = V.UnitZ;
        static readonly int[] Sides = { -1, 1 };
        readonly Binding[] bind;
        readonly int[] bends;
        readonly M[] joints;
        readonly float size, offset;
        enum Species { Sheep, Martin, Hunter }
        readonly Species species;
        Point previousPosition;
        float previousHeight, previousYaw, travelPhase;

        AnimalSkin(AnimalForm form, int count, Species species, ulong identity, float size)
        {
            if (!(size > 0) || !Rules.Finite(size)) throw new ArgumentOutOfRangeException(nameof(size));
            this.species = species;
            this.size = size;
            offset = Tau * Rules.Unit(identity, 501);
            bind = form.Bindings();
            bends = form.Bends();
            joints = new M[count];
            Mesh = new Chunk(0, new Vertex[bind.Length], form.Indices());
        }

        // Each segment is authored in the parent joint's local frame. At a
        // joint, the second influence starts at the child's pivot in that frame.
        void Skin(Point position, float y, float yaw)
        {
            M root = M.CreateScale(size) * M.CreateRotationY(yaw) * M.CreateTranslation(position.X, y, position.Z);
            for (int i = 0; i < joints.Length; i++) joints[i] *= root;
            var vertices = Mesh.Vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                ref readonly Binding point = ref bind[i];
                ref readonly M a = ref joints[point.Joint];
                V p = V.Transform(point.At, a);
                V n = V.TransformNormal(point.Normal, a);
                if (point.Weight > 0)
                {
                    ref readonly M b = ref joints[point.Other];
                    p = V.Lerp(p, V.Transform(point.At - point.Pivot, b), point.Weight);
                    n = V.Lerp(n, V.TransformNormal(point.Normal, b), point.Weight);
                }
                vertices[i] = new Vertex(p, V.Normalize(n), point.Color, point.Material);
            }
            static V Position(Vertex v) => new V(v.X, v.Y, v.Z);
            foreach (int i in bends)
            {
                int a = Mesh.Indices[i], b = Mesh.Indices[i + 1], c = Mesh.Indices[i + 2];
                V origin = Position(vertices[a]);
                V cross = V.Cross(Position(vertices[b]) - origin, Position(vertices[c]) - origin);
                if (cross.LengthSquared() == 0) continue;
                V n = V.Normalize(cross);
                vertices[a] = new Vertex(vertices[a], n);
                vertices[b] = new Vertex(vertices[b], n);
                vertices[c] = new Vertex(vertices[c], n);
            }
        }

        static M Place(V at, float pitch = 0, float yaw = 0, float roll = 0) =>
            M.CreateRotationZ(roll) * M.CreateRotationX(pitch) * M.CreateRotationY(yaw) * M.CreateTranslation(at);

        static float Cycle(float t) => t - Floor(t);
        static float Pulse(float t) => .5f - .5f * Cos(t);
    }
}
