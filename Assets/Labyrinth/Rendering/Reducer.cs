using System;
using System.Collections.Generic;
using System.Numerics;

namespace Labyrinth.Rendering
{
    // Takes triangles out of a surface where that moves it least, by edge
    // collapse with quadric error: M. Garland and P. Heckbert, "Surface
    // Simplification Using Quadric Error Metrics", SIGGRAPH 1997. Corners
    // only ever move onto other corners, so walls stay flat and tops stay
    // level. Seams never move: neighbours at another level still meet there.
    // The same surface always gives the same result.
    // Reuses its pages, so keep one and use it from one thread.
    internal sealed class Reducer
    {
        // A plane's outer product, with the weight it carries.
        struct Quadric
        {
            double xx, xy, xz, yy, yz, zz, x, y, z, one, weight;

            public void Add(Vector3 n, Vector3 at, double w)
            {
                double a = n.X, b = n.Y, c = n.Z, d = -(a * at.X + b * at.Y + c * at.Z);
                xx += w * a * a; xy += w * a * b; xz += w * a * c; yy += w * b * b; yz += w * b * c; zz += w * c * c;
                x += w * a * d; y += w * b * d; z += w * c * d; one += w * d * d; weight += w;
            }

            // A paint that runs evenly across a face, as its slope and the
            // paint at the origin.
            public void Add(Vector3 slope, double d, double w)
            {
                double a = slope.X, b = slope.Y, c = slope.Z;
                xx += w * a * a; xy += w * a * b; xz += w * a * c; yy += w * b * b; yz += w * b * c; zz += w * c * c;
                x += w * a * d; y += w * b * d; z += w * c * d; one += w * d * d;
            }

            public void Weigh(double w) => weight += w;

            public void Add(in Quadric q)
            {
                xx += q.xx; xy += q.xy; xz += q.xz; yy += q.yy; yz += q.yz; zz += q.zz;
                x += q.x; y += q.y; z += q.z; one += q.one; weight += q.weight;
            }

            // Mean squared distance from the planes gathered so far.
            public double At(Vector3 p) => weight <= 0 ? 0 : Math.Max(0, Sum(p) / weight);

            public double Sum(Vector3 p)
            {
                double a = p.X, b = p.Y, c = p.Z;
                return xx * a * a + yy * b * b + zz * c * c + 2 * (xy * a * b + xz * a * c + yz * b * c + x * a + y * b + z * c) + one;
            }

            public double Weight => weight;
        }

        readonly List<DistrictCorner> corners = new List<DistrictCorner>();
        int[] faces = Array.Empty<int>(), place = Array.Empty<int>(), first = Array.Empty<int>(), around = Array.Empty<int>();
        int[] table = Array.Empty<int>(), up = Array.Empty<int>(), scratch = Array.Empty<int>();
        readonly List<int> spot = new List<int>();          // the place of each corner
        readonly List<Vector3> at = new List<Vector3>();     // where each place is, from the first corner
        readonly List<int> seat = new List<int>();          // one corner of each place
        Vector3[] least = Array.Empty<Vector3>(), most = Array.Empty<Vector3>();
        Quadric[] errors = Array.Empty<Quadric>();
        // How the paint of land runs over the faces around a place, after
        // H. Hoppe, "New Quadric Metric for Simplifying Meshes with
        // Appearance Attributes", IEEE Visualization 1999.
        const int Paints = 10;
        // Paint may be wrong by this much of its full range, and by more
        // where the surface may be too.
        static double Faint(float error) => .035 + .3 * error;
        Quadric[] paints = Array.Empty<Quadric>();
        double[] runs = Array.Empty<double>();              // slope and origin of each paint, summed
        bool land;
        double dear;                                        // square metres a full step of paint is worth
        bool[] held = Array.Empty<bool>(), busy = Array.Empty<bool>();
        readonly List<ulong> order = new List<ulong>();
        readonly List<(int From, int To)> edges = new List<(int, int)>();
        int used;                                           // face corners in use

