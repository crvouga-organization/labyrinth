using static System.MathF;

namespace Labyrinth.Contracts
{
    // Radii and joint centres in adult lengths. The last two columns
    // are the depth and forward reach of the low lip relative to the jaw,
    // measured from the detailed skin at the indicated tilt in radians.
    public readonly struct WildMuzzle
    {
        public const float CollarZ = .121f, Lean = .035f, Lower = .062f, Dip = .004f;
        public const float Limit = .998f;
        public readonly float High, Deep, SkullY, SkullZ, Tilt, Back, Depth, Forward;
        public float CollarY => High + .04f * Deep;
        public float HipY => Back + .37f * Deep;

        WildMuzzle(float high, float deep, float y, float z, float tilt,
                   float depth, float forward, bool flanks = false)
        {
            High = high; Deep = deep; SkullY = y; SkullZ = z; Tilt = tilt;
            Depth = depth; Forward = forward;
            Back = high + (flanks ? deep * .22f : .014f);
        }

        public static WildMuzzle For(Creature form) => form switch
        {
            Creature.Deer => new WildMuzzle(.54f, .195f, .893f, .343f, 1.13f, .2265f, .0186f),
            Creature.Goat => new WildMuzzle(.48f, .204f, .726f, .333f, 1.13f, .2386f, .0118f),
            Creature.Boar => new WildMuzzle(.402f, .25f, .442f, .328f, .5f, .3022f, .1694f),
            Creature.Hare => new WildMuzzle(.286f, .186f, .45f, .333f, .806f, .1935f, .05f, true),
            Creature.Rodent => new WildMuzzle(.225f, .15f, .302f, .299f, .398f, .1727f, .155f, true),
            Creature.Fox => new WildMuzzle(.417f, .165f, .555f, .327f, 1.036f, .2196f, .0367f),
            Creature.Cat => new WildMuzzle(.389f, .171f, .556f, .36f, .806f, .1871f, .0331f),
            Creature.Wolf => new WildMuzzle(.477f, .202f, .647f, .294f, 1.036f, .2908f, .0341f),
            Creature.Otter => new WildMuzzle(WildTrail.Immersion(form), .142f, .303f, .377f, .398f, .1544f, .0892f),
            Creature.Weasel => new WildMuzzle(.179f, .112f, .265f, .38f, .398f, .1259f, .078f),
            _ => default
        };

        // Bend at the shoulder, then project the resulting neck on the
        // water plane. The animal can reach farther on a descending bank.
        internal float Reach(float pitch, float level)
        {
            float y = CollarY - HipY, z = CollarZ + WildTrail.Hip;
            float high = HipY + y * Cos(Lean) - z * Sin(Lean) - High * Lower;
            float along = -WildTrail.Hip + y * Sin(Lean) + z * Cos(Lean);
            float rise = SkullY - CollarY, run = SkullZ - CollarZ;
            float neck = rise * rise + run * run;
            float down = high * Cos(pitch) - along * Sin(pitch) - Depth - level + Dip;
            // Same flexion limit as the posed neck.
            if (down * down > neck * Limit * Limit) return 0;
            return high * Sin(pitch) + along * Cos(pitch) + Sqrt(neck - down * down) + Forward;
        }
    }

    // World coordinates of the low lip and its wet source, height above the support in
    // metres, any small change of heading in radians and the lateral
    // rise per metre under the feet on a solid bank.
    internal readonly struct BankContact
    {
        internal const float MinimumDepth = .002f;
        public readonly Point At, Source;
        public readonly float Level, Turn, CrossSlope;

        public BankContact(Point at, Point source, float level, float turn, float crossSlope = 0)
        {
            At = at; Source = source; Level = level; Turn = turn; CrossSlope = crossSlope;
        }
    }

    public sealed partial class WildlifeRoutes
    {
        sealed partial class Fitting
        {
            bool NextBank(AnimalSpecies s, Point source, out Point lip)
            {
                lip = default;
                var at = surveyed[surveyed.Count - 1];
                if (at.Distance(source) > SurveyGrid.Step) return false;
                float y = TrailLevel(s, at, out float level);
                var foot = Footing(s, at, y, level);
                if (!BankEdge(s, foot, source, out var edge, out _)) return false;
                lip = edge.At;
                return true;
            }

            bool BankEdge(AnimalSpecies s, TrailPoint a, Point wet, out TrailPoint edge, out float depth)
            {
                edge = a;
                float soil = TrailLevel(s, a.At, out float stage);
                depth = stage - soil;
                if (depth > -.10f * s.Length) return false;
                for (int j = 0; j < 10; ++j)
                {
                    Point p = (wet + edge.At) * .5f;
                    float y = TrailLevel(s, p, out float water);
                    if (water > y) wet = p;
                    else
                    {
                        edge = Footing(s, p, y, water);
                        depth = water - y;
                    }
                }
                return a.At.Distance(edge.At) > .01f && depth > -.04f * s.Length;
            }

