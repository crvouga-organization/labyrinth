using System.Collections.Generic;
using static System.MathF;

namespace Labyrinth.Contracts
{
    // On the country side the outer piers shelter the shutter stops.
    // All bearings are measured from the surviving stone, in gate metres.
    public sealed class GateShelter
    {
        public enum Part { Corbel, Knee, Arm, Lintel, Cover }
        public readonly struct Member
        {
            public readonly Part Kind;
            public readonly Block Body;
            public readonly float Bottom;
            internal Member(Part kind, Block body, float bottom)
            {
                Kind = kind; Body = body; Bottom = bottom;
            }
        }

        public readonly Portal Gate;
        public readonly float Arm, Eaves;
        public readonly IReadOnlyList<Member> Members;
        readonly MillPart bounds;
        const float Back = PlantSupport.ShutterBed + .09f, Thickness = .108f, Run = .317f;
        public const float Bearing = GateSize.OuterTravel + .06f;

        GateShelter(Portal gate, int courses, float fall)
        {
            Gate = gate;
            Arm = gate.HalfWidth + .64f;
            Eaves = Back + courses * Run;
            var members = new List<Member>(14 + 2 * courses);
            float crest = float.MinValue, foot = float.MaxValue, halfWidth = 0;
            void Put(Part kind, float x, float half, float near, float far, float low, float high)
            {
                Point right = gate.Outward.Right;
                Point p = gate.Center + right * x - gate.Outward * ((near + far) / 2);
                Point h = right * half + gate.Outward * ((far - near) / 2);
                var box = new Block(p, new Point(Abs(h.X), Abs(h.Z)), gate.Base + high);
                members.Add(new Member(kind, box, gate.Base + low));
                halfWidth = Max(halfWidth, Abs(x) + half);
                crest = Max(crest, box.Top);
                foot = Min(foot, gate.Base + low);
            }

            // Tails are let into the pier. Each bed can advance only a
            // fraction of its length, with the inner half in compression.
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * Arm;
                for (int i = 0; i < 5; i++)
                {
                    float reach = Stonework.Thickness / 2 + (.18f + .024f * i) * (i + 1);
                    float y = Bearing - .34f - .363f * (5 - i);
                    Put(Part.Corbel, x, .251f + .032f * i, -.21f, reach, y, y + .363f);
                }
                Put(Part.Knee, x, .153f, 1.83f, Eaves - .71f, Bearing - .69f, Bearing - .34f);
                Put(Part.Arm, x, .211f, -.30f, Eaves - .09f, Bearing - .34f, Bearing);
            }
            // One through timber for each overlapping roof board.
            // The fall leads water away from the guides and their shoes.
            for (int i = 0; i < courses; i++)
            {
                float z = Back + i * Run, high = Bearing + .222f + fall * (courses - 1 - i);
                Put(Part.Lintel, 0, Arm + .25f, z, z + Run, Bearing, high);
                Put(Part.Cover, 0, Arm + .431f, z, z + Run, high, high + Thickness);
            }
            Members = members.AsReadOnly();
            Point broad = gate.Outward.Right * halfWidth + gate.Outward * ((Eaves + .30f) / 2);
            bounds = new MillPart(new Block(gate.Center - gate.Outward * ((Eaves - .30f) / 2),
                new Point(Abs(broad.X), Abs(broad.Z)), crest), foot);
        }

        public bool Crosses(Point a, float from, Point b, float to, float pad = 0, float height = 0)
        {
            if (Max(from, to) + height < bounds.Bottom || !bounds.Crosses(a, from, b, to, pad, height))
                return false;
            for (int i = 0; i < Members.Count; ++i)
            {
                Member member = Members[i];
                if (new MillPart(member.Body, member.Bottom).Crosses(a, from, b, to, pad, height)) return true;
            }
            return false;
        }

        internal static GateShelter Fit(IIsland island, IReadOnlyList<Block> walls)
        {
            if (!(island is ILayeredIsland { Atlas: { } })) return null;
            Portal g = island.Works.Entrance;
            if (g.HalfWidth <= 0) return null;
            // Keep a full bed above each mortise. Measure on both sides
            // of each tail in case a damaged head stopped short.
            float lower = float.MaxValue;
            for (int side = -1; side <= 1; side += 2)
                foreach (float across in new[] { .23f, 1.05f })
                {
                    Point p = g.Center + g.Outward.Right * (side * (g.HalfWidth + across));
                    float head = float.MinValue;
                    for (int i = 0; i < walls.Count; i++)
                    {
                        var wall = walls[i];
                        if (!wall.Contains(p) || Abs(wall.Half.Dot(g.Outward)) != Stonework.Thickness / 2) continue;
                        head = Max(head, walls.Profile(i).Head(p) - g.Base);
                    }
                    lower = Min(lower, head);
                }
            if (lower < Bearing + .54f) return null;
            int courses = System.Math.Min(9, 6 + (int)((lower - Bearing - .54f) / .168f));
            float wet = island.Sample(g.Center).Moisture;
            var roof = new GateShelter(g, courses, .044f + .041f * wet);
            // A shelf can be pitched into the outer face of a high
            // bank. Leave it off if a loaded crew could hit the foot.
            for (int side = -1; side <= 1; side += 2)
            for (float d = Foundations.Cell; d <= roof.Eaves; d += Foundations.Cell)
            {
                Point under = g.Center + g.Outward.Right * (side * roof.Arm) - g.Outward * d;
                if (island.Sample(under).Y + 2.25f > roof.bounds.Bottom) return null;
            }
            return roof;
        }
    }
}
