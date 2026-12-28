using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;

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

            public void Constant(double d, double w) => one += w * d * d;
            public void Weigh(double w) => weight += w;

            public void Add(in Quadric q)
            {
                xx += q.xx; xy += q.xy; xz += q.xz; yy += q.yy; yz += q.yz; zz += q.zz;
                x += q.x; y += q.y; z += q.z; one += q.one; weight += q.weight;
            }

            // Mean squared distance from the planes gathered so far.
            public double At(Vector3 p) => weight <= 0 ? 0 : Math.Max(0, Sum(p) / weight);

            public readonly double Sum(Vector3 p)
            {
                double a = p.X, b = p.Y, c = p.Z;
                return xx * a * a + yy * b * b + zz * c * c + 2 * (xy * a * b + xz * a * c + yz * b * c + x * a + y * b + z * c) + one;
            }

            public readonly double Weight => weight;
        }

        DistrictCorner[] corners = Array.Empty<DistrictCorner>();
        int count, places;                                  // corners and places in use
        int[] faces = Array.Empty<int>(), incoming = Array.Empty<int>(), first = Array.Empty<int>(), around = Array.Empty<int>();
        int[] mark = Array.Empty<int>();                    // the place of each face corner, as Around found it
        int[] table = Array.Empty<int>(), up = Array.Empty<int>(), packedIndex = Array.Empty<int>();
        int[] spot = Array.Empty<int>();                    // the place of each corner
        Vector3[] at = Array.Empty<Vector3>();              // where each place is, from the first corner
        int[] seat = Array.Empty<int>();                    // one corner of each place
        Vector3[] least = Array.Empty<Vector3>(), most = Array.Empty<Vector3>();
        Quadric[] errors = Array.Empty<Quadric>();
        // How the paint of land runs over the faces around a place, after
        // H. Hoppe, "New Quadric Metric for Simplifying Meshes with
        // Appearance Attributes", IEEE Visualization 1999.
        const int Channels = 7, Paints = Channels + 3;
        // Paint may be wrong by this much of its full range, and by more
        // where the surface may be too.
        static double Faint(float error) => .035 + .3 * error;
        Quadric[] paints = Array.Empty<Quadric>();

        // All four terms of one appearance attribute are consumed together.
        struct Gradient
        {
            public double X, Y, Z, Origin;

            public void Add(double x, double y, double z, double origin)
            {
                X += x; Y += y; Z += z; Origin += origin;
            }

            public readonly double At(Vector3 p) => X * p.X + Y * p.Y + Z * p.Z + Origin;
        }

        Gradient[] runs = Array.Empty<Gradient>();
        double[] dyes = Array.Empty<double>();              // the paint at each original corner
        // Seat is finished with the position table before Paint starts.
        // Each original corner fits one list in a single table entry.
        int[] activeChannels => table;
        bool land;
        double dear;                                        // square metres a full step of paint is worth
        bool[] held = Array.Empty<bool>(), busy = Array.Empty<bool>();
        // What a place already costs where it stands, or less than nothing
        // when that must be asked again. A calm place had no edge worth
        // collapsing and has not changed since.
        double[] stands = Array.Empty<double>(), faded = Array.Empty<double>();
        bool[] calm = Array.Empty<bool>();
        ulong[] order = Array.Empty<ulong>(), work = Array.Empty<ulong>();
        readonly List<(int From, int To)> edges = new List<(int, int)>();
        readonly int[] bins = new int[256];
        int used;                                           // face corners in use
        int slots;                                          // the table's size, less one

        static void Room<T>(ref T[] page, int count) { if (page.Length < count) page = new T[Math.Max(count, page.Length * 2)]; }

        public Shape Result { get; private set; }

        public Shape Reduce(Shape source, float error) { foreach (int _ in Steps(source, error)) { } return Result; }

        // So many faces, corners or edges at a time: a fraction of a
        // millisecond, so that a browser can draw a frame in between.
        const int Slice = 400;

        public IEnumerable<int> Steps(Shape source, float error, float keepBelow = float.PositiveInfinity,
                                      DistrictCorner[] page = null)
        {
            // Only a collapse can change the triangles or append corners.
            // The spatial cut reads the original mesh directly.
            Begin(source);
            Room(ref corners, count); Room(ref faces, used);
            Array.Copy(source.Corners, corners, count);
            Array.Copy(source.Faces, faces, used);
            yield return 0;
            for (int i = 0; i < count; i += 4 * Slice) { Seat(corners, i, Math.Min(i + 4 * Slice, count)); yield return 0; }
            // Even a tiny patch of ground can continue in the next
            // visibility section. Only measure separate pieces for removal
            // on surfaces where a whole piece may disappear.
            if (used > 0 && corners[faces[0]].Material != 7)
            {
                BeginJoin();
                Connect(faces, 0, used);
                Enclose();
                yield return 0;
                DropSmall(error);
                yield return 0;
            }
            double limit = (double)error * error * .25;     // half as the mean leaves the whole for the worst
            land = used > 0 && Land(corners[faces[0]]);
            dear = limit / (Faint(error) * Faint(error));
            Prepare(source.Seam);
            yield return 0;
            if (land) for (int i = 0; i < count; i += Slice) { Paint(i, Math.Min(i + Slice, count)); yield return 0; }
            for (int f = 0; f < used; f += 3 * Slice) { Measure(f, Math.Min(f + 3 * Slice, used), error < .1f); yield return 0; }
            for (int pass = 0; pass < 12; pass++)
            {
                int before = used;
                if (pass != 0) Around(false); // Prepare already indexed the original faces.
                edges.Clear();
                yield return pass;
                for (int f = 0; f < used; f += 3 * Slice) { Gather(f, Math.Min(f + 3 * Slice, used), limit); yield return pass; }
                Settle();
                yield return pass;
                if (edges.Count <= 128) Array.Sort(order, 0, edges.Count);
                else
                {
                    Room(ref work, edges.Count);
                    for (int shift = 32; shift < 64; shift += 8)
                    {
                        OrderByte(order, work, bins, edges.Count, shift);
                        (order, work) = (work, order);
                        yield return pass;
                    }
                }
                for (int i = 0; i < edges.Count; i += Slice) { Collapse(i, Math.Min(i + Slice, edges.Count)); yield return pass; }
                Tidy();
                if (used > before * .97f) break;
            }
            // The count is final before any indices or corners leave
            // scratch storage. A rejected level reuses its source mesh.
            if (used >= keepBelow)
            {
                Result = source;
                yield break;
            }
            var kept = new int[used];
            Array.Copy(faces, kept, used);
            Result = Pack(corners, kept, source.Seam == null ? null : held, spot, page);
        }

        // The index array belongs to the new piece. Reuse it in face
        // order, copying each distinct corner only once. The adjacency
        // list is no longer needed, so it holds the inverse mapping.
        internal Shape Pack(DistrictCorner[] source, int[] indices, bool[] seam, int[] seamIndex = null,
                            DistrictCorner[] page = null)
        {
            Room(ref packedIndex, source.Length);
            Room(ref around, indices.Length);
            int n = 0;
            for (int i = 0; i < indices.Length; i++)
            {
                int vertex = indices[i];
                if (packedIndex[vertex] == 0)
                {
                    around[n] = vertex;
                    packedIndex[vertex] = ++n;
                }
                indices[i] = packedIndex[vertex] - 1;
            }
            var packed = page != null && page.Length >= n ? page : new DistrictCorner[n];
            var stays = seam == null ? null : new bool[n];
            for (int i = 0; i < n; i++)
            {
                int v = around[i];
                packed[i] = source[v];
                if (stays != null) stays[i] = seam[seamIndex == null ? v : seamIndex[v]];
                packedIndex[v] = 0;
            }
            return new Shape(packed, n, indices, stays);
        }

        void Begin(Shape source)
        {
            count = source.CornerCount;
            used = source.Faces.Length;
            places = 0;
            Room(ref spot, count); Room(ref at, count); Room(ref seat, count);
            int size = 16;
            while (size < count * 2) size *= 2;
            Room(ref table, size);
            Array.Clear(table, 0, size);
            slots = size - 1;
        }

        // Corners at one point are one place, whatever their normals say.
        void Seat(DistrictCorner[] corners, int from, int to)
        {
            Vector3 origin = corners[0].Position;
            for (int i = from; i < to; i++)
            {
                Vector3 p = corners[i].Position - origin;
                uint key = unchecked((uint)BitConverter.SingleToInt32Bits(p.X) * 73856093u ^
                                     (uint)BitConverter.SingleToInt32Bits(p.Y) * 19349663u ^
                                     (uint)BitConverter.SingleToInt32Bits(p.Z) * 83492791u);
                int slot = (int)((key ^ key >> 15) & (uint)slots);
                while (table[slot] != 0 && at[table[slot] - 1] != p) slot = slot + 1 & slots;
                if (table[slot] == 0) { at[places] = p; seat[places] = i; table[slot] = ++places; }
                spot[i] = table[slot] - 1;
            }
        }

        int Root(int i)
        {
            while (up[i] != i) i = up[i] = up[up[i]];
            return i;
        }

        // Every parent is the earliest of the joined places. A scan in
        // the same order then finds the final root in one hop per parent.
        void BeginJoin()
        {
            Room(ref up, places);
            for (int i = 0; i < places; i++) up[i] = i;
        }

        void Connect(int[] faces, int from, int to)
        {
            for (int i = from; i < to; i += 3)
            {
                int a = Root(spot[faces[i]]);
                int b = Root(spot[faces[i + 1]]);
                int c = Root(spot[faces[i + 2]]);
                up[a] = up[b] = up[c] = Math.Min(a, Math.Min(b, c));
            }
        }

        void Enclose()
        {
            Room(ref least, places); Room(ref most, places);
            for (int i = 0; i < places; i++)
            {
                int r = up[i] = up[up[i]];
                if (r == i)
                {
                    least[r] = most[r] = at[i];
                    continue;
                }
                least[r] = Vector3.Min(least[r], at[i]);
                most[r] = Vector3.Max(most[r], at[i]);
            }
        }

        // A piece hardly wider than the error is not worth a triangle. Leaves
        // are many: a field of them still shows when no single one does.
        void DropSmall(float error)
        {
            int left = 0;
            for (int i = 0; i < used; i += 3)
            {
                int r = up[spot[faces[i]]];
                if (Vector3.Distance(least[r], most[r]) < error * (corners[faces[i]].Material == 4 ? .4f : 1.5f)) continue;
                for (int k = 0; k < 3; k++) faces[left++] = faces[i + k];
            }
            used = left;
        }

        // The faces around every place.
        void Around(bool measure)
        {
            Room(ref first, places + 1);
            Room(ref around, used);
            Array.Clear(first, 0, places + 1);
            Room(ref mark, used);
            for (int i = 0; i < used; i++) first[(mark[i] = spot[faces[i]]) + 1]++;
            for (int i = 0; i < places; i++) first[i + 1] += first[i];
            if (measure)
            {
                // Only the original faces need predecessors. Neighbour
                // uses them to find material boundaries in Measure.
                Room(ref incoming, used);
                for (int f = 0; f < used; f += 3)
                {
                    int a = first[mark[f]]++, b = first[mark[f + 1]]++, c = first[mark[f + 2]]++;
                    around[a] = f; around[b] = f + 1; around[c] = f + 2;
                    incoming[a] = mark[f + 2]; incoming[b] = mark[f]; incoming[c] = mark[f + 1];
                }
            }
            else for (int i = 0; i < used; i++) around[first[mark[i]]++] = i;
            for (int i = places; i > 0; i--) first[i] = first[i - 1];
            first[0] = 0;
        }

        int Neighbour(int a, int b)
        {
            // Only a single face running from b to a can be a smooth
            // neighbour. Repeated corners and forks are boundaries.
            // Count the reverse edges before reading any of their corners.
            // Only one match can be used. In that case its slot is the sum.
            int hits = 0, slot = 0, end = first[a + 1];
            for (int n = first[a]; n < end; n++)
            {
                int match = incoming[n] == b ? 1 : 0;
                hits += match;
                slot = unchecked(slot + match * n);
            }
            if (hits != 1) return -1;
            int i = around[slot];
            return mark[i % 3 == 2 ? i - 2 : i + 1] == a ? -1 : i;
        }

        void Prepare(bool[] seam)
        {
            Room(ref errors, places); Room(ref held, places); Room(ref busy, places);
            Room(ref stands, places); Room(ref calm, places);
            Array.Clear(errors, 0, places); Array.Clear(held, 0, places); Array.Clear(calm, 0, places);
            Array.Fill(stands, -1, 0, places);
            if (land)
            {
                Room(ref faded, places);
                Array.Fill(faded, -1, 0, places);
                Room(ref paints, places); Room(ref runs, places * Paints); Room(ref dyes, count * Paints);
                Array.Clear(paints, 0, places); Array.Clear(runs, 0, places * Paints);
            }
            if (seam != null) for (int i = 0; i < seam.Length; i++) held[spot[i]] |= seam[i];
            Around(true);
            // A blade or a leaf has no width to give away.
            for (int i = 0; i < used; i++) if (corners[faces[i]].Material == 4) held[mark[i]] = true;
        }

        // The normal counts as paint: it lights land and parts rock from turf.
        void Paint(int from, int to)
        {
            const double unit = 1 / 255.0;
            for (int i = from; i < to; i++)
            {
                ref readonly var c = ref corners[i];
                int start = i * Paints;
                dyes[start] = c.R * unit;
                dyes[start + 1] = c.G * unit;
                dyes[start + 2] = c.PaintBlue * unit;
                dyes[start + 3] = c.LeafFlex * unit;
                dyes[start + 4] = c.Pigment * unit;
                dyes[start + 5] = c.Wheel * unit;
                dyes[start + 6] = c.Detail * unit;
                dyes[start + 7] = c.Normal.X;
                dyes[start + 8] = c.Normal.Y;
                dyes[start + 9] = c.Normal.Z;

                // A zero target contributes nothing in Faded. Pack one-based
                // indices, lowest channel first, to keep the same sum order.
                int channels = 0;
                for (int k = Channels - 1; k >= 0; --k)
                    if (dyes[start + k] != 0) channels = (channels << 4) | (k + 1);
                activeChannels[i] = channels;
            }
        }

        void Measure(int start, int end, bool paint)
        {
            for (int f = start; f < end; f += 3)
            {
                Vector3 a = at[mark[f]], b = at[mark[f + 1]], c = at[mark[f + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                float twice = n.Length();
                if (twice < 1e-12f) continue;
                n /= twice;
                if (land) Run(f, n, twice);
                Quadric plane = default;
                plane.Add(n, a, twice);
                for (int k = 0; k < 3; k++)
                {
                    int from = mark[f + k], to = mark[k == 2 ? f : f + k + 1];
                    errors[from].Add(plane);
                    int other = Neighbour(from, to);
                    // Keep the edge of an open piece, the line where one
                    // material meets another and, near by, one colour.
                    if (other >= 0)
                    {
                        if (faces[f + k] == faces[other]) continue;
                        ref readonly var mine = ref corners[faces[f + k]];
                        ref readonly var theirs = ref corners[faces[other]];
                        if (paint ? Same(mine, theirs) : mine.Material == theirs.Material) continue;
                    }
                    // VisibleSections cuts the ground before Levels sees it.
                    // The other face may be in a different section at any
                    // level of detail. Preserve both ends of that edge.
                    else if (corners[faces[f + k]].Material == 7)
                        held[from] = held[to] = true;
                    Vector3 along = at[to] - at[from];
                    Vector3 wall = Vector3.Cross(along, n);
                    float length = wall.Length();
                    if (length < 1e-9f) continue;
                    wall /= length;
                    Quadric edge = default;
                    edge.Add(wall, at[from], along.LengthSquared());
                    errors[from].Add(edge);
                    errors[to].Add(edge);
                }
            }
        }

        // Land carries smooth facts in its bytes, everything else carries marks.
        static bool Land(in DistrictCorner c) => c.Material == 6 || c.Material == 7;

        static bool Same(in DistrictCorner a, in DistrictCorner b) =>
            a.Material == b.Material && (Land(a) || a.Detail == b.Detail && a.Wheel == b.Wheel && a.LeafFlex == b.LeafFlex &&
                Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 24);

        void Gather(int start, int end, double limit)
        {
            for (int f = start; f < end; f += 3)
            {
                // The face across brings the other half. Keep the
                // original winding for the tie break in OrderByte.
                int a = mark[f], b = mark[f + 1], c = mark[f + 2];
                if (a <= b) Offer(a, b, limit);
                if (b <= c) Offer(b, c, limit);
                if (c <= a) Offer(c, a, limit);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void Offer(int a, int b, double limit)
        {
            if (held[a] && held[b] || calm[a] && calm[b]) return;
            double ab = held[a] ? double.MaxValue : Cost(a, b, limit), ba = held[b] ? double.MaxValue : Cost(b, a, limit);
            if (ab > limit && ba > limit) return;
            // Among equals, take the short edges first. Add the same
            // distance to each cost before comparing, even on a tie.
            double penalty = 1e-9 * Vector3.DistanceSquared(at[a], at[b]);
            ab += penalty;
            ba += penalty;
            double cost = Math.Min(ab, ba);
            if (cost > limit) return;
            if (order.Length == edges.Count) Array.Resize(ref order, Math.Max(128, 2 * edges.Count));
            order[edges.Count] = (ulong)(uint)BitConverter.SingleToInt32Bits((float)cost) << 32 | (uint)edges.Count;
            edges.Add(ab <= ba ? (a, b) : (b, a));
        }

        void Settle()
        {
            Array.Fill(calm, true, 0, places);
            foreach (var (from, to) in edges) calm[from] = calm[to] = false;
            Array.Clear(busy, 0, places);
        }

        // Gather appends the edge numbers in increasing order. A stable
        // sort on just the four cost bytes therefore preserves the same
        // tie break without merging the heads at every collapse.
        internal static void OrderByte(ulong[] order, ulong[] work, int[] bins, int count, int shift)
        {
            Array.Clear(bins, 0, bins.Length);
            for (int i = 0; i < count; i++) ++bins[(int)((order[i] >> shift) & 255)];
            int sum = 0;
            for (int i = 0; i < bins.Length; i++)
            {
                int size = bins[i];
                bins[i] = sum;
                sum += size;
            }
            for (int i = 0; i < count; i++)
            {
                ulong key = order[i];
                work[bins[(int)((key >> shift) & 255)]++] = key;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        double Cost(int from, int to, double limit)
        {
            Vector3 p = at[to];
            if (stands[to] < 0) stands[to] = errors[to].At(p);
            double cost = Math.Max(errors[from].At(p), stands[to]);
            if (cost > limit) return double.MaxValue;
            if (land)
            {
                if (faded[to] < 0) faded[to] = Faded(to, to);
                cost += dear * Math.Max(Faded(from, to), faded[to]);
            }
            return cost;
        }

        // Mean squared step between the paint there was around one place and
        // the paint of another.
        double Faded(int around, int to)
        {
            ref readonly var q = ref paints[around];
            double weight = q.Weight;
            if (weight <= 0) return 0;
            Vector3 p = at[to];
            double sum = q.Sum(p);
            int r = around * Paints, corner = seat[to], dye = corner * Paints;
            for (int channels = activeChannels[corner]; channels != 0; channels >>= 4)
            {
                int k = (channels & 15) - 1;
                double s = dyes[dye + k];
                sum += s * (s * weight - 2 * runs[r + k].At(p));
            }
            for (int k = Channels; k < Paints; k++)
            {
                double s = dyes[dye + k];
                sum += s * (s * weight - 2 * runs[r + k].At(p));
            }
            return Math.Max(0, sum / weight);
        }

        void Run(int f, Vector3 n, float twice)
        {
            int p = mark[f], q = mark[f + 1], o = mark[f + 2];
            Vector3 a = at[p], b = at[q], c = at[o];
            Vector3 u = Vector3.Cross(c - a, n) / twice, v = Vector3.Cross(n, b - a) / twice;
            Quadric all = default;
            all.Weigh(twice);
            // A seam can have several colours at one place. Measure with
            // each face's own paint and use the seat only for Faded.
            int ia = faces[f] * Paints, ib = faces[f + 1] * Paints, ic = faces[f + 2] * Paints;
            for (int k = 0; k < Paints; k++)
            {
                double s = dyes[ia + k], t = dyes[ib + k], w = dyes[ic + k];
                // The same value at all corners has zero slope.
                // Only its intercept contributes to the paint error.
                if (s == t && t == w)
                {
                    if (s == 0) continue;
                    all.Constant(s, twice);
                    double flat = twice * s;
                    runs[p * Paints + k].Origin += flat;
                    runs[q * Paints + k].Origin += flat;
                    runs[o * Paints + k].Origin += flat;
                    continue;
                }
                Vector3 slope = u * (float)(t - s) + v * (float)(w - s);
                double d = s - Vector3.Dot(slope, a);
                all.Add(slope, d, twice);
                double x = twice * slope.X, y = twice * slope.Y, z = twice * slope.Z, one = twice * d;
                runs[p * Paints + k].Add(x, y, z, one);
                runs[q * Paints + k].Add(x, y, z, one);
                runs[o * Paints + k].Add(x, y, z, one);
            }
            paints[p].Add(all); paints[q].Add(all); paints[o].Add(all);
        }

        void Collapse(int start, int end)
        {
            for (int i = start; i < end; i++)
            {
                var (from, to) = edges[(int)(uint)order[i]];
                if (busy[from] || busy[to] || !Clean(from, to)) continue;
                errors[to].Add(errors[from]);
                stands[to] = -1;
                calm[to] = false;
                if (land)
                {
                    faded[to] = -1;
                    paints[to].Add(paints[from]);
                    for (int k = 0; k < Paints; k++)
                    {
                        ref readonly var r = ref runs[from * Paints + k];
                        runs[to * Paints + k].Add(r.X, r.Y, r.Z, r.Origin);
                    }
                }
                Follow(from, to);
                busy[from] = busy[to] = true;
            }
        }

        // Without the faces that have become lines.
        void Tidy()
        {
            int left = 0;
            for (int f = 0; f < used; f += 3)
            {
                int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                if (spot[a] == spot[b] || spot[b] == spot[c] || spot[c] == spot[a]) continue;
                faces[left++] = a; faces[left++] = b; faces[left++] = c;
            }
            used = left;
        }

        // No face may turn over, and the surface may not fold onto itself.
        bool Clean(int from, int to)
        {
            Vector3 p = at[to];
            int shared = 0, end = first[from + 1];
            for (int n = first[from]; n < end; n++)
            {
                int f = around[n] / 3 * 3;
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
            int start = first[from], end = first[from + 1];
            // If every corner occupies a different place, there is just
            // one possible match. This stays true until Match adds one.
            if (count == places && Same(corners[from], corners[to]) &&
                Vector3.Dot(corners[from].Normal, corners[to].Normal) > (Land(corners[from]) ? -2 : .8f))
            {
                for (int i = start; i < end; i++) faces[around[i]] = to;
                return;
            }
            // Busy places cannot collapse twice in one pass. Every
            // occurrence of this corner is still in the original list.
            for (int n = start; n < end; n++)
            {
                int corner = faces[around[n]];
                if (spot[corner] != from) continue;
                int match = Match(corner, to, n == start);
                for (int m = n; m < end; m++)
                    if (faces[around[m]] == corner) faces[around[m]] = match;
            }
        }

        int Match(int corner, int to, bool initial)
        {
            var mine = corners[corner];
            int best = -1, end = first[to + 1];
            float closest = Land(mine) ? -2 : .8f;
            if (initial)
            {
                // Neither endpoint has moved this pass. The index lists
                // precisely the destination corners in face order.
                for (int n = first[to]; n < end; n++)
                {
                    int other = faces[around[n]];
                    if (!Same(mine, corners[other])) continue;
                    float alike = Vector3.Dot(mine.Normal, corners[other].Normal);
                    if (alike > closest) { closest = alike; best = other; }
                }
            }
            else
            {
                for (int n = first[to]; n < end; n++)
                {
                    // Earlier colours of this same collapse may already have
                    // moved onto the destination. Include those new neighbours
                    // in face order, even though the index predates the move.
                    int f = around[n] / 3 * 3;
                    for (int k = 0; k < 3; k++)
                    {
                        int other = faces[f + k];
                        if (spot[other] != to || !Same(mine, corners[other])) continue;
                        float alike = Vector3.Dot(mine.Normal, corners[other].Normal);
                        if (alike > closest) { closest = alike; best = other; }
                    }
                }
            }
            if (best >= 0) return best;
            if (count == corners.Length) Array.Resize(ref corners, 2 * count);
            if (count == spot.Length) Array.Resize(ref spot, 2 * count);
            corners[count] = new DistrictCorner(mine, corners[seat[to]].Position);
            spot[count] = to;
            return count++;
        }

        // Interleave nine bits of column with nine bits of row once per
        // coordinate, instead of bit by bit on every triangle.
        internal const int MaxRank = 9;
        static readonly int[] column = Spread();

        static int[] Spread()
        {
            var values = new int[1 << MaxRank];
            for (int i = 1; i < values.Length; i++) values[i] = (values[i >> 1] << 2) | (i & 1);
            return values;
        }

        // The square each face belongs to, its column and row laced together
        // bit by bit. Whole pieces go by their middle.
        const int Batch = 16384;
        public IEnumerable<int> Squares(Shape whole, Vector3 low, float side, int rank, int[] owner)
        {
            Begin(whole);
            var corners = whole.Corners;
            var faces = whole.Faces;
            for (int i = 0; i < count; i += Batch)
            {
                Seat(corners, i, Math.Min(i + Batch, count));
                yield return 0;
            }
            BeginJoin();
            for (int f = 0; f < used; f += 3 * Batch)
            {
                Connect(faces, f, Math.Min(f + 3 * Batch, used));
                yield return 0;
            }
            Enclose();
            yield return 0;
            for (int f = 0; f < used; f += 3 * Batch)
            {
                Assign(corners, faces, low, side, rank, owner, f, Math.Min(f + 3 * Batch, used));
                yield return 0;
            }
        }

        void Assign(DistrictCorner[] corners, int[] faces, Vector3 low, float side, int rank, int[] owner,
                    int from, int to)
        {
            Vector3 offset = corners[0].Position - low;
            int last = (1 << rank) - 1;
            for (int f = from; f < to; f += 3)
            {
                int r = up[spot[faces[f]]];
                Vector3 size = most[r] - least[r];
                Vector3 middle = size.X <= side && size.Z <= side ? (most[r] + least[r]) * .5f
                    : (at[spot[faces[f]]] + at[spot[faces[f + 1]]] + at[spot[faces[f + 2]]]) / 3;
                middle += offset;
                int x = Math.Clamp((int)(middle.X / side), 0, last), z = Math.Clamp((int)(middle.Z / side), 0, last);
                owner[f / 3] = column[x] | column[z] << 1;
            }
        }

        // Corners at places that faces of more than one square share. Asked
        // straight after Squares, of the same surface.
        public IEnumerable<int> Seams(int[] faces, int[] owner, bool[] seam)
        {
            // The piece boxes are finished. Reuse their parent links for
            // the first square (one-based), or -1 once a second touches.
            Array.Clear(up, 0, places);
            for (int from = 0; from < owner.Length; from += Batch)
            {
                int to = Math.Min(from + Batch, owner.Length);
                for (int t = from; t < to; t++)
                {
                    int square = owner[t] + 1;
                    for (int k = 0; k < 3; k++)
                    {
                        int p = spot[faces[3 * t + k]];
                        if (up[p] == 0) up[p] = square;
                        else if (up[p] != square) up[p] = -1;
                    }
                }
                yield return 0;
            }
            for (int i = 0; i < seam.Length; i++) seam[i] = up[spot[i]] < 0;
        }
    }
}
