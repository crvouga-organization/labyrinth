using System;
using System.Threading;
using Labyrinth.Contracts;
using static Labyrinth.World.Geometry;
using static Labyrinth.World.Terrain;

namespace Labyrinth.World
{
    // Route along edges of the actual terrain triangles. The other diagonal
    // would jump across a dry bank at its midpoint. Equal heads drain toward
    // the earlier spill, never through a cycle or a fictitious current.
    internal sealed class Drainage
    {
        internal static readonly int[] Edges = { 1, Size, -1, -Size, Size+1, -Size-1 };
        const int Unknown = -2, Ocean = -1;
        readonly Earth[] cells;
        readonly int[] next = new int[Length], order = new int[Length], area = new int[Length];
        readonly int[] load = new int[Length];
        readonly short[] level = new short[Length];
        readonly Frontier open = new Frontier(Length);
        int count;

        internal Drainage(Earth[] cells) => this.cells = cells;

        // Priority-Flood. The outer two rings lie on the ocean floor.
        internal void Route(CancellationToken token)
        {
            Array.Fill(next, Unknown);
            int tail = 1;
            order[0] = 0;
            next[0] = Ocean;
            for (int j = 0; j < tail; j++)
            {
                if ((j & 8191) == 0) token.ThrowIfCancellationRequested();
                int i = order[j];
                level[i] = Tide;
                foreach (int step in Edges)
                {
                    int n = i + step;
                    if ((uint)n >= Length || next[n] != Unknown || Math.Abs(i % Size - n % Size) > 1) continue;
                    if (cells[n].Bed <= Tide)
                    {
                        order[tail++] = n;
                        next[n] = Ocean;
                    }
                    else
                    {
                        level[n] = cells[n].Bed;
                        next[n] = i;
                        open.Offer(n, level[n]);
                    }
                }
            }
            count = 0;
            while (open.Count > 0)
            {
                if ((count & 4095) == 0) token.ThrowIfCancellationRequested();
                int i = open.Take();
                order[count++] = i;
                area[i] = 1;
                int steepest = 0;
                for (int k = 0; k < Edges.Length; k++)
                {
                    int n = i + Edges[k];
                    if (next[n] == Unknown)
                    {
                        level[n] = Math.Max(level[i], cells[n].Bed);
                        next[n] = i;
                        open.Offer(n, level[n]);
                    }
                    else
                    {
                        int slope = (level[i] - level[n]) * (k < 4 ? 1000 : 707);
                        if (slope > steepest) { steepest = slope; next[i] = n; }
                        // A stream going across the opposite diagonal must turn
                        // at a lower vertex. The shallower leg limits projected
                        // grade over the two steps (2 reduced by the diagonal).
                        if (slope <= 0 || k >= 4 || next[n] == Ocean ||
                            Math.Abs(next[n] - i) != Size - 1 || level[n] <= level[next[n]]) continue;
                        int diagonal = Math.Min(level[i] - level[n], level[n] - level[next[n]]) * 1414;
                        if (diagonal > steepest) { steepest = diagonal; next[i] = n; }
                    }
                }
            }
            for (int j = count - 1; j >= 0; j--)
            {
                int i = order[j];
                if (next[next[i]] != Ocean) area[next[i]] += area[i];
            }
        }

        // Each centimetre of mobile load represents 0.16 m³ on the survey.
        // A storm transports the excess to the next reach. Quiet pools trap
        // it and any remainder leaving the mouth goes out to sea.
        internal void Erode(float monthlyRain)
        {
            Array.Clear(load, 0, Length);
            float runoff = MathF.Sqrt(monthlyRain / 175);
            for (int j = count - 1; j >= 0; j--)
            {
                int i = order[j], n = next[i];
                ref Earth e = ref cells[i];
                float drop = MathF.Max(0, e.Bed - level[n]) * 0.01f;
                float grade = drop / At(i).Distance(At(n));
                float resistance = e.Resistance / 255f;
                float power = runoff * MathF.Sqrt(area[i]) * grade;
                float scour = MathF.Min(0.75f, power * (0.14f - 0.095f * resistance));
                float fall = MathF.Max(0, grade - 0.47f - 0.29f * resistance) * 0.65f;
                int removed = Cm(MathF.Min(drop * 0.36f, scour + fall));
                int capacity = Round(power * 18);
                int deposit = Math.Min(32, Math.Max(0, load[i] - capacity));
                e.Bed += (short)(deposit - removed);
                load[n] += load[i] + removed - deposit;
            }
            for (int i = 0; i < Length; i++)
            {
                if (next[i] != Ocean || load[i] == 0) continue;
                // The submerged fan thins at the shoreline. Keep the exported
                // fines below low water during this short erosion step.
                cells[i].Bed += (short)Math.Min(Math.Min(32, load[i]), Math.Max(0, Tide - 1 - cells[i].Bed));
            }
        }

        // A valley must gather a perennial catchment before its tributaries
        // can sustain exposed water. Work back from those outlets, then
        // downstream from the divides. Reuse the spent sediment workspace.
        internal const int MinimumSource = 48;
        const int Perennial = 360;

