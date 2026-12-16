using System;
using System.Linq;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using static Labyrinth.Art.IngredientLibrary;

namespace Labyrinth.Baking
{
    internal static class Inspection
    {
        internal const int TriangleBudget = 200000;
        static void Deck(IngredientModel model, int group, float half)
        {
            var v = model.Geometry.Vertices;
            Check(model.Geometry.Group == group && model.Min.Y < Harbor.Sea && model.Max.Y > Harbor.Deck + 3);
            Check(model.Min.Z <= -.97f * half && model.Max.Z >= .97f * half);
            Check(v.Any(p => Math.Abs(p.Y - Harbor.Deck) <= .02f && p.NY > .95f));
        }

        internal static void CheckFamily(Recipe recipe, IngredientFamily family)
        {
            int count = recipe.Inputs.TryGetValue("variants", out var n) ? int.Parse(n) : 0;
            var models = family.Models;
            var tiles = family.Tiles;
            var sounds = family.Sounds;
            Check(models.Sum(m => m.Geometry.Indices.Length / 3) <= TriangleBudget);
            foreach (var model in models)
            {
                var span = model.Max - model.Min;
                Check(span.X > .005f && span.Y > .005f && span.Z > .005f);
                if (recipe.Family != "people") Check(model.JointCount == 0);
                if (recipe.Family != "flagship") Check(model.Geometry.Group == 0);
            }
            int products = models.Count + tiles.Count + sounds.Count;
            switch (recipe.Family)
            {
                case "flagship":
                    Check(products == 2);
                    Deck(family.Model("schooner"), 0, Harbor.ShipHalfLength);
                    Deck(family.Model("launch"), 1, Harbor.BoatHalfLength);
                    break;
                case "houses":
                    Check(products == 6);
                    foreach (string part in new[] { "casement", "shutter", "loft", "awning", "fishmonger", "inn" })
                        Check(family.Model(part).Max.Length() < 3);
                    break;
                case "ashlar":
                    Check(products == count);
                    for (int i = 0; i < count; i++)
                    {
                        var block = family.Model("block-" + i);
                        Check(block.Min.Y == 0 && block.Max.Y == .295f && block.Max.X <= .63f);
                    }
                    break;
                case "bower":
                    Check(products == 2 * count);
                    for (int i = 0; i < count; i++)
                    {
                        var near = family.Model("near-" + i);
                        var far = family.Model("far-" + i);
                        Check(near.Identity == far.Identity && far.Geometry.Indices.Length < near.Geometry.Indices.Length);
                        Check(near.Max.Y == far.Max.Y && near.Min.Y == far.Min.Y);
                    }
                    break;
                case "leafage":
                    Check(products == count);
                    for (int i = 0; i < count; i++) Check(family.Model("frond-" + i).Max.Z < .8f);
                    break;
                case "skerries":
                    Check(products == count);
                    for (int i = 0; i < count; i++)
                    {
                        var rock = family.Model("outcrop-" + i);
                        Check(rock.Min.Y < 0 && rock.Max.Y > .5f);
                    }
                    break;
                case "people":
                    Check(products == 4);
                    for (int i = 0; i < 4; i++)
                    {
                        var body = family.Model("crew-" + i);
                        Check(body.Identity == (ulong)i && body.Height == BodyShape.For((ulong)i).Height);
                        Check(body.JointCount == (int)Bone.Count && body.Joints.Length == body.Geometry.Vertices.Length);
                        Check(body.Min.Length() < 1 && body.Max.Length() < 1);
                        var pose = Gallery.Stand(body);
                        var mesh = body.Geometry;
                        Vector3 At(int j)
                        {
                            int vertex = mesh.Indices[j];
                            var v = mesh.Vertices[vertex];
                            return Vector3.Transform(new Vector3(v.X, v.Y, v.Z), pose[body.Joints[vertex]]);
                        }
                        for (int j = 0; j < mesh.Indices.Length; j += 3)
                        {
                            var a = At(j);
                            Check(Vector3.Cross(At(j + 1) - a, At(j + 2) - a).LengthSquared() > 1e-20f);
                        }
                    }
                    break;
                case "glazes":
                    Check(products == 3);
                    foreach (string name in new[] { "timber", "stone", "linen" })
                    {
                        var tile = family.Tile(name);
                        Check(tile.Linear && tile.Width == 128 && tile.Height == 128);
                        var rgba = tile.Rgba;
                        for (int j = 0; j < rgba.Length; j += 4)
                        {
                            var normal = new Vector3(rgba[j], rgba[j + 1], rgba[j + 2]) / 127.5f - Vector3.One;
                            Check(normal.Z > 0 && Math.Abs(normal.LengthSquared() - 1) < .015f && rgba[j + 3] > 0);
                        }
                    }
                    break;
                case "pigments":
                    var ramp = family.Tile("wetness");
                    Check(products == 1 && !ramp.Linear && ramp.Width == 32 && ramp.Height == 15);
                    break;
                case "cumulus":
                    var sky = family.Tile("clouds");
                    Check(products == 1 && sky.Linear && sky.Width == 256 && sky.Height == 256);
                    for (int i = 0; i < sky.Width; i++)
                    {
                        int row = i * sky.Width;
                        Check(Math.Abs(sky.Rgba[4 * row] - sky.Rgba[4 * (row + sky.Width - 1)]) < 40);
                        Check(Math.Abs(sky.Rgba[4 * i] - sky.Rgba[4 * (i + sky.Width * (sky.Height - 1))]) < 40);
                    }
                    break;
                case "timbres":
                    Check(products == 12 && sounds.Count == 12);
                    foreach (string name in new[] { "earth", "timber", "stone", "grass", "water", "bell", "wheel",
                                                    "mechanism", "latch", "lift", "discovery", "bank" })
                    {
                        var clip = family.Sound(name);
                        Check(clip.Rate == 48000 && clip.Mono.Length > clip.Rate / 4);
                    }
                    break;
                default: throw new ArgumentException("Unknown recipe.");
            }
        }

        static float[] Coords(Vector3 p) => new[] { p.X, p.Y, p.Z };
        internal static object Measure(IngredientFamily kit) => new {
            models = kit.Models.Select(m => new {
                name = m.Name, identity = m.Identity.ToString(), vertices = m.Geometry.Vertices.Length,
                triangles = m.Geometry.Indices.Length / 3, group = m.Geometry.Group, joints = m.JointCount,
                height = m.Height, minMetres = Coords(m.Min), maxMetres = Coords(m.Max)
            }).ToArray(),
            tiles = kit.Tiles.Select(t => new {
                name = t.Name, width = t.Width, height = t.Height, linear = t.Linear,
                sha256 = Digest(t.Rgba), texels = t.Width * t.Height
            }).ToArray(),
            sounds = kit.Sounds.Select(s => new {
                name = s.Name, rate = s.Rate, samples = s.Mono.Length, seconds = s.Mono.Length / (double)s.Rate,
                peak = s.Mono.Max(x => Math.Abs((int)x)) / 32768d,
                rms = Math.Sqrt(s.Mono.Average(x => x * (double)x)) / 32768d
            }).ToArray()
        };
    }
}
