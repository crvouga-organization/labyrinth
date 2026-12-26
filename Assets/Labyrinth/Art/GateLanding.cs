using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        void PaveLanding(IslandAtlas atlas, GateLanding landing)
        {
            if (landing.Road == 0) return;
            const float pitch = GateLanding.Pitch;
            Point across = landing.Gate.Outward.Right;
            var source = atlas.Ancients.Sites[landing.Road - 1];
            float left = Rules.Clamp(landing.Depth / source.Height, 0, 1);
            for (int i = 0; i < landing.Rows; ++i)
            for (int j = -landing.Half; j < landing.Half;)
            {
                // Half stones begin alternate rows to break up the joints.
                int width = j + 1 < landing.Half && (i % 2 == 0 || j > -landing.Half) ? 2 : 1;
                Point p = landing.Centre(i, j) + across * ((width - 1) * pitch * .5f);
                Point at = island.Frame.ToGeographic(p);
                int k = SurveyGrid.Index(at);
                var r = atlas.Ruins[k];
                float use = (atlas.Ancients[k].Traffic + r.Road + atlas.Town[k].Traffic) / 765f;
                float edge = Abs((p - landing.Gate.Center).Dot(across)) / (landing.Half * pitch);
                float polish = Rules.Ease(use * (1 - edge * edge));
                float wet = r.Damp / 255f;
                float rise = .005f + .018f * left * (1 - .68f * polish);
                int stone = QuarryStone(atlas.Land[k].Rock);
                int earth = Mix(0x7f6445, 0x35392c, wet);
                int fresh = Mix(stone, 0xfde8bc, .11f + .24f * polish);
                float grain = Vein(at, StoneBed(p), left);
                int face = Tint(Mix(earth, fresh, .40f + .28f * left + .32f * polish), .89f + grain * .21f);
                int joint = Tint(earth, .52f);
                BedTile(p, joint, face, rise, width == 1 ? default : across);
                j += width;
            }
        }
    }
}