        static void Room<T>(ref T[] page, int count) { if (page.Length < count) page = new T[Math.Max(count, page.Length * 2)]; }

        public Shape Result { get; private set; }

        public Shape Reduce(Shape source, float error) { foreach (int _ in Steps(source, error)) { } return Result; }

        // One pass at a time, so that a browser can breathe in between.
        public IEnumerable<int> Steps(Shape source, float error)
        {
            Begin(source);
            DropSmall(error);
            double limit = (double)error * error * .25;     // half as the mean leaves the whole for the worst
            land = used > 0 && Land(corners[faces[0]]);
            dear = limit / (Faint(error) * Faint(error));
            Measure(source.Seam, error < .1f);
            for (int pass = 0; pass < 12; pass++)
            {
                yield return pass;
                int before = used;
                Gather(limit);
                Collapse();
                if (used > before * .97f) break;
            }
            var kept = new int[used];
            Array.Copy(faces, kept, used);
            Room(ref scratch, corners.Count);
            Array.Clear(scratch, 0, corners.Count);
            bool[] seam = source.Seam == null ? null : new bool[corners.Count];
            if (seam != null) for (int i = 0; i < seam.Length; i++) seam[i] = held[spot[i]];
            Result = Levels.Pack(corners.ToArray(), kept, scratch, seam);
        }

        // Corners at one point are one place, whatever their normals say.
        void Begin(Shape source)
        {
            corners.Clear(); spot.Clear(); at.Clear(); seat.Clear();
            corners.AddRange(source.Corners);
            used = source.Faces.Length;
            Room(ref faces, used);
            Array.Copy(source.Faces, faces, used);
            int size = 16;
            while (size < corners.Count * 2) size *= 2;
            Room(ref table, size);
            Array.Clear(table, 0, size);
            Vector3 origin = corners.Count > 0 ? corners[0].Position : default;
            for (int i = 0; i < corners.Count; i++)
            {
                Vector3 p = corners[i].Position - origin;
                uint key = unchecked((uint)BitConverter.SingleToInt32Bits(p.X) * 73856093u ^
                                     (uint)BitConverter.SingleToInt32Bits(p.Y) * 19349663u ^
                                     (uint)BitConverter.SingleToInt32Bits(p.Z) * 83492791u);
                int slot = (int)((key ^ key >> 15) & (uint)(size - 1));
                while (table[slot] != 0 && at[table[slot] - 1] != p) slot = slot + 1 & size - 1;
                if (table[slot] == 0) { at.Add(p); seat.Add(i); table[slot] = at.Count; }
                spot.Add(table[slot] - 1);
            }
        }

        int Root(int i)
        {
            while (up[i] != i) i = up[i] = up[up[i]];
            return i;
        }

        // Which places hang together, and the box of each such piece.
        void Join()
        {
            Room(ref up, at.Count);
            for (int i = 0; i < at.Count; i++) up[i] = i;
            for (int i = 0; i < used; i += 3)
            {
                int a = Root(spot[faces[i]]);
                up[Root(spot[faces[i + 1]])] = a;
                up[Root(spot[faces[i + 2]])] = a;
            }
            Room(ref least, at.Count); Room(ref most, at.Count);
            for (int i = 0; i < at.Count; i++) { least[i] = new Vector3(float.MaxValue); most[i] = new Vector3(float.MinValue); }
            for (int i = 0; i < at.Count; i++)
            {
                int r = Root(i);
                least[r] = Vector3.Min(least[r], at[i]);
                most[r] = Vector3.Max(most[r], at[i]);
            }
        }

        // A piece hardly wider than the error is not worth a triangle. Leaves
        // are many: a field of them still shows when no single one does.
        void DropSmall(float error)
        {
            Join();
            int count = 0;
            for (int i = 0; i < used; i += 3)
            {
                int r = Root(spot[faces[i]]);
                if (Vector3.Distance(least[r], most[r]) < error * (corners[faces[i]].Material == 4 ? .4f : 1.5f)) continue;
                for (int k = 0; k < 3; k++) faces[count++] = faces[i + k];
            }
            used = count;
        }

