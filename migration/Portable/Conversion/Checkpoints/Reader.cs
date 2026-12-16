using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Labyrinth.Migration.Checkpoints
{
    // bincode 1.3, fixed-width little endian. No seeking, guessing a footer,
    // unbounded collections, recursion or deserialization into engine objects.
    internal sealed partial class Reader
    {
        private readonly ReadOnlyMemory<byte> input;
        private int offset, end;
        private ushort pendingMesh;
        private const int ExpansionLimit = 32 << 20;
        private int meshBudget;
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("LROCK001");

        internal Reader(ReadOnlyMemory<byte> input)
        {
            this.input = input;
            end = input.Length;
            if (input.Span.StartsWith(Magic))
            {
                Take(Magic.Length);
                NextLiteral();
                Check(pendingMesh != 0, "empty terrain archive");
            }
        }

        private InvalidDataException Error(string what) =>
            new InvalidDataException($"Checkpoint at byte {offset} has invalid {what}.");
        private void Check(bool ok, string what)
        {
            if (!ok) throw Error(what);
        }

        private ReadOnlySpan<byte> Take(int size)
        {
            Check((uint)size <= end - offset, "field length or terrain boundary");
            var part = input.Span.Slice(offset, size);
            offset += size;
            return part;
        }

        // LROCK001 alternates literal runs with immutable chart references.
        // Consume a reference *only* in a collider shape slot and later match
        // its model and scale to that collider's owner. No mesh gets expanded.
        private void NextLiteral()
        {
            end = input.Length;
            pendingMesh = U16();
            if (pendingMesh == 0) return;
            int model = pendingMesh >> 8, scale = pendingMesh & 255;
            Check(model >= 3 && model < 8 && scale >= 1 && scale <= 192, "rock model or scale");
            // Conservative charge per form including its acceleration tree,
            // normals, up to 1,600 vertices and 400 triangles (regrowth.rs).
            meshBudget += 192 << 10;
            Check(meshBudget <= ExpansionLimit - input.Length, "terrain expansion budget");
            uint size = U32();
            Check(size > 0 && size <= end - offset, "terrain literal");
            end = offset + (int)size;
        }

        private bool Done => offset == input.Length && pendingMesh == 0;
        private byte U8() => Take(1)[0];
        private ushort U16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
        private uint U32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
        private ulong U64() => BinaryPrimitives.ReadUInt64LittleEndian(Take(8));
        private UInt128 Tag() => BinaryPrimitives.ReadUInt128LittleEndian(Take(16));
        private bool Bool() => U8() switch { 0 => false, 1 => true, _ => throw Error("boolean or option") };
        private uint Variant(uint last)
        {
            uint tag = U32();
            Check(tag <= last, "variant");
            return tag;
        }

        private float F32()
        {
            float f = BinaryPrimitives.ReadSingleLittleEndian(Take(4));
            Check(float.IsFinite(f), "floating point number");
            return f;
        }

        private void Floats(int count)
        {
            for (int i = 0; i < count; ++i) F32();
        }

        private int Count(int minWidth, int max = 65536, bool acrossTerrain = false)
        {
            ulong n = U64();
            int available = (acrossTerrain ? input.Length : end) - offset;
            Check(n <= (ulong)max && n <= (ulong)(available / minWidth), "sequence length");
            return (int)n;
        }

        private void SkipVector(int width, int max = 65536) => Take(Count(width, max) * width);

        private static T[] ReadArray<T>(int length, Func<T> read)
        {
            var result = new T[length];
            for (int i = 0; i < result.Length; i++) result[i] = read();
            return result;
        }

        private Xz Point() => new Xz(F32(), F32());
        private Xz OptionalPoint() => Bool() ? Point() : null;
        private Xyz Vector() => new Xyz(F32(), F32(), F32());
        private Orientation Rotation()
        {
            var q = new Orientation(F32(), F32(), F32(), F32());
            float length2 = q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W;
            Check(Math.Abs(length2 - 1) < 0.001f, "rotation");
            return q;
        }
        private Transform Pose() => new Transform(Rotation(), Vector());
    }
}
