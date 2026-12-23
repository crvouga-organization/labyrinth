using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Trousers or stockings that show as flakes in the middle of a skirt, seen from all around as a
        // player sees them. Drawn small without a picture: which piece is in front at each dot.
        static void CheckFlakes()
        {
            const float dot = .003f, half = .39f;
            const int side = 260;
            var depth = new float[side * side];
            var piece = new int[side * side];
            var where = new int[side * side];
            var seen = new bool[side * side];
            // How far away an apron is, and what is worn under it.
            float[] front = new float[side * side], below = new float[side * side];
            var aprons = new SortedDictionary<string, (float Area, float Worst, int Pictures, string Who)>();
            // And how far off it an apron stands, looked at from above.
            var lifts = new SortedDictionary<string, (float Off, int Dots)>();
            var stack = new Stack<int>();
            var sums = new SortedDictionary<string, (float Area, float Worst, int Pictures, string Who)>();
            // Where one looks through between two clothes, or at the inside of one. A long skirt shows that at its hem.
            var holes = new Dictionary<string, float>();
            var cast = new List<(ulong Id, bool Crew, BodyShape Shape, Labyrinth.Motion.Look Look)>();
            for (ulong id = 0; cast.Count < 28; id++)
            {
                ulong face = Rules.Stream(id, 5);
                var shape = BodyShape.Resident(face, 1.50f + .015f * (id % 24));
                var look = Labyrinth.Motion.Look.Of(People, shape, Wardrobe.For(face, 47, 20 + (int)(id % 24) * 2, .4f, (Trade)(id % 6)));
                // Few wear an apron over a long skirt, so ask for some.
                if (id < 24 || look.Wears.Contains("apron") && look.Wears.Contains("longskirt")) cast.Add((id, false, shape, look));
            }
            // The crew in what they come in, in jerkins and in mail.
            for (int id = 0; id < 12; id++)
            {
                var shape = BodyShape.For((ulong)id % 4);
                cast.Add(((ulong)id, true, shape, Labyrinth.Motion.Look.Crew(People, shape, id % 4, id < 4 ? Ware.None : id < 8 ? Ware.Jerkin : Ware.Mail)));
            }
            foreach (string doing in new[] { "stand", "walk", "kneel", "sit", "mend", "drink" })
                foreach (var (id, crew, shape, look) in cast)
                {
                    if (crew && doing is not ("stand" or "walk" or "kneel") || !crew && doing == "kneel") continue;
                    string skirt = look.Wears.Find(w => w is "longskirt" or "smockskirt" or "coatskirt" or "mailskirt" or "jerkinskirt");
                    bool apron = look.Wears.Contains("apron");
                    if (skirt == null && !apron) continue;
                    bool gown = skirt == "longskirt";
                    var body = new Dressed(People, shape, look);
                    var kind = new int[body.Corners.Length];
                    var layer = new int[body.Corners.Length];
                    int next = 0;
                    foreach (string name in look.Wears)
                        for (int end = next + People[name].Count; next < end; next++) { layer[next] = name == "apron" ? 2 : name is "longskirt" or "trousers" or "tucked" or "breeches" ? 1 : 0; kind[next] = name is "trousers" or "tucked" or "breeches" || gown && name == "stockings" ? 1 : 2; }
                    // A thigh between a sleeve and a coat is no flake.
                    for (int i = 0; i < kind.Length; i++) if (Dressed.Limb(body.Corners[i].Bones & 255)) kind[i] = 3;
                    var rig = new FigureRig(People, body);
                    var motion = new BodyMotion(shape);
                    // Somebody on foot is looked at four times in a stride, level, uphill and downhill.
                    bool walks = doing == "walk";
                    var pace = walks ? Point.Forward(0) * 1.3f : default;
                    var slope = Point.Forward(0) * (walks ? (id % 3) switch { 0 => 0, 1 => .25f, _ => -.25f } : 0);
                    BodyPose pose = default;
                    int steps = 0;
                    void Go(int count)
                    {
                        for (; count > 0; count--, steps++)
                        {
                            var here = pace * (steps / 60f);
                            var ground = new FootSupport(here, here.Dot(slope), slope);
                            pose = motion.Step(new BodyInput(here, ground.Y, 0, pace, ground, ground) { Stint = Enum.TryParse<Stint>(doing, true, out var stint) ? stint : Stint.None, Kneel = doing == "kneel" ? .22f : 0 }, 1 / 60f);
                        }
                    }
                    Go(134);
                    var faces = body.Faces[0];
                    // A long skirt is looked at from the belt down.
                    var low = new Vector3(0, gown ? .40f : apron ? .20f : 0, 0);
                    var at = new Vector3[body.Corners.Length];
                    for (int quarter = 0; quarter < (walks ? 4 : 1); quarter++)
                    {
                        Go(16);
                        rig.Solve(pose);
                        for (int i = 0; i < at.Length; i++) Dressed.Skin(rig, body.Corners[i], out at[i], out _);
                        for (int view = 0; view < 10; view++)
                        {
                            float yaw = view * MathF.PI / 5 + .1f, fall = view % 2 == 0 ? .15f : .75f;
                            var ray = new Vector3(MathF.Sin(yaw) * MathF.Cos(fall), -MathF.Sin(fall), MathF.Cos(yaw) * MathF.Cos(fall));
                            var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, ray));
                            var up = Vector3.Cross(ray, right);
                            Array.Fill(depth, float.MaxValue); Array.Clear(piece); Array.Clear(where); Array.Fill(front, float.MaxValue); Array.Fill(below, float.MaxValue); Array.Clear(seen);
                            for (int f = 0; f < faces.Length; f += 3)
                            {
                                Vector3 On(int i) { var p = at[faces[i]] + low; return new Vector3((Vector3.Dot(p, right) + half) / dot, (Vector3.Dot(p, up) + half) / dot, Vector3.Dot(p, ray)); }
                                Vector3 a = On(f), b = On(f + 1), c = On(f + 2);
                                float all = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
                                if (MathF.Abs(all) < 1e-6f) continue;
                                bool outer = Vector3.Dot(Vector3.Cross(at[faces[f + 1]] - at[faces[f]], at[faces[f + 2]] - at[faces[f]]), ray) <= 0;
                                int x0 = Math.Max(0, (int)MathF.Ceiling(Math.Min(a.X, Math.Min(b.X, c.X)))), x1 = Math.Min(side - 1, (int)Math.Max(a.X, Math.Max(b.X, c.X)));
                                int y0 = Math.Max(0, (int)MathF.Ceiling(Math.Min(a.Y, Math.Min(b.Y, c.Y)))), y1 = Math.Min(side - 1, (int)Math.Max(a.Y, Math.Max(b.Y, c.Y)));
                                for (int y = y0; y <= y1; y++)
                                    for (int x = x0; x <= x1; x++)
                                    {
                                        float u = ((x - a.X) * (c.Y - a.Y) - (y - a.Y) * (c.X - a.X)) / all, v = ((b.X - a.X) * (y - a.Y) - (b.Y - a.Y) * (x - a.X)) / all;
                                        if (u < 0 || v < 0 || u + v > 1) continue;
                                        float z = a.Z + u * (b.Z - a.Z) + v * (c.Z - a.Z);
                                        int k = y * side + x;
                                        if (outer && layer[faces[f]] == 2) front[k] = Math.Min(front[k], z);
                                        if (outer && layer[faces[f]] == 1) below[k] = Math.Min(below[k], z);
                                        if (z >= depth[k]) continue;
                                        depth[k] = z; where[k] = f;
                                        piece[k] = kind[faces[f]] == 2 && !outer ? 4 : kind[faces[f]];
                                    }
                            }
                            if (apron && ray.Z < -.6f)
                            {
                                float torn = 0;
                                for (int k = 0; k < front.Length; k++) if (front[k] < float.MaxValue && front[k] - below[k] is > .001f and < .07f) torn += dot * dot * 1e4f;
                                string who = $"{doing} {(gown ? "gown" : "trousers")}";
                                if (view % 2 == 1)
                                    for (int k = 0; k < front.Length; k++)
                                        if (front[k] < below[k] && below[k] < front[k] + .25f) lifts[who] = (lifts.GetValueOrDefault(who).Off + below[k] - front[k], lifts.GetValueOrDefault(who).Dots + 1);
                                var got = aprons.GetValueOrDefault(who);
                                aprons[who] = (got.Area + torn, Math.Max(got.Worst, torn), got.Pictures + 1, torn > got.Worst ? $"{id} view {view}" : got.Who);
                            }
                            if (skirt == null) continue;
                            int found = 0, gaps = 0;
                            for (int k = 0; k < piece.Length; k++)
                            {
                                if (piece[k] is 2 or 3 || seen[k]) continue;
                                int what = piece[k];
                                // One patch of trousers and what lies around it.
                                var patch = new List<int>();
                                int edge = 0, cloth = 0;
                                stack.Push(k); seen[k] = true;
                                while (stack.Count > 0)
                                {
                                    int q = stack.Pop(), qx = q % side, qy = q / side;
                                    patch.Add(q);
                                    for (int d = 0; d < 4; d++)
                                    {
                                        int nx = qx + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = qy + (d == 2 ? 1 : d == 3 ? -1 : 0);
                                        if (nx < 0 || ny < 0 || nx >= side || ny >= side) { edge++; continue; }
                                        int n = ny * side + nx;
                                        if (piece[n] == what) { if (!seen[n]) { seen[n] = true; stack.Push(n); } }
                                        else { edge++; if (piece[n] == 2) cloth++; }
                                    }
                                }
                                if (patch.Count > 900 || cloth < .95f * edge) continue;
                                // The slit of a coat is there to show some.
                                var mid = body.Corners[faces[where[patch[patch.Count / 2]]]].At / shape.Height;
                                if (what == 1 && (skirt is "coatskirt" or "jerkinskirt") && mid.Z > 0 && mid.Y < .59f && MathF.Abs(mid.X) < .05f) continue;
                                // So is a calf between a hem and a shoe.
                                if (what == 1 && mid.Y < (gown ? .13f : .40f)) continue;
                                if (what != 1) { gaps += patch.Count; continue; }
                                found += patch.Count;
                            }
                            holes[$"{doing,-5} {skirt}"] = holes.GetValueOrDefault($"{doing,-5} {skirt}") + gaps * dot * dot * 1e4f;
                            float area = found * dot * dot * 1e4f;
                            string key = $"{doing,-5} {skirt}";
                            var sum = sums.GetValueOrDefault(key);
                            sums[key] = (sum.Area + area, Math.Max(sum.Worst, area), sum.Pictures + 1, area > sum.Worst ? $"{id} view {view}" : sum.Who);
                        }
                    }
                }
            string told = string.Join(", ", sums.Select(x => $"{System.Text.RegularExpressions.Regex.Replace(x.Key, " +", " ")} {x.Value.Area / x.Value.Pictures:F2}"));
            Console.WriteLine($"Trousers in flakes through a skirt, cm2 a view: {told}. Gaps and insides at most {holes.Where(h => !h.Key.EndsWith("longskirt")).Max(h => h.Value / sums[h.Key].Pictures):F1}");
            Console.WriteLine("What lies under an apron shows through, cm2 a view: " + string.Join(", ", aprons.Select(x => $"{x.Key} {x.Value.Area / x.Value.Pictures:F1} at most {x.Value.Worst:F0}, off by {lifts[x.Key].Off / lifts[x.Key].Dots * 100:F1} cm")));
            Require(aprons.Count == 10, "nobody in an apron");
            foreach (var (key, s) in aprons)
            {
                Require(s.Area / s.Pictures < (key.StartsWith("walk") ? 2 : 12) && s.Worst < 60, $"an apron tears: {key}, {s.Area / s.Pictures:F0} cm2 a view, {s.Worst:F0} on {s.Who}");
                Require(key.StartsWith("stand") || key.StartsWith("walk") || lifts[key].Off / lifts[key].Dots < .06f, $"an apron stands off: {key}, {lifts[key].Off / lifts[key].Dots * 100:F1} cm");
            }
            foreach (var (key, s) in sums)
            {
                // Through the slit of a coat one may see the far thigh.
                Require(s.Area / s.Pictures < .8f && s.Worst < (key.EndsWith("coatskirt") ? 30 : 20), $"trousers show through: {key}, {s.Area / s.Pictures:F1} cm2 a view, {s.Worst:F0} on {s.Who}");
                Require(key.EndsWith("longskirt") || holes[key] / s.Pictures < 5, $"a skirt gapes: {key}, {holes[key] / s.Pictures:F1} cm2 a view");
            }
        }
    }
}
