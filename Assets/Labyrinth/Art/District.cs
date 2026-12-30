using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    // Contract coordinates in metres. Cross(b-a,c-a) points out. Colours are sRGB.
    public readonly struct Vertex
    {
        public readonly float X, Y, Z, NX, NY, NZ, R, G, B, Material;

        internal Vertex(V p, V n, int rgb, int material)
        {
            X = p.X; Y = p.Y; Z = p.Z;
            NX = n.X; NY = n.Y; NZ = n.Z;
            R = (rgb >> 16 & 255) / 255f;
            G = (rgb >> 8 & 255) / 255f;
            B = (rgb & 255) / 255f;
            Material = material;
        }

        internal Vertex(Vertex source, V normal)
        {
            this = source;
            NX = normal.X; NY = normal.Y; NZ = normal.Z;
        }

        internal Vertex(Vertex source, float y)
        {
            this = source;
            Y = y;
        }

        internal Vertex(Vertex a, Vertex b, float t, V p)
        {
            X = p.X; Y = p.Y; Z = p.Z;
            V n = V.Normalize(V.Lerp(new V(a.NX, a.NY, a.NZ), new V(b.NX, b.NY, b.NZ), t));
            NX = n.X; NY = n.Y; NZ = n.Z;
            R = a.R + t * (b.R - a.R);
            G = a.G + t * (b.G - a.G);
            B = a.B + t * (b.B - a.B);
            Material = a.Material;
        }
    }

    // How a mesh may be thinned or cut in pieces. Four corners in a row, drawn
    // as (a, b, c) and (a, c, d), are one board, stone or pane: keep them
    // together, because the grain and the joints are read from all four. Glass
    // stays in one mesh with its lamp. In a built mesh, a quad whose shorter
    // side is under 5 cm is trim. It is less than a pixel wide beyond 100 m
    // and can go there, from the picture and from the far shadows.
    public sealed class Chunk
    {
        // 0 fixed world, 1 moving boat or associated gear, 2 water,
        // 3 rotate in world space about District.Wheel(island).
        public readonly byte Group;
        public TenderPart Davit { get; private set; }
        internal Chunk Rigged(TenderPart part) => new Chunk(1, Vertices, Indices) { Davit = part };
        // One part in the boat frame rides the straight cable. Its axle
        // translates with the launch, without taking the wave roll.
        public bool HaulWheel { get; private set; }
        internal Chunk TurningOnLine() => new Chunk(1, Vertices, Indices) { HaulWheel = true };
        public Vertex[] Vertices { get; private set; }
        public int[] Indices { get; private set; }
        // Per-vertex wind response, 0 pinned to 255 fully exposed. An empty
        // array means the entire mesh is stationary under wind.
        public readonly byte[] LeafFlex;
        // Only for the surveyed ground. Signed depth about the occupied
        // waterline, at the same 64 steps per metre as the water sheet.
        public readonly byte[] Waterline;
        // Only cutout meshes have corners. Groups of four encode the bottom
        // left, bottom right, top right, top left of a single coverage mask.
        // 1–4 twig, 5–8 grasses, 9–12 wildflowers, 13–16 fronds.
        public readonly byte[] LeafCorners;
        public readonly bool CastsShadow, Bark;
        // World-fixed meadow tips and their solid stems or fallen leaves.
        // Canopies and trunks remain visible beyond this detail layer.
        public readonly bool PlantDetail;
        // The stone the old works were cut from, all their walls taken
        // together. Zero for a mesh that nobody laid in courses.
        public int Quarry { get; internal set; }
        // Footprints of flags that survived the final cut. Their roots
        // and joints matter even after LetGo releases the high detail.
        public IReadOnlyList<(Point A, Point B, Point C)> Flagstones { get; internal set; }

        internal Chunk(byte group, Vertex[] vertices, int[] indices, byte[] leafFlex = null,
                       bool castsShadow = true, byte[] leafCorners = null, bool bark = false,
                       bool plantDetail = false, byte[] waterline = null)
        {
            Group = group; Vertices = vertices; Indices = indices;
            LeafFlex = leafFlex ?? System.Array.Empty<byte>();
            Waterline = waterline ?? System.Array.Empty<byte>();
            if (Waterline.Length > 0 && (Waterline.Length != vertices.Length || group != 0))
                throw new System.ArgumentException("One sounding per bank vertex.",nameof(waterline));
            LeafCorners = leafCorners ?? System.Array.Empty<byte>();
            CastsShadow = castsShadow;
            Bark = bark;
            PlantDetail = plantDetail || LeafCorners.Length != 0 && !castsShadow;
            if (PlantDetail && (castsShadow || bark || group != 0))
                throw new System.ArgumentException("Plant detail must be fixed and shadowless.",nameof(plantDetail));
            if (LeafFlex.Length != 0 && LeafFlex.Length != vertices.Length)
                throw new System.ArgumentException("One wind weight per vertex.", nameof(leafFlex));
            if (LeafCorners.Length != 0 && (LeafCorners.Length != vertices.Length || bark))
                throw new System.ArgumentException("One corner per leaf vertex.", nameof(leafCorners));
        }

        // Its faces are drawn from somewhere else. What stays says what it was
        // made of and where its lamps hang: glass, and a corner between two lamps.
        public void LetGo()
        {
            var kept = new System.Collections.Generic.List<Vertex>();
            for (int i = 0; i < Vertices.Length; i++)
                if (i == 0 || Vertices[i].Material == 5 || Vertices[i - 1].Material == 5) kept.Add(Vertices[i]);
            Vertices = kept.ToArray();
            Indices = System.Array.Empty<int>();
        }
    }

    public static partial class District
    {
        // Fit a mounted chart on the loading thread. Resolve all district parts
        // before handing the first batch to the renderer.
        public static IEnumerable<Chunk> Build(IIsland island, IngredientLibrary ingredients, bool groupByStreet = false,
                                               WildlifeRoutes wildlife = null, WildSupports supports = null, bool undergrowth = true) =>
            Finished(Steps(island, ingredients, groupByStreet, wildlife, supports, undergrowth));

        internal static IEnumerable<Chunk> Finished(IEnumerable<Chunk> steps)
        {
            foreach (var chunk in steps) if (chunk != null) yield return chunk;
        }

        // The same island for a host with one thread. Fitting the ground takes
        // seconds in a browser, so a null marks each place to rest inside it.
        // Skip the undergrowth or water sheet when the host draws its own.
        // Keep the fitted bed, water levels and contact shade in both cases.
        public static IEnumerable<Chunk> Steps(IIsland island, IngredientLibrary ingredients, bool groupByStreet = false,
                                               WildlifeRoutes wildlife = null, WildSupports supports = null, bool undergrowth = true,
                                               bool waterSheet = true)
        {
            if (island == null) throw new System.ArgumentNullException(nameof(island));
            if (ingredients == null) throw new System.ArgumentNullException(nameof(ingredients));
            var art = new Workshop(island, new DistrictParts(ingredients))
            {
                Undergrowth = undergrowth, WaterSheetNeeded = waterSheet
            };
            art.SurveyRefuges(wildlife, supports);
            foreach (var chunk in ingredients.Fleet(island.Port.Harbor)) yield return chunk;
            foreach (var chunk in Shore(island, art, ingredients, groupByStreet)) yield return chunk;
        }

#if !UNITY_5_3_OR_NEWER
        // Standalone geometry studies can compare the unfitted recipes.
        public static IEnumerable<Chunk> Build(IIsland island) => Finished(Unfitted(island));

        static IEnumerable<Chunk> Unfitted(IIsland island)
        {
            var art = new Workshop(island);
            art.Schooner();
            yield return art.Take();
            if (island.Port.Harbor.Davits)
            {
                art.ShipTender();
                yield return art.Take(1).Rigged(TenderPart.Cutter);
            }
            else
            {
                art.Launch();
                yield return art.Take(1);
            }
            foreach (var chunk in Shore(island, art, null)) yield return chunk;
        }
#endif

        static IEnumerable<Chunk> Shore(IIsland island, Workshop art, IngredientLibrary ingredients,
                                        bool groupByStreet = false)
        {
            art.Quay();
            yield return art.Take();
            foreach (var chunk in art.LandscapeSteps()) yield return chunk;
            var mount = Wheel(island);
            foreach (var street in art.Village(mount, groupByStreet)) yield return street;
            art.Mill(mount);
            if (island is ISettlement town) art.PitWheel(MillShaft.For(town).Grist);
            yield return art.Take(3);
            // The accommodation is a separate, stationary batch. Keep
            // the launch and wheel in their own moving frames.
#if !UNITY_5_3_OR_NEWER
            if (ingredients == null)
            {
                art.Quarters();
                yield return art.Take();
                if (island.Port.Harbor.Davits)
                {
                    art.DavitPair();
                    yield return art.Take();
                    for (TenderPart part = TenderPart.Shutter; part <= TenderPart.Drums; part++)
                    {
                        art.RiggingPiece(part);
                        yield return art.Take(1).Rigged(part);
                    }
                }
                else
                {
                    art.TractionWheel();
                    yield return art.Take(1).TurningOnLine();
                }
            }
            else
#endif
            {
                yield return ingredients.Quarters(island.Port.Harbor);
                if (island.Port.Harbor.Davits)
                    foreach (var part in ingredients.Tackle(island.Port.Harbor)) yield return part;
                else yield return ingredients.HaulWheel();
            }
            var harbor = island.Port.Harbor;
            for (int i = 0; i < harbor.Wharf.Count; i++)
            {
                art.PierStage(harbor.Wharf.House(harbor,i));
                yield return art.Take();
            }
            foreach (var vine in art.Vines) yield return vine;

            foreach (var rest in art.MasonrySteps()) yield return rest;
            if (art.HasMesh)
            {
                yield return null;
                Chunk stone = null;
                foreach (var part in art.WeldSteps())
                {
                    if (part == null) yield return null;
                    else stone = part;
                }
                stone.Flagstones = art.Flagstones;
                yield return null;
                if (art.Undergrowth)
                {
                    art.PlantWalls(stone);
                    yield return null;
                }
                // The walls of an issued chart are modelled stone by stone.
                if (island is ILayeredIsland { Atlas: { } }) stone.Quarry = Workshop.OneQuarry(stone);
                yield return null;
                var ivy = art.Ivy();
                if (ivy != null) yield return ivy;
                yield return stone;
            }
            foreach (var chunk in art.WildGround()) yield return chunk;
        }
    }

    internal sealed partial class Workshop
    {
        const int Matte = 0, Wood = 1, Metal = 2, Cloth = 3, Leaf = 4, Glass = 5, Water = 6, Earth = 7;
        // Claddings that need a scan of their own. The renderer lights shakes
        // and reed as timber, slate and rubble as stone, laid rope as cloth.
        // Fired is clay out of a kiln, for a tile that is not one flat panel.
        // See Finishes.cs.
        const int Shake = 8, Reed = 9, Slate = 10, Rubble = 11, Rope = 12, Fired = 13;
        // A reflecting surface held in a basin has no river flow field.
        const int StillWater = 14;
        // Earth, lime, tar and iron. The few paints are old and thin, the way
        // ochre, red oxide and verdigris look after some winters by the sea.
        const int Tar = 0x2b2a28, Iron = 0x3b3e41, Pine = 0x3f4d45, Jade = 0x5f7f70,
            Gold = 0xb58d50, Brass = 0x9b7242, Copper = 0x7f523b, Red = 0x82402f,
            Linen = 0xdccfae, Hemp = 0xa9916b, Teak = 0x7b5b40, Oak = 0x957650,
            Pitch = 0x352b22, Umber = 0x5b4535, Glow = 0xffbc55;
        const float Tau = 2 * PI;
        static readonly V X = V.UnitX, Y = V.UnitY, Z = V.UnitZ;
        static readonly int[] Sides = { -1, 1 };
        readonly IIsland island;
        readonly IIslandLevels levels;
        readonly Harbor harbor;

        readonly DistrictParts parts;

        internal Workshop(IIsland island, DistrictParts parts = null)
        {
            this.island = island;
            levels = island as IIslandLevels;
            harbor = island.Port.Harbor;
            this.parts = parts;
        }

        internal bool HasMesh => indices.Count != 0;
        // Countryside cover is drawn, not collided, and must not enter the shadow map.
        bool shadeMeshes = true;

        static V At(Point p, float h) => new V(p.X, h, p.Z);
        static V Rad(float angle) => new V(Sin(angle), 0, Cos(angle));
        V Ground(Point p) => At(p, Level(p));
        static int Byte(float x) => (int)Rules.Clamp(x + .5f, 0, 255);
        internal static int Tint(int rgb, float value) =>
            Byte((rgb >> 16) * value) << 16 | Byte((rgb >> 8 & 255) * value) << 8 | Byte((rgb & 255) * value);
        internal static int Mix(int a, int b, float t)
        {
            float w = 1 - Rules.Clamp(t, 0, 1);
            return Byte((a >> 16) * w + (b >> 16) * (1 - w)) << 16 |
                   Byte((a >> 8 & 255) * w + (b >> 8 & 255) * (1 - w)) << 8 |
                   Byte((a & 255) * w + (b & 255) * (1 - w));
        }

        int Add(V p, V n, int color, int mat)
        {
            vertices.Add(new Vertex(p, n, color, mat));
            return vertices.Count - 1;
        }

        void Face(int a, int b, int c)
        {
            indices.Add(a); indices.Add(b); indices.Add(c);
        }

        void Tri(V a, V b, V c, V outward, int color, int mat = Matte, int tip = -1)
        {
            V n = V.Cross(b - a, c - a);
            if (n.LengthSquared() < 1e-14f) return;
            if (V.Dot(n, outward) < 0) { (a, b) = (b, a); n = -n; }
            n = V.Normalize(n);
            Face(Add(a, n, color, mat), Add(b, n, color, mat), Add(c, n, tip < 0 ? color : tip, mat));
        }

        // First and last edges can carry different pigments (e.g. rain-darkened feet).
        void Panel(V a, V b, V c, V d, V outward, int color, int mat = Matte, int end = -1)
        {
            V n = V.Cross(c - a, d - b);
            if (n.LengthSquared() < 1e-14f) return;
            if (V.Dot(n, outward) < 0) { (a, b) = (b, a); (d, c) = (c, d); n = -n; }
            n = V.Normalize(n);
            int i = Add(a, n, color, mat);
            Add(b, n, color, mat);
            Add(c, n, end < 0 ? color : end, mat);
            Add(d, n, end < 0 ? color : end, mat);
            // A piece cut to a point, as under the top of a hip, has one face.
            if (V.Cross(b - a, c - a).LengthSquared() > 1e-14f) Face(i, i + 1, i + 2);
            if (V.Cross(c - a, d - a).LengthSquared() > 1e-14f) Face(i, i + 2, i + 3);
        }

        // Full edge vectors allow cross-grain joinery, tilted roofs and rotated façades.
        void Slab(V p, V x, V y, V z, int color, int mat = Wood)
        {
            x *= .5f; y *= .5f; z *= .5f;
            int baseColor = Tint(color, .87f);
            foreach (int s in Sides)
            {
                V a = p + x * s, b = p + y * s, c = p + z * s;
                Panel(a-y-z, a-y+z, a+y+z, a+y-z, x*s, baseColor, mat, color);
                Panel(b-x-z, b-x+z, b+x+z, b+x-z, y*s, s > 0 ? color : baseColor, mat);
                Panel(c-x-y, c+x-y, c+x+y, c-x+y, z*s, baseColor, mat, color);
            }
        }

        void Box(V p, float w, float h, float d, int color, int mat = Wood) =>
            Slab(p, X*w, Y*h, Z*d, color, mat);

        static V Across(V axis) => V.Normalize(V.Cross(Abs(axis.Y) > .98f ? X : Y, axis));

        void Beam(V a, V b, float width, int color, int mat = Wood, float height = 0)
        {
            V axis = V.Normalize(b-a), u = Across(axis);
            Slab((a+b)*.5f, u*width, V.Cross(axis,u)*(height > 0 ? height : width), b-a, color, mat);
        }

        void Spar(V a, V b, float r, float t, int color, int mat = Wood, int count = 8, bool caps = true)
        {
            V axis = V.Normalize(b-a), u = Across(axis), v = V.Cross(axis, u);
            V prev = u;
            int foot = Tint(color, .84f);
            for (int i = 1; i <= count; i++)
            {
                float angle = i * Tau / count;
                V next = i == count ? u : u*Cos(angle) + v*Sin(angle);
                Panel(a+prev*r, a+next*r, b+next*t, b+prev*t, prev+next, foot, mat, color);
                if (caps)
                {
                    Tri(a+prev*r, a+next*r, a, -axis, foot, mat);
                    Tri(b+prev*t, b+next*t, b, axis, color, mat);
                }
                prev = next;
            }
        }

        void Turn(V p, int mat, int count, params (float h, float r, int color)[] rings)
        {
            for (int i = 1; i < rings.Length; i++)
            {
                var a = rings[i-1]; var b = rings[i];
                Spar(p+Y*a.h, p+Y*b.h, a.r, b.r, b.color, mat, count, false);
            }
            var top = rings[rings.Length-1];
            V center = p + Y*top.h;
            for (int i = 0; i < count; i++)
                Tri(center+Rad(i*Tau/count)*top.r, center+Rad((i+1)*Tau/count)*top.r, center, Y, top.color, mat);
        }

        void Cord(V a, V b, float sag, float radius, int color = Hemp, int steps = 7)
        {
            V prev = a;
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i / steps;
                V next = V.Lerp(a,b,t) - Y*(4*sag*t*(1-t));
                Spar(prev, next, radius, radius, color, Rope, 5, false);
                prev = next;
            }
        }

        void Hoop(V p, V u, V v, float radius, float gauge, int color, int mat, int count = 16)
        {
            Ring(p,u,v,radius,radius,gauge,color,mat,count,1);
        }

        // Joined tube sections keep the same roll around a hoop or a flat coil.
        void Ring(V p, V u, V v, float start, float finish, float gauge, int color,
                  int mat, int count, float turns)
        {
            const int sides = 6;
            int first = vertices.Count;
            V axis = V.Cross(u,v);
            bool closed = start == finish;
            for (int i = 0; i <= count; i++)
            {
                float t = i/(float)count;
                float a = t*Tau*turns;
                V radial = u*Cos(a)+v*Sin(a);
                V center = p+radial*(start+(finish-start)*t);
                for (int j = 0; j < sides; j++)
                {
                    if (closed && i == count) break;
                    float angle = j*Tau/sides;
                    V n = radial*Cos(angle)+axis*Sin(angle);
                    int c = mat == Cloth ? Tint(color,(i+j)%3 == 0 ? .81f : 1.02f) : color;
                    Add(center+n*gauge,n,c,mat);
                }
                if (i == 0) continue;
                int previous = first+(i-1)*sides;
                int next = closed && i == count ? first : first+i*sides;
                for (int j = 0; j < sides; j++)
                {
                    int k = (j+1)%sides;
                    Face(previous+j,next+j,next+k);
                    Face(previous+j,next+k,previous+k);
                }
            }
        }
    }
}
