using System.Linq;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Player;
using Labyrinth.Simulation;
using Labyrinth.World;
using static Labyrinth.Checks.Program;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static void CheckOuterWorks(SurveyedIsland island, Chunk mesh)
        {
            var g = island.Works.Entrance;
            var landing = island.EntranceLanding();
            var roof = island.EntranceShelter();
            string name = $"Outer gate on {island.Seed}";
            Require(landing.Road > 0 && landing.Depth > 0 && landing.Near > GateSize.Outer.HalfDepth,
                    name + " lost its road at the landing");
            var way = mesh.Flagstones.Where(t => t.A.Distance(g.Center) <= landing.Far + g.HalfWidth).ToArray();
            var steps = new OutdoorSteps(island, null);

            static bool Over(Point p, Point a, Point b, Point c)
            {
                float Cross(Point x, Point y) => (p - x).Dot((y - x).Right);
                float i = Cross(a, b), j = Cross(b, c), k = Cross(c, a);
                return Min(i, Min(j, k)) >= -.00001f || Max(i, Max(j, k)) <= .00001f;
            }
            for (int row = 0; row < landing.Rows; ++row)
            for (int col = -landing.Half; col < landing.Half; ++col)
            {
                Point p = landing.Centre(row, col);
                float y = island.Sample(p).Y;
                Require(landing.Paved(p) && way.Any(t => Over(p, t.A, t.B, t.C)), $"{name} has no stone under {p}");
                var strike = steps.Strike(p, y, 0, 1, 1, false, 0, 0, default);
                Require(strike.Surface == Labyrinth.Audio.Footing.Stone && !steps.Root(p, y, 1, out _),
                        $"{name} admits soft soil under the stone at {p}");
            }
            Require(!landing.Paved(g.Center) && !landing.Paved(g.Center - g.Outward * (landing.Far + .01f)) &&
                    landing.Tread(g.Center) > 0 && landing.Tread(g.Center + g.Outward.Right * g.HalfWidth) == 0,
                    name + " paved outside the surviving bed");

            // If the road has been lost there is no cut landing, even
            // if enough of each head survives to bear the roof.
            var ruins = island.Atlas.Ruins;
            var rest = ruins.Sites.Where(s => s.Kind != Feature.Road || s.Parent != landing.Road).ToArray();
            var bare = new StoneTrial(island, new LayerMap<RuinCell>(ruins.Cells.ToArray(), rest), island.Walls);
            Require(bare.EntranceLanding().Road == 0 && bare.EntranceLanding().Tread(g.Center) == 0 &&
                    (bare.EntranceShelter() == null) == (roof == null),
                    name + " invented a landing or changed the guide head after losing the terminal road");
            if (roof == null) return;

            foreach (var piece in roof.Members)
            {
                var box = piece.Body;
                Point p = box.Center - g.Center;
                Require(Abs(p.Dot(g.Outward.Right)) - Abs(box.Half.Dot(g.Outward.Right)) > g.HalfWidth ||
                        Abs(p.Dot(g.Outward)) - Abs(box.Half.Dot(g.Outward)) > PlantSupport.ShutterBed,
                        name + " obstructed the leaf");
            }
            // Lowering one bearing must cost the span but leave the
            // landing, its traffic and the opposite cheek where they were.
            Point socket = g.Center + g.Outward.Right * roof.Arm;
            var broken = island.Walls.Select(b => b.Contains(socket)
                ? new Block(b.Center, b.Half, g.Base + Stonework.Bearing) : b).ToArray();
            var weaker = new StoneTrial(island, ruins, broken);
            Require(weaker.EntranceShelter() == null && weaker.EntranceLanding().Road == landing.Road &&
                    weaker.EntranceLanding().Tread(g.Center) == landing.Tread(g.Center),
                    name + " hangs from one pier or loses its bed with the roof");

            using var contacts = new SurveyContacts();
            contacts.Bind(island, new MotionFrame());
            var air = new Ground(island, false);
            foreach (int direction in new[] { -1, 1 })
            {
                var along = g.Outward * direction;
                Point a = g.Center + along * landing.Far, b = g.Center - along * landing.Far;
                float eyes = g.Base + 1.6f;
                Require(contacts.Clear(a, eyes, b, eyes, .44f) && air.Visible(b, eyes, a, eyes) &&
                        !roof.Crosses(a, g.Base, b, g.Base, Rules.FreightRadius, 2.25f),
                        name + " obstructed a loaded crossing under an open shutter");
                Point over = g.Center - g.Outward * ((landing.Near + roof.Eaves) / 2);
                float y = g.Base + GateShelter.Bearing;
                float from = y - direction, to = y + direction;
                var contact = new SoundContact(Cue.Bird, over, to).Screened(island, new AcousticScene(over, from, 0));
                Require(roof.Crosses(over, from, over, to) && !contacts.Clear(over, from, over, to) &&
                        !air.Visible(over, from, over, to) && contact.Obstruction > 0,
                        name + " has no screen through the roof");
            }
        }
    }
}
