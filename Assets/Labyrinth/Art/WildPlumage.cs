using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using static System.MathF;
using static Labyrinth.Art.Workshop;

namespace Labyrinth.Art
{
    public sealed partial class WildBody
    {
        // Work in fractions of the skull radius. Place the eyes on the
        // same shaped crown that carries the cheek and orbital markings.
        void BirdHead(float r, int cap, int throat, int bill)
        {
            bool owl = form == Creature.Owl, falcon = form == Creature.Raptor;
            bool teal = form == Creature.Waterbird && !Heron;
            bool seed = form == Creature.Songbird && Species.Activity != Behaviour.Hunt;
            bool osprey = falcon && Species.Activity == Behaviour.Fish;
            V Shape(V p)
            {
                float z = p.Z;
                float x = p.X * (1 - .102f * z);
                float y = p.Y * ((owl ? 1.04f : .878f) - .078f * z) + .06f * (1 - z * z) - .126f * z;
                if (owl && z > .49f) z += .34f * (.49f - z);
                return jaw + new V(x, y, z * (owl ? 1.083f : 1.122f)) * r;
            }
            int Markings(V p)
            {
                float cheek = Abs(p.X), z = p.Z, y = p.Y;
                int dye = Mix(cap, throat, Rules.Ease((-y - .36f) * 2.17f));
                if (owl)
                {
                    float dx = cheek - .425f, dy = y - .026f;
                    float arc = Sqrt(dx * dx + .72f * dy * dy);
                    float rim = Rules.Ease((z - .34f) * 5.4f);
                    int face = arc > .524f ? 0x453127 : Mix(0x917150, 0xe6d2ae, Rules.Ease(arc * 2.24f));
                    dye = Mix(dye, face, rim);
                    if (y > .53f) dye = Tint(dye, 1 + .216f * Cos(19 * cheek + 9 * z));
                }
                else if (teal)
                {
                    float mask = Abs(y - .18f + z * .18f);
                    dye = Mix(0x884524, 0x825035, z * z);
                    if (z < .64f)
                        dye = Mix(dye, mask > .26f ? 0xdebe87 : 0x1b5646, Rules.Ease((.441f - mask) * 8f));
                }
                else if (falcon)
                {
                    if (osprey)
                    {
                        float stripe = Abs(y - .19f - .19f * Min(0, z));
                        dye = Mix(dye, 0x3a2d26, Rules.Ease((.331f - stripe) * 6) * Rules.Ease(cheek * 3));
                    }
                    else
                    {
                        if (y < .316f) dye = Mix(0xe8d8b8, throat, Rules.Ease(-y));
                        if (y > -.717f && y < .346f && cheek > .49f)
                        {
                            float bar = Min(Abs(z - .52f - y * .17f), Abs(z + .284f - y * .22f));
                            dye = Mix(dye, 0x31241d, Rules.Ease((.21f - bar) * 6.32f));
                        }
                    }
                }
                else if (Heron)
                    dye = Mix(dye, 0x463f42, Rules.Ease((.25f - Abs(y - .33f)) * 6) * Rules.Ease(.58f - z));
                else if (form == Creature.Songbird)
                {
                    float brow = y - .272f + .172f * z;
                    if (cheek > .44f)
                    {
                        dye = Mix(dye, seed ? 0x663926 : 0x4b4630, Rules.Ease((.254f - Abs(brow + .213f)) * 8));
                        dye = Mix(dye, seed ? 0xe49c5d : 0xf1da8a, Rules.Ease((.217f - Abs(brow - .229f)) * 7));
                    }
                }
                return Tint(dye, .988f + .063f * Cos(15 * y + 4 * z) + .04f * Sin(27 * cheek + z * 12));
            }
            mesh.Coat(Head, Fur, fine ? owl ? 12 : 9 : 4, fine ? owl ? 20 : 16 : 8,
                Shape(-Z), Shape(Z), Markings(-Z), Markings(Z),
                (v, angle) =>
                {
                    float a = PI * v, band = Sin(a);
                    var p = new V(band * Cos(angle), band * Sin(angle), -Cos(a));
                    return (Shape(p), Markings(p));
                });
            foreach (int s in Sides)
            {
                V d = V.Normalize(owl ? new V(s * .421f, .059f, .893f) :
                                        new V(s * .833f, .144f, .499f));
                var origin = Shape(d);
                if (owl) d = V.Normalize(d + Z * .853f);
                float eye = r * (owl ? .211f : falcon ? .182f : teal ? .126f : .153f);
                BirdEye(origin - d * (eye * (owl ? .31f : .22f)), d, eye, owl ? 0x70441e : osprey || Heron ? 0xd9a441 :
                        falcon ? 0x966931 : form == Creature.Gull ? 0xbca174 : 0x55372b);
            }
            Bill(r, owl ? 0xe4ac59 : bill, teal, falcon || owl, seed);
        }

