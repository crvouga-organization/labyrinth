using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        const float WallRadius = Stonework.Thickness / 2;
        static readonly Point EastWall = new Point(1, 0), NorthWall = new Point(0, 1);
        static readonly Point[] WallSides = { EastWall, NorthWall, -EastWall, -NorthWall };

        // Each arm includes the entire square at both joints. Cut those
        // squares out of the run. One quoin carries all the returns there,
        // including any step in their surviving heights.
        sealed class StoneArm
        {
            public Block Wall;
            public Stonework.Crown Profile;
            public SiteRecord Ruin;
            public Point Along;
            public float Foot, Hard, Loss, Half, Cap;
            public int Rock, Lifts, Jamb, Light;
            public float Thickness, Shoulder;
            public StoneArm Socket;
            public bool Slab => Thickness > 0;
            public Portal Opening;
            public GateSize Leaf;
            public StoneJoint Left, Right;
            // The short transverse screen has no other arms to tie.
            public bool Screen => Jamb == 0 && Light == 0 && !Slab && Half < Stonework.Bay / 2;
            // At a light the pier runs through to its exposed back. The
            // next stone gives just one end to the shared square joint.
            public float End => Slab ? Shoulder / 2 : Light != 0 ? Half - (Jamb == 0 ? WallRadius : 0) :
                Half - (Screen ? .13f + .12f * Loss : Stonework.Thickness);
            public float Spring => Wall.Top - Cap;
        }

        sealed class StoneJoint
        {
            public Point Center;
            public StoneArm Owner;
            public float Foot = float.MaxValue;
            public readonly StoneArm[] Arms = new StoneArm[4];

            static int Side(Point d) => d.X > 0 ? 0 : d.Z > 0 ? 1 : d.X < 0 ? 2 : 3;

            public void Take(StoneArm arm, Point direction)
            {
                Arms[Side(direction)] = arm;
                if (Owner == null || arm.Profile.Head(Center) > Owner.Profile.Head(Center)) Owner = arm;
                Foot = Min(Foot, arm.Foot);
            }

            // The last through-stone on a lower cross wall continues at
            // the same elevation into the face of the taller structure.
            public float Cross(Point normal, float above, float below)
            {
                float level = above;
                void Try(StoneArm arm)
                {
                    if (arm == null || arm.Screen || arm.Jamb != 0 || arm.Light != 0) return;
                    if (arm.Spring > level && arm.Spring < below) level = arm.Spring;
                }
                Try(Arms[Side(normal)]);
                Try(Arms[Side(-normal)]);
                return level;
            }

            // Short returns leave a much longer side exposed. Carry the
            // facing round it with a broader heel than on a straight joint.
            public float Shoulder(Point outward, float head)
            {
                var across = Arms[Side(outward)];
                if (across != null) return .16f;
                var back = Arms[Side(-outward)];
                if (back != null) return .71f + .46f * Rules.Ease((head - back.Profile.Head(Center)) / 6);
                int k = Side(outward);
                return Arms[(k + 1) % 4] == null || Arms[(k + 3) % 4] == null ? 1.1f : .075f;
            }
        }

        enum WallUse : byte { Bank, Yard, Gallery, Sled, Water, Store }
        struct WallBay
        {
            public WallUse Use;
            public float Traffic, Haul;
            public SiteRecord Original, Cover, Load;
        }

        static Point BayCenter(Point p)
        {
            const float pitch = Stonework.Bay;
            return new Point(Round(p.X / pitch) * pitch, Round(p.Z / pitch) * pitch);
        }

        // Court and mechanism sites are geographic. Recover their occupied
        // bay, including the offset of a pan or collecting basin from its
        // centre. A roof is a bearing only where its survey still survives.
        Dictionary<Point, WallBay> WallBays(IslandAtlas atlas)
        {
            var bays = new Dictionary<Point, WallBay>();
            foreach (var s in atlas.Ancients.Sites)
            {
                // The latch is fixed to a gate. It has no separate
                // collecting court and must not displace the store.
                if (s.Kind == Feature.Mechanism && s.Subtype == 5) continue;
                if (s.Kind is not (Feature.Court or Feature.Gallery or Feature.Terrace or Feature.Cistern or
                    Feature.Canal or Feature.Mechanism or Feature.Roof)) continue;
                Point p = BayCenter(island.Frame.ToWorld(s.At));
                bays.TryGetValue(p, out var bay);
                if (s.Kind == Feature.Roof) bay.Original = s;
                else if (s.Kind == Feature.Mechanism)
                {
                    bay.Use = s.Subtype < 3 ? WallUse.Sled : WallUse.Water;
                    if (s.Subtype == 2 || s.Subtype == 4) bay.Load = s;
                }
                else if (s.Kind is Feature.Cistern or Feature.Canal || s.Why == Cause.Water) bay.Use = WallUse.Water;
                else if (s.Why == Cause.Storage) bay.Use = WallUse.Store;
                else if (s.Kind == Feature.Court) bay.Use = WallUse.Yard;
                else if (s.Kind == Feature.Gallery) bay.Use = WallUse.Gallery;
                bay.Traffic = Max(bay.Traffic, atlas.Ancients[s.Cell].Traffic / 255f);
                bays[p] = bay;
            }
            // Charge the recorded run plus 1.75 m of haul per metre
            // of lift. The grade is in half-percent units. Use the
            // hardest delivery to either end of a built link.
            foreach (var s in atlas.Ancients.Sites)
            {
                if (s.Kind is not (Feature.Causeway or Feature.Stair)) continue;
                foreach (int sign in Sides)
                {
                    Point p = BayCenter(island.Frame.ToWorld(s.At + s.Direction * (s.Radius * sign)));
                    if (!bays.TryGetValue(p, out var bay)) continue;
                    bay.Haul = Max(bay.Haul, s.Radius * 2 * (1 + 1.75f * s.Subtype * .005f));
                    bay.Traffic = Max(bay.Traffic, atlas.Ancients[s.Cell].Traffic / 255f);
                    bays[p] = bay;
                }
            }
            foreach (var s in atlas.Ruins.Sites)
            {
                if (s.Kind != Feature.Roof) continue;
                Point p = BayCenter(island.Frame.ToWorld(s.At));
                bays.TryGetValue(p, out var bay);
                bay.Cover = s;
                bays[p] = bay;
            }
            return bays;
        }

        IEnumerable<Chunk> BondedWalls(IslandAtlas atlas)
        {
            var joints = new Dictionary<Point, StoneJoint>();
            var arms = new List<StoneArm>(finishedWalls.Count);
            var bays = WallBays(atlas);
            StoneJoint Tie(StoneArm arm, int sign)
            {
                Point outward = arm.Along * sign;
                Point p = arm.Wall.Center + outward * (arm.Half - WallRadius);
                // A split can put this contact half an ulp away from
                // the transverse arm. Resolve against its common bay.
                if (arm.Light != 0)
                {
                    Point seat = arm.Opening.Center + outward * (Stonework.Bay / 2);
                    if (seat.Distance(p) > .001f)
                        throw new System.InvalidOperationException("Broken bay at sluice return");
                    p = seat;
                }
                if (!joints.TryGetValue(p, out var joint))
                    joints.Add(p, joint = new StoneJoint { Center = p });
                joint.Take(arm, -outward);
                return joint;
            }

            int i = 0;
            foreach (var s in atlas.Ruins.Sites)
            {
                if (s.Kind is not (Feature.Ruin or Feature.Rubble)) continue;
                var profile = finishedWalls.Profile(i);
                var b = profile.Bed;
                var parent = atlas.Ancients.Sites[s.Parent - 1];
                var wear = atlas.Ruins[s.Cell];
                Point axis = b.Half.X > b.Half.Z ? EastWall : NorthWall;
                float half = Max(b.Half.X, b.Half.Z);
                int rock = QuarryStone((Lithology)parent.Subtype);
                float foot = s.Y;
                // A corner sample misses a gully under the middle of a face.
                int cuts = (int)Ceiling(half * 2);
                for (int k = 0; k <= cuts; ++k)
                {
                    Point p = b.Center + axis * (half * (2f * k / cuts - 1));
                    foot = Min(foot, Min(StoneBed(p + axis.Right * WallRadius), StoneBed(p - axis.Right * WallRadius)));
                }
                foot -= .35f;
                if (s.Kind == Feature.Rubble)
                {
                    if (axis.Dot(WorkAxis(s.Direction)) < 0) axis = -axis;
                    Slump(b, axis, half, foot, rock, atlas, s, parent);
                    ++i;
                    yield return null;
                    continue;
                }

                float lost = Rules.Clamp(1 - s.Height / parent.Height, 0, 1);
                float damage = Min(1, .42f * wear.Fracture / 255f + .49f * lost +
                    .26f * wear.Roots / 255f + .19f * (1 - s.Year / 3200f));
                var arm = new StoneArm
                {
                    Wall = b, Profile = profile, Along = axis, Half = half, Ruin = s, Foot = foot,
                    Hard = atlas.Land[parent.Source].Resistance / 255f, Loss = damage, Rock = rock,
                    Lifts = System.Math.Max(0, (int)Round((b.Top - island.Walls[i].Top) / Stonework.Thickness)),
                    Cap = Min((b.Top - foot) * .19f, .45f + .54f * damage)
                };
                if (half < Stonework.Bay / 2) FindGuide(atlas, arm);
                if (!arm.Screen && !arm.Slab)
                {
                    if (arm.Jamb != -1 && arm.Light != -1) arm.Left = Tie(arm, -1);
                    if (arm.Jamb != 1 && arm.Light != 1) arm.Right = Tie(arm, 1);
                }
                arms.Add(arm);
                ++i;
            }

            // Pair each thin screen with the reveal that receives it.
            // A socket shares its edge with the slab, never its faces.
            foreach (var pier in arms)
            {
                if (pier.Light == 0 || pier.Slab) continue;
                Point dir = pier.Along * pier.Light;
                Point at = pier.Wall.Center + dir * pier.Half;
                foreach (var screen in arms)
                {
                    if (!screen.Slab || !screen.Wall.Contains(at)) continue;
                    float reach = (screen.Wall.Center - at).Dot(dir) + screen.Half;
                    if (pier.Socket != null || screen.Socket != null || screen.Wall.Top > pier.Wall.Top ||
                        reach < .12f || reach > screen.Half * 2 - .04f)
                        throw new System.InvalidOperationException("Unsupported screen at the sluice");
                    pier.Socket = screen;
                    screen.Socket = pier;
                    screen.Shoulder = reach;
                }
            }

            // Scale the quarry beds against the two exposed elevations.
            // Tall districts spend the same detail on working edges and
            // bring up fewer, broader blocks for the upper banks.
            float area = 0;
            foreach (var arm in arms) area += 4 * arm.End * ((arm.Profile.Stepped ? arm.Profile.Upper.Top : arm.Wall.Top) - arm.Ruin.Y);
            float highBond = Max(bond, Sqrt(area / 33900));
            Shelter(island.EntranceShelter());
            foreach (var arm in arms)
            {
                if (arm.Slab) LightScreen(atlas, arm);
                else if (arm.Jamb != 0) GatePier(atlas, arm);
                else if (arm.Light != 0) SluiceReturn(atlas, arm);
                else
                {
                    foreach (int sign in Sides)
                    {
                        Point n = arm.Along.Right * sign;
                        bays.TryGetValue(arm.Wall.Center + n * (Stonework.Bay / 2), out var bay);
                        new WallFace(this, atlas, arm, n, bay, highBond).Build();
                    }
                    Coping(atlas, arm);
                    if (arm.Screen) ScreenEnds(arm, atlas.Ruins[arm.Ruin.Cell]);
                }
                // Emit a joint when its tallest arm is laid. Enumeration of
                // the lookup table must never decide the order of the mesh.
                if (arm.Left?.Owner == arm) Quoin(atlas, bays, arm.Left);
                if (arm.Right?.Owner == arm) Quoin(atlas, bays, arm.Right);
                yield return null;
            }
        }

        // The two walks go around this low, solid screen. Run its
        // courses right through to both ends. A pair of heavy corner
        // returns here would read as the jambs of a blocked passage.
        void ScreenEnds(StoneArm arm, RuinCell state)
        {
            float mitre = arm.Half - arm.End;
            int rows = (int)Max(2, Round((arm.Wall.Top - arm.Foot) / 1.36f));
            int stain = Mix(0x784d36, 0x37563a, state.Damp / 255f);
            foreach (int sign in Sides)
            {
                V n = At(arm.Along * sign, 0), u = V.Cross(Y, n);
                V root = At(arm.Wall.Center, arm.Foot) + n * arm.End;
                V a = root - u * WallRadius, b = root + u * WallRadius;
                V c = b + (n - u) * mitre, d = a + (n + u) * mitre;
                for (int i = 1; i <= rows; ++i)
                {
                    float height = (arm.Wall.Top - arm.Foot) * i / rows;
                    V lift = Y * (arm.Foot + height - a.Y);
                    float grain = Vein(arm.Ruin.At, a.Y, arm.Hard);
                    int color = Tint(arm.Rock, .76f + .34f * grain);
                    int heel = Mix(color, stain, i == 1 ? .79f : .33f);
                    Panel(a, d, d + lift, a + lift, n, heel, Matte, color);
                    Panel(d, c, c + lift, d + lift, n, heel, Matte, color);
                    Panel(c, b, b + lift, c + lift, n, heel, Matte, color);
                    a += lift; b += lift; c += lift; d += lift;
                }
                Panel(a, b, c, d, Y, arm.Rock);
            }
        }

        // The weathering bed reaches half way along the quoin beyond
        // the last timber. Give it that exact patch of stone, including
        // the rake at the end of the fascia. Adjacent galleries can
        // have different ceiling heights.
        void Quoin(IslandAtlas atlas, Dictionary<Point, WallBay> bays, StoneJoint joint)
        {
            var arm = joint.Owner;
            float head = arm.Profile.Head(joint.Center);
            Point p = island.Frame.ToGeographic(joint.Center);
            var state = atlas.Ruins[SurveyGrid.Index(p)];
            float grain = Vein(p, head, arm.Hard);
            float nick = .084f + .20f * arm.Loss + .095f * grain;
            int dry = Mix(arm.Rock, 0xdcc6a1, .133f * arm.Hard);
            int dark = Mix(0x554633, 0x48543d, state.Damp / 255f);
            V center = At(joint.Center, head);
            for (int k = 0; k < 4; ++k)
            {
                var other = joint.Arms[k];
                var prev = joint.Arms[(k + 3) % 4];
                var next = joint.Arms[(k + 1) % 4];
                V n = At(WallSides[k], 0), u = At(WallSides[(k + 1) % 4], 0);
                bool seam = prev != null && next != null && other == null && joint.Arms[(k + 2) % 4] == null;
                float left = other == null && prev == null ? WallRadius - nick : WallRadius;
                float right = other == null && next == null ? WallRadius - nick : WallRadius;
                V a = center + n * WallRadius - u * left, b = center + n * WallRadius + u * right;
                Tri(center, a, b, Y, Tint(dry, .85f), Matte, dry);
                bool chamfer = right < WallRadius;
                V c = center + u * WallRadius + n * right;
                if (chamfer) Tri(center, b, c, Y, dry);
                float low = other?.Profile.Head(joint.Center) ?? joint.Foot;
                if (head - low < .0001f) continue;
                (float start, float end) Eave(StoneArm support, int sign)
                {
                    if (other != null || support == null) return default;
                    Point along = WallSides[(k + 1) % 4] * sign;
                    Point bay = joint.Center + (WallSides[k] + along) * (Stonework.Bay / 2);
                    if (!bays.TryGetValue(bay, out var room)) return default;
                    var roof = room.Cover;
                    if (roof.Kind != Feature.Roof || Abs(WorkAxis(roof.Direction).Dot(along)) < .99f ||
                        EaveReach(bay, -along, roof.Radius, roof.Y) < roof.Radius) return default;
                    return (roof.Y + roof.Height * BeamFraction, roof.Y + roof.Height);
                }
                var before = Eave(prev, -1);
                var after = Eave(next, 1);
                float height = head - low;
                int count = (int)Max(1, Round(height / (1.18f + .56f * bond + .33f * arm.Hard)));
                float at = low;
                for (int row = 0; row < count; ++row)
                {
                    float target = low + height * (row + 1) / count;
                    float cut = Vein(p, target, arm.Hard);
                    float to = row == count - 1 ? head : target + (cut - .5f) * .54f;
                    float reveal = Rules.Ease((at - arm.Ruin.Y - 2) / 5);
                    int face = Tint(dry, (.76f + .31f * cut) * (1 - reveal * (.13f + .22f * grain)));
                    if (to == head) face = Mix(face, 0xf1d8a5, .19f + .33f * arm.Hard);
                    float damp = state.Damp / 255f;
                    int heel = Mix(face, dark, .18f + .61f * Rules.Ease((arm.Ruin.Y + .91f - at) * .81f) + .17f * damp);
                    heel = Tint(heel, 1 - reveal * (.26f + .09f * arm.Loss));
                    if (seam)
                    {
                        // No buttress here. The courses keep the stain of
                        // the adjoining face through the end-to-end bond.
                        float wet = damp + (1 - damp) * state.Shade / 255f;
                        float fall = Rules.Ease((head - to) / (2 * Stonework.Thickness));
                        int body = Mix(arm.Rock, dark, (.40f + .52f * wet) * fall);
                        face = Tint(body, (.84f + .25f * cut) * (1 - .26f * fall));
                        heel = Tint(Mix(body, dark, wet), .52f + .19f * cut);
                    }
                    V baseAt = Y * (at - head), top = Y * (to - head);
                    if (at < before.end && to > before.start || at < after.end && to > after.start)
                    {
                        TrimEave(center, n, -u, left, at, to, before, heel, face);
                        TrimEave(center, n, u, right, at, to, after, heel, face);
                    }
                    else if (to - at < .29f || at > arm.Ruin.Y + 3.3f || other != null)
                        Panel(a + baseAt, b + baseAt, b + top, a + top, n, heel, Matte, face);
                    else
                    {
                        V slope = top - Y * Min(.13f, .12f * (to - at));
                        float edge = .067f + .055f * arm.Loss;
                        V f = a + slope + u * edge - n * edge;
                        V g = b + slope - u * edge - n * edge;
                        Facet(a + baseAt, b + baseAt, g, f, n, heel, face);
                        Facet(f, g, b + top, a + top, n, Tint(heel, .88f), face);
                        Tri(a + baseAt, f, a + top, n, heel, Matte, dry);
                        Tri(b + baseAt, g, b + top, n, heel, Matte, face);
                    }
                    if (chamfer)
                        Panel(b + baseAt, c + baseAt, c + top, b + top, n + u, heel, Matte, face);
                    at = to;
                }
            }
        }

        void TrimEave(V center, V n, V u, float width, float low, float high,
                      (float start, float end) bed, int heel, int face)
        {
            V p = center + n * WallRadius - Y * center.Y;
            void Strip(float from, float to)
            {
                if (to - from < .0001f) return;
                V a = p + Y * from, b = p + Y * to;
                Panel(a, a + u * width, b + u * width, b, n, heel, Matte, face);
            }
            if (bed.end <= bed.start || bed.end <= low || bed.start >= high)
            {
                Strip(low, high);
                return;
            }
            Strip(low, bed.start);
            Strip(bed.end, high);
            // The fascia leaves just a sloping fillet at the centre.
            float start = Max(low, bed.start), end = Min(high, bed.end);
            V lip = p + Y * start, head = p + Y * end;
            V Flare(float y) => u * (FasciaSplay * (bed.end - y) / (bed.end - bed.start));
            Tri(lip, lip + Flare(start), head, n, heel);
            if (bed.end - end > .0001f)
                Tri(head, head + Flare(end), lip + Flare(start), n, heel);
        }
    }
}
