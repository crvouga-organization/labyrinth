using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        IslandAtlas habitat;
        PlantCut stand;
        GroundGrid roots;
        readonly List<PlantObservation> patch = new List<PlantObservation>();
        // Off when the renderer plants its own blades and scans there.
        internal bool Undergrowth = true;

        // Return the fine fractions to the soil. Small pieces of litter
        // tint the bed continuously, even where there is too little mass
        // for a separate leaf. Keep weathering and wear in Landscape.
        partial void RootPigment(Surface s, Point p, V normal, ref int grass)
        {
            var atlas = ((ILayeredIsland)island).Atlas;
            if (atlas.Regrowth == null || normal.Y < .53f || s.Wear > .78f) return;
            Point geo = island.Frame.ToGeographic(p);
            float x = geo.X/SurveyGrid.Step, z = geo.Z/SurveyGrid.Step;
            int i = (int)Floor(x), j = (int)Floor(z);
            if ((uint)(i+SurveyGrid.Half) >= SurveyGrid.Side-1 ||
                (uint)(j+SurveyGrid.Half) >= SurveyGrid.Side-1) return;
            int start = (j+SurveyGrid.Half)*SurveyGrid.Side+i+SurveyGrid.Half;
            int pigment = grass;
            int TintAt(int id)
            {
                var plants = atlas.Regrowth[id];
                if (plants.Cover == 0 && plants.Litter == 0) return pigment;
                var town = atlas.Town[id];
                float live = PlantSupport.Remaining(plants.Cover,town)/255f;
                float mulch = PlantSupport.Remaining(plants.Litter,town)/255f;
                float shade = plants.Canopy/255f;
                float water = atlas.Land[id].Moisture/255f;
                var form = FieldGuide.Plant(plants.Herb).Form;
                int cover = form switch
                {
                    GrowthForm.Grass or GrowthForm.TallGrass => Mix(0x9e9149,0x487234,water),
                    GrowthForm.Reed or GrowthForm.Sedge => Mix(0xa99650,0x647b37,water),
                    GrowthForm.Fern or GrowthForm.Moss => Mix(0x858042,0x445e29,water),
                    _ => Mix(0x99854a,0x536f34,water)
                };
                int soil = Mix(0x997a43,0x553d26,.7f*water+.3f*shade);
                // The close-cut layer is continuous over established
                // stolons. Weak and exposed soils still show the bank.
                float joined = form is GrowthForm.Grass or GrowthForm.TallGrass or GrowthForm.Herb or GrowthForm.Flower
                    ? Rules.Ease(atlas.Land[id].SoilCm*.083f)*Rules.Ease(live*4.2f) : 0;
                float lit = plants.Light/255f;
                int mass = Tint(cover,.79f+.17f*lit-.094f*shade);
                int colour = Mix(pigment,mass,.74f*Sqrt(live)+.31f*joined);
                return Mix(colour,soil,Min(.83f,mulch*(.71f+.4f*shade)));
            }
            float u = Rules.Ease(x-i), v = Rules.Ease(z-j);
            int front = Mix(TintAt(start),TintAt(start+1),u);
            int back = Mix(TintAt(start+SurveyGrid.Side),TintAt(start+SurveyGrid.Side+1),u);
            grass = Mix(front,back,v);
        }

        partial void FitCommunities(GroundGrid grid, ref bool fitted)
        {
            if (!(island is ILayeredIsland layer) || layer.Atlas?.Regrowth == null) return;
            fitted = true;
            habitat = layer.Atlas;
            stand = new PlantCut(layer);
            roots = grid;
            foreach (var slab in IslandRelief.For(island).Masonry)
                if (slab.Kind == Feature.Bridge) spans.Add(slab);
            PlantFaces(atlasRock,Rooting.Rock);
        }

        internal void PlantWalls(Chunk walls)
        {
            if (stand != null) PlantFaces(walls,Rooting.Masonry);
        }

        // Run on the loading thread. A tile never claims a neighbour's
        // ground and can be fitted again in isolation. The renderer chooses
        // which of the four layers to submit for the current eye.
        internal IEnumerable<Chunk> PlantBed(int tile)
        {
            patch.Clear();
            stand.Read(tile,patch,FitShoot);
            if (patch.Count == 0 && refuges?[tile] == null) yield break;
            foreach (var site in patch)
                if (site.Tier == PlantTier.Tree) CanopyStem(site);
            if (HasMesh) yield return new Chunk(0,vertices.Take(),indices.Take(),bark:true);
            foreach (var plant in patch)
                if (plant.Tier != PlantTier.Tree) GroundPlant(plant);
            RefugeBed(tile);
            if (HasMesh)
                yield return new Chunk(0,vertices.Take(),indices.Take(),castsShadow:false,plantDetail:true);
            foreach (var spray in crownLeaves) spray.Open(this);
            foreach (var stem in leaders) stem.Open(this);
            if (HasMesh) yield return TakeCards(true);
            crownLeaves.Clear();
            leaders.Clear();
            foreach (var shoot in smallLeaves) shoot.Open(this);
            foreach (var blade in fieldBlades) blade.Open(this);
            if (HasMesh) yield return TakeCards(false);
            smallLeaves.Clear();
            fieldBlades.Clear();
        }

        // Each cutout represents a single branch or group of leaves. Its
        // lower width follows the actual surface, the two tips share wind.
        readonly List<Spray> smallLeaves = new List<Spray>();

        readonly struct Spray
        {
            readonly V origin, end, edge;
            readonly int low, high;
            readonly float wind;
            readonly byte mask;

            public Spray(V origin, V end, V edge, int low, int high, float wind, byte mask = 1)
            {
                this.origin = origin; this.end = end; this.edge = edge;
                this.low = low; this.high = high; this.wind = wind; this.mask = mask;
            }

            public static float Breadth(byte mask) => mask == 5 ? .79f : mask == 13 ? .72f : .58f;

            public void Open(Workshop bed)
            {
                V cross = V.Cross(edge,end-origin);
                if (cross.LengthSquared() <= .0000000001f) return;
                V normal = V.Normalize(cross);
                if (normal.Y < 0) normal = -normal;
                normal = V.Normalize(normal+Y*.74f);
                V side = cross.Y < 0 ? -edge : edge;
                // Roots are narrower than the sprays above them. Keep
                // broader tillering at soil level for true grass.
                V baseEdge = side*Breadth(mask);
                int a = bed.Add(origin-baseEdge,normal,low,Leaf);
                bed.Add(origin+baseEdge,normal,low,Leaf);
                bed.Add(end+side,normal,high,Leaf);
                bed.Add(end-side,normal,Tint(high,.9f),Leaf);
                bed.Face(a,a+1,a+2); bed.Face(a,a+2,a+3);
                bed.WeightCards(a,mask,Max(.012f,wind));
            }
        }

        // Phyllotaxis separates subsequent buds. The initial bearing is
        // geographic, inherited from the parent or local light gradient.
        const float Divergence = 2.3999632f;
        Point World(Point geographic) => island.Frame.ToWorld(geographic);
        V Heading(in SiteRecord site)
        {
            Point d = PlantSupport.Outward(site);
            return At(island.Frame.North.Right*d.X+island.Frame.North*d.Z,0);
        }

        static V Turn(V aim, float angle) => aim*Cos(angle)+V.Cross(Y,aim)*Sin(angle);
        static Point Horizontal(V point) => new Point(point.X,point.Z);

        bool FreeBed(Point at, float radius, bool flower = false)
        {
            // A pollinator still needs its measured blossom. Only thin
            // other shoots which would grow through a moving guardian.
            if (!flower)
                for (int k = 0; k < guardianBeds.Length; ++k)
                    if (guardianBeds[k].Occupied(at, radius)) return false;
            float lane = LaneDistance(at,radius+2);
            if (lane < radius+PlantSupport.LaneMargin) return false;
            // Use measured wall, threshold, field and doorway extents at
            // every distance. Do not assume the port or ruin is central.
            int i = SurveyGrid.Index(island.Frame.ToGeographic(at));
            bool traffic = i >= 0 && habitat.Town[i].Traffic > 0;
            float wear = traffic || at.Distance(island.Port.Center) < 96 ? island.Sample(at).Wear : 0;
            return ClearVerge(at,radius,wear);
        }

        void GroundPlant(in PlantObservation plant)
        {
            var site = plant.Site;
            var species = FieldGuide.Plant(site.Subtype);
            Point at = World(site.At);
            V outward = Heading(site);
            if (plant.Support == Rooting.Masonry || plant.Support == Rooting.Rock && HasFace(plant))
            {
                Clinging(plant);
                return;
            }
            if (!roots.Bearing(at,out var foot,out var up,out float depth))
                return;
            if (plant.Support == Rooting.Tree)
            {
                Epiphyte(plant);
                return;
            }
            // Blossoms and lily pads stay. Insects and frogs rest on them.
            if (!Undergrowth && !(plant.Tier != PlantTier.Litter && species.Form is GrowthForm.Flower or GrowthForm.Herb or GrowthForm.Lily)) return;
            if (plant.Tier == PlantTier.Litter)
            {
                if (plant.Cover >= 60 && depth == 0 && FreeBed(at,site.Radius)) Duff(plant,foot,up,outward);
                return;
            }

            // The survey establishes occupancy. At finer resolution the
            // resting surface and door and work clearances can only take
            // habitat away. A flooded bank cannot become a floating field.
            float radius = site.Radius;
            if (!species.Depth.Allows(depth)) return;
            if (species.Form == GrowthForm.Grass || species.Form == GrowthForm.TallGrass ||
                species.Form == GrowthForm.Aquatic)
            {
                Sward(plant,foot,up,outward,depth);
                return;
            }
            if (species.Form == GrowthForm.Fern) radius = Max(radius,site.Height+.61f*site.Radius);
            bool flower = species.Form is GrowthForm.Herb or GrowthForm.Flower;
            if (!FreeBed(at, radius + PlantSupport.BedMargin, flower)) return;
            switch (species.Form)
            {
                case GrowthForm.Shrub:
                    Thicket(plant,foot,outward,habitat.Land[plant.Sample].Wind/255f);
                    break;
                case GrowthForm.Lily: Lily(plant,foot,depth,outward); break;
                case GrowthForm.Fern: Fronds(plant,foot,up,outward); break;
                case GrowthForm.Moss:
                    if (ExposedRock(habitat.Land[plant.Sample])) Cushion(plant,foot,up,radius);
                    break;
                case GrowthForm.Succulent: Rosette(plant,foot,up); break;
                case GrowthForm.Herb:
                case GrowthForm.Flower: Wildflower(plant,foot,up,outward); break;
                case GrowthForm.Sedge:
                case GrowthForm.Reed: Emergent(plant,foot,up,outward); break;
            }
        }
    }
}