        void TailFan(float width, float length, int back, int tips)
        {
            V end = new V(0, breast + .08f, -length);
            if (!fine)
            {
                mesh.Loft(4, Fur, hip, end,
                    Belt(Tail, V.Lerp(hip, end, .261f), width * .597f, .025f, back),
                    Belt(Tail, V.Lerp(hip, end, .823f), width, .012f, tips));
                return;
            }
            for (int i = -3; i <= 3; ++i)
            {
                float lobe = i / 3f;
                V start = hip + X * (lobe * foldedSpan * .458f);
                V point = end + new V(lobe * width, 0, Abs(lobe) * .057f);
                Feather(Tail, start, point, X * .042f, .016f, back, tips);
            }
        }

        // Rounded ends overlap like shingles when folded. Narrow
        // the primaries toward their tips without a row of spikes.
        void Feather(int bone, V a, V b, V width, float depth, int back, int tip)
        {
            var up = V.Normalize(V.Cross(b - a, width)) * depth;
            mesh.Loft(5, Fur, a, b,
                new Section(bone, V.Lerp(a, b, .326f), width, up, back),
                new Section(bone, V.Lerp(a, b, .892f), width * .796f, up * .416f, tip));
        }

        int Plume(in Binding b, bool wing)
        {
            V p = b.At;
            if (wing)
            {
                // A pale edge at the secondary tips, a coloured panel
                // on the duck and a dark wrist on the fish hawk.
                float u = Abs(p.X) / this.wing, v = -p.Z / this.wing;
                bool duck = form == Creature.Waterbird && !Heron;
                if (duck && u > .235f && u < .58f && v > .082f)
                    return v > .23f ? 0xddd9c7 : 0x245b5c;
                if (form == Creature.Raptor && Species.Activity == Behaviour.Fish && b.Normal.Y < 0)
                    return u > .491f && u < .707f ? 0x3a312b : 0xcfc4ac;
                float striation = .811f + .096f * Cos(42 * u + 2 * v);
                int dark = Tint(b.Color, striation);
                if (u > .24f && u < .61f && v > .186f && form != Creature.Gull)
                    return Mix(dark, 0xe9d3a1, .42f);
                return dark;
            }
            if (b.Joint != Body && b.Joint != Neck) return b.Color;
            // Match the throat boundary across the neck and breast even
            // where they use different axes and move independently.
            float front = Rules.Ease((p.Z + .013f) * 3.4f);
            float light = Rules.Ease((breast - p.Y + .055f + .104f * front) * 6.41f);
            float vanes = Max(0, Sin(67 * p.Z + 54 * Abs(p.X) + 14 * p.Y));
            int baseColor = b.Joint == Body ? mantle : Mix(mantle, b.Color, Rules.Ease((p.Y - breast) * 5.9f));
            int chest = Mix(baseColor, underside, light);
            if (form == Creature.Owl || form == Creature.Raptor)
                return Mix(chest, 0x492f1e, .534f * light * vanes * vanes);
            return Tint(chest, .961f + .093f * vanes);
        }