        void Collect(float normal)
        {
            Array.Clear(load, 0, Length);
            for (int j = 0; j < count; j++)
            {
                int i = order[j], n = next[i];
                // Negative values encode the depth to saturated ground in
                // centimetres, offset by one to leave zero for disconnected
                // slopes. Beyond the wet valley floor allow a 2% recession
                // plus 4 cm per metre climbed. Only shallow seepage can
                // sustain a runnel through the weathered surface layer.
                if (area[i] >= Perennial) load[i] = -1;
                else if (area[i] >= MinimumSource && load[n] < 0)
                {
                    int recession = Round(2 * At(i).Distance(At(n)) + .04f * (level[i] - level[n]));
                    int depth = -load[n] - 1 + recession;
                    if (depth <= 36 + normal * .08f) load[i] = -1 - depth;
                }
            }
            // Steeper, wetter hollows need less contributing area. Once
            // collected, a runnel crosses gentler ground and pond spillways
            // without disappearing. Positive values are cut depths in cm.
            for (int j = count - 1; j >= 0; j--)
            {
                int i = order[j], n = next[i];
                if (load[i] == 0) continue;
                if (load[i] < 0)
                {
                    float grade = (level[i] - level[n]) * .01f / At(i).Distance(At(n));
                    float runoff = Saturate(normal / 400 + grade * 1.5f);
                    if (area[i] < Round(112 - 64 * runoff)) continue;
                    load[i] = 5 + Round(3 * runoff + 4 * Saturate((area[i] - MinimumSource) / 260f));
                }
                int capacity = area[i] < Perennial ? 8 + (area[i] - MinimumSource) * 42 / (Perennial - MinimumSource)
                                                  : 44 + Math.Min(45, area[i] / 52);
                load[i] = Math.Min(load[i], capacity);
                if (next[n] != Ocean) load[n] = Math.Max(load[n], load[i] + 12);
            }
        }

        internal void Inundate(LandCell[] survey, float rain, float normal = 160)
        {
            for (int i = 0; i < Length; i++)
            {
                cells[i].Stage = Tide;
                survey[i].Downstream = next[i];
                if (next[i] == Ocean) survey[i].Form |= Landform.Sea;
            }
            Collect(normal);
            float supply = MathF.Sqrt(rain / 160);
            for (int j = 0; j < count; j++)
            {
                int i = order[j], n = next[i];
                ref Earth e = ref cells[i];
                e.Catchment = (ushort)Math.Min(area[i], ushort.MaxValue);
                if (level[i] > e.Bed)
                {
                    e.Stage = level[i];
                    continue;
                }
                if (load[i] <= 0) continue;
                // Keep flood head and old incision independent of the season.
                e.Stage = level[i];
                e.Bed = (short)(e.Stage - load[i]);
                float fall = (level[i] - level[n]) * 0.01f;
                if (fall <= 0) continue;
                survey[i].Form |= Landform.Channel;
                if (next[n] == Ocean) Outfall(i, n);
                float section = MathF.Sqrt(Math.Min(50, load[i]) / 50f);
                float speed = MathF.Min(2.9f, (0.48f + MathF.Sqrt(fall) * 0.78f +
                                 0.009f * MathF.Sqrt(area[i])) * supply * section);
                var v = (At(n) - At(i)).Unit * speed;
                e.Vx = (sbyte)Round(v.X * 40);
                e.Vz = (sbyte)Round(v.Z * 40);
            }

            // Interpolate the wet cross-section to dry banks on both sides.
            for (int j = 0; j < count; j++)
            {
                int i = order[j];
                if (!cells[i].Wet) continue;
                foreach (int step in Adjacent)
                {
                    ref Earth bank = ref cells[i + step];
                    if (bank.Wet) continue;
                    bank.Stage = (short)Math.Max(bank.Stage, Math.Min(cells[i].Stage, bank.Bed - 75));
                }
            }
            Basins(survey);
        }

        // A sediment bar can be almost dry at low tide. Carry the last
        // flowing section through it, then spread the current into the
        // adjoining sea. Cuts overlap by maximum depth in any visit order.
        void Outfall(int i, int mouth)
        {
            ref readonly Earth river = ref cells[i];
            ref Earth sea = ref cells[mouth];
            Point reach = At(mouth) - At(i);
            int section = river.Stage - river.Bed;
            float grade = (river.Stage - Tide) * .01f / reach.Length;
            float scour = Saturate(MathF.Sqrt(grade) * (1 - .64f * sea.Resistance / 255f));
            int depth = Math.Max(Tide - river.Bed + 1, Round(section * (.61f + .39f * scour)));
            sea.Bed = (short)Math.Min(sea.Bed, Tide - depth);

            Point jet = reach.Unit;
            foreach (int step in Edges)
            {
                int n = mouth + step;
                if ((uint)n >= Length || next[n] != Ocean || Math.Abs(n % Size - mouth % Size) > 1) continue;
                Point arm = At(n) - At(mouth);
                float forward = jet.Dot(arm.Unit);
                if (forward <= 0) continue;
                // The effective spread of the jet increases by 19 cm per metre.
                float fraction = section / (section + arm.Length * 19);
                int cut = Round(depth * fraction * forward * forward);
                cells[n].Bed = (short)Math.Min(cells[n].Bed, Tide - cut);
            }
        }

        void Basins(LandCell[] survey)
        {
            const Landform mapped = Landform.Sea | Landform.Channel | Landform.Pond | Landform.Lake;
            for (int i = 0; i < Length; i++)
            {
                if (!cells[i].Wet || (survey[i].Form & mapped) != 0) continue;
                int tail = 1;
                order[0] = i;
                survey[i].Form |= Landform.Pond;
                for (int j = 0; j < tail; j++)
                foreach (int step in Edges)
                {
                    int n = order[j] + step;
                    if ((survey[n].Form & mapped) != 0 || !cells[n].Wet || cells[n].Stage != cells[i].Stage) continue;
                    order[tail++] = n;
                    survey[n].Form |= Landform.Pond;
                }
                if (tail * Step * Step < 640) continue;
                for (int j = 0; j < tail; j++)
                    survey[order[j]].Form = (survey[order[j]].Form & ~Landform.Pond) | Landform.Lake;
            }
        }
    }
}
