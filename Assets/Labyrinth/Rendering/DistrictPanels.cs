using System;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // A panel in the workshop is a pair of flat triangles with four distinct
    // corners. Fit the grain to the longer edge, distinguish a tall limewash
    // panel from rough ashlar and preserve the dark-to-light glazing gradient.
    // Shared or split faces keep their ordinary projection.
    internal static class DistrictPanels
    {
        public const byte Clay = 20, Timber = 24, CrossGrain = 28, Plaster = 32, Pane = 36, Lamp = 40, Drum = 44, Stone = 48, Flame = 52,
            Glow = 56, Rill = 60; // a steady light in its own colour, and running water
        // Charcoal on fire, where the panel is glass. Its lumps have no joints.
        public const byte Coal = Stone;
        // A shelf's worth of books on one panel of cloth.
        public const byte Books = 8;
        // A way into a thick wall, on one panel of stone. The shader draws the
        // jambs, the sill and a dim room, or the back of a niche.
        public const byte Opening = 12, Niche = Opening | 64;
        // A window with nobody home. The shader reads the high bits as well.
        public const byte DarkPane = Pane | 64;

        static bool TaperedWall(in Vertex a, in Vertex b, in Vertex c, in Vertex d)
        {
            // The daymark narrows as it rises. Ordinary blocks and rectangular
            // courses keep their bedding even when they have the same colour.
            if (a.Y != b.Y || c.Y != d.Y || a.Y >= c.Y ||
                a.NX != d.NX || b.NX != c.NX || a.NZ != d.NZ || b.NZ != c.NZ) return false;
            float x0 = b.X-a.X, z0 = b.Z-a.Z, x1 = c.X-d.X, z1 = c.Z-d.Z;
            return x1*x1+z1*z1 < .96f*(x0*x0+z0*z0);
        }

        internal static byte[] Fit(Chunk chunk)
        {
            // A ground face takes its finish from the occupied stage.
            if (chunk.Waterline.Length > 0) return chunk.Waterline;
            var v = chunk.Vertices;
            var f = chunk.Indices;
            if (chunk.Bark || chunk.Group == 2 || chunk.LeafCorners.Length > 0 ||
                f.Length < 6 || v.Length == 0 || v[0].Material == 7) return Array.Empty<byte>();
            // Coincident corners can be welded to a different panel, even
            // across a doorway. Reject either panel if one corner also serves
            // another triangle. Otherwise the provoking corner on one side of
            // a diagonal could select a finish from an adjacent panel.
            var marks = new byte[v.Length];
            for (int i = 0; i < f.Length; i++)
                if (marks[f[i]] < 3) ++marks[f[i]];
            for (int i = 0; i + 5 < f.Length; i += 3)
            {
                int a = f[i], b = f[i + 1], c = f[i + 2], d = f[i + 5];
                if (b != a + 1 || c != a + 2 || d != a + 3 || f[i + 3] != a || f[i + 4] != c) continue;
                if (marks[a] != 2 || marks[b] != 1 || marks[c] != 2 || marks[d] != 1) continue;
                ref readonly var foot = ref v[a];
                ref readonly var head = ref v[c];
                if (foot.Material > 1 && foot.Material != Finishes.SlateClad || head.Material != foot.Material) continue;
                bool flat = foot.NX == head.NX && foot.NY == head.NY && foot.NZ == head.NZ;
                if (!flat && (foot.Material != 0 || foot.NY < .01f || foot.NY > .05f ||
                    head.Y-foot.Y < 1.8f || !TaperedWall(foot,v[b],head,v[d]))) continue;
                float x = MathF.Abs(foot.X - head.X), y = MathF.Abs(foot.Y - head.Y);
                float z = MathF.Abs(foot.Z - head.Z);
                float up = MathF.Abs(foot.NY);
                byte kind;
                if (foot.Material == 1)
                {
                    bool top = up >= MathF.Max(MathF.Abs(foot.NX), MathF.Abs(foot.NZ));
                    kind = (top ? z > x : y > MathF.Max(x, z)) ? CrossGrain : Timber;
                }
                else if (!flat) kind = Drum;
                else if (up > .001f && up < .01f && y >= 1.8f && head.R > .62f && head.G > .52f)
                    kind = Plaster;
                // The smallest casement light stands 330 mm high and
                // the widest reveal spans 449 mm to the mullion. Require
                // a narrow, level pane. Wet slate can reflect the same
                // gradient across a broad ashlar or a sloping cut.
                else if (up < .01f && foot.B > foot.R && head.B > head.R &&
                         head.G - foot.G > .24f && head.B - foot.B > .22f &&
                         v[d].Y - foot.Y >= .30f && head.Y - v[b].Y >= .30f &&
                         foot.Y == v[b].Y && head.Y == v[d].Y &&
                         x*x + z*z <= .45f*.45f)
                    kind = Pane;
                else if (foot.NY > .49f && foot.NY < .9999f && y < .42f &&
                         head.G > foot.G && head.R > foot.R)
                    kind = Clay;
                else kind = Stone;
                // Keep the same source for each of the four corners of a cut.
                // The top two bits offset individual boards and masonry courses.
                int cut = (int)(foot.X * 71 + foot.Y * 83 + foot.Z * 47);
                // Wrap the same surface across four adjacent drum panels.
                if (kind == Drum)
                    cut = (int)MathF.Round(MathF.Atan2(foot.NX + head.NX,foot.NZ + head.NZ) *
                                           (District.DaymarkFaces / (2*MathF.PI)));
                int shift = (cut & 3) << 6;
                // Stone uses the last four kinds for the mirror and dip of
                // its bedding plane. All corners share the same quarry cut.
                if (kind == Stone) shift |= cut & 12;
                for (int k = 0; k < 4; ++k) marks[a + k] = (byte)(shift | kind | k);
                i += 3;
            }
            for (int i = 0; i < marks.Length; ++i)
                if (marks[i] < Clay) marks[i] = 0;
            return marks;
        }
    }
}