        void BirdEye(V origin, V axis, float radius, int iris)
        {
            V across = V.Normalize(V.Cross(Y, axis)) * radius;
            V up = V.Normalize(V.Cross(axis, across)) * radius;
            V depth = axis * radius;
            Section Lid(float z, float width, float height, int back, int front = -1) =>
                new Section(Head, origin + depth * z, width * across, height * up, back, front);
            if (!fine)
            {
                mesh.Loft(5, Eye, origin - depth * 1.18f, origin + depth * .592f,
                    Lid(.072f, 1, .926f, 0x211b18));
                return;
            }
            mesh.Loft(10, Fur, origin - depth * 1.04f, origin + depth * .178f,
                Lid(-.703f, 1.56f, 1.327f, 0x33251c, 0xb39166),
                Lid(.055f, 1.13f, 1.015f, 0x4b3324, 0xb18c5e),
                Lid(.171f, .975f, .893f, 0x181412));
            mesh.Loft(10, Eye, origin - depth * .222f, origin + depth * .647f,
                Lid(.14f, .958f, .915f, 0x211810),
                Lid(.356f, .859f, .827f, Tint(iris, .57f), iris),
                Lid(.52f, .607f, .607f, 0x120e0c));
        }

        V pecking, dabble, skim;

        // Solve once for the three supports. In side view the head
        // follows a circular arc relative to the pitched breast.
        V Dip(V point, float lean, float chin, float height, float pivot)
        {
            V arm = jaw - collar;
            float drop = point.Z * Sin(chin) - point.Y * Cos(chin);
            float shoulder = breast + (collar.Y - breast) * Cos(lean) - (collar.Z - pivot) * Sin(lean);
            float reach = (height + drop - shoulder) / arm.Length();
            float arc = Acos(Rules.Clamp(reach, -1, 1)) - Atan2(arm.Z, arm.Y);
            return new V(lean, arc - lean, chin - arc);
        }

        void Bill(float r, int baseColor, bool teal, bool hook, bool seed)
        {
            float length = Heron ? .304f : seed ? .104f : teal ? .19f : hook ? .103f :
                                    form == Creature.Songbird ? .131f : .164f;
            float half = Heron ? .026f : teal ? .057f : hook ? .035f : seed ? .043f : .027f;
            float depth = Heron ? .018f : teal ? .017f : hook ? .033f : seed ? .039f : .018f;
            V root = jaw + r * (Z * .787f - Y * .196f);
            V Point(float u, float height) => root + Z * (u * length) + Y * (height * depth);
            int tip = form == Creature.Raptor ? 0x2d2b2a : teal ? 0x69625c : Tint(baseColor, .73f);
            float dip = hook ? -1.205f : -.628f;
            V end = Point(1, dip);
            pecking = Dip(end - jaw, .406f, 1.113f, .006f, .028f);
            dabble = Dip(end - jaw, .171f, .489f, WildTrail.Immersion(form), .028f);
            skim = Dip(end - jaw, .859f, 1.248f, -WildTrail.Hover, -.039f);
            if (!fine)
            {
                mesh.Loft(4, Hide, Point(-.23f, .17f), end,
                    Belt(Head, root, half, depth, baseColor, 0x382c24),
                    Belt(Head, Point(.66f, -.16f), half * (teal ? 1 : .533f),
                         depth * .69f, tip, 0x423223));
                return;
            }
            mesh.Loft(8, Hide, Point(-.23f, .17f), end,
                Belt(Head, Point(.1f, .12f), half * 1.1f, depth, baseColor, 0x352921),
                Belt(Head, Point(.4f, .16f), half, depth * .88f, baseColor, 0x422f22),
                Belt(Head, Point(.698f, hook ? .09f : -.21f), half * (teal ? 1.09f : .61f),
                     depth * (hook ? .66f : .466f), hook ? tip : baseColor, 0x29201c),
                Belt(Head, Point(.897f, hook ? -.28f : -.46f), half * (teal ? .89f : .282f),
                     depth * (hook ? .376f : .186f), tip, 0x28211b));
            int low = Tint(baseColor, .758f);
            mesh.Loft(6, Hide, Point(.081f, -.416f), Point(hook ? .841f : .967f, hook ? -.573f : dip - .056f),
                Belt(Head, Point(.31f, -.786f), half * .926f, depth * .44f, 0x3a2b21, low),
                Belt(Head, Point(.646f, -.721f), half * (teal ? 1 : .568f), depth * .277f, 0x33261f, low));
        }
    }
}