        // The faces around every place.
        void Around()
        {
            int places = at.Count;
            Room(ref first, places + 1);
            Room(ref around, used);
            Array.Clear(first, 0, places + 1);
            for (int i = 0; i < used; i++) first[spot[faces[i]] + 1]++;
            for (int i = 0; i < places; i++) first[i + 1] += first[i];
            for (int i = 0; i < used; i++) around[first[spot[faces[i]]]++] = i / 3 * 3;
            for (int i = places; i > 0; i--) first[i] = first[i - 1];
            first[0] = 0;
        }

        int Neighbour(int a, int b, out int more)
        {
            // The face that runs from b to a where this one runs from a to b.
            int found = -1; more = 0;
            for (int n = first[a]; n < first[a + 1]; n++)
            {
                int f = around[n];
                for (int k = 0; k < 3; k++)
                    if (spot[faces[f + k]] == b && spot[faces[f + (k + 1) % 3]] == a) { found = f; more++; }
            }
            return found;
        }

        void Measure(bool[] seam, bool paint)
        {
            int places = at.Count;
            Room(ref errors, places); Room(ref held, places); Room(ref busy, places);
            Array.Clear(errors, 0, places); Array.Clear(held, 0, places);
            if (land)
            {
                Room(ref paints, places); Room(ref runs, places * Paints * 4);
                Array.Clear(paints, 0, places); Array.Clear(runs, 0, places * Paints * 4);
            }
            if (seam != null) for (int i = 0; i < seam.Length; i++) held[spot[i]] |= seam[i];
            Around();
            // A blade or a leaf has no width to give away.
            for (int i = 0; i < used; i++) held[spot[faces[i]]] |= corners[faces[i]].Material == 4;
            for (int f = 0; f < used; f += 3)
            {
                Vector3 a = at[spot[faces[f]]], b = at[spot[faces[f + 1]]], c = at[spot[faces[f + 2]]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                float twice = n.Length();
                if (twice < 1e-12f) continue;
                n /= twice;
                if (land) Run(f, n, twice);
                for (int k = 0; k < 3; k++)
                {
                    int from = spot[faces[f + k]], to = spot[faces[f + (k + 1) % 3]];
                    errors[from].Add(n, at[from], twice);
                    int other = Neighbour(from, to, out int more);
                    // Keep the edge of an open piece, the line where one
                    // material meets another and, near by, one colour.
                    if (more == 1 && Alike(corners[faces[f + k]], other, from, paint)) continue;
                    Vector3 along = at[to] - at[from];
                    Vector3 wall = Vector3.Cross(along, n);
                    float length = wall.Length();
                    if (length < 1e-9f) continue;
                    wall /= length;
                    errors[from].Add(wall, at[from], along.LengthSquared());
                    errors[to].Add(wall, at[from], along.LengthSquared());
                }
            }
        }

        bool Alike(in DistrictCorner mine, int f, int where, bool paint)
        {
            for (int k = 0; k < 3; k++)
                if (spot[faces[f + k]] == where)
                    return paint ? Same(mine, corners[faces[f + k]]) : mine.Material == corners[faces[f + k]].Material;
            return true;
        }

        // Land carries smooth facts in its bytes, everything else carries marks.
        static bool Land(in DistrictCorner c) => c.Material == 6 || c.Material == 7;

        static bool Same(in DistrictCorner a, in DistrictCorner b) =>
            a.Material == b.Material && (Land(a) || a.Detail == b.Detail && a.Wheel == b.Wheel && a.LeafFlex == b.LeafFlex &&
                Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 24);

        void Gather(double limit)
        {
            Around();
            order.Clear(); edges.Clear();
            for (int f = 0; f < used; f += 3)
                for (int k = 0; k < 3; k++)
                {
                    int a = spot[faces[f + k]], b = spot[faces[f + (k + 1) % 3]];
                    if (a > b || held[a] && held[b]) continue;  // the face across brings the other half
                    double ab = held[a] ? double.MaxValue : Cost(a, b), ba = held[b] ? double.MaxValue : Cost(b, a);
                    double cost = Math.Min(ab, ba);
                    if (cost > limit) continue;
                    order.Add((ulong)(uint)BitConverter.SingleToInt32Bits((float)cost) << 32 | (uint)edges.Count);
                    edges.Add(ab <= ba ? (a, b) : (b, a));
                }
            order.Sort();       // no two keys are alike, so no sort may differ
        }

        double Cost(int from, int to)
        {
            Vector3 p = at[to];
            double cost = Math.Max(errors[from].At(p), errors[to].At(p));
            if (land) cost += dear * Math.Max(Faded(from, to), Faded(to, to));
            // Among equals, take the short ones first.
            return cost + 1e-9 * Vector3.DistanceSquared(at[from], p);
        }

        // The normal counts as paint: it lights land and parts rock from turf.
        static double Paint(in DistrictCorner c, int which) => which switch
        {
            0 => c.R * (1 / 255.0), 1 => c.G * (1 / 255.0), 2 => c.B * (1 / 255.0), 3 => c.LeafFlex * (1 / 255.0),
            4 => c.Pigment * (1 / 255.0), 5 => c.Wheel * (1 / 255.0), 6 => c.Detail * (1 / 255.0),
            7 => c.Normal.X, 8 => c.Normal.Y, _ => c.Normal.Z
        };

        // Mean squared step between the paint there was around one place and
        // the paint of another.
        double Faded(int around, int to)
        {
            ref readonly var q = ref paints[around];
            double weight = q.Weight;
            if (weight <= 0) return 0;
            Vector3 p = at[to];
            var corner = corners[seat[to]];
            double sum = q.Sum(p);
            for (int k = 0, r = around * Paints * 4; k < Paints; k++, r += 4)
            {
                double s = Paint(corner, k);
                sum += s * (s * weight - 2 * (runs[r] * p.X + runs[r + 1] * p.Y + runs[r + 2] * p.Z + runs[r + 3]));
            }
            return Math.Max(0, sum / weight);
        }

        void Run(int f, Vector3 n, float twice)
        {
            Vector3 a = at[spot[faces[f]]], b = at[spot[faces[f + 1]]], c = at[spot[faces[f + 2]]];
            Vector3 u = Vector3.Cross(c - a, n) / twice, v = Vector3.Cross(n, b - a) / twice;
            for (int j = 0; j < 3; j++) paints[spot[faces[f + j]]].Weigh(twice);
            for (int k = 0; k < Paints; k++)
            {
                double s = Paint(corners[faces[f]], k), t = Paint(corners[faces[f + 1]], k), w = Paint(corners[faces[f + 2]], k);
                Vector3 slope = u * (float)(t - s) + v * (float)(w - s);
                double d = s - Vector3.Dot(slope, a);
                for (int j = 0; j < 3; j++)
                {
                    int place = spot[faces[f + j]], r = (place * Paints + k) * 4;
                    paints[place].Add(slope, d, twice);
                    runs[r] += twice * slope.X; runs[r + 1] += twice * slope.Y; runs[r + 2] += twice * slope.Z; runs[r + 3] += twice * d;
                }
            }
        }

        void Collapse()
        {
            Array.Clear(busy, 0, at.Count);
            foreach (ulong key in order)
            {
                var (from, to) = edges[(int)(uint)key];
                if (busy[from] || busy[to] || !Clean(from, to)) continue;
                errors[to].Add(errors[from]);
                if (land)
                {
                    paints[to].Add(paints[from]);
                    for (int k = 0; k < Paints * 4; k++) runs[to * Paints * 4 + k] += runs[from * Paints * 4 + k];
                }
                Follow(from, to);
                busy[from] = busy[to] = true;
            }
            int count = 0;
            for (int f = 0; f < used; f += 3)
            {
                int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                if (spot[a] == spot[b] || spot[b] == spot[c] || spot[c] == spot[a]) continue;
                faces[count++] = a; faces[count++] = b; faces[count++] = c;
            }
            used = count;
        }

        // No face may turn over, and the surface may not fold onto itself.
        bool Clean(int from, int to)
        {
            Vector3 p = at[to];
            int shared = 0;
            for (int n = first[from]; n < first[from + 1]; n++)
            {
                int f = around[n];
                int a = spot[faces[f]], b = spot[faces[f + 1]], c = spot[faces[f + 2]];
                if (a == b || b == c || c == a) continue;       // gone already
                if (a == to || b == to || c == to) { shared++; continue; }
                Vector3 u = at[a], v = at[b], w = at[c];
                Vector3 old = Vector3.Cross(v - u, w - u);
                if (a == from) u = p; else if (b == from) v = p; else w = p;
                Vector3 now = Vector3.Cross(v - u, w - u);
                if (Vector3.Dot(old, now) <= .25f * old.Length() * now.Length()) return false;
            }
            return shared <= 2;
        }

        // Every corner of the place that goes takes the matching corner of
        // the place it goes to, or carries its own paint there.
        void Follow(int from, int to)
        {
            for (int n = first[from]; n < first[from + 1]; n++)
            {
                int f = around[n];
                for (int k = 0; k < 3; k++)
                {
                    int corner = faces[f + k];
                    if (spot[corner] != from) continue;
                    int match = Match(corner, to);
                    // The same corner serves several faces. Move them together.
                    for (int m = n; m < first[from + 1]; m++)
                        for (int j = 0; j < 3; j++)
                            if (faces[around[m] + j] == corner) faces[around[m] + j] = match;
                }
            }
        }

        int Match(int corner, int to)
        {
            var mine = corners[corner];
            int best = -1;
            float closest = Land(mine) ? -2 : .8f;
            for (int n = first[to]; n < first[to + 1]; n++)
                for (int k = 0; k < 3; k++)
                {
                    int other = faces[around[n] + k];
                    if (spot[other] != to || !Same(mine, corners[other])) continue;
                    float alike = Vector3.Dot(mine.Normal, corners[other].Normal);
                    if (alike > closest) { closest = alike; best = other; }
                }
            if (best >= 0) return best;
            corners.Add(new DistrictCorner(mine, corners[seat[to]].Position));
            spot.Add(to);
            return corners.Count - 1;
        }

        // The square each face belongs to, its column and row laced together
        // bit by bit. Whole pieces go by their middle.
        public int[] Squares(Shape whole, Vector3 low, float side, int rank)
        {
            Begin(whole);
            Join();
            Vector3 origin = corners.Count > 0 ? corners[0].Position : default;
            var owner = new int[used / 3];
            int last = (1 << rank) - 1;
            for (int f = 0; f < used; f += 3)
            {
                int r = Root(spot[faces[f]]);
                Vector3 size = most[r] - least[r];
                Vector3 middle = size.X <= side && size.Z <= side ? (most[r] + least[r]) * .5f
                    : (at[spot[faces[f]]] + at[spot[faces[f + 1]]] + at[spot[faces[f + 2]]]) / 3;
                middle += origin - low;
                int x = Math.Clamp((int)(middle.X / side), 0, last), z = Math.Clamp((int)(middle.Z / side), 0, last), square = 0;
                for (int bit = 0; bit < rank; bit++) square |= (x >> bit & 1) << 2 * bit | (z >> bit & 1) << 2 * bit + 1;
                owner[f / 3] = square;
            }
            return owner;
        }

        // Corners at places that faces of more than one square share. Asked
        // straight after Squares, of the same surface.
        public bool[] Seams(int[] owner)
        {
            var mine = new int[at.Count];
            var shared = new bool[at.Count];
            for (int i = 0; i < used; i++)
            {
                int p = spot[faces[i]], square = owner[i / 3] + 1;
                shared[p] |= mine[p] != 0 && mine[p] != square;
                mine[p] = square;
            }
            var seam = new bool[corners.Count];
            for (int i = 0; i < seam.Length; i++) seam[i] = shared[spot[i]];
            return seam;
        }
    }
}
