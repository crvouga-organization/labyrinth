using System;

namespace Labyrinth.Migration.Checkpoints
{
    internal sealed partial class Reader
    {
        private sealed record Shape(ShapeKind Kind, float[] Parameters, ushort Mesh = 0);

        private Shape ReadShape(bool child = false)
        {
            if (!child && offset == end && pendingMesh != 0)
            {
                ushort mesh = pendingMesh;
                NextLiteral();
                return new Shape(ShapeKind.Rock, Array.Empty<float>(), mesh);
            }
            Shape Primitive(ShapeKind kind, int count)
            {
                float[] p = ReadArray(count, F32);
                Check(kind == ShapeKind.Capsule ? p[^1] > 0 : Array.TrueForAll(p, x => x > 0), "shape dimensions");
                return new Shape(kind, p);
            }

            switch (U32())
            {
                case 0: return Primitive(ShapeKind.Ball, 1);
                case 1: return Primitive(ShapeKind.Box, 3);
                case 2: return Primitive(ShapeKind.Capsule, 7);
                case 6 when !child:
                    Mesh();
                    return new Shape(ShapeKind.Rock, Array.Empty<float>());
                case 9 when !child:
                    Heights();
                    return new Shape(ShapeKind.Ground, Array.Empty<float>());
                case 10 when !child:
                    int pieces = Count(36, 8192);
                    for (int i = 0; i < pieces; i++) { Pose(); ReadShape(true); }
                    Tree(pieces);
                    Check(Count(24) == pieces, "compound bounds");
                    Floats(6 * (pieces + 1));
                    return new Shape(ShapeKind.Compound, Array.Empty<float>());
                case 12: return Primitive(ShapeKind.Cylinder, 2);
                case 14: return Primitive(ShapeKind.RoundedBox, 4);
                case 16: return Primitive(ShapeKind.RoundedCylinder, 3);
                default: throw Error("collider shape");
            }
        }

        private void Heights()
        {
            int heights = Count(4, 1 << 20);
            Floats(heights);
            ulong rows = U64(), cols = U64();
            Check(rows >= 2 && cols >= 2 && rows <= 4096 && cols <= 4096 &&
                  rows * cols == (ulong)heights, "height dimensions");
            int cells = Count(1, 1 << 20);
            Check((rows - 1) * (cols - 1) == (ulong)cells, "height cells");
            for (int i = 0; i < cells; ++i) Check(U8() <= 7, "height cell flags");
            Check(U64() == rows - 1 && U64() == cols - 1, "height cell dimensions");
            Floats(9); // scale + AABB
            Check(U64() == (ulong)cells * 2 && U8() <= 1, "height triangles");
        }

        private int Tree(int? expected)
        {
            Floats(6);
            int nodes = Count(118, 16384);
            for (int i = 0; i < nodes; i++)
            {
                Floats(24); // four AABBs
                Take(16); // child indices
                U32(); U8(); U8();
            }
            SkipVector(4); // dirty nodes
            SkipVector(4); // free nodes
            int leaves = Count(9, 8192);
            Check(expected == null || leaves == expected, "tree leaf count");
            for (int i = 0; i < leaves; ++i)
                Check(U32() < nodes && U8() < 4 && U32() < leaves, "tree leaf");
            return leaves;
        }

        // Older saves may inline the same immutable outcrop. The mesh is
        // part of the chart. Keep its identity and position, never its BVH.
        private void Mesh()
        {
            int leaves = Tree(null);
            int vertices = Count(12, 1600);
            Floats(vertices * 3);
            int faces = Count(12, 400);
            Check(vertices >= 4 && faces >= 4 && leaves == faces, "rock geometry");
            for (int i = 0; i < faces * 3; i++) Check(U32() < vertices, "triangle vertex");
            if (Bool())
            {
                Check(Count(12) == vertices, "vertex normals");
                Floats(3 * vertices);
                Check(Count(36) == faces, "edge normals");
                Floats(9 * faces);
            }
            Check(!Bool() && !Bool(), "unsupported rock topology");
            U16();
        }
    }
}
