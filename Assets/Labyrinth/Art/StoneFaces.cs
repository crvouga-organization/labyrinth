using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // A mitre often has four edges in different planes. Resolve the
        // break on the diagonal instead of smoothing it into a warped face.
        void Facet(V a, V b, V c, V d, V n, int heel, int top)
        {
            Tri(a, b, c, n, heel, Matte, top);
            Tri(c, d, a, n, top, Matte, heel);
        }

        static bool CanDress(V a, V b, V c, V d, V e, V n, bool whole)
        {
            V mid = (a + b + c + e) * .25f;
            float Area(V p, V q, V r) => V.Dot(V.Cross(q - p, r - p), n);
            float sign = Area(a, b, mid) < 0 ? -1 : 1;
            bool Fits(V p, V q, V r) => sign * Area(p, q, r) > .001f;
            if (!Fits(b, c, mid) || !Fits(e, a, mid)) return false;
            if (!whole) return Fits(b, c, e) && Fits(c, e, a);
            // A split upper stone can face either way. Both diagonals
            // across its undressed field have to stay inside the bed.
            return Fits(c, d, mid) && Fits(d, e, mid) && Fits(b, c, d) && Fits(d, e, a) &&
                   Fits(c, d, a) && Fits(d, e, b);
        }

        // Bring a single lip along the bond. Its ends die into the
        // dressed returns. Both blocks at a joint share the whole profile.
        void CrossTie(V a, V b, V c, V d, V n, StoneArm arm, float depth, bool first, bool last, bool key)
        {
            V toe = n * ((WallRadius - depth) * (1 - arm.Loss * .38f));
            V left = first ? default : toe, right = last ? default : toe;
            V p = V.Lerp(a, d, .26f) + left, q = V.Lerp(b, c, .26f) + right;
            V r = V.Lerp(c, b, .14f) + right * .87f, s = V.Lerp(d, a, .14f) + left * .87f;
            int shadow = Tint(arm.Rock, .29f + .18f * arm.Loss);
            int lip = Tint(arm.Rock, key ? 1.26f : 1.06f);
            Facet(a, b, q, p, n, shadow, Tint(shadow, .83f));
            Panel(p, q, r, s, n, Tint(arm.Rock, .63f), Matte, lip);
            Facet(s, r, c, d, n, lip, Tint(lip, .73f));
        }

        // Across deep banks the end of a long tie alternates with the
        // broad face of the stretcher beside it. Give both a common bed.
        void Header(V a, V b, V c, V d, V n, int heel, int face, float wear, bool end)
        {
            V step = n * (end ? .062f - .017f * wear : .024f);
            float seat = end ? .39f : .19f;
            V p = V.Lerp(a, d, seat) + step, q = V.Lerp(b, c, seat) + step;
            V r = V.Lerp(b, c, .89f) + step, s = V.Lerp(a, d, .89f) + step;
            V jamb = V.Normalize(b - a);
            V rake = (q - p) * (end ? .084f : .039f);
            p += rake; q -= rake;
            V head = (r - s) * (end ? .057f : .039f);
            s += head; r -= head;
            int lip = Mix(face, 0xd6b98d, end ? .48f : .19f);
            Panel(a, b, q, p, n, Tint(heel, .86f), Matte, heel);
            Panel(p, q, r, s, n, heel, Matte, lip);
            Facet(s, r, c, d, n, lip, face);
            Facet(a, p, s, d, -jamb, Tint(heel, .89f), face);
            Facet(b, q, r, c, jamb, Tint(heel, .89f), face);
        }

        // Keep the broad bed plumb. A tilted fourth corner on a tall ashlar
        // was enough to select the lime finish of a tapered harbour wall.
        // Put the fracture on the margin, where the stone has actually lost
        // section. The four fillets share every edge with their neighbours.
        void Boss(V a, V b, V c, V d, V n, int heel, int face, float loss, float grain, bool dressed)
        {
            float cut = dressed ? .115f : .11f + .18f * loss;
            V push = n * (dressed ? .031f : .044f - .017f * loss);
            V mid = (a + b + c + d) * .25f;
            V p = V.Lerp(a, mid, cut * (.98f + .39f * grain)) + push;
            V q = V.Lerp(b, mid, cut) + push;
            V r = V.Lerp(c, mid, cut * (.94f + .51f * loss)) + push;
            V s = V.Lerp(d, mid, cut * (.86f + grain)) + push;
            int joint = Tint(heel, .84f);
            Panel(a, b, q, p, n, joint, Matte, heel);
            Facet(b, c, r, q, n, joint, Tint(face, .93f));
            Panel(c, d, s, r, n, Tint(face, 1.04f));
            Facet(d, a, p, s, n, joint, Tint(heel, .94f));
            Panel(p, q, r, s, n, heel, Matte, face);
        }

        // Tall slabs protect the dry store. Alternate a broad slab
        // with a deeper upright carrying the projecting head back to
        // the plinth. The parted arris remains inside its seat.
        void Orthostat(V a, V b, V c, V d, V n, int heel, int face, float split, float load)
        {
            float edge = .145f + .15f * split;
            V rise = n * (.050f + .018f * load);
            V left = V.Lerp(a, b, edge), right = V.Lerp(b, a, edge);
            V p = V.Lerp(left, V.Lerp(d, c, edge), .14f) + rise;
            V q = V.Lerp(right, V.Lerp(c, d, edge), .14f) + rise;
            V r = V.Lerp(V.Lerp(b, a, .071f), V.Lerp(c, d, .071f), .906f) + rise;
            V s = V.Lerp(V.Lerp(a, b, .071f), V.Lerp(d, c, .071f), .906f) + rise;
            int foot = Tint(heel, .90f), top = Mix(face, 0xc7a476, .21f);
            Panel(a, b, q, p, n, foot, Matte, heel);
            Panel(p, q, r, s, n, heel, Matte, top);
            Facet(a, p, s, d, n, foot, face);
            Facet(b, c, r, q, n, foot, face);
            Facet(s, r, c, d, n, Tint(top, .89f), face);
        }

        // Broad battered liners keep joints out of the damp toe of
        // a collecting court. A narrow splay throws the wash forward.
        // Cut back the whole slab towards the drier head.
        void Liner(V a, V b, V c, V d, V n, int heel, int head, float fracture, float wet, float wick, float salt)
        {
            float reach = .066f - .021f * fracture;
            V seat = (b - a) * .049f, brow = (c - d) * .064f;
            V p = V.Lerp(a, d, .061f) + seat + n * reach;
            V q = V.Lerp(b, c, .061f) - seat + n * reach;
            V s = V.Lerp(a, d, .86f) + brow + n * .031f;
            V r = V.Lerp(b, c, .86f) - brow + n * .031f;
            int dark = Mix(heel, 0x264a43, .25f + .59f * wet);
            int pale = Mix(head, 0xd1ccb0, .24f);
            Panel(a, b, q, p, n, Tint(dark, .88f));
            Facet(b, c, r, q, n, dark, head);
            Panel(c, d, s, r, n, pale);
            Facet(d, a, p, s, n, heel, dark);
            // Follow the grade under each end. Keep the cuts fixed
            // when only damp changes. A low stain grades into the
            // lighter minerals left along a fractured, salty face.
            float Lift(V point)
            {
                float ground = StoneBed(new Point(point.X, point.Z));
                return Rules.Clamp((ground + .87f + .59f * fracture - p.Y) / (s.Y - p.Y), .19f, .73f);
            }
            float x = Lift(p), y = Lift(q);
            V l = V.Lerp(p, s, x), k = V.Lerp(q, r, y);
            V g = V.Lerp(p, s, x + .16f), f = V.Lerp(q, r, y + .16f);
            float damp = Rules.Ease((wick + .23f - ((k.Y + l.Y) * .5f - a.Y)) / .49f);
            int wash = Mix(heel, 0x3e5c45, .56f * damp);
            int crust = Mix(head, 0xcebf96, damp * (.18f + .35f * salt));
            Facet(p, q, k, l, n, dark, wash);
            Facet(l, k, f, g, n, wash, crust);
            Facet(g, f, r, s, n, crust, pale);
        }

        // Two staggered beds share a continuous broken line. A projecting
        // stone keys into the seat above on both sides of a vertical joint.
        // A dropped arris cuts the same corner off the face and both
        // returns. Keep the heel broad on a sound, unweathered bed.
        void Joggle(V a, V b, V c, V d, V e, V n, float loss, float grain, int heel, int skin, bool whole, float openSeam)
        {
            if (a.Y > c.Y) (heel, skin) = (skin, heel);
            float cut = .059f + .168f * loss + .076f * grain;
            V push = n * (.030f + .012f * grain - .012f * loss);
            V mid = (a + b + c + e) * .25f;
            V p = V.Lerp(a, mid, cut) + push, q = V.Lerp(b, mid, cut) + push;
            V r = V.Lerp(c, mid, cut) + push, s = V.Lerp(e, mid, cut) + push;
            V key = V.Lerp(d, mid, cut) + push;
            // Clip a corner only while the common key still sees both
            // ends of the new arris. Either bed can be laid upside down.
            float Area(V x, V y, V z) => V.Dot(V.Cross(y - x, z - x), n);
            bool forward = Area(p, q, key) > 0;
            float stress = loss * (.31f + .91f * grain);
            V toe = V.Lerp(p, q, .036f + stress * .29f);
            V lip = V.Lerp(p, s, .15f + loss * .37f);
            bool chip = whole && stress > .23f && (forward ? 1 : -1) * Area(lip, toe, key) > .001f;
            int dark = Tint(heel, .86f - .53f * openSeam);
            Panel(a, b, q, chip ? toe : p, n, Tint(heel, .95f - .56f * openSeam));
            // Cut the long returns separately along the diagonal. A shallow
            // rake on a tall key otherwise reads as a plastered wall.
            Facet(b, c, r, q, n, dark, Tint(skin, .91f - .49f * openSeam));
            Facet(e, a, chip ? lip : p, s, n, dark, Tint(heel, .90f - .43f * openSeam));
            if (!whole)
            {
                Panel(c, e, s, r, n, Tint(skin, 1 - .38f * openSeam));
                Panel(p, q, r, s, n, heel, Matte, skin);
                return;
            }
            Panel(c, d, key, r, n, Tint(skin, .95f - .39f * openSeam));
            Panel(d, e, s, key, n, Tint(skin, .95f - .39f * openSeam));
            int left = Add(chip ? toe : p, n, heel, Matte);
            int right = Add(q, n, heel, Matte);
            int corner = Add(r, n, skin, Matte);
            int peak = Add(key, n, skin, Matte);
            int end = Add(s, n, skin, Matte);
            int heelEnd = chip ? Add(lip, n, heel, Matte) : left;
            void Fan(int i, int j)
            {
                if (forward) Face(i, j, peak);
                else Face(j, i, peak);
            }
            Fan(left, right);
            Fan(right, corner);
            Fan(end, heelEnd);
            if (chip)
            {
                Fan(heelEnd, left);
                Tri(lip, toe, a, n, Mix(skin, 0xceac84, .21f), Matte, dark);
            }
        }

        // Keep a large split bed visible across the court. A single
        // arris catches the sky where it meets the broken joint.
        void Crag(V a, V b, V c, V d, V e, V n, float grain, float loss, int color, bool whole)
        {
            if (grain < .5f) { (a, b) = (b, a); (c, e) = (e, c); }
            int foot = Tint(color, .92f);
            int lip = Tint(color, 1.04f);
            if (a.Y > c.Y) (foot, lip) = (lip, foot);
            if (!whole)
            {
                Panel(a, b, c, e, n, foot, Matte, lip);
                return;
            }
            // A sound high bed keeps its full corner. Cut a chip only
            // where both old damage and the weak end of this vein meet.
            if (loss * (1.25f - grain) < .29f)
            {
                Panel(a, b, d, e, n, foot, Matte, lip);
                Tri(b, c, d, n, foot, Matte, lip);
                return;
            }
            // Chip the exposed corner, leaving the other two thirds
            // on the bed. Keep the fall of the wash vertical.
            V key = V.Lerp(c, (b + d) * .5f, .103f + .39f * loss) + n * (.030f + .034f * grain);
            Panel(a, b, d, e, n, foot, Matte, lip);
            Tri(b, key, d, n, color, Matte, lip);
            Tri(b, c, key, n, Tint(color, .87f), Matte, lip);
            Tri(c, d, key, n, Tint(color, .91f), Matte, lip);
        }

        // Under a heavy cap the lip throws water clear of the split
        // face. Keep the central bed vertical and cut the fall back
        // through the two angled margins up to full bearing width.
        void HighBed(V a, V b, V c, V d, V n, int heel, int face, float loss, float grain)
        {
            float rise = .76f + .16f * grain;
            float cut = .05f + .13f * loss;
            V left = V.Lerp(a, d, rise), right = V.Lerp(b, c, rise);
            V forward = n * V.Dot(left - a, n);
            V p = V.Lerp(left, right, cut) - forward;
            V q = V.Lerp(right, left, cut * (.73f + grain * .62f)) - forward;
            Panel(a, b, q, p, n, Tint(heel, .92f), Matte, Mix(heel, face, .46f));
            Panel(p, q, c, d, n, Tint(heel, .54f), Matte, Tint(face, .84f));
            Tri(a, p, d, n, heel, Matte, face);
            Tri(b, q, c, n, heel, Matte, face);
        }

        void SplitFace(V a, V b, V c, V d, V n, int heel, int skin, float loss, float grain)
        {
            if (grain < .5f) { (a, b) = (b, a); (c, d) = (d, c); }
            V tip = c + (b - c) * (.047f + .077f * loss) + (d - c) * (.028f + .034f * loss) +
                    n * (.038f + .014f * grain);
            Facet(a, b, tip, d, n, Tint(heel, .94f), skin);
            Tri(b, c, tip, n, Tint(heel, .86f), Matte, skin);
            Tri(c, d, tip, n, Tint(skin, .88f), Matte, skin);
        }

        // A thick drip over a protected bed. Quoins keep their full head.
        // Loose arrises retreat only into the measured surviving section.
        void Coping(IslandAtlas atlas, StoneArm arm)
        {
            var profile = arm.Profile;
            float w = arm.End;
            if (!profile.Stepped)
            {
                Ridge(atlas, arm, -w, w, arm.Wall.Top);
                return;
            }

            // Bond back into the tall angle and leave a ragged shelf at
            // the short one. The exposed end is cut on the same plane as
            // the upper contact, including the first stone over the shelf.
            int end = System.Math.Sign(profile.Retreat);
            float split = (profile.Upper.Center - arm.Wall.Center).Dot(arm.Along)
                            + end * profile.Upper.Half.Dot(arm.Along);
            float first = end < 0 ? split : -w, last = end < 0 ? w : split;
            Ridge(atlas, arm, end < 0 ? -w : split, end < 0 ? split : w, arm.Wall.Top);
            Ridge(atlas, arm, first, last, profile.Upper.Top);
            V u = At(arm.Along, 0), n = At(arm.Along.Right, 0), side = n * WallRadius;
            V origin = At(arm.Wall.Center, arm.Spring);
            int rows = System.Math.Abs(profile.Retreat);
            for (int k = 0; k < rows; ++k)
            {
                V low = origin + Y * (Stonework.Thickness * k);
                V high = origin + Y * (Stonework.Thickness * (k + 1));
                int count = (int)Max(2, Round((last - first) / (2.2f + arm.Hard)));
                float z = first;
                for (int j = 0; j < count; ++j)
                {
                    float next = j + 1 == count ? last : first + (last - first) * (j + ((k & 1) == 0 ? .79f : 1.16f)) / count;
                    Point p = island.Frame.ToGeographic(arm.Wall.Center + arm.Along * z);
                    float shade = Vein(p, high.Y, arm.Hard);
                    int skin = Tint(arm.Rock, .92f + .27f * shade);
                    int baseRock = Tint(skin, .47f + .19f * arm.Loss);
                    foreach (int sign in Sides)
                    {
                        V a = low + side * sign + u * z, b = a + u * (next - z);
                        V c = high + side * sign + u * next, d = c - u * (next - z);
                        Panel(a, b, c, d, n * sign, baseRock, Matte, skin);
                    }
                    z = next;
                }
                V heel = low + u * split, lip = high + u * split;
                if (k == 0) heel += Y * arm.Cap;
                Panel(heel - side, heel + side, lip + side, lip - side, u * end, Tint(arm.Rock, .54f), Matte, arm.Rock);
                if (k + 1 == rows)
                {
                    V head = lip + Y * arm.Cap;
                    Panel(lip - side, lip + side, head + side, head - side, u * end,
                          Tint(arm.Rock, .71f), Matte, Tint(arm.Rock, 1.29f));
                }
            }
        }

        void Ridge(IslandAtlas atlas, StoneArm arm, float from, float to, float height)
        {
            float w = (to - from) * .5f;
            float offset = from + w;
            int count = 2 * (int)Max(1, Round(w / (1.75f + .59f * arm.Hard)));
            V u = At(arm.Along, 0), n = At(arm.Along.Right, 0);
            V center = At(arm.Wall.Center + arm.Along * offset, height - arm.Cap);
            // Leave the load at the bay centre on a full stone. On the
            // sheltered side of a break the centre of this run has shifted.
            bool across = offset != 0 && from < 0 && to > 0;
            int peakAt = across ? System.Math.Max(1, System.Math.Min(count - 1,
                (int)Round(-from * count / (to - from)))) : count / 2;
            V rear = default, ridge = default, front = default, bed = default;
            for (int i = 0; i <= count; ++i)
            {
                float x = !across ? w * (2f * i / count - 1) : i <= peakAt
                    ? from * (1 - i / (float)peakAt) - offset
                    : to * ((i - peakAt) / (float)(count - peakAt)) - offset;
                Point p = island.Frame.ToGeographic(arm.Wall.Center + arm.Along * (offset + x));
                var state = atlas.Ruins[SurveyGrid.Index(p)];
                float vein = Vein(p, height, arm.Hard);
                float loss = arm.Loss * (.48f + .32f * vein + .39f * state.Fracture / 255f);
                bool corner = i == 0 || i == count;
                if (!corner && i != peakAt) x += (vein - .5f) * .69f;
                // The ridge can sag between the centre and the returns.
                // Keep the lower half of the cap intact across its width
                // so that either side can still carry a gallery spring.
                float aCut = .39f + .21f * vein, bCut = .52f - .19f * vein;
                float ridgeCut = .20f + .27f * vein;
                float limit = (arm.Cap * .5f) / Max(Max(aCut, bCut), ridgeCut);
                float edge = corner ? 0 : Min(limit, (.23f + 1.85f * loss) * (.41f + 1.25f * vein));
                V root = center + u * x, top = root + Y * arm.Cap;
                V a = top - n * WallRadius + (n * .18f - Y * aCut) * edge;
                V b = top + n * WallRadius - (n * .17f + Y * bCut) * edge;
                V peak = i == peakAt ? top : top - Y * (edge * ridgeCut);
                int cap = Mix(Tint(arm.Rock, 1.52f), 0x52603b, state.Damp / 255f * (.27f + .49f * loss));
                if (i > 0)
                {
                    int wash = Tint(cap, .66f);
                    Panel(bed - n * WallRadius, root - n * WallRadius, a, rear, -n, wash, Matte, cap);
                    Panel(bed + n * WallRadius, root + n * WallRadius, b, front, n, wash, Matte, cap);
                    Panel(rear, a, peak, ridge, Y, cap);
                    Panel(front, b, peak, ridge, Y, cap);
                }
                rear = a; front = b; ridge = peak; bed = root;
            }
        }
    }
}