            BankContact? Drink(AnimalSpecies s, Point facing, Point source)
            {
                float size = s.Length;
                var mouth = WildMuzzle.For(s.Form);
                int last = steps.Count - 1;
                TrailPoint end = steps[last];
                var previous = steps[last > 0 ? last - 1 : 0];
                float draft = WildTrail.Immersion(s.Form) * size;
                // The visible sheet starts one millimetre above its bed.
                // Leave room for the two survey heights to be fitted.
                float best = BankContact.MinimumDepth;
                int stop = -1;
                TrailPoint step = default;
                BankContact? contact = null;

                // The feet can reach the middle of a pond narrower than
                // the animal. Stop earlier along the same approach or
                // turn slightly to reach water at the side of the trail.
                for (int arc = 0; arc < 11 && best < .008f; ++arc)
                {
                    float angle = (arc % 2 == 0 ? -1 : 1) * ((arc + 1) / 2) * .118f;
                    Measure(previous, end, angle, -1);
                    if (best > .004f) break;
                    int at = last;
                    for (int j = 1; j <= 26 && best < .013f; ++j)
                    {
                        float position = end.Along - size * (.026f * j);
                        if (position <= .03f) break;
                        while (at > 0 && steps[at - 1].Along >= position) --at;
                        var a = steps[at - 1];
                        var b = steps[at];
                        float u = (position - a.Along) / (b.Along - a.Along);
                        var p = a.At + (b.At - a.At) * u;
                        float y = TrailLevel(s, p, out float w);
                        var sole = Footing(s, p, y, w);
                        if (Passage(s, w - y) != TrailEnd.Resource) continue;
                        float rise = WildTrail.Height(sole, draft) - WildTrail.Height(a, draft);
                        float run = p.Distance(a.At);
                        if (run < .005f || Steep(s, run, rise) || run > .045f && Bend(s, a, sole, out _, out _) ||
                            Blocked(a, sole, .52f * size) || MeetsTree(a, sole, .52f * size, out _)) continue;
                        Measure(a, sole.Travel(a.Along + Sqrt(run * run + rise * rise)), angle, at);
                    }
                }
                if (stop >= 0)
                {
                    steps.RemoveRange(stop, steps.Count - stop);
                    steps.Add(step);
                }
                // Measure across the final stance, after the wettest
                // reachable lip has won. Leave the jaw solve intact.
                if (contact.HasValue && step.Support == WildSupport.Ground)
                {
                    var bank = contact.Value;
                    float half = WildTrail.HalfStance * size;
                    Point across = (bank.At - step.At).Unit.Right * half;
                    float side = (Level(step.At + across, out _) - Level(step.At - across, out _)) / (2 * half);
                    return new BankContact(bank.At, bank.Source, bank.Level, bank.Turn, side);
                }
                return contact;

                void Measure(TrailPoint a, TrailPoint b, float angle, int index)
                {
                    Point d = b.At - a.At;
                    float slope = (WildTrail.Height(b, draft) - WildTrail.Height(a, draft)) / Max(.0001f, d.Length);
                    var direction = d.Squared < .000001f ? facing : d.Unit;
                    if (angle != 0) direction = Point.Forward(direction.Yaw + angle);
                    float pitch = WildPose.Incline(slope, b.Buoyancy / 255f);
                    float length = .47f;
                    float offset = b.Support == WildSupport.Water ? mouth.High : 0;
                    Point tip = default;
                    float depth = 0, level = 0;
                    for (int i = 0; i < 4; ++i)
                    {
                        tip = b.At + direction * (length * size);
                        float bed = TrailLevel(s, tip, out float water);
                        level = water - b.Y;
                        depth = water - bed;
                        float reach = mouth.Reach(pitch, level / size + offset);
                        if (reach <= 0) return;
                        if (Abs(reach - length) < .001f) break;
                        length = reach;
                    }
                    if (depth <= best || !SamePool(tip, source)) return;
                    // The jaw can project past the shoulders. Sweep
                    // from the root to the lip over the same obstacles.
                    var jaw = new TrailPoint(tip, b.Y + level, WildSupport.Ground);
                    float cheek = .14f * size;
                    if (Blocked(b, jaw, cheek) || MeetsTree(b, jaw, cheek, out _)) return;
                    best = depth;
                    stop = index;
                    step = b;
                    contact = new BankContact(tip, source, level, angle);
                }
            }
        }
    }
}
