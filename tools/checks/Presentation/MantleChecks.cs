using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // What grows on one measured wall: rooted in the ground, clear of what
        // people use, and thicker for one changed cause.
        static void CheckMantle()
        {
            static WallFace Wall(ulong seed = 9, bool window = false, bool passage = false)
            {
                var face = new WallFace { Along = Vector3.UnitX, Out = Vector3.UnitZ, Half = 5.35f, Top = 7, Seed = seed, PassLeft = passage };
                for (int i = 0; i < face.Ground.Length; i++) face.Ground[i] = .08f * i;
                if (window) face.Keep.Add((-1, 1, 1, 4));
                return face;
            }
            static (Mantle Solid, Mantle Cards, Mantle Fine) Grown(WallFace face, IvyLook look)
            {
                var made = (new Mantle(), new Mantle(), new Mantle());
                Mantle.Climb(made.Item1, made.Item2, made.Item3, face, look);
                return made;
            }
            var plain = new IvyLook { Old = Vector3.One, Young = Vector3.One, Plants = 3, Vigour = 12, Curtains = .3f };
            var first = Grown(Wall(), plain);
            Require(!first.Solid.Empty && !first.Cards.Empty && !first.Fine.Empty, "nothing climbs a good wall");
            // Moving outside the maze changes what can still be seen
            // from the hill, never what grew or where it was rooted.
            var outer = Wall();
            outer.Beyond = new Mantle();
            var outside = Grown(outer, plain);
            Require(first.Cards.Corners.Select(c => c.Position).SequenceEqual(outside.Cards.Corners.Select(c => c.Position)) &&
                    first.Cards.Faces.SequenceEqual(outside.Cards.Faces) && first.Fine.Corners.SequenceEqual(outside.Fine.Corners) &&
                    first.Cards.Corners.All(c => !c.WithBed), "The view from outside changed a living shoot");
            var silhouette = outer.Beyond;
            int patches = 0;
            for (int i = 0; i < outside.Cards.Faces.Count;)
            {
                int a = outside.Cards.Faces[i], from = i;
                while (i < outside.Cards.Faces.Count && outside.Cards.Faces[i] == a) i += 3;
                if (!outside.Cards.Corners[a].WithBed) continue;
                // Only living ivy squares carry over. A raised spray has
                // a fifth vertex at its centre and four triangles.
                int rim = a + (i - from == 12 ? 1 : 0);
                for (int j = 0; j < 4; ++j)
                {
                    var p = outside.Cards.Corners[rim + j];
                    var q = outside.Cards.Corners[rim + (j + 1) % 4];
                    var r = silhouette.Corners[4 * patches + j];
                    Require(p.WithBed && Vector3.Distance(r.Position, (p.Position + q.Position) * .5f) < .0001f,
                            "The distant ivy left its support or grew over a gap");
                }
                patches++;
            }
            Require(patches > 0 && silhouette.Faces.Count == patches * 6 && silhouette.Corners.Count == patches * 4,
                    "Far ivy survived the shoots that shaded it out");
            foreach (int sign in new[] { -1, 1 })
            {
                var crest = new Stonework.Crown(new Block(default, new Point(6.65f, .65f), 17), 3 * sign, new Point(1, 0));
                var face = Wall();
                face.Bearing(crest, new Point(sign, 0), 10);
                for (int k = -21; k <= 21; ++k)
                {
                    float x = k * .25f, y = crest.Head(new Point(x * sign, 0)) - 10;
                    Require(face.Head(x) == y && face.Free(x, y) && !face.Free(x, y + .25f),
                            "A surviving vine roots above a broken step");
                }
            }
            var again = Grown(Wall(), plain);
            Require(first.Cards.Corners.SequenceEqual(again.Cards.Corners) && first.Fine.Corners.SequenceEqual(again.Fine.Corners) &&
                    first.Solid.Faces.SequenceEqual(again.Solid.Faces), "one wall grew two ways");
            Require(!first.Cards.Corners.SequenceEqual(Grown(Wall(10), plain).Cards.Corners), "two walls grew alike");
            foreach (var part in new[] { first.Solid, first.Cards, first.Fine })
                foreach (var c in part.Corners)
                    Require(MathF.Abs(c.Facing.Length() - 1) < .02f && c.Position.Z > -1.2f && c.Position.Z < 1 && c.Position.Y > -.8f && c.Position.Y < 8.6f &&
                            (c.Wears < Leaves.Pages.Length || c.Wears >= Mantle.Scan && c.Wears < Mantle.Scan + (int)Skin.Count), "growth left its wall");

            // However much climbs a wall, the leaves close over it once. What was
            // taken out from under others leaves every card whole.
            var rank = Grown(Wall(), new IvyLook { Old = Vector3.One, Young = Vector3.One, Plants = 9, Vigour = 40, Curtains = .3f });
            for (int i = 0; i < rank.Cards.Faces.Count; i += 3)
            {
                Vector3 a = rank.Cards.Corners[rank.Cards.Faces[i]].Position, b = rank.Cards.Corners[rank.Cards.Faces[i + 1]].Position, c = rank.Cards.Corners[rank.Cards.Faces[i + 2]].Position;
                Require(MathF.Max((a - b).Length(), MathF.Max((b - c).Length(), (c - a).Length())) < 2.4f, "a leaf was torn from its card");
            }
            Require(rank.Cards.Faces.Distinct().Count() == rank.Cards.Corners.Count, "growth keeps corners that nothing uses");
            Console.WriteLine($"Rank growth: {rank.Cards.Faces.Count / 3} triangles of leaves on {rank.Solid.Faces.Count / 3} of wood");
            Require(rank.Cards.Faces.Count / 3 < 900, $"a wall under rank growth costs {rank.Cards.Faces.Count / 3} triangles");

            // Growth follows a wall that leans back, all the way up it.
            var leaning = Wall(); leaning.Lean = .09f;
            var leant = Grown(leaning, plain);
            foreach (var (upright, tilted) in new[] { (first.Solid, leant.Solid), (first.Cards, leant.Cards), (first.Fine, leant.Fine) })
            {
                Require(upright.Corners.Count == tilted.Corners.Count, "a lean changed what grows");
                for (int i = 0; i < upright.Corners.Count; i++)
                {
                    Vector3 p = upright.Corners[i].Position, gone = tilted.Corners[i].Position - p;
                    // A leaf keeps its shape and goes with the point it is rooted in.
                    float ground = leaning.GroundAt(p.X), wall = .09f * Math.Clamp((7 - p.Y) / (7 - ground), 0, 1);
                    Require(MathF.Abs(gone.Z - wall) < .025f && MathF.Abs(gone.X) + MathF.Abs(gone.Y) < .02f, $"growth {p.Y:0.0} m up a leaning wall is {gone.Z - wall:0.000} m off it");
                }
            }

            // A card with fewer corners still holds all of its leaf.
            float cut0 = 0, cut1 = 0, kept = 0;
            for (int cell = 0; cell < Leaves.Count; cell++)
            {
                var measured = Leaves.Outline(cell); var few = Mantle.Tight(cell); int n = few.Length / 2;
                kept += n;
                for (int k = 0; k < n; k++)
                {
                    float ax = few[2 * k], ay = few[2 * k + 1], bx = few[2 * ((k + 1) % n)], by = few[2 * ((k + 1) % n) + 1];
                    cut1 += (ax * by - ay * bx) / 2;
                    Require(ax >= 0 && ay >= 0 && ax <= 255 && ay <= 255, $"{Leaves.At(cell).Name} reaches into the next cell");
                    for (int i = 0; i < measured.Length; i += 2)
                        Require((bx - ax) * (measured[i + 1] - ay) - (by - ay) * (measured[i] - ax) > -2 * MathF.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay)) * .01f, $"{Leaves.At(cell).Name} is cut off");
                }
                for (int i = 0, m = measured.Length; i < m; i += 2) cut0 += (measured[i] * measured[(i + 3) % m] - measured[i + 1] * measured[(i + 2) % m]) / 2f;
            }
            Require(kept < Leaves.Count * 5.7f, $"leaf cards keep {kept / Leaves.Count:0.0} corners");
            Require(cut1 < cut0 * 1.15f, $"cards with fewer corners cover {cut1 / cut0:0.00} times as much");

            // A window stays open. The middle of a leaf spray may touch its frame, no more.
            static int Inside(Mantle part, float x0, float y0, float x1, float y1)
            {
                int n = 0;
                for (int i = 0; i < part.Faces.Count; i += 3)
                {
                    var mid = (part.Corners[part.Faces[i]].Position + part.Corners[part.Faces[i + 1]].Position + part.Corners[part.Faces[i + 2]].Position) / 3;
                    if (mid.X > x0 && mid.X < x1 && mid.Y > y0 && mid.Y < y1) n++;
                }
                return n;
            }
            int open = 0, shut = 0, brushed = 0, still = 0;
            for (ulong seed = 0; seed < 12; seed++)
            {
                open += Inside(Grown(Wall(seed, window: true), plain).Cards, -.45f, 1.5f, .45f, 3.5f);
                shut += Inside(Grown(Wall(seed), plain).Cards, -.45f, 1.5f, .45f, 3.5f);
                brushed += Inside(Grown(Wall(seed, passage: true), plain).Cards, -5.3f, .9f, -4.7f, 1.7f);
                still += Inside(Grown(Wall(seed), plain).Cards, -5.3f, .9f, -4.7f, 1.7f);
            }
            // Large sprays of old leaves close a wall with fewer cards.
            Require(shut > 40 && open < shut / 12, $"leaves cover a window: {open} against {shut}");
            Require(brushed < still / 3 + 4, $"leaves grow where people brush past: {brushed} against {still}");

            // One cause at a time: a damper wall, then a fire.
            // One wall is a roll of the dice, so a dozen are compared.
            var damp = plain; damp.Vigour *= 1.6f;
            float dry = 0, wet = 0;
            for (ulong seed = 0; seed < 12; seed++)
            {
                dry += Grown(Wall(seed), plain).Cards.Faces.Count;
                wet += Grown(Wall(seed), damp).Cards.Faces.Count;
            }
            Require(wet > dry * 1.15f, $"damp walls grew {wet / dry:0.00} times what dry ones did");
            var burnt = plain; burnt.Bare = 1;
            int twigs = Leaves.At(Leaves.Of(LeafKind.Twig).First).Slice;
            Require(Grown(Wall(), burnt).Cards.Corners.All(c => c.Wears == twigs) && first.Cards.Corners.All(c => c.Wears != twigs), "fire left green leaves");

            // The faces of a hedge close: every edge between two of them is shared.
            var box = new Mantle.HedgeBox
            {
                Along = Vector3.UnitX, Out = Vector3.UnitZ, Wild = 1, Low = new Vector3(-1.6f, 0, -.6f), High = new Vector3(1.6f, 1.9f, .6f),
                Left = true, Right = true, Top = true, Front = true, Back = true, Ground = _ => 0, Lift = _ => 0
            };
            var hedge = new Mantle();
            hedge.Hedge(box, HedgeLook.Of(Theme.Overgrown));
            static (int, int, int) At(Vector3 p) => ((int)MathF.Round(p.X * 500), (int)MathF.Round(p.Y * 500), (int)MathF.Round(p.Z * 500));
            var edges = new Dictionary<((int, int, int), (int, int, int)), int>();
            for (int i = 0; i < hedge.Faces.Count; i += 3)
                for (int k = 0; k < 3; k++)
                {
                    var a = At(hedge.Corners[hedge.Faces[i + k]].Position); var b = At(hedge.Corners[hedge.Faces[i + (k + 1) % 3]].Position);
                    if (a == b) continue;
                    edges[(a, b)] = edges.GetValueOrDefault((a, b)) + 1;
                }
            // Only its foot, which stands in the ground, is open.
            int loose = edges.Count(e => !edges.ContainsKey((e.Key.Item2, e.Key.Item1)) && (e.Key.Item1.Item2 > 60 || e.Key.Item2.Item2 > 60));
            Require(loose == 0, $"a hedge gapes at {loose} edges");
            // What climbs behind a hedge is left out, and only where the hedge
            // that is drawn stands between it and any eye before the wall.
            var screened = Wall(); var bare = Wall();
            screened.Hedges.Add(new Mantle.HedgeBox
            {
                Along = Vector3.UnitX, Out = Vector3.UnitZ, From = new Vector3(21, 0, 4), Wild = 1, Low = new Vector3(-4, -.35f, -.25f), High = new Vector3(4, 4.2f, .17f),
                Left = true, Right = true, Top = true, Front = true, Ground = bare.GroundAt, Lift = _ => 0
            });
            var screen = new Mantle(); screen.Hedge(screened.Hedges[0], HedgeLook.Of(Theme.Overgrown));
            bool Behind(Vector3 from, Vector3 way)
            {
                for (int i = 0; i < screen.Faces.Count; i += 3)
                {
                    Vector3 a = screen.Corners[screen.Faces[i]].Position, u = screen.Corners[screen.Faces[i + 1]].Position - a, v = screen.Corners[screen.Faces[i + 2]].Position - a;
                    var h = Vector3.Cross(way, v); float det = Vector3.Dot(u, h);
                    if (MathF.Abs(det) < 1e-9f) continue;
                    var s = from - a; float x = Vector3.Dot(s, h) / det; var q = Vector3.Cross(s, u); float y = Vector3.Dot(way, q) / det;
                    if (x >= 0 && y >= 0 && x + y <= 1 && Vector3.Dot(v, q) / det > 0) return true;
                }
                return false;
            }
            var whole = Grown(bare, plain); var cut = Grown(screened, plain);
            int hidden = 0;
            foreach (var (all, left) in new[] { (whole.Cards, cut.Cards), (whole.Fine, cut.Fine) })
            {
                int k = 0;
                foreach (var c in all.Corners)
                {
                    if (k < left.Corners.Count && left.Corners[k].Position == c.Position) { k++; continue; }
                    hidden++;
                    // The ground hides the rest.
                    if (c.Position.Y < bare.GroundAt(c.Position.X)) continue;
                    foreach (var way in new[] { new Vector3(0, 0, 1), new Vector3(.7f, 0, .7f), new Vector3(-.7f, 0, .7f), new Vector3(0, .5f, .8f), new Vector3(0, -.3f, .9f) })
                        Require(Behind(c.Position, way), $"a leaf at {c.Position} was left out in plain sight");
                }
                Require(k == left.Corners.Count, "a hedge changed the leaves outside it");
            }
            Require(hidden > 40 && cut.Solid.Faces.Count < whole.Solid.Faces.Count, $"only {hidden} corners were left out behind a hedge");
            Console.WriteLine($"Growth: {first.Cards.Faces.Count / 3} and {first.Fine.Faces.Count / 3} triangles of leaves on {first.Solid.Faces.Count / 3} of wood over one wall, {wet / dry:0.00} times the leaves where it is damp, a hedge of {hedge.Faces.Count / 3} closes and hides {hidden} corners behind it, cards of {kept / Leaves.Count:0.0} corners cover {cut1 / cut0:0.00} times as much.");
        }
    }
}
