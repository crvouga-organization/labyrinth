using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Mature pigment by herbarium identity. Exposure changes the
        // sunlit faces and water stress bleaches tips on the same species.
        static int LeafColour(in PlantObservation p)
        {
            int stem = p.Site.Subtype switch
            {
                1 => 0x6f9442, 2 => 0x759334, 3 => 0x5f9039, 4 => 0x80905b, 5 => 0x356331,
                6 => 0x4b803c, 7 => 0x638829, 8 => 0x528031, 9 => 0x416334, 10 => 0x315638,
                11 => 0x5c773c, 12 => 0x4e755f, 13 => 0x679625, 14 => 0x7b8e35, 15 => 0x367c33,
                16 => 0x497937, 17 => 0x6e8837, 18 => 0x779451, 19 => 0x628233, 20 => 0x78804a,
                21 => 0x3a651e, 22 => 0x528133, 23 => 0x72a749, 24 => 0x438748, 25 => 0x549227,
                34 => 0xacac59, 35 => 0x8ea73a, 36 => 0x809644, 37 => 0xaebb63, 38 => 0x559137,
                39 => 0xab994e, 40 => 0x97994f, 41 => 0xadad5a, 42 => 0x729539, 43 => 0x7a9836,
                44 => 0x8caa4e, 45 => 0xa89f48, 46 => 0x507535, 47 => 0x62933d, 48 => 0x87924d,
                49 => 0x60a837, 50 => 0x4e852b, 51 => 0x639341, 52 => 0x437737, 53 => 0x558c44,
                54 => 0x657b32, 55 => 0x809342, 56 => 0x909b72, 57 => 0x41733e, 58 => 0x385d32,
                59 => 0x608f39, 60 => 0x84992e, 61 => 0x3d7333, 62 => 0x5b863e, 63 => 0x498445,
                64 => 0x809738, 65 => 0x478448, 66 => 0x3c7952, 67 => 0x39714d, 71 => 0x79975e,
                72 => 0x68a35b, 73 => 0x97974e, _ => 0x64923b
            };
            float dry = 1-p.Moisture/255f;
            return Tint(Mix(stem,0xc5a065,.39f*dry*dry),.87f+.25f*(p.Light/255f));
        }

        static int BoleColour(in PlantObservation plant)
        {
            int bark = plant.Site.Subtype switch
            {
                1 => 0x9b8e74, 2 => 0x735641, 4 => 0x948369, 6 => 0x8f7a5a, 7 => 0xa66341,
                9 => 0x914d2c, 10 => 0x60493f, 13 or 14 or 15 => 0x97724a,
                16 or 17 => 0x765540, _ => 0x876347
            };
            return Tint(bark,1.08f-.33f*(plant.Moisture/255f));
        }

        // The same three rings support the stem, vines and epiphytes.
        // Polygonal radius matters on a small tree. The round circumscribed
        // cylinder can be several centimetres clear of the actual bark.
        readonly struct Trunk
        {
            public readonly V Foot, Start, Waist, Fork, Perch, Reach, Lee;
            public readonly float Width, Throat, Seat, Cavity, Lining;
            public readonly int Sides;
            readonly List<Flight> flights;

            public Trunk(Workshop forest, in SiteRecord site, int sample)
            {
                var world = forest.island;
                if (!forest.roots.Bearing(forest.World(site.At),out Foot,out V up,out _))
                    throw new InvalidDataException("No ground under installed stem.");
                PlantSupport.Perch(site,out var bearing,out float level,out Throat);
                Perch = At(forest.World(bearing),level-Throat);
                V basePoint = At(forest.World(site.At),Perch.Y);
                Reach = forest.Heading(site);
                float wind = forest.habitat.Land[sample].Wind/255f;
                Lee = world is IRockSurvey survey ? At(survey.PrevailingWind,0)*wind : default;
                bool palm = FieldGuide.Plant(site.Subtype).Form == GrowthForm.Palm;
                Sides = palm ? 5 : site.Height > 8 ? 7 : 6;
                Width = PlantSupport.TrunkRadius(site);
                Start = Foot-Y*(.05f+Width*Max(.71f,(up-Y).Length()/Max(.4f,up.Y)));
                V thirst = up-Y*up.Y;
                V lean = (Perch-basePoint)*.27f + (Lee*.12f+thirst*.19f)*site.Radius;
                Fork = basePoint+lean;
                // Keep the perch horizontal, separated from the trunk.
                Seat = forest.PerchSpace(site,out Cavity,out Lining);
                flights = Seat > 0 ? forest.Departures(site.At) : null;
                float space = Max(1.7f*Throat,Seat+1.54f*Throat);
                if (V.Dot(Perch-Fork,Reach) < space)
                    Fork -= Reach*(space-V.Dot(Perch-Fork,Reach));
                if (Fork.Y <= Start.Y+.05f)
                    throw new InvalidDataException("Tree crown below fitted ground.");
                V twist = V.Cross(Y,Reach);
                float crook = site.Subtype == 4 ? 1.09f : palm ? 1.47f : .96f;
                Waist = V.Lerp(Start,Fork,.36f)+
                    (twist*(.57f-1.48f*wind)-Reach*(.19f+.67f*up.Y)-Lee*.89f)*(crook*Width);
            }

            // Extend the leading shoot away from an occupied fork.
            public V Leader(V tip) => Seat > 0 ?
                tip-Reach*Max(0,1.97f*Seat+2.3f*Throat-V.Dot(Perch-tip,Reach)) : tip;

            // A side branch over the nest can survive. Test the whole
            // sloping segment within the height of a folded adult.
            public bool Crowded(V start, V end, float radius)
            {
                if (Seat <= 0) return false;
                foreach (var flight in flights)
                    if (flight.Meets(start,end,radius)) return true;
                V a = start-Perch, d = end-start;
                float bottom = -Throat-Seat*1.6f-radius, top = Throat+Seat*1.6f+radius;
                float lo = 0, hi = 1;
                if (Abs(d.Y) < .0001f)
                {
                    if (a.Y < bottom || a.Y > top) return false;
                }
                else
                {
                    float r = (bottom-a.Y)/d.Y, s = (top-a.Y)/d.Y;
                    lo = Max(0,Min(r,s));
                    hi = Min(1,Max(r,s));
                    if (lo > hi) return false;
                }
                a.Y = d.Y = 0;
                float t = Rules.Clamp(-V.Dot(a,d)/Max(.000001f,d.LengthSquared()),lo,hi);
                return (a+d*t).LengthSquared() < (Seat+radius)*(Seat+radius);
            }

            public V Grip(float height, V outward)
            {
                float f = Rules.Clamp((height-Start.Y)/(Fork.Y-Start.Y),0,1);
                bool lower = f < .36f;
                float t = lower ? f/.36f : (f-.36f)/.64f;
                float waist = Width*.52f+Throat*1.32f*.48f;
                float r = lower ? Width*(1-t)+waist*t : waist*(1-t)+Throat*1.32f*t;
                V mid = lower ? V.Lerp(Start,Waist,t) : V.Lerp(Waist,Fork,t);
                V axis = V.Normalize(Fork-Start), u = Across(axis), v = V.Cross(axis,u);
                float a = Atan2(V.Dot(outward,v),V.Dot(outward,u));
                float side = Tau/Sides;
                float theta = a-side*(Floor(a/side)+.5f);
                return mid+(u*Cos(a)+v*Sin(a))*(r*Cos(side*.5f)/Cos(theta));
            }
        }

        // A fork, its eaves and the light reaching them are common to
        // every shoot. Height relative to the field guide measures vigour,
        // including the effects of competition and exposure at establishment.
        readonly struct Habit
        {
            public readonly Trunk Stem;
            public readonly PlantSupport.RootFan Roots;
            public readonly float Height, Radius, Top, Wind, Sun;
            public float Vigour => Roots.Vigour;
            public float Turn => Roots.Turn;
            public readonly int Bark, Leaf;
            public readonly byte Species;

            public V Bud(V tip)
            {
                V reach = tip-Stem.Foot;
                reach.Y = 0;
                float span = Radius*.746f;
                return reach.LengthSquared() > span*span ? tip-reach+V.Normalize(reach)*span : tip;
            }

            public Habit(Workshop forest, in PlantObservation plant)
            {
                var site = plant.Site;
                Stem = new Trunk(forest,site,plant.Sample);
                Species = site.Subtype;
                Height = site.Height;
                Top = site.Y+Height;
                var root = Horizontal(Stem.Foot);
                float clear = Min(forest.WallDistance(root),forest.WorkDistance(root));
                Radius = Min(site.Radius,Max(clear-.12f,V.Distance(Stem.Fork,Stem.Perch)+Stem.Throat));
                Roots = new PlantSupport.RootFan(forest.island,site);
                Wind = forest.habitat.Land[plant.Sample].Wind/255f;
                Sun = plant.Light/255f;
                Bark = Mix(BoleColour(plant),0x584738,.26f);
                Leaf = Tint(Mix(LeafColour(plant),0x2d5242,.22f),.94f+.16f*Roots.Vigour);
            }
        }

        // Keep the foundation in the same bark batch at every range.
        void CanopyStem(PlantObservation plant)
        {
            var type = FieldGuide.Plant(plant.Site.Subtype);
            var growth = new Habit(this,plant);
            var tree = growth.Stem;
            int bark = growth.Bark;
            float r = tree.Throat;
            Limb(tree.Start,tree.Fork,tree.Width,r*1.32f,bark,tree.Sides,tree.Waist);
            if (tree.Seat > 0) PerchLimb(tree,bark);
            else Limb(tree.Fork,tree.Perch,r*1.13f,r,bark,4);
            RootFlare(growth,type.Form);
            switch (type.Form)
            {
                case GrowthForm.Palm: PalmFronds(growth); break;
                case GrowthForm.Conifer: Whorls(growth); break;
                default: Spreading(growth); break;
            }
        }

        // The forest draws the stems and the crowns. A nest, a hive or a
        // roost keeps the one limb that it rests on, out from the stem.
        void HomeLimb(PlantObservation plant)
        {
            if (PerchSpace(plant.Site,out _,out _) <= 0) return;
            var growth = new Habit(this,plant);
            var tree = growth.Stem;
            V stem = At(World(plant.Site.At),tree.Fork.Y-1.6f*tree.Throat);
            if (V.Distance(stem,tree.Fork) > tree.Throat)
                Limb(stem,tree.Fork,1.4f*tree.Throat,1.13f*tree.Throat,growth.Bark,6);
            PerchLimb(tree,growth.Bark);
        }

        // Measure the part of the drip line that faces a sheltered
        // opening. The sample outside it can belong to another tile.
        float ClearLight(in Habit growth, V toward)
        {
            var tree = growth.Stem;
            Point at = Horizontal(tree.Foot+toward*(growth.Radius+SurveyGrid.Step));
            int cell = SurveyGrid.Index(island.Frame.ToGeographic(at));
            float shade = cell < 0 ? 0 : habitat.Regrowth[cell].Canopy/255f;
            float weather = growth.Wind-V.Dot(toward,tree.Lee);
            return Rules.Clamp(1-.23f*weather-.42f*shade+.1f*V.Dot(toward,tree.Reach),.32f,1);
        }

        // Keep the load-bearing wood continuous up to the last division.
        // The taper from that fork to a pin is a closed three-faced cone.
        static V Elbow(V from, V tip, V turn)
        {
            V axis = V.Normalize(tip-from);
            return V.Lerp(from,tip,.53f)+(turn-axis*V.Dot(turn,axis));
        }

        void Bough(V from, V elbow, V tip, float radius, int colour, bool old = false)
        {
            // Carry the same ordered ring through the elbow. Its normal
            // follows the whole branch so neither part can fold back on it.
            V axis = V.Normalize(tip-from);
            V u = Across(axis), v = V.Cross(axis,u);
            int first = vertices.Count;
            // A lower, older elbow has begun to sag under the outer
            // branches. Keep two rings here with the side twig between.
            V bend = old ? V.Lerp(elbow,tip,.23f) : elbow;
            int rings = old ? 3 : 2;
            for (int j = 0; j < rings; ++j)
            {
                V center = j == 0 ? from : j == rings-1 ? bend : V.Lerp(from,elbow,.73f);
                float r = j == 0 ? radius : j == rings-1 ? .65f*radius : .81f*radius;
                for (int i = 0; i < 3; i++)
                {
                    V normal = i == 0 ? u : v*(i == 1 ? .8660254f : -.8660254f)-u*.5f;
                    Add(center+normal*r,normal,Tint(colour,.82f+.14f*normal.Y),Wood);
                }
            }
            for (int j = 1; j < rings; ++j, first += 3)
            for (int i = 0; i < 3; i++)
            {
                int p = first+i, q = first+(i+1)%3;
                Face(p,q,q+3); Face(p,q+3,p+3);
            }
            TwigEnd(first,bend,tip,colour);
        }

        void Spur(V from, V tip, float radius, int colour)
        {
            V axis = V.Normalize(tip-from), u = Across(axis), v = V.Cross(axis,u);
            int first = vertices.Count;
            Add(from+u*radius,u,Tint(colour,.83f),Wood);
            V left = v*.8660254f-u*.5f, right = -v*.8660254f-u*.5f;
            Add(from+left*radius,left,Tint(colour,.78f+.24f*left.Y),Wood);
            Add(from+right*radius,right,Tint(colour,.78f+.24f*right.Y),Wood);
            TwigEnd(first,from,tip,colour);
        }

        void TwigEnd(int first, V from, V tip, int colour)
        {
            int end = Add(tip,V.Normalize(tip-from),Tint(colour,1.11f),Wood);
            for (int i = 0; i < 3; i++) Face(first+i,first+(i+1)%3,end);
        }
    }
}
