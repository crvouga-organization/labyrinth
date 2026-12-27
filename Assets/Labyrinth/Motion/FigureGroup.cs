using System;
using System.Numerics;

namespace Labyrinth.Motion
{
    // Distant residents have the same cut for the eye and the shadow.
    // Share a draw only with a few neighbours. The sheet still gives
    // each corner its own person's pose, wet clothes and position.
    internal sealed class FigureGroup
    {
        public const int Limit = 8;
        const float Range = 32; // metres from the first resident
        struct Member
        {
            public Outfit.Cut Cut;
            public int Row;
            public Vector3 At;
            public float Radius;
        }
        readonly Member[] members = new Member[Limit];
        public int Count { get; private set; }
        public int Vertices { get; private set; }
        public int Indices { get; private set; }
        public bool Changed { get; private set; }

        public bool Fits(Outfit.Cut cut, Vector3 at) => Count < Limit &&
            Vertices + cut.Corners.Length <= ushort.MaxValue &&
            (Count == 0 || Vector3.DistanceSquared(members[0].At, at) <= Range * Range);

        public void Add(Outfit.Cut cut, int row, Vector3 at, float size)
        {
            if (!Fits(cut, at) || (uint)row > byte.MaxValue) throw new ArgumentOutOfRangeException();
            members[Count++] = new Member { Cut = cut, Row = row, At = at, Radius = .5f * size };
            Vertices += cut.Corners.Length;
            Indices += cut.Faces.Length;
            Changed = true;
        }

        int Find(int row)
        {
            for (int i = 0; i < Count; i++) if (members[i].Row == row) return i;
            throw new InvalidOperationException("Missing resident in the distant mesh.");
        }

        public bool Move(int row, Vector3 at)
        {
            int i = Find(row);
            // Give travellers room to move without repeatedly changing
            // neighbours as they cross the edge of a street.
            if (i != 0 && Vector3.DistanceSquared(members[0].At, at) > 4 * Range * Range) return false;
            members[i].At = at;
            return true;
        }

        public void Remove(int row)
        {
            int i = Find(row);
            Vertices -= members[i].Cut.Corners.Length;
            Indices -= members[i].Cut.Faces.Length;
            members[i] = members[--Count];
            members[Count] = default;
            Changed = true;
        }

        public void Measure(out Vector3 low, out Vector3 high)
        {
            low = new Vector3(float.MaxValue);
            high = new Vector3(float.MinValue);
            for (int i = 0; i < Count; ++i)
            {
                ref readonly var m = ref members[i];
                var reach = new Vector3(m.Radius);
                low = Vector3.Min(low, m.At - reach);
                high = Vector3.Max(high, m.At + reach);
            }
        }

        // Repack on a change of members or clothes, never for a step.
        public void Pack(Span<FigureCorner> corners, Span<ushort> indices)
        {
            int vertex = 0, index = 0;
            for (int i = 0; i < Count; ++i)
            {
                ref readonly var m = ref members[i];
                var cut = m.Cut;
                cut.Corners.AsSpan().CopyTo(corners.Slice(vertex));
                for (int j = 0; j < cut.Corners.Length; ++j) corners[vertex + j].Kind |= (uint)m.Row;
                foreach (ushort face in cut.Faces) indices[index++] = (ushort)(vertex + face);
                vertex += cut.Corners.Length;
            }
            Changed = false;
        }
    }
}
